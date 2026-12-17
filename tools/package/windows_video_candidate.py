"""以本地双后端签名包为只读基线生成可核对的 Windows 视频候选，禁止复用原签名。"""
from pathlib import Path
import argparse, hashlib, io, json, tarfile, gzip

ROOT = Path(__file__).resolve().parents[2]
SDK = 'com.blazetc.humanvision'
INPUT = SDK + '.input'
BASE = {SDK: ('0.4.4-local-android', '9ceb47b4c416d13226688ae3ad340d80370629b1fc0d83ee892e6c84aa7ef916'),
        INPUT: ('0.1.4', '10e6355e07d6d371e0322ed5c1cd27e772ddaf86bab77fd33778caab8a21ba9b')}
FILES = ['Editor/HumanVisionSdkEditor.cs', 'Editor/HumanVisionSdkPresetEditor.cs',
         'Runtime/Demo/Sdk/HumanVisionSdk.cs', 'Runtime/Demo/Sdk/HumanVisionSdkOptions.cs',
         'Runtime/Demo/Sdk/HumanVisionSdkPreset.cs', 'Runtime/Demo/Input/HumanVisionNativeFrameSource.cs',
         'Runtime/Demo/Settings/HumanVisionSettingsData.cs']
NEW = ['Editor/WindowsVideoSettingsDrawer.cs', 'Runtime/Demo/Sdk/WindowsVideoSettings.cs',
       'Runtime/Demo/Input/HumanVisionNativeFrameSource.Windows.cs','Tests/EditMode/WindowsVideoTests.cs']
WIN = 'Runtime/Plugins/x86_64/humanvision_winvideo.dll'

def sha(p):
    with p.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()

def contents(p):
    with tarfile.open(p, 'r:gz') as t:
        for item in t:
            if item.isdir():
                continue
            if not item.isfile() or not item.name.startswith('package/') or '..' in item.name:
                raise ValueError(item.name)
            if item.name != 'package/.attestation.p7m':
                yield item.name[8:],t.extractfile(item).read()

def package(args, versions):
    args.output.mkdir(parents=True,exist_ok=False)
    report = {}
    for name, (old, baseline) in BASE.items():
        archive = args.original / f'{name}-{old}.tgz'
        if sha(archive) != baseline:
            raise ValueError('签名基线不符 '+name)
        edits = {}
        if name == SDK:
            for f in FILES + NEW + [x+'.meta' for x in NEW]:
                edits[f]=(ROOT/'upm'/SDK/f).read_bytes()
            sdk_source = 'Runtime/Demo/Sdk/HumanVisionSdk.cs'
            source_version = json.loads((ROOT/'upm'/SDK/'package.json').read_bytes())['version']
            token = f'const string Version = "{source_version}"'.encode()
            if edits[sdk_source].count(token) != 1:
                raise ValueError('SDK 版本常量不匹配')
            edits[sdk_source] = edits[sdk_source].replace(token, f'const string Version = "{versions[name]}"'.encode())
        else:
            edits[WIN]=args.dll.read_bytes()
            edits[WIN+'.meta']=(ROOT/'upm'/INPUT/'Runtime/Plugins/x86_64/humanvision_input.dll.meta').read_bytes().replace(
                b'fd4c546808225af8b34719b3497e4f10', b'9c0faae1444b4d24a9c8f800f7766cae')
        target = args.output / f'{name}-{versions[name]}.tgz'
        files, changed = {}, []
        with target.open('xb') as out, gzip.GzipFile(filename='',fileobj=out,mtime=0,mode='wb',compresslevel=1) as gz, tarfile.open(fileobj=gz,mode='w|') as t:
            def add(k, data):
                if k in files:
                    raise ValueError(k)
                files[k]=hashlib.sha256(data).hexdigest()
                m=tarfile.TarInfo('package/'+k)
                m.size=len(data)
                t.addfile(m,io.BytesIO(data))
            for key,data in contents(archive):
                if key=='package.json':
                    manifest=json.loads(data)
                    manifest['version']=versions[name]
                    if name==SDK:
                        manifest['dependencies'][INPUT]=versions[INPUT]
                    data=(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n').encode()
                    changed.append(key)
                if key in edits:
                    data=edits.pop(key)
                    changed.append(key)
                add(key,data)
            if any(k in FILES for k in edits):
                raise ValueError('包内源码布局不匹配')
            for k,data in edits.items():
                add(k,data)
                changed.append(k)
        report[name]=dict(version=versions[name],filename=target.name,sha256=sha(target),base=baseline,
                          modified=changed,files=files,signature='unsigned local candidate')
    (args.output/'inventory.json').write_text(json.dumps(report,indent=2,ensure_ascii=False),encoding='utf8')

def verify(args):
    report=json.loads((args.output/'inventory.json').read_bytes())
    for name in [SDK, INPUT]:
        rec=report[name]
        target=args.output/rec['filename']
        if rec['base']!=BASE[name][1] or sha(target)!=rec['sha256']:
            raise ValueError(target)
        digests={k:hashlib.sha256(data).hexdigest() for k,data in contents(target)}
        if digests!=rec['files']:
            raise ValueError('归档文件散列不符')
        if args.project:
            root=args.project
            lock=json.loads((root/'Packages/packages-lock.json').read_bytes())['dependencies'][name]
            if lock['source']!='local-tarball' or not lock['version'].endswith(target.name):
                raise ValueError(lock)
            matches=[p for p in (root/'Library/PackageCache').glob(name+'@*')
                     if (p/'package.json').exists() and json.loads((p/'package.json').read_bytes())['version']==rec['version']]
            if len(matches)!=1:
                raise ValueError(matches)
            for k,expected in digests.items():
                if sha(matches[0]/k)!=expected:
                    raise ValueError(k)
        print('PASS',target.name,rec['sha256'],len(digests),'files',len(rec['modified']),'changes')
    if not any(x.endswith('.rknn') for x in report[SDK]['files']):
        raise ValueError('缺少本地 RKNN 模型')

if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--output',type=Path,required=True)
    parser.add_argument('--original',type=Path)
    parser.add_argument('--dll',type=Path)
    parser.add_argument('--revision',type=int,default=1)
    parser.add_argument('--project',type=Path)
    args=parser.parse_args()
    if args.original:
        package(args,{SDK:f'0.4.5-winvideo.{args.revision}',INPUT:f'0.1.5-winvideo.{args.revision}'})
    verify(args)
