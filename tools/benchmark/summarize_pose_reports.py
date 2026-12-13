"""Read Runtime Prefab Acceptance JSON files. Keep raw runs and compare like-for-like groups only."""
import argparse
import collections
import json
import math
from pathlib import Path

KEYS = ('group','sdk','unity','platform','device','operatingSystem','profile','backend','width',
        'height','source','inputPolicy','capacity','preview','skeleton','targetFps','warmupSeconds')
# Legacy runs have no copy geometry or GPU scheduling identity. Keep them separate.
OPTIONAL_KEYS = ('gpuScheduling','copyWidth','copyHeight')
RATES = dict(inferenceFps='calls', publishedFps='publications', outputFps='delivered',
             validFps='validSkeletons', gameFps='frames')
METRICS = ('nativePrepareMs','nativeExecuteMs','nativeCopyMs','nativeTransferMs','nativeDecodeMs',
           'nativeNmsMs','nativeTrackMs','nativeFilterMs','nativeQueueMs','nativeCaptureToReadyMs',
           'pipelineMs','resultAgeMs','unityFrameMs','cpuPercent','processPssMB','processRssMB','missingJointFraction')


def validate(row):
    if any(k not in row for k in KEYS) or not row['group'] or not row['backend']:
        raise ValueError("Missing test identity")
    if not row['flags'] & 1 or row['run'] < 1 or not math.isfinite(row['seconds']) or row['seconds'] <= 0:
        raise ValueError("Unmeasured run")
    if min(row[k] for k in ('calls','publications','delivered','frames')) < 1:
        raise ValueError("No new delivered result")
    for k, counter in RATES.items():
        if row[counter] < 0 or not math.isclose(row[counter]/row['seconds'], row[k], rel_tol=1e-5):
            raise ValueError("Inconsistent measured rate "+k)
    names = set()
    for m in row['metrics']:
        if m['name'] in names or m['count'] < 0:
            raise ValueError("Invalid or duplicate metric")
        names.add(m['name'])
        if m['count'] and any(not math.isfinite(m[k]) or m[k]<0 for k in ('mean','p95')):
            raise ValueError("Invalid metric values")


def aggregate(runs):
    seconds = sum(row['seconds'] for row in runs)
    values = {k:sum(row[counter] for row in runs)/seconds for k,counter in RATES.items()}
    for k in ('framesOver50Ms','framesOver100Ms','dropped'):
        values[k+'_per_second'] = sum(row[k] for row in runs)/seconds
    values['framesOver25Ms_per_second'] = (sum(row['framesOver25Ms'] for row in runs)/seconds
                                           if all('framesOver25Ms' in row for row in runs) else None)
    for k in METRICS:
        samples = [m for row in runs for m in row['metrics'] if m['name']==k and m['count']]
        # If an entire run lacks the metric, keep it missing rather than mixing windows.
        values[k+'_mean'] = (sum(m['mean']*m['count'] for m in samples)/sum(m['count'] for m in samples)
                             if len(samples)==len(runs) else None)
        values[k+'_worst_window_p95'] = (max(m['p95'] for m in samples) if len(samples)==len(runs) else None)
    return values


def compare(rows):
    grouped = collections.defaultdict(lambda: collections.defaultdict(list))
    seen = set()
    for row in rows:
        validate(row)
        token = row['group'],row['run']
        if token in seen:
            raise ValueError(f"Repeated result {token}")
        seen.add(token)
        grouped[tuple(row.get(k) for k in KEYS + OPTIONAL_KEYS)][row['flags']].append(row)
    results = []
    for context,sets in grouped.items():
        if 1 not in sets:
            continue
        a = aggregate(sets[1])
        for flag,runs in sets.items():
            if flag == 1:
                continue
            b = aggregate(runs)
            item = dict(zip(KEYS + OPTIONAL_KEYS,context))
            item.update(flags_A=1, flags_B=flag, trials_A=len(sets[1]), trials_B=len(runs), A=a, B=b)
            for k,base in a.items():
                direction = 1 if k in RATES else -1
                suffix = '_change_pct' if direction==1 else '_saving_pct'
                item[k+suffix] = ((b[k]-base)*100*direction/base if base and b[k] is not None else None)
            results.append(item)
    return results


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder',type=Path,help='Directory of original PoseBenchmark JSON files')
    parser.add_argument('output',type=Path,help='New summary file outside the raw folder')
    args = parser.parse_args()
    if args.output.resolve().parent == args.folder.resolve():
        parser.error("Keep the summary separate from raw files")
    data = [json.loads(p.read_text(encoding='utf-8-sig')) for p in sorted(args.folder.glob('*.json'))]
    if not data:
        parser.error("No reports found")
    pairs = compare(data)
    report = dict(runs=len(data), comparisons=pairs, note="Check source content, test order, duration and thermal state. "
                  "Rates use summed counts / elapsed time. Means are weighted by sample count. "
                  "Worst window P95 is not the combined percentile. Null means unavailable.")
    encoded = json.dumps(report,indent=2,ensure_ascii=False,allow_nan=False)
    with args.output.open("x",encoding="utf8") as file:
        file.write(encoded+"\n")
    print(len(data),"runs,",len(pairs),"matched comparisons")
