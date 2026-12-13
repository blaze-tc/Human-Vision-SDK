"""Pack and verify UPM tarballs. Released payload bytes must equal the reviewed input."""
import base64
import gzip
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tarfile
import tempfile

ATTEST = 'package/.attestation.p7m'
LEGACY = 'package/.signature'


def check_organization(value):
    if not isinstance(value, str) or not re.fullmatch(r'[1-9][0-9]{0,24}', value):
        raise ValueError('A numeric Unity Cloud organization ID is required to sign a release')


def _payload(files):
    seen = set()
    for key in files:
        if (not key.startswith('package/') or '\\' in key or ':' in key or '\x00' in key or
                any(s in ('', '.', '..') or s.endswith((' ', '.')) for s in key.split('/')) or
                key.casefold() in seen or key.casefold() in (ATTEST, LEGACY)):
            raise ValueError('Unsafe or reserved UPM payload path: '+key)
        seen.add(key.casefold())
    if 'package/package.json' not in files:
        raise ValueError('Missing package manifest')


def isolate(root):
    """Prevent Unity from stamping an enclosing worktree's remote and revision."""
    boundary = root / '.git'
    if boundary.exists() or boundary.is_symlink():
        raise FileExistsError(boundary)
    # The root is always a newly created staging area, never the source checkout.
    subprocess.run(['git', 'init', '--bare', '--quiet', '--template=', str(boundary.resolve())],
                   cwd=root, check=True, timeout=30)


def signing_payload(files):
    """Match Unity's package.json rendering and its hash index. All other bytes stay exact."""
    _payload(files)
    def unique(pairs):
        obj = {}
        for key, value in pairs:
            if key in obj:
                raise ValueError('Duplicate package manifest key: '+key)
            obj[key] = value
        return obj
    name = 'package/package.json'
    manifest = json.loads(files[name].decode('utf-8-sig'), object_pairs_hook=unique)
    if not isinstance(manifest, dict) or not all(isinstance(manifest.get(k), str) and manifest[k]
                                                 for k in ('name', 'version')):
        raise ValueError('Missing package identity')
    canonical = json.dumps(manifest, ensure_ascii=False, allow_nan=False, indent=2) + '\n'
    result = {**files, name: canonical.encode('utf-8')}
    # Never use normalization to bless a substituted source. First prove the old
    # index covers the unmodified tree. Only package.json changes on transport.
    index = 'package/asset-sha256.json'
    if index in files:
        assets = json.loads(files[index].decode('utf-8-sig'), object_pairs_hook=unique)
        expected = {k[len('package/'):]: hashlib.sha256(data).hexdigest() for k, data in files.items()
                    if k != index and not k.endswith('.meta')}
        if assets != expected:
            raise ValueError('UPM source asset hash closure differs before signing')
        if files[name] != result[name]:
            assets['package.json'] = hashlib.sha256(result[name]).hexdigest()
            result[index] = (json.dumps(assets, sort_keys=True, indent=2, ensure_ascii=False) + '\n').encode()
    return result


def prepare(folder, files):
    _payload(files)
    folder.mkdir(parents=True, exist_ok=False)
    for name, data in files.items():
        target = folder / name[len('package/'):]
        target.parent.mkdir(parents=True, exist_ok=True)
        with target.open('xb') as out:
            out.write(data)


def _verify_cms(blob):
    # Use the OS certificate trust store. Never accept mere presence of a .p7m.
    shell = shutil.which('pwsh')
    if not shell:
        raise RuntimeError('PowerShell 7 with .NET SignedCms and RFC 3161 is required for release verification')
    script = Path(__file__).with_name('verify_upm_cms.ps1')
    proc = subprocess.run([shell, '-NoProfile', '-NonInteractive', '-File', str(script)],
                          input=blob, capture_output=True, timeout=120)
    if proc.returncode or not proc.stdout.strip():
        raise ValueError('Unity CMS signature or certificate trust check failed')
    return json.loads(proc.stdout.decode('utf-8-sig'))


def verify(path, expected, organization=None):
    """Check the Unity archive attestation, then the exact package file closure."""
    if organization is not None:
        check_organization(organization)
    _payload(expected)
    seen = set()
    attestation = None
    offset = None
    legacy = False
    with tarfile.open(path, 'r:gz') as archive:
        for m in archive:
            if not m.isfile() or m.name in seen:
                raise ValueError('Unsafe or duplicate UPM member')
            seen.add(m.name)
            if m.name in (ATTEST, LEGACY):
                if offset is not None or not 0 < m.size <= 1024 * 1024:
                    raise ValueError('Unexpected UPM signature member')
                if m.name == ATTEST:
                    attestation = archive.extractfile(m).read()
                else:
                    legacy = True
                continue
            if offset is None:
                offset = m.offset
            data = expected.get(m.name)
            if data is None or len(data) != m.size or archive.extractfile(m).read() != data:
                raise ValueError('Signed UPM payload differs: '+m.name)
    if attestation is None or offset is None:
        raise ValueError('Missing Unity attestation')
    if seen - {ATTEST, LEGACY} != set(expected):
        raise ValueError('Signed UPM omitted reviewed assets')
    claims = _verify_cms(attestation)
    # The archive claim covers the original uncompressed tar including its end
    # blocks, following the Unity signature prefix. Reject unknown formats.
    digest = hashlib.sha256()
    with gzip.open(path, 'rb') as data:
        data.seek(offset)
        for block in iter(lambda: data.read(1024 * 1024), b''):
            digest.update(block)
    manifest = json.loads(expected['package/package.json'].decode('utf-8-sig'))
    if (claims.get('format') != 'archive' or claims.get('version') != 1 or
            claims.get('artifactType') != 'upmPackage' or
            claims.get('packageName') != manifest['name'] or claims.get('packageVersion') != manifest['version'] or
            claims.get('integrity') != 'sha256-'+base64.b64encode(digest.digest()).decode('ascii')):
        raise ValueError('Unity attestation does not match package identity or tar digest')
    if organization is not None:
        if (claims.get('ownerOrgId') != organization or not claims.get('ownerOrgName') or
                claims.get('publishingChannel') != 'public'):
            raise ValueError('Unconfirmed Unity signing organization. Check attestation format and organization ID.')
    return dict(organization=organization, organization_name=claims.get('ownerOrgName'),
                integrity=claims['integrity'], channel=claims.get('publishingChannel'),
                attestation_sha256=hashlib.sha256(attestation).hexdigest(), legacy_signature=legacy)


def publish(target, files, organization, signed_dir=None, cli='upm'):
    """Use official CI signing, or accept a separately Editor-signed archive after verification."""
    check_organization(organization)
    if target.exists():
        raise FileExistsError(target)
    files = signing_payload(files)
    with tempfile.TemporaryDirectory(dir=target.parent, prefix='.upm-sign-') as work:
        folder = Path(work).resolve()
        if signed_dir is not None:
            source = Path(signed_dir) / target.name
            if not source.is_file() or source.is_symlink():
                raise ValueError('Missing signed package: '+target.name)
            archive = folder / target.name
            shutil.copyfile(source, archive)
        else:
            if not all(os.environ.get(key) for key in ('UPM_SERVICE_ACCOUNT_KEY_ID','UPM_SERVICE_ACCOUNT_KEY_SECRET')):
                raise ValueError('Missing UPM_SERVICE_ACCOUNT credentials. Use CI secrets or an Editor-signed directory.')
            binary = shutil.which(cli)
            if not binary:
                raise ValueError('Install the Unity Package Manager CLI')
            isolate(folder)
            prepare(folder/'source', files)
            out = folder/'signed'
            out.mkdir()
            subprocess.run([binary,'pack',str(folder/'source'),'--organization-id',organization,
                            '--destination',str(out)], check=True, timeout=900, cwd=folder)
            archive = out / target.name
            if not archive.is_file():
                raise ValueError('Unity signing did not produce '+target.name)
        receipt = verify(archive, files, organization)
        with archive.open('rb') as src, target.open('xb') as dst:
            shutil.copyfileobj(src,dst)
        return receipt
