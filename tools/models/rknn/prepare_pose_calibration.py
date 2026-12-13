"""Create a portable RKNN input list from authorized real media. Use separate captures for evaluation."""
import argparse
import hashlib
import json
from pathlib import Path
import cv2
import numpy as np


def fit(rgb, width, height):
    if (width <= 0 or height <= 0 or width % 32 or height % 32 or
            rgb.ndim != 3 or rgb.shape[2] != 3 or rgb.dtype != np.uint8):
        raise ValueError("Static multiple-of-32 dimensions and RGB8 required")
    h, w = rgb.shape[:2]
    # Match the SDK's centered, truncated letterbox extent.
    nw, nh = (width, h * width // w) if w * height >= h * width else (w * height // h, height)
    if min(nw, nh) < 1:
        raise ValueError("Degenerate resize")
    left, top = (width - nw) // 2, (height - nh) // 2
    out = np.full((height, width, 3), 114, np.uint8)
    out[top:top+nh, left:left+nw] = cv2.resize(rgb, (nw, nh), interpolation=cv2.INTER_LINEAR)
    return out


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def frames(path, stride):
    suffix = path.suffix.lower()
    if suffix == ".rgb":
        # Same checked 960x540 RGB24 layout as the offline comparison tool.
        frame_bytes = 960 * 540 * 3
        if not path.stat().st_size or path.stat().st_size % frame_bytes:
            raise ValueError("Expected integral 960x540 RGB frames")
        data = np.memmap(path, mode="r", dtype=np.uint8).reshape(-1, 540, 960, 3)
        for index in range(0, len(data), stride):
            yield index, data[index]
    elif suffix in (".jpg", ".jpeg", ".png", ".bmp"):
        bgr = cv2.imdecode(np.fromfile(path, np.uint8), cv2.IMREAD_COLOR)
        if bgr is None:
            raise ValueError("Unreadable picture")
        yield 0, cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
    else:
        capture = cv2.VideoCapture(str(path))
        try:
            index = 0
            while capture.isOpened():
                ok, bgr = capture.read()
                if not ok:
                    break
                if index % stride == 0:
                    yield index, cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
                index += 1
            if not index:
                raise ValueError(f"No readable video frames in {path.name}")
        finally:
            capture.release()


def prepare(sources, destination, width, height, stride, per_source, holdouts):
    if min(stride, per_source) < 1:
        raise ValueError("Require positive stride and per-source cap")
    blocked_sources, blocked_frames = set(), set()
    for path in holdouts:
        data = json.loads(path.read_text(encoding="utf8"))["records"]
        if not data:
            raise ValueError("Empty validation manifest")
        for row in data:
            blocked_sources.add(row["source_sha256"])
            blocked_frames.add(row["rgb_sha256"])
    destination.mkdir(parents=True, exist_ok=False)
    records, seen = [], set()
    for path in sources:
        signature = sha(path)
        if signature in blocked_sources:
            raise ValueError("Validation source reused in calibration")
        count = 0
        for index, rgb in frames(path, stride):
            digest = hashlib.sha256(rgb.tobytes()).hexdigest()
            if digest in blocked_frames:
                raise ValueError("Validation frame reused in calibration")
            if digest in seen:
                continue
            sample = fit(rgb, width, height)
            ok, png = cv2.imencode(".png", cv2.cvtColor(sample, cv2.COLOR_RGB2BGR))
            if not ok:
                raise ValueError("PNG encoding failed")
            filename = f"frame-{len(records):06d}.png"
            png.tofile(destination/filename)
            records.append(dict(file=filename, index=index, source_sha256=signature,
                                rgb_sha256=digest, sha256=sha(destination/filename),
                                source_size=list(rgb.shape[:2][::-1])))
            seen.add(digest)
            count += 1
            if count >= per_source:
                break
    if not records:
        raise ValueError("Empty calibration input")
    manifest = dict(size=[width, height], stride=stride, per_source=per_source, pad=114,
                    holdouts=[sha(x) for x in holdouts], records=records)
    (destination/"manifest.json").write_text(json.dumps(manifest, indent=2), encoding="utf8")
    (destination/"dataset.txt").write_text("".join(r["file"]+"\n" for r in records), encoding="utf8")
    return records


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", nargs="+", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--size", nargs=2, type=int, required=True, metavar=("WIDTH", "HEIGHT"))
    parser.add_argument("--stride", type=int, default=30)
    parser.add_argument("--per-source", type=int, default=100)
    parser.add_argument("--exclude", nargs="+", type=Path, default=[], help="Held-out manifest.json files")
    args = parser.parse_args()
    result = prepare(args.source, args.output, *args.size, args.stride, args.per_source, args.exclude)
    print(len(result), "unique frames. Review scene representation before conversion.")
