"""Read-only check of the two local tarballs in a clean Unity import project.

Version strings alone cannot distinguish a cached Input hotfix from the reviewed
consumer. This complements the release snapshot and signature checks.
"""
import argparse
import json
import tarfile
from pathlib import Path

from package_release_snapshot import PACKAGES, ROOT, read_json, sha256

SDK, INPUT = PACKAGES
PREVIEW_FILES = {
    INPUT: ('Runtime/NativeLiveFrameConsumer.cs',
            'Tests/EditMode/NativeLiveFrameConsumerTests.cs',
            'Tests/PlayMode/NativeLiveDefaultSamplingFenceTests.cs'),
    SDK: ('Editor/HumanVisionSdkPresetEditor.cs',
          'Runtime/Demo/Input/RuntimeLivePreviewConsumer.cs',
          'Runtime/Demo/Input/HumanVisionNativeFrameSource.cs',
          'Runtime/Demo/Sdk/HumanVisionSdk.cs',
          'Runtime/Demo/Sdk/HumanVisionSdkOptions.cs',
          'Runtime/Demo/Settings/HumanVisionSettingsData.cs',
          'Tests/EditMode/NativeLiveAttachmentTests.cs'),
}


def check(project, root=ROOT):
    packages = project / 'Packages'
    manifest = read_json(packages / 'manifest.json')['dependencies']
    lock = read_json(packages / 'packages-lock.json')['dependencies']
    cache = project / 'Library/PackageCache'
    result = {}
    for name, paths in PREVIEW_FILES.items():
        ref = manifest.get(name, '')
        entry = lock.get(name, {})
        if (not ref.startswith('file:') or not ref.endswith('.tgz') or
                entry.get('version') != ref or entry.get('source') != 'local-tarball' or
                entry.get('depth') != 0 or (packages / name).exists()):
            raise ValueError(f'Expected a direct tarball and matching lock entry for {name}')
        matches = list(cache.glob(name + '@*'))
        if len(matches) != 1:
            raise ValueError(f'Expected one PackageCache entry for {name} in a clean import')
        source, installed = root / 'upm' / name, matches[0]
        archive = packages / ref.removeprefix('file:')
        wanted = {'package/' + p for p in (*paths, 'package.json', 'asset-sha256.json')}
        data = {}
        with tarfile.open(archive, 'r:gz') as tar:
            for member in tar:
                if member.name in wanted:
                    if not member.isfile() or member.name in data:
                        raise ValueError('Invalid or duplicate archive member: ' + member.name)
                    data[member.name] = tar.extractfile(member).read()
        if data.keys() != wanted:
            raise ValueError('Missing archive members: ' + ', '.join(sorted(wanted - data.keys())))
        descriptors = [read_json(source / 'package.json'), json.loads(data['package/package.json']),
                       read_json(installed / 'package.json')]
        version = descriptors[0]['version']
        if not version or any(d['name'] != name or d['version'] != version for d in descriptors):
            raise ValueError('Package identity differs: ' + name)
        if name == SDK and any(d['dependencies'].get(INPUT) != result[INPUT]['version']
                               for d in [*descriptors, entry]):
            raise ValueError('SDK dependency must pin the reviewed Input version')
        indexes = [read_json(source / 'asset-sha256.json'), json.loads(data['package/asset-sha256.json']),
                   read_json(installed / 'asset-sha256.json')]
        hashes = {}
        for path in paths:
            digest = sha256((source / path).read_bytes())
            if (sha256(data['package/' + path]) != digest or sha256((installed / path).read_bytes()) != digest or
                    any(index.get(path) != digest for index in indexes)):
                raise ValueError('Preview source, archive, asset index or installed bytes differ: ' + path)
            hashes[path] = digest
        result[name] = dict(version=version, installed=installed.name, sha256=hashes)
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--project', type=Path, required=True)
    args = parser.parse_args()
    print(json.dumps(check(args.project), indent=2))
