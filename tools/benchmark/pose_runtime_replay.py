"""Windows x64 SDK replay: submit a real RGB frame, wait on the test harness only, read raw results."""
import argparse
import ctypes as c
import hashlib
import json
import os
from pathlib import Path
import time
import numpy as np

u,i,q,f,p = c.c_uint32,c.c_int32,c.c_int64,c.c_float,c.c_void_p

class Config(c.Structure):
    _fields_ = [('size',u),('version',u),('root',c.c_char_p),('profile',c.c_char_p),('people',i),('reserved',u)]


class Frame(c.Structure):
    _fields_ = [('size',i),('width',i),('height',i),('stride',i),('format',i),
                ('id',q),('timestamp',q),('data',p),('bytes',i)]


class Stats(c.Structure):
    _fields_ = [('size',u),('version',u),('seq',q),('hands',q),('frame',q),
                ('timestamp',q),('revision',q),('dropped',q),('bodyFps',f),('handsFps',f),
                ('prepare',f),('infer',f),('post',f),('reserved',u)]


class Joint(c.Structure):
    _fields_ = [('struct_size',u),('api_version',u),('x',f),('y',f),('xn',f),('yn',f),('confidence',f),
                ('valid',c.c_uint8),('derived',c.c_uint8),('reserved',c.c_uint16),
                ('timestamp',q),('prediction',f),('reserved2',u)]


class Body(c.Structure):
    _fields_ = [('size',u),('version',u),('track',q),('region',i),('life',i),('revision',q),
                ('frame',q),('timestamp',q),('box',f*4),('confidence',f),('reserved',u),('joints',Joint*32)]


def trial(api,root,profile,flags,frames,warm,repeats,capacity,interval_ms):
    args=Config(c.sizeof(Config),0x40000,str(root).encode(),f"{profile}#bench={flags}".encode(),capacity,0)
    handle=p()
    buf=c.create_string_buffer(8192)
    if api.HV_RuntimeCreate(c.byref(args),c.byref(handle),buf,len(buf)) != 0:
        raise RuntimeError(buf.value.decode('utf8',errors='replace'))
    try:
        total=warm+repeats*len(frames)
        stats=Stats(c.sizeof(Stats),0x40000)
        people=u()
        bodies=(Body*8)()
        rows=[]
        for number in range(1,total+1):
            rgb=frames[(number-1)%len(frames)]
            # Respect the native profile admission cap. This wait is outside the measurement.
            if number>1:
                delay=before+interval_ms*1000-api.HV_RuntimeClockUs()
                if delay>0:
                    time.sleep(delay/1e6)
            before=api.HV_RuntimeClockUs()
            frame=Frame(c.sizeof(Frame),rgb.shape[1],rgb.shape[0],rgb.strides[0],3,number,before,rgb.ctypes.data,rgb.nbytes)
            if api.HV_RuntimeSubmit(handle,c.byref(frame)):
                raise RuntimeError("Submit failed")
            submitted=api.HV_RuntimeClockUs()
            while stats.frame!=number:
                if api.HV_RuntimeCopy(handle,q(0),bodies,8,c.byref(people),c.byref(stats)):
                    raise RuntimeError("Copy failed")
                if stats.frame==number:
                    break
                if api.HV_RuntimeClockUs()-before>8000000:
                    api.HV_RuntimeGetError(handle,buf,len(buf))
                    error=buf.value
                    api.HV_RuntimeGetDiagnostics(handle,buf,len(buf))
                    raise RuntimeError(f"Frame {number}, have {stats.frame}, seq {stats.seq}, {error!r} {buf.value!r}")
                time.sleep(.0004)
            if stats.seq!=number or stats.timestamp!=before or stats.dropped or people.value>capacity:
                raise RuntimeError("Unexpected observation identity")
            if number>warm:
                observed=api.HV_RuntimeClockUs()
                keypoints=[]
                for j in range(people.value):
                    b=bodies[j]
                    if b.frame!=number or b.timestamp!=before:
                        raise RuntimeError("Held or predicted body")
                    keypoints.extend((k.x,k.y,k.confidence,k.valid) for k in b.joints)
                rows.append(dict(frame=number,people=people.value,
                                 submit=(submitted-before)/1000,
                                 observe=(observed-before)/1000,pre=stats.prepare,infer=stats.infer,
                                 post=stats.post,total=stats.prepare+stats.infer+stats.post,
                                 digest=hashlib.sha256(np.array(keypoints,'<f4').tobytes()).hexdigest()))
        if api.HV_RuntimeGetDiagnostics(handle,buf,len(buf)):
            raise RuntimeError("Cannot read diagnostics")
        data=dict(x.split("=",1) for x in buf.value.decode().splitlines() if "=" in x)
        if int(data["PoseCalls"])!=total or int(data["PoseLab"].split(',')[0])!=flags:
            raise ValueError(data)
        return dict(profile=profile,actual=data["Actual backend"],flags=flags,frames=rows,
                    warm=warm,interval_ms=interval_ms,diagnostics=data['PoseLab'])
    finally:
        api.HV_RuntimeDestroy(handle)


def main():
    a=argparse.ArgumentParser(description=__doc__)
    a.add_argument("--dll",type=Path,required=True)
    a.add_argument("--runtime",type=Path,required=True)
    a.add_argument("--rgb",type=Path,required=True)
    a.add_argument("--output",type=Path,required=True)
    a.add_argument("--interval-ms",type=int,default=50,choices=range(40,501),metavar="40..500")
    a.add_argument("--capacity",type=int,default=4,choices=range(1,9))
    a.add_argument("--repeats",type=int,default=2)
    a.add_argument("--warm",type=int,default=5)
    a.add_argument("--backends",nargs="+",default=["directml","cpu"],choices=["directml","cpu"])
    a.add_argument("--levels",nargs="+",default=["medium","high","low"],choices=["low","medium","high"])
    a.add_argument("--modes",nargs="+",type=int,default=[1,25,25,1],choices=[1,9,17,25])
    opt=a.parse_args()
    if c.sizeof(p)!=8 or c.sizeof(Body)!=1608 or c.sizeof(Stats)!=80:
        raise RuntimeError('Unexpected C ABI packing')
    frames=np.fromfile(opt.rgb,np.uint8).reshape(-1,540,960,3)
    if len(frames)<1 or min(opt.warm,opt.repeats)<1:
        raise ValueError("real frames and warmup required")
    dll=opt.dll.resolve()
    with os.add_dll_directory(str(dll.parent)),opt.output.open("x",encoding="utf8") as output:
        api=c.WinDLL(str(dll))
        api.HV_RuntimeClockUs.restype=q
        for backend in opt.backends:
            for level in opt.levels:
                for flags in opt.modes:
                    run=trial(api,opt.runtime.resolve(),f"windows-yolo-{backend}-{level}",flags,frames,
                              opt.warm,opt.repeats,opt.capacity,opt.interval_ms)
                    output.write(json.dumps(run)+"\n")
                    output.flush()
                    print(run["profile"],run["actual"],flags,round(np.mean([r["total"] for r in run["frames"]]),3),flush=True)


if __name__=="__main__":
    main()
