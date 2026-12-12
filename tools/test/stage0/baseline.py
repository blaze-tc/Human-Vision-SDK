"""Capture local candidate provenance. Do not infer the running backend from a package."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import re
import subprocess
import zipfile

SDK = Path(__file__).resolve().parents[3]
ASSETS = "assets/HumanVision/Runtime/"
MODEL = ASSETS + "modelpacks/yolov8n-pose-rectangle640x384-rknn-nonquantized-experimental/body.rknn"
PROFILE = ASSETS + "profiles/android-rknn-npu-quality-medium.json"
REFERENCE = {
    MODEL: "d2c1d88ed6402ac250cf0f5f1372d7493c25e191f9eb4f655cea27d423f4e0fb",
    PROFILE: "6a2757efb8f9758b51e9475516ec45e7e3f22af75d64f726a8dc745e802a6627",
    "libhumanvision.so": "a68b3209804b422beffc272c4a1d11b6bef31a23b7e32f11d014ab3613881b83",
    "libhumanvision_input.so": "a53148c75ca9117e9ba1f98be3d9e5e3633e9e297014cb36f9c3ce3c375d673f",
    "librknnrt.so": "07a8398be5caed21a1998ffa313e0425bb9e76b154a8dbbc667d71722c009351",
}
HEADERS = {
    "events": "module,tid,begin_us,end_us,stage,session,source,generation,epoch,revision,frame,body,hand,unity_frame,slot,version,value,aux",
    "frames": "phase,unity_frame,unity_us,present_us,gc_bytes,temperature_c,backend,native_input,native_fresh,consumed,roi0,roi1,roi2,roi3,new_texture",
    "photos": "request,source,generation,epoch,revision,frame,body,region,track_id,request_us,texture_us,result_us,copy_us,outcome",
}


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def inspect_packages(paths):
    entries, owners, assets = {}, {}, {}
    index = None
    packages = []
    for path in paths:
        packages.append({"name": path.name, "sha256": digest(path)})
        prefix = ("jni" if path.suffix.lower() == ".aar" else "lib") + "/arm64-v8a/"
        with zipfile.ZipFile(path) as archive:
            for item in archive.infolist():
                name = item.filename
                if item.is_dir():
                    continue
                key = name.removeprefix(prefix)
                if not name.startswith(ASSETS) and not (name.startswith(prefix) and key in REFERENCE):
                    continue
                with archive.open(item) as data:
                    sha = hashlib.file_digest(data, "sha256").hexdigest()
                if name.startswith(ASSETS):
                    if name in assets and sha != assets[name]:
                        raise ValueError("conflicting asset " + name)
                    assets[name] = sha
                    if name == ASSETS + "index.json":
                        index = json.loads(archive.read(item)).get("files")
                if key not in REFERENCE:
                    continue
                if key in entries and entries[key] != sha:
                    raise ValueError("conflicting split payload " + key)
                entries[key] = sha
                owners.setdefault(key, []).append(path.name + "/" + name)
    changed = sorted(k for k in entries if entries[k] != REFERENCE[k])
    missing = sorted(REFERENCE.keys() - entries.keys())
    return dict(packages=packages, entries=entries, owners=owners, assets=assets, index=index, changed=changed,
                missing=missing, matches_reference=not (missing or changed))


def compare_cs(source, cache):
    def listing(root):
        return {p.relative_to(root).as_posix(): hashlib.sha256(
            p.read_bytes().removeprefix(b"\xef\xbb\xbf").replace(b"\r\n", b"\n")).hexdigest()
                for p in root.rglob("*.cs")}
    left, right = listing(source), listing(cache)
    return dict(sdk=len(left), cached=len(right),
                differences=sorted(k for k in left.keys() | right.keys() if left.get(k) != right.get(k)))


def index_diff(source, packaged):
    return dict(source=len(source), packaged=len(packaged),
                unmatched=sum(row not in source for row in packaged))


def inspect_game(game, candidate):
    manifest = game / "Packages/manifest.json"
    settings = game / "Assets/SensoryAarTool/Configuration/Vision_NPU_Mid.asset"
    deps = json.loads(manifest.read_text("utf-8-sig"))["dependencies"]
    options = dict(re.findall(r"^  (computeMode|modelLevel|outputWidth|outputHeight): (\d+)",
                              settings.read_text("utf-8-sig"), re.M))
    packages = {}
    for name in ("com.blazetc.humanvision", "com.blazetc.humanvision.input"):
        caches = list((game / "Library/PackageCache").glob(name + "@*"))
        record = {"declared": name in deps, "cache_count": len(caches)}
        if len(caches) == 1:
            record.update(compare_cs(SDK/"upm"/name/"Runtime", caches[0]/"Runtime"))
            record["version"] = json.loads((caches[0]/"package.json").read_text("utf-8-sig"))["version"]
        packages[name] = record
    runtime = game / "Assets/StreamingAssets/HumanVision/Runtime"
    delta = []
    for name, expected in candidate["assets"].items():
        p = (runtime/name.removeprefix(ASSETS)).resolve()
        if not p.is_relative_to(runtime.resolve()) or not p.is_file() or digest(p) != expected:
            delta.append(name)
    rows = json.loads((runtime/"index.json").read_text("utf-8-sig"))["files"]
    subset = index_diff(rows, candidate["index"]) if candidate["index"] is not None else None
    return dict(manifest_sha256=digest(manifest), settings_sha256=digest(settings), settings=options,
                index_diff=subset,
                packages=packages, packaged_runtime_files=len(candidate["assets"]), asset_differences=delta)


def create_run(run, aar, game=None, installed=(), variant="A0"):
    def git(*args):
        return subprocess.check_output(["git", "-C", str(SDK), *args], text=True).strip()
    candidate = inspect_packages([aar])
    data = dict(run_id=run.name, variant=variant, baseline_frozen=False, sdk_commit=git("rev-parse","HEAD"),
                working_tree=git("status","--porcelain").splitlines(),
                candidate=candidate, installed=inspect_packages(installed) if installed else None,
                game=inspect_game(game,candidate) if game else None,
                device=dict.fromkeys(("board","firmware","driver","vulkan_uuid","refresh_hz","power",
                                      "temperature_c","actual_backend","loaded_libraries","decoder","host")),
                scene=dict.fromkeys(("clip_sha256","fps","bitrate","visible_size","analysis_size","network",
                                     "people","quality","switches","start_us","end_us")))
    data["installed_differences"] = None
    if data["installed"] is not None:
        actual = data["installed"]["entries"]
        expected = candidate["entries"]
        data["installed_differences"] = sorted(k for k in REFERENCE if k not in expected or actual.get(k) != expected[k])
    run.mkdir(exist_ok=False, parents=True)
    for kind, header in HEADERS.items():
        with (run/(kind+".csv")).open("w", newline="", encoding="utf-8") as f:
            csv.writer(f).writerow(header.split(","))
    for folder in ("raw","xml"):
        (run/folder).mkdir()
    (run/"manifest.json").write_text(json.dumps(data, ensure_ascii=False, indent=2), "utf-8")
    (run/"summary.md").write_text(
        f"# {variant} · {run.name}\n\n本地 AAR 五项一致性 {candidate['matches_reference']}。"
        "安装包、实际加载路径、运行后端和同板对照需独立核验，基线未冻结。\n", "utf-8")
    return data


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", type=Path, required=True)
    parser.add_argument("--aar", type=Path, required=True)
    parser.add_argument("--game", type=Path)
    parser.add_argument("--installed", type=Path, nargs="+", default=[])
    parser.add_argument("--variant", choices=("A0","A0d"), default="A0")
    args = parser.parse_args()
    record = create_run(**vars(args))
    print(record["run_id"], "AAR matches historical A0:", record["candidate"]["matches_reference"],
          "installed evidence:", bool(record["installed"]), "board acceptance: pending")
