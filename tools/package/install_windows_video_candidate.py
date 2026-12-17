"""仅切换本地签名基线与独立的 Windows 视频候选包。Unity 关闭后执行。"""
import argparse
import hashlib
import json
import os
import tempfile
from pathlib import Path
from types import SimpleNamespace
from windows_video_candidate import BASE, SDK, INPUT, sha, verify


def require(condition, message):
    if not condition:
        raise ValueError(message)


def replace(path, old, new, staging):
    require(path.read_bytes() == old, '文件已发生变化，停止写入 ' + str(path))
    if new == old:
        return
    with tempfile.NamedTemporaryFile(dir=staging, delete=False) as stream:
        stream.write(new)
    require(path.read_bytes() == old, '并发变化，停止写入 ' + str(path))
    os.replace(stream.name, path)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=('install', 'restore'))
    parser.add_argument('--project', type=Path, required=True)
    parser.add_argument('--backup', type=Path, required=True)
    parser.add_argument('--output', type=Path, help='已核验的本地候选目录，仅安装需要')
    args = parser.parse_args()
    project, folder = args.project.resolve(), args.backup.resolve()
    require(not (project/'Temp/UnityLockfile').exists(), '目标项目有 Unity 锁，请先正常退出编辑器')
    require('.codex' in folder.parts and folder.drive == project.drive, '备份需在业务工作区同盘的 .codex 内')
    manifest, lock = project/'Packages/manifest.json', project/'Packages/packages-lock.json'
    current, resolved = manifest.read_bytes(), lock.read_bytes()
    install = args.action == 'install'
    if install:
        require(args.output is not None and not folder.exists(), '安装需要候选目录和未使用的备份目录')
        output = args.output.resolve()
        verify(SimpleNamespace(output=output, project=None))
        inventory = json.loads((output/'inventory.json').read_bytes())
        original, locked = current, resolved
    else:
        record = json.loads((folder/'receipt.json').read_bytes())
        require(record['project'] == str(project), '还原记录不属于本项目')
        for name, digest in record['hashes'].items():
            require(sha(folder/name) == digest, '备份校验失败 ' + name)
        original = (folder/'manifest.json').read_bytes()
        locked = (folder/'packages-lock.json').read_bytes()

    deps = json.loads(original)['dependencies']
    original_lock = json.loads(locked)
    candidate = original
    for name, (_, digest) in BASE.items():
        spec = deps[name]
        require(spec.startswith('file:') and original_lock['dependencies'][name]['version'] == spec,
                '需要已解析的本地正式包 ' + name)
        source = (manifest.parent/spec[5:]).resolve()
        require(sha(source) == digest, '正式包散列不符 ' + name)
        if install:
            target = (output/inventory[name]['filename']).resolve()
            require(target.parent == output and target.suffix == '.tgz', '不允许外部候选路径')
            token = json.dumps(spec, ensure_ascii=False).encode()
            require(candidate.count(token) == 1, '依赖声明不唯一 ' + name)
            candidate = candidate.replace(token, json.dumps('file:' + target.as_posix(), ensure_ascii=False).encode())

    if install:
        folder.mkdir(parents=True)
        data = {'manifest.json': original, 'packages-lock.json': locked, 'candidate.json': candidate}
        for name, value in data.items():
            (folder/name).write_bytes(value)
        record = dict(project=str(project), version=inventory[INPUT]['version'],
                      hashes={k:hashlib.sha256(v).hexdigest() for k,v in data.items()})
        (folder/'receipt.json').write_text(json.dumps(record, indent=2), encoding='utf8')
        require(lock.read_bytes() == locked, '解析结果发生变化')
        replace(manifest, original, candidate, folder)
    else:
        candidate = (folder/'candidate.json').read_bytes()
        require(current in (candidate, original), 'manifest 出现外部改动，保留现场')
        if resolved != locked:
            spec = json.loads(candidate)['dependencies']
            expected = original_lock['dependencies']
            for name in BASE:
                expected[name]['version'] = spec[name]
            expected[SDK]['dependencies'][INPUT] = record['version']
            require(json.loads(resolved) == original_lock, '锁文件出现非候选变动，保留现场')
        replace(manifest, current, original, folder)
        replace(lock, resolved, locked, folder)
        require(manifest.read_bytes() == original and lock.read_bytes() == locked, '还原后校验失败')
    print(args.action, 'manifest sha256', sha(manifest), 'backup', folder)


if __name__ == '__main__':
    main()
