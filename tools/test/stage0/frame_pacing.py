"""Describe slow Unity intervals without treating concurrent work as a blocking cause."""
from bisect import bisect_left, bisect_right
from collections import defaultdict

MAIN = {"poll_result", "result_event", "refresh_stats", "journal_copy", "journal_progress", "live_tick"}
RENDER = {"render_live", "access_texture", "access_queue", "live_copy_submit", "live_sampling_submit"}
WORKER = {"rknn_call", "pipeline", "analysis_wait", "mask", "readback_copy", "convert",
          "convert_submit", "convert_fence_cpu", "convert_invalidate", "capture_invalidate"}


def wait_union(spans):
    total = last = 0
    for begin, end in sorted(spans):
        total += max(0, end-max(begin, last))
        last = max(last, end)
    return total


def _overlaps(events, details, tid):
    """Clip by time, not a global last-seen frame ID. Only index the long intervals."""
    if not details or tid is None:
        return
    starts = [d["begin_us"] for d in details]
    ends = [d["end_us"] for d in details]
    buckets = [defaultdict(list) for _ in details]
    held = [defaultdict(list) for _ in details]
    waiting = [[] for _ in details]
    for e in events:
        stage = e["stage"]
        is_lock = stage.startswith("lock.")
        if not is_lock and stage not in MAIN and stage not in WORKER and stage not in RENDER:
            continue
        begin, finish = e["begin_us"], e["end_us"]
        if is_lock:
            # The timestamp after unlock includes trace overhead. Use the measured hold time.
            acquired = begin + e["value"]
            finish = acquired + e["aux"]
            token = (e["session"], e["module"], e["version"])
        for i in range(bisect_right(ends, begin), bisect_left(starts, finish)):
            a, b = max(begin, starts[i]), min(finish, ends[i])
            if a >= b:
                continue
            spans = buckets[i]
            if e["tid"] == tid:
                spans["main"].append((a,b))
                if is_lock and a < acquired:
                    stop = min(acquired,b)
                    spans["wait"].append((a,stop))
                    waiting[i].append((token,stage,a,stop))
            elif is_lock:
                if e["version"] and acquired < b:
                    held[i][token].append((stage,e["tid"],max(acquired,a),b))
                continue
            elif stage in RENDER:
                spans["render"].append((a,b))
            elif stage in WORKER:
                spans["worker"].append((a,b))
            else:
                continue
            spans[stage].append((a,b))

    for i,d in enumerate(details):
        if d["main_tid"] is None:
            continue
        spans = buckets[i]
        d["main_wait_us"] = wait_union(spans.pop("wait", ()))
        d["main_observed_us"] = wait_union(spans.pop("main", ()))
        d["render_overlap_us"] = wait_union(spans.pop("render", ()))
        d["worker_overlap_us"] = wait_union(spans.pop("worker", ()))
        d["stage_us"] = {stage:wait_union(parts) for stage,parts in spans.items()}
        d["holder_overlaps"] = []
        for token,stage,a,b in waiting[i]:
            for owner,other,c,z in held[i].get(token, ()):
                overlap = min(b,z)-max(a,c)
                if overlap > 0:
                    d["holder_overlaps"].append(dict(module=token[1], lock=token[2], waiter=stage,
                        holder=owner, tid=other, overlap_us=overlap, begin_us=max(a,c), end_us=min(b,z)))


def frame_intervals(events, sample, start, end, trace_ok=True):
    """Return independent Unity and display samples, with >50ms pairs for manual review."""
    updates = [e for e in events if e["stage"] == "unity_update" and e["module"] == "runtime"
               and start <= e["end_us"] < end]
    threads = {e["tid"] for e in updates}
    valid = (trace_ok and len(threads) == 1 and len({e["session"] for e in events}) == 1)
    tid = next(iter(threads)) if valid else None
    marks = {}
    if valid:
        for e in updates:
            frame = e["unity_frame"]
            marks[frame] = min(marks.get(frame,end), e["end_us"])
    clock = "frames.csv" if sample else "unity_update" if marks else None
    rows = sample or sorted((dict(unity_frame=k,unity_us=v,present_us=None,gc_bytes=None)
                             for k,v in marks.items()), key=lambda f:f["unity_us"])
    pauses = sorted((e["end_us"],e["stage"]) for e in events if e["stage"] in ("unity_pause","unity_resume"))
    changes = [t for t,_ in pauses]
    unity, present, details = [], [], []
    skipped = 0
    for a,b in zip(rows,rows[1:]):
        left,right = a["unity_us"],b["unity_us"]
        pos = bisect_right(changes,left)
        if (a["unity_frame"]+1 != b["unity_frame"] or right <= left or
                (pos and pauses[pos-1][1] == "unity_pause") or pos < bisect_right(changes,right)):
            skipped += 1
            continue
        delta = right-left
        unity.append(delta)
        p,q = a["present_us"],b["present_us"]
        display = None
        if p is not None and q is not None and start <= p < q < end:
            display = q-p
            present.append(display)
        if delta <= 50000 and (display is None or display <= 50000):
            continue
        # Matched presentation deltas are separate from CPU time within [left,right).
        marker = marks.get(a["unity_frame"])
        synced = marker is not None and left <= marker < right
        details.append(dict(unity_frame=a["unity_frame"], next_frame=b["unity_frame"],
                            begin_us=left, end_us=right, unity_delta_us=delta,
                            present_delta_us=display, gc_bytes=a.get("gc_bytes"),
                            main_tid=tid if synced else None, main_wait_us=None, main_observed_us=None,
                            render_overlap_us=None, worker_overlap_us=None, stage_us=None, holder_overlaps=None))
    _overlaps(events, details, tid)
    return unity, present, dict(clock=clock, valid_pairs=len(unity), skipped_pairs=skipped,
        unity_over_50ms=sum(t > 50000 for t in unity) if unity else None,
        present_over_50ms=sum(t > 50000 for t in present) if present else None, details=details)
