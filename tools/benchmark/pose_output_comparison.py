"""Compare real out0/out1 probe artifacts with FP32. This measures drift, never AP."""
import argparse
import json
from pathlib import Path

import numpy as np

LIMBS = ("shoulder", "elbow", "wrist", "hip", "knee", "ankle")
SIZES = {"low": (512, 288), "medium": (640, 384), "high": (960, 576)}


def iou(a, b):
    wh = np.maximum(0, np.minimum(a[2:], b[2:]) - np.maximum(a[:2], b[:2]))
    overlap = np.prod(wh)
    return overlap / max(1e-10, np.prod(a[2:] - a[:2]) + np.prod(b[2:] - b[:2]) - overlap)


def decode(detection, points, width, height, source=(960, 540)):
    """Replicate DFL17 candidate selection before tracking for 16:9 trials."""
    if width % 32 or height % 32 or width * 9 > height * 16 or source[0] * 9 != source[1] * 16:
        raise ValueError("Requires the rectangular 16:9 probe contract")
    rows = sum((width // stride) * (height // stride) for stride in (8, 16, 32))
    det = detection.astype(np.float64).reshape(rows,65)
    kp = points.astype(np.float64).reshape(rows,17,3)
    if not np.isfinite(det).all() or not np.isfinite(kp).all():
        raise ValueError("Nonfinite probe output")
    top = (height - width * 9 // 16) // 2
    scale = width / source[0]
    proposals = []
    offset = 0
    for stride in (8, 16, 32):
        grid = width // stride
        size = grid * (height // stride)
        for i in np.flatnonzero(det[offset:offset+size,64] >= -1.1):
            anchor = i + offset
            score = np.float32(1 / (1 + np.exp(-det[anchor,64])))
            if score < .25:
                continue
            xy = np.array([i % grid, i // grid])
            center = (xy + .5) * stride
            logits = det[anchor,:64].reshape(4,16)
            weights = np.exp(logits - logits.max(axis=1, keepdims=True))
            dist = weights @ np.arange(16) / weights.sum(axis=1) * stride
            box = np.r_[center-dist[:2],center+dist[2:]]
            proposals.append((score,anchor,box,xy,stride))
        offset += size
    kept, result = [], []
    for score, anchor, box, xy, stride in sorted(proposals, key=lambda p: (-p[0],p[1])):
        if any(iou(box, other) > .45 for other in kept):
            continue
        kept.append(box)
        box = np.clip((box - [0,top,0,top]) / scale, 0, np.tile(np.array(source)-1,2))
        if np.any(box[2:] <= box[:2]):
            continue
        pts = ((2 * kp[anchor,:,:2]+xy) * stride - [0,top]) / scale
        valid = (kp[anchor,:,2] >= np.log(.2/.8)) & (pts >= 0).all(1) & (pts < source).all(1)
        result.append((box,pts,valid))
    return sorted(result,key=lambda p: -np.prod(p[0][2:]-p[0][:2]))[:8]


def compare(pairs):
    distances = {name: [] for name in LIMBS}
    reference = candidate = matched = gained = lost = common = total = 0
    for a,b in pairs:
        reference += len(a)
        candidate += len(b)
        edges = sorted((-iou(x[0],y[0]),i,j) for i,x in enumerate(a) for j,y in enumerate(b))
        used_a,used_b = set(),set()
        for neg,i,j in edges:
            if neg > -.5 or i in used_a or j in used_b:
                continue
            matched += 1
            used_a.add(i)
            used_b.add(j)
            _,x,v = a[i]
            _,y,u = b[j]
            lost += int((v & ~u).sum())
            gained += int((u & ~v).sum())
            common += int((v & u).sum())
            total += len(v)
            for k in range(5,17):
                if v[k] and u[k]:
                    distances[LIMBS[(k-5)//2]].append(float(np.linalg.norm(x[k]-y[k])))
    def stats(values):
        return dict(n=len(values),mean=float(np.mean(values)),p95=float(np.percentile(values,95)),
                    maximum=max(values)) if values else dict(n=0)
    return dict(reference=reference,candidate=candidate,matched=matched,valid_lost=lost,
                valid_gained=gained,common=common,points=total,limbs={k:stats(v) for k,v in distances.items()})


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("input", type=Path)
    p.add_argument("output", type=Path)
    p.add_argument("--samples", type=int, default=8)
    args = p.parse_args()
    if args.samples < 1:
        p.error("empty input")
    out = {"units":"960x540 px, per frame greedy IoU>=0.5, matched mutually valid points, no labels"}
    for level,(width,height) in SIZES.items():
        def data(mode, i):
            prefix = f"{level}-{mode}-1-f{i}"
            a,b = [np.fromfile(args.input/f"{prefix}-{n}.bin",dtype="<f4") for n in (0,1)]
            return decode(a,b,width,height)
        ref = [data("baseline",i) for i in range(args.samples)]
        if not any(ref):
            raise ValueError("No people in FP32 reference")
        for mode in ("fp16-storage","fp16-arithmetic"):
            out[level+'-'+mode] = compare((a,data(mode,i)) for i,a in enumerate(ref))
    args.output.write_text(json.dumps(out,indent=2),encoding="utf8")


if __name__ == "__main__":
    main()
