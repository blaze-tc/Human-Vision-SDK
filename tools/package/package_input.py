"""Package standalone input without mutating the source tree or inference package."""
import argparse
import hashlib
import json
import tarfile
from pathlib import Path
from check_input_package import check


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--root', type=Path, default=Path(__file__).resolve().parents[2] / 'upm/com.blazetc.humanvision.input')
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--unsigned-local', required=True, action='store_true',
                        help='Local development only. Use package_release_snapshot.py for signed release archives.')
    args = parser.parse_args()
    errors = check(args.root)
    if errors:
        raise ValueError('\n'.join(errors))
    version = json.loads((args.root / 'package.json').read_text())['version']
    package = args.output / ('com.blazetc.humanvision.input-' + version + '.tgz')
    if package.exists():
        raise FileExistsError('Use an immutable new output directory.')
    files = {p.relative_to(args.root).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest()
             for p in sorted(args.root.rglob('*')) if p.is_file()}
    # Match the release snapshot's asset check. A local hotfix may have the
    # same version as an installed package while its consumer bytes differ.
    assets = {name: digest for name, digest in files.items()
              if not name.endswith('.meta') and name != 'asset-sha256.json'}
    if json.loads((args.root / 'asset-sha256.json').read_bytes()) != assets:
        raise ValueError('Input asset-sha256.json differs from the source tree.')
    args.output.mkdir(parents=True, exist_ok=True)
    with tarfile.open(package, 'x:gz', format=tarfile.PAX_FORMAT) as archive:
        for relative in files:
            archive.add(args.root / relative, arcname='package/' + relative)
    (args.output / 'input-source-sha256.json').write_text(json.dumps(files, indent=2) + '\n')
    (args.output / 'input-package-sha256.json').write_text(json.dumps({package.name: hashlib.sha256(package.read_bytes()).hexdigest()}, indent=2) + '\n')
    print(package)


if __name__ == '__main__':
    main()
