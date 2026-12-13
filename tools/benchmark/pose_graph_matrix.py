"""Offline model screening. No downloads or device claims. Use trusted release weights only."""
import argparse
import collections
import hashlib
import json
import os
import statistics
import sys
import time
from pathlib import Path

import cv2
import numpy as np
import onnx
import onnxruntime as ort

from pose_output_comparison import compare, decode, iou
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "models/rknn"))
from recover_pinned_onnx import recover

SHAPES = ((640,384),(960,576),(512,288),(768,448),(960,544),(640,640))
NAMES = ["yolo"+v+s+"-pose" for s in "nsm" for v in ("v8","11","26")]


def sha(file):
    return hashlib.sha256(file.read_bytes()).hexdigest()


def convert(path, name, shape, args, digests):
    w,h = shape
    if name == "sdk":
        recover(args.sdk / "yolov8n_pose.ncnn.param", args.sdk / "yolov8n_pose.ncnn.bin", path, w, h)
        return
    import torch
    from ultralytics import YOLO, settings
    settings.update({"sync": False})
    torch.set_num_threads(2)
    weights = args.weights / (name+".pt")
    if "sha256:"+sha(weights) != digests[weights.name]:
        raise ValueError("Untrusted weight file")
    if (weights.with_suffix(".onnx")).exists():
        raise FileExistsError("Export destination exists")
    model = YOLO(str(weights))
    result = Path(model.export(format="onnx",imgsz=(h,w),opset=17,batch=1,device="cpu",
                               half=False,dynamic=False,simplify=False,nms=False,verbose=False))
    if result.resolve() != weights.with_suffix(".onnx").resolve():
        raise RuntimeError("Unexpected export destination")
    result.rename(path)


def unmap(raw, width, height):
    """One-to-many [1,56,N] or end-to-end [1,N,57]. Never use DFL twice."""
    if (width, height) not in SHAPES:
        raise ValueError("unexpected input size")
    anchors = sum((width // stride) * (height // stride) for stride in (8, 16, 32))
    if len(raw) == 2:
        if [t.shape for t in raw] != [(1, anchors, 65), (1, anchors, 51)]:
            raise ValueError("unexpected DFL tensor layout")
        return decode(*raw, width, height)
    if len(raw)!=1 or raw[0].ndim!=3 or raw[0].shape[0]!=1 or not np.isfinite(raw[0]).all():
        raise ValueError("unexpected output")
    end = raw[0].shape == (1, 300, 57)
    if not end and raw[0].shape != (1, 56, anchors):
        raise ValueError("unreviewed output layout")
    rows = raw[0][0] if end else raw[0][0].T
    offset = np.array([0,(height-width*9//16)//2])
    result = []
    for i in np.argsort(-rows[:,4],kind='stable'):
        row = rows[i].astype(float)
        if row[4] < .25:
            break
        if end and row[5] != 0:
            raise ValueError("non-person class in pose head")
        box = row[:4].reshape(2,2)
        if not end:
            box = np.array([box[0]-box[1]/2, box[0]+box[1]/2])
        box = np.clip((box-offset)*(960./width),0,[959,539]).ravel()
        if np.any(box[:2]>=box[2:]) or (not end and any(iou(box,x[0])>.45 for x in result)):
            continue
        pose = row[6 if end else 5:].reshape(17,3)
        pos = (pose[:,:2]-offset)*(960./width)
        valid = (pose[:,2]>=.2) & (pos>=0).all(1) & (pos<[960,540]).all(1)
        result.append((box,pos,valid))
    return sorted(result,key=lambda p:-np.prod(p[0][2:]-p[0][:2]))[:8]


def inspect_graph(path, shape, frames, opt, warm, repeats):
    w,h = shape
    graph = onnx.load(path)
    onnx.checker.check_model(graph)
    ops = collections.Counter(node.op_type for node in graph.graph.node)
    params = sum(int(np.prod(v.dims)) for v in graph.graph.initializer)
    inferred = onnx.shape_inference.infer_shapes(graph)
    dims = {v.name:[d.dim_value for d in v.type.tensor_type.shape.dim] for v in inferred.graph.value_info}
    weights = {v.name:v.dims for v in graph.graph.initializer}
    macs = 0
    covered = 0
    for node in graph.graph.node:
        if node.op_type != 'Conv':
            continue
        output = dims.get(node.output[0],[])
        if len(output)==4 and all(output) and node.input[1] in weights:
            covered += 1
            macs += int(np.prod(output))*int(np.prod(weights[node.input[1]][1:]))
    bench = dict(sha256=sha(path),bytes=path.stat().st_size,ops=ops,initializer_elements=params,
                 conv_count_covered=covered,conv_gmac=macs / 1.e9)
    del inferred, graph
    session = ort.InferenceSession(str(path),opt,providers=['CPUExecutionProvider'])
    src, = session.get_inputs()
    if src.shape != [1,3,h,w] or src.type!='tensor(float)':
        raise ValueError("non-static FP32 input")
    inputs=[]
    rh=w*9//16
    top=(h-rh)//2
    for f in frames:
        padded=np.full((h,w,3),114,np.uint8)
        padded[top:top+rh] = cv2.resize(f,(w,rh),interpolation=cv2.INTER_LINEAR)
        inputs.append({src.name:np.ascontiguousarray(padded.transpose(2,0,1)[None],np.float32)/255.})
    for i in range(warm):
        session.run(None,inputs[i%len(inputs)])
    ms, poses = [], []
    for i in range(repeats * len(inputs)):
        feed=inputs[i%len(inputs)]
        t=time.perf_counter_ns()
        raw=session.run(None,feed)
        ms.append((time.perf_counter_ns()-t)/1.e6)
        if i<len(inputs):
            poses.append(unmap(raw,w,h))
    bench.update(outputs=[list(v.shape) for v in raw],warmup=warm,n=len(ms),mean=statistics.mean(ms),
                 p50=float(np.percentile(ms,50)),p95=float(np.percentile(ms,95)),p99=float(np.percentile(ms,99)),
                 people=[len(x) for x in poses],provider=session.get_providers())
    return bench,poses


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--weights',type=Path,required=True,help="Trusted local .pt files in a writable isolated directory")
    p.add_argument('--digests',type=Path,required=True,help="Reviewed release records with name and digest fields")
    p.add_argument('--sdk',type=Path,required=True,help="Audited SDK ncnn param/bin directory")
    p.add_argument('--frames',type=Path,required=True,help="RGB24, concatenated 960x540 real frames")
    p.add_argument('--out',type=Path,required=True)
    p.add_argument('--models',nargs='+',choices=NAMES,default=NAMES)
    p.add_argument('--warm',type=int,default=3)
    p.add_argument('--repeat',type=int,default=2)
    args=p.parse_args()
    frames=np.fromfile(args.frames,np.uint8).reshape(-1,540,960,3)
    if not len(frames) or min(args.warm,args.repeat)<1:
        p.error("Real inputs, warm-up and repeats are required")
    digests={r['name']:r['digest'] for r in json.loads(args.digests.read_text(encoding='utf-8-sig'))}
    args.out.mkdir(parents=True,exist_ok=True)
    if any(args.out.iterdir()):
        p.error("Choose a new evidence folder")
    os.environ.update(YOLO_OFFLINE="true", YOLO_AUTOINSTALL="false", YOLO_CONFIG_DIR=str(args.out.resolve()/'ultra'))
    opt=ort.SessionOptions()
    opt.intra_op_num_threads=2
    opt.inter_op_num_threads=1
    opt.execution_mode=ort.ExecutionMode.ORT_SEQUENTIAL
    opt.add_session_config_entry("session.intra_op.allow_spinning","0")
    errors = []
    for shape in SHAPES:
        truth = None
        for name in ['sdk', *args.models]:
            path=args.out/f'{name}-{shape[0]}x{shape[1]}.onnx'
            try:
                convert(path,name,shape,args,digests)
                row,poses=inspect_graph(path,shape,frames,opt,args.warm,args.repeat)
                if name=='sdk':
                    truth=poses
                if truth is None:
                    raise RuntimeError("Missing SDK reference")
                row.update(name=name,size=shape,ort=ort.__version__,samples_sha256=sha(args.frames),
                           drift=compare(zip(truth,poses)),device_verified=False,approved_for_distribution=False)
                path.with_suffix('.json').write_text(json.dumps(row,indent=2),encoding='utf8')
                print('RESULT',path.name,round(row['mean'],2),row['outputs'],row['drift']['matched'],flush=True)
            except Exception as error:
                errors.append([path.name,repr(error)])
                print('REJECT',errors[-1],flush=True)
    if errors:
        (args.out/'errors.json').write_text(json.dumps(errors),encoding='utf8')
        raise SystemExit(1)


if __name__ == '__main__':
    main()
