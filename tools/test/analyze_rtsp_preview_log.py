"""Read exported venue diagnostics. Report only aggregate counters, never input addresses."""
import argparse
import json
import re
from collections import Counter
from pathlib import Path


COUNTERS = ('sourceDecoded', 'sourceLivePublished', 'sourceAnalysisPublished', 'nativeFresh')
WAITS = {'geometry', 'bind', 'firstFrame', 'render', 'submit', 'retry', 'completion',
         'copy', 'return', 'poll', 'failed', 'retire'}


def snapshot(line):
    # One log record may also contain a multiline SDK snapshot with another source= key.
    text = line.split(' runtime=', 1)[0].split('[HVLive]', 1)[0]
    fields = dict(re.findall(r'\b(\w+)=([^\s]+)', text))
    time = re.search(r'\+(\d+(?:\.\d+)?)s ', text)
    if not time or fields.get('previewEnabled') != 'True':
        return None
    try:
        source = fields['source'], fields['sourceEpoch']
        if source != (fields['runtimeSource'], fields['runtimeEpoch']):
            return None
        counts = [int(fields[name]) for name in COUNTERS]
    except (KeyError, ValueError):
        return None
    return source, float(time[1]), counts, 'Live preview stopped advancing.' in text


def record_visible(fields, previous, by_size):
    """Count consecutive displayed samples only within one stream, generation and geometry."""
    size = fields.get('displaySize', '')
    if not re.fullmatch(r'[1-9]\d{0,4}x[1-9]\d{0,4}', size):
        return None
    try:
        identity = int(fields['source']), int(fields['generation']), size
        frame = int(fields['imageInputFrame'])
    except (KeyError, ValueError):
        return None
    if frame <= 0:
        return None
    bucket = by_size.setdefault(size, dict(samples=0, advanced=0, repeated=0, regressed=0))
    bucket['samples'] += 1
    if previous and previous[0] == identity:
        delta = frame - previous[1]
        bucket['advanced' if delta > 0 else 'repeated' if delta == 0 else 'regressed'] += 1
    return identity, frame


def analyze(lines):
    result = dict(intervals=0, seconds=0, decoded=0, live_published=0, analysis_published=0, fresh=0,
                  consumer_stall_intervals=0, decode_without_live_intervals=0, empty=0, wait_samples={})
    previous = picture = visible = None
    result['visible_by_size'] = {}
    result['image_held_while_pose_advanced'] = 0
    waits = Counter()
    for line in lines:
        if '[HVLive]' in line:
            wait = re.search(r'\bwait=(\w+)(?:\s|$)', line.partition('[HVLive]')[2])
            if wait and wait[1] in WAITS:
                waits[wait[1]] += 1
        if ' [presented.frame] ' in line:
            last, picture = picture, None
            fields = dict(re.findall(r'\b(\w+)=([^\s]+)', line))
            live = fields.get('display') in ('live', 'live_skeleton') and fields.get('toggle') == 'True'
            visible = record_visible(fields, visible, result['visible_by_size']) if live else None
            if fields.get('display') == 'empty':
                result['empty'] += 1
            elif live and fields['display'] == 'live_skeleton':
                identity = ('source', 'generation', 'imageInputFrame', 'sourceTimeUs')
                if all(re.fullmatch(r'\d{1,20}', fields.get(k, '')) for k in (*identity, 'skeletonSourceFrame')):
                    picture = tuple(fields[k] for k in identity), int(fields['skeletonSourceFrame'])
                    if last and picture[0] == last[0] and picture[1] > last[1]:
                        result['image_held_while_pose_advanced'] += 1
        if ' [statistics] ' not in line:
            continue
        before, previous = previous, snapshot(line)
        if not before or not previous or before[0] != previous[0]:
            continue
        delta = [end - start for start, end in zip(before[2], previous[2])]
        elapsed = previous[1] - before[1]
        if elapsed <= 0 or min(delta) < 0:
            continue
        result['intervals'] += 1
        result['seconds'] += elapsed
        for key, value in zip(('decoded', 'live_published', 'analysis_published', 'fresh'), delta):
            result[key] += value
        # Require both ends to report the consumer timeout. A hidden UI alone proves nothing.
        if before[3] and previous[3] and delta[1] > 0:
            result['consumer_stall_intervals'] += 1
        if delta[0] > 0 and not delta[1]:
            result['decode_without_live_intervals'] += 1
    result['seconds'] = round(result['seconds'], 6)
    result['wait_samples'] = dict(waits)
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('log', type=Path, help='One diagnostics log file per session')
    args = parser.parse_args()
    with args.log.open(encoding='utf-8-sig', errors='replace') as stream:
        print(json.dumps(analyze(stream), indent=2))
