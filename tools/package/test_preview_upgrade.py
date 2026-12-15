"""Local UPM upgrade checks must catch stale code even when versions match."""
import hashlib
import json
import tarfile
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import check_preview_upgrade as upgrade
import package_input


class PreviewUpgradeTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.project = self.root / 'project'
        self.packages = self.project / 'Packages'
        self.packages.mkdir(parents=True)
        manifest, self.lock = {}, {}
        for name, paths in upgrade.PREVIEW_FILES.items():
            version = '1.2.3' if name == upgrade.INPUT else '2.3.4'
            deps = {} if name == upgrade.INPUT else {upgrade.INPUT: '1.2.3'}
            manifest[name] = f'file:{name}.tgz'
            self.lock[name] = dict(version=manifest[name], depth=0, source='local-tarball', dependencies=deps)
            payload = {p: p.encode() for p in paths}
            payload['package.json'] = json.dumps(dict(name=name, version=version, dependencies=deps)).encode()
            payload['asset-sha256.json'] = json.dumps({
                p: hashlib.sha256(data).hexdigest() for p, data in payload.items()}).encode()
            with tarfile.open(self.packages / (name + '.tgz'), 'w:gz') as archive:
                for path, data in payload.items():
                    for folder in (self.root / 'upm' / name, self.installed(name)):
                        (folder / path).parent.mkdir(parents=True, exist_ok=True)
                        (folder / path).write_bytes(data)
                    archive.add(self.installed(name) / path, 'package/' + path)
        (self.packages / 'manifest.json').write_text(json.dumps(dict(dependencies=manifest)))
        self.save_lock()

    def installed(self, name):
        return self.project / 'Library' / 'PackageCache' / (name + '@test')

    def save_lock(self):
        (self.packages / 'packages-lock.json').write_text(json.dumps(dict(dependencies=self.lock)))

    def test_exact_pair(self):
        result = upgrade.check(self.project, self.root)
        self.assertEqual('1.2.3', result[upgrade.INPUT]['version'])

    def test_old_same_version_in_package_cache(self):
        (self.installed(upgrade.INPUT) / 'Runtime/NativeLiveFrameConsumer.cs').write_text('old')
        with self.assertRaisesRegex(ValueError, 'NativeLiveFrameConsumer'):
            upgrade.check(self.project, self.root)

    def test_missing_diagnostic_bridge_in_installed_sdk(self):
        (self.installed(upgrade.SDK) / 'Runtime/Demo/Input/HumanVisionNativeFrameSource.cs').write_text('old')
        with self.assertRaisesRegex(ValueError, 'HumanVisionNativeFrameSource'):
            upgrade.check(self.project, self.root)

    def test_preview_limit_and_persisted_settings_must_upgrade_together(self):
        for relative in ('Runtime/Demo/Sdk/HumanVisionSdkOptions.cs',
                         'Runtime/Demo/Settings/HumanVisionSettingsData.cs'):
            with self.subTest(relative=relative):
                path = self.installed(upgrade.SDK) / relative
                path.parent.mkdir(exist_ok=True, parents=True)
                path.write_text('old')
                with self.assertRaisesRegex(ValueError, path.stem):
                    upgrade.check(self.project, self.root)
                path.write_bytes((self.root / 'upm' / upgrade.SDK / relative).read_bytes())

    def test_stale_local_index_stops_unsigned_export(self):
        source = self.root / 'upm' / upgrade.INPUT
        (source / 'Runtime/NativeLiveFrameConsumer.cs').write_text('revised')
        output = self.root / 'local'
        argv = ['package_input.py', '--root', str(source), '--output', str(output), '--unsigned-local']
        with patch('sys.argv', argv), patch.object(package_input, 'check', return_value=[]), \
                self.assertRaisesRegex(ValueError, 'asset-sha256'):
            package_input.main()
        self.assertFalse(list(output.glob('*.tgz')))

    def test_same_version_tarball_replaced_after_import(self):
        source = self.root / 'upm' / upgrade.INPUT
        with tarfile.open(self.packages / (upgrade.INPUT + '.tgz'), 'w:gz') as tar:
            for path in (*upgrade.PREVIEW_FILES[upgrade.INPUT], 'package.json', 'asset-sha256.json'):
                old = 'package.json' if path.endswith('NativeLiveFrameConsumer.cs') else path
                tar.add(source / old, 'package/' + path)
        with self.assertRaisesRegex(ValueError, 'NativeLiveFrameConsumer'):
            upgrade.check(self.project, self.root)

    def test_checkout_advanced_but_archive_and_cache_agree_on_old_bytes(self):
        (self.root / 'upm' / upgrade.INPUT / 'Runtime/NativeLiveFrameConsumer.cs').write_text('new')
        with self.assertRaisesRegex(ValueError, 'NativeLiveFrameConsumer'):
            upgrade.check(self.project, self.root)

    def test_stale_lock_path(self):
        self.lock[upgrade.INPUT]['version'] = 'file:previous.tgz'
        self.save_lock()
        with self.assertRaisesRegex(ValueError, 'lock'):
            upgrade.check(self.project, self.root)

    def test_stale_sdk_pin(self):
        self.lock[upgrade.SDK]['dependencies'][upgrade.INPUT] = '1.2.2'
        self.save_lock()
        with self.assertRaisesRegex(ValueError, 'dependency'):
            upgrade.check(self.project, self.root)

    def test_ambiguous_cache(self):
        self.installed(upgrade.INPUT).with_name(upgrade.INPUT + '@old').mkdir()
        with self.assertRaisesRegex(ValueError, 'PackageCache'):
            upgrade.check(self.project, self.root)
