"""Signing is fail-closed. Positive validation uses a genuine Unity tarball separately."""
import contextlib
import gzip
import hashlib
import io
import json
import subprocess
import sys
import os
import tarfile
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import package_release_snapshot as release
import signed_upm


class SignedUpmTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.target = self.root / "result.tgz"
        self.files = {"package/package.json": b'{"name":"com.test.pose","version":"1.0.0"}',
                      "package/RuntimeData~/asset": b"asset", "package/Samples~/Sample.unity": b"scene"}

    @unittest.skipUnless(os.getenv("HV_UPM_SIGNED_TEST_PACKAGE"), "Set a genuine Unity-signed fixture for CMS integration")
    def test_real_unity_archive_and_tampered_variants(self):
        # This test uses a cached Unity registry tarball. Never ship a private key or a mock trust store.
        path = Path(os.environ["HV_UPM_SIGNED_TEST_PACKAGE"])
        with tarfile.open(path, 'r:gz') as tar:
            files = {m.name: tar.extractfile(m).read() for m in tar if m.isfile()}
        signature = files.pop(signed_upm.ATTEST)
        files.pop(signed_upm.LEGACY, None)
        verified = signed_upm.verify(path, files)
        self.assertEqual(verified["channel"], "unity")
        with self.assertRaisesRegex(ValueError, "organization"):
            signed_upm.verify(path, files, organization="123")
        # The last byte may be in the timestamp token. Verify that too.
        with self.assertRaisesRegex(ValueError, "signature"):
            signed_upm._verify_cms(signature[:-1] + bytes([signature[-1] ^ 8]))
        self.target.write_bytes(gzip.compress(gzip.decompress(path.read_bytes()) + bytes(512)))
        with self.assertRaisesRegex(ValueError, "digest"):
            signed_upm.verify(self.target, files)
        files['package/package.json'] = b'{}'
        with self.assertRaisesRegex(ValueError, "payload differs"):
            signed_upm.verify(path, files)

    def test_legacy_exporters_require_explicit_local_mode_before_writing(self):
        import package_input
        import package_upm
        for module, argv in [(package_input, ['--root', str(self.root), '--output', str(self.root/'local')]),
                             (package_upm, [str(self.root/'missing.unitypackage'), '--source-root', str(self.root),
                                            '--dest', str(self.root/'local')])]:
            error = io.StringIO()
            with self.subTest(module=module.__name__), patch.object(sys, 'argv', [module.__name__, *argv]), \
                    contextlib.redirect_stderr(error), self.assertRaises(SystemExit):
                module.main()
            self.assertIn('--unsigned-local', error.getvalue())
            self.assertFalse((self.root/'local').exists())

    def test_manifest_normalization_rewrites_only_reviewed_manifest_digest(self):
        manifest = 'package/package.json'
        index = 'package/asset-sha256.json'
        source = dict(self.files)
        rows = {name[len('package/'):]:hashlib.sha256(data).hexdigest() for name,data in source.items()}
        source[index] = json.dumps(rows).encode()
        payload = signed_upm.signing_payload(source)
        updated = json.loads(payload[index])
        self.assertEqual(updated['package.json'], hashlib.sha256(payload[manifest]).hexdigest())
        self.assertEqual(payload, signed_upm.signing_payload(payload))
        self.assertEqual(updated['RuntimeData~/asset'], rows['RuntimeData~/asset'])
        source['package/RuntimeData~/asset'] = b'unreviewed'
        with self.assertRaisesRegex(ValueError, 'closure'):
            signed_upm.signing_payload(source)

    def test_unity_packing_isolated_from_parent_revision(self):
        signed_upm.isolate(self.root)
        self.assertTrue((self.root/'.git').is_dir())
        with self.assertRaises(FileExistsError):
            signed_upm.isolate(self.root)
        stage = self.root/'source'
        payload = signed_upm.signing_payload(self.files)
        signed_upm.prepare(stage, payload)
        self.assertEqual(subprocess.check_output(['git', 'rev-parse', '--absolute-git-dir'],
                                                cwd=stage, text=True).strip().replace('\\','/'),
                         (self.root/'.git').resolve().as_posix())
        self.assertEqual(payload['package/package.json'],
                         b'{\n  "name": "com.test.pose",\n  "version": "1.0.0"\n}\n')
        self.assertEqual(payload['package/RuntimeData~/asset'], b"asset")
        with self.assertRaisesRegex(ValueError, 'Duplicate'):
            signed_upm.signing_payload({'package/package.json': b'{"name":"a","name":"b"}'})

    @unittest.skipUnless(all(os.getenv(k) for k in ('HV_UPM_TEST_INPUT_DIR', 'HV_UPM_TEST_SIGNED_DIR',
                                                    'HV_UNITY_ORGANIZATION_ID')), "Requires real paired organization signatures")
    def test_genuine_organization_pair_and_wrong_organization(self):
        organization = os.environ['HV_UNITY_ORGANIZATION_ID']
        for name in release.PACKAGES:
            source = Path(os.environ['HV_UPM_TEST_INPUT_DIR']) / name
            files = {'package/'+k: (source/k).read_bytes() for k in release.file_hashes(source)}
            manifest = json.loads(files['package/package.json'])
            self.assertEqual(manifest['name'], name)
            target = self.root / (name+'-'+manifest['version']+'.tgz')
            receipt = signed_upm.publish(target, files, organization, os.environ['HV_UPM_TEST_SIGNED_DIR'])
            self.assertTrue(receipt['organization_name'])
            self.assertEqual(receipt['organization'], organization)
            self.assertEqual(receipt['channel'], 'public')
            wrong = '2' if organization == '1' else '1'
            with self.assertRaisesRegex(ValueError, 'organization'):
                signed_upm.verify(target, signed_upm.signing_payload(files), wrong)

    def test_no_silent_unsigned_release(self):
        with self.assertRaisesRegex(ValueError, "organization"):
            release.build(self.root, self.root/"output", {})
        self.assertFalse((self.root/"output").exists())

    def test_explicit_unsigned_does_not_accept_signing_options(self):
        with self.assertRaises(ValueError):
            release.build(self.root, self.root/"output", {}, unsigned_local=True, organization="123")
        self.assertFalse((self.root/"output").exists())

    def test_no_credentials_no_fallback(self):
        with patch.object(signed_upm.os, "environ", {}):
            with self.assertRaisesRegex(ValueError, "UPM_SERVICE_ACCOUNT"):
                signed_upm.publish(self.target,self.files,"123")
        self.assertFalse(self.target.exists())

    def test_no_bare_tarball_as_signed_input(self):
        release.write_tgz(self.target,self.files)
        with self.assertRaisesRegex(ValueError,"attestation"):
            signed_upm.verify(self.target,self.files,organization="123")

    def test_junk_signature_rejected(self):
        release.write_tgz(self.target,{"package/.attestation.p7m":b"invalid",**self.files})
        with self.assertRaises(ValueError):
            signed_upm.verify(self.target,self.files,organization="123")

    def test_stage_keeps_tilde_payload_and_refuses_overwrite(self):
        stage = self.root/"content"
        signed_upm.prepare(stage,self.files)
        self.assertEqual((stage/"RuntimeData~/asset").read_bytes(),b"asset")
        self.assertEqual((stage/"Samples~/Sample.unity").read_bytes(),b"scene")
        with self.assertRaises(FileExistsError):
            signed_upm.prepare(stage,self.files)

    def test_unsafe_or_presigned_input_rejected(self):
        for name in ("../outside","package/../outside","package/.attestation.p7m","package/.signature",
                     "package/C:/foo","package/a\\b","package//file","package/./file"):
            with self.subTest(name=name),self.assertRaises(ValueError):
                signed_upm.prepare(self.root/"invalid",dict(self.files,**{name:b'oops'}))
            self.assertFalse((self.root/"invalid").exists())
        self.assertFalse((self.root/"outside").exists())


if __name__ == "__main__":
    unittest.main()
