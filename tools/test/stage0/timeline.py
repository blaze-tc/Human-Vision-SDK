"""Analyse one explicit active interval. Never estimate presentation from Update or PTS."""
import argparse
from collections import Counter, defaultdict
import csv
import json
import math
from pathlib import Path

from baseline import HEADERS
from frame_pacing import frame_intervals, wait_union

META = {"trace_end", "trace_limit", "trace_lost", "boot_sync"}
PREFIX = ("session", "source", "generation", "epoch", "revision")
KEY = PREFIX + ("frame", "body")
FLOWS = {
    "queue": ("input_submit", {"input_replaced", "input_taken"}),
    "admission": ("input_taken", {"admit", "rate_skip", "invalid_time", "mask_failed", "input_stale"}),
    "analysis": ("analysis_selected", {"analysis_published", "analysis_failed", "analysis_stale", "analysis_rejected"}),
    "live": ("live_selected", {"live_published", "live_failed", "live_stale", "live_rejected"}),
    "pending": ("image_queued", {"pending_replaced", "analysis_selected", "analysis_no_slot", "pending_discard"}),
}


def read(path, kind="events"):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        reader = csv.DictReader(stream)
        if reader.fieldnames != HEADERS[kind].split(","):
            raise ValueError(f"unexpected {kind} header in {path}")
        result = []
        for row in reader:
            if None in row or None in row.values():
                raise ValueError(f"truncated or extra columns at {path}:{reader.line_num}")
            for k, v in row.items():
                if k in {"stage", "module", "phase", "backend"}:
                    continue
                if kind == "frames" and not v:
                    row[k] = None
                else:
                    row[k] = float(v) if k == "temperature_c" else int(v)
            if kind == "frames" and (row["unity_frame"] is None or row["unity_us"] is None or not row["phase"]):
                raise ValueError("each frame requires phase, unity_frame and monotonic unity_us")
            result.append(row)
        return result


def export(path, events):
    if path.exists() and path.read_text(encoding="utf-8-sig").strip() != HEADERS["events"]:
        raise FileExistsError(path)
    with path.open("w" if path.exists() else "x", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=HEADERS["events"].split(","))
        writer.writeheader()
        writer.writerows(events)


def integrity(events):
    faults = set()
    if len({e["session"] for e in events}) != 1:
        faults.add("mixed_session")
    if {e["module"] for e in events} != {"input", "runtime"}:
        faults.add("module_set")
    sizes, terminal = Counter(), {}
    for e in events:
        stage, mod = e["stage"], e["module"]
        if e["end_us"] < e["begin_us"]:
            faults.add("invalid_span")
        if stage.startswith("lock.") and (min(e["value"],e["aux"]) < 0 or
                e["begin_us"]+e["value"]+e["aux"] > e["end_us"]):
            faults.add("invalid_lock")
        if stage == "trace_limit" or (stage == "trace_lost" and e["value"]):
            faults.add(stage)
        if stage == "trace_end":
            if mod in terminal:
                faults.add("duplicate_end")
            terminal[mod] = e["value"]
        if stage not in META:
            sizes[mod] += 1
    for mod in ("input", "runtime"):
        if mod not in terminal:
            faults.add("missing_end")
        elif sizes[mod] != terminal[mod]:
            faults.add("row_count")
    return sorted(faults)


def distribution(values):
    ordered = sorted(values)
    def nearest(q):
        return ordered[math.ceil(len(ordered)*q/100)-1] if ordered else None
    return dict(n=len(ordered), p95=nearest(95), p99=nearest(99), maximum=nearest(100))


def project(e, fields):
    return tuple(e[k] for k in fields)


def flow(events, bounds, name):
    start, end = bounds
    enter, exits = FLOWS[name]
    pending, entered, finished = set(), 0, 0
    initial = None
    unmatched = 0
    for e in events:
        stage = e["stage"]
        if stage != enter and stage not in exits:
            continue
        if initial is None and e["end_us"] >= start:
            initial = len(pending)
        inside = e["end_us"] >= start
        key = project(e, PREFIX+("frame",)) if name in {"admission","queue"} else project(e, ("session","generation","frame"))
        if stage == enter:
            entered += int(inside)
            pending.add(key)
        else:
            finished += int(inside)
            unmatched += int(inside and key not in pending)
            pending.discard(key)
    if initial is None:
        initial = len(pending)
    return dict(entered=entered, finished=finished, in_flight_start=initial, in_flight_end=len(pending),
                unexplained=initial+entered-finished-len(pending), unmatched_exits=unmatched)


def conversion_timing(window):
    """Group queue timestamp deltas by actual branch mask. Never align device ticks to a CPU clock."""
    paths = {1:"analysis", 2:"live", 3:"both", 5:"analysis_capture", 7:"both_capture"}
    metrics = {"gpu_total_ns", "gpu_analysis_ns", "gpu_live_ns",
               "gpu_live_copy_ns", "gpu_post_analysis_ns"}
    samples, publication = defaultdict(list), defaultdict(list)
    missing = 0
    for e in window:
        if e["module"] != "input":
            continue
        stage = e["stage"]
        key = project(e, ("session","generation","frame","tid"))
        if stage in metrics:
            samples[key].append(e)
        elif stage == "gpu_time_missing":
            missing += 1
        elif stage in ("analysis_selected","analysis_published"):
            publication[key].append(e)
    buckets = defaultdict(lambda: defaultdict(list))
    incomplete = 0
    for key, points in samples.items():
        mode = points[0]["aux"]
        required = {"gpu_total_ns"}
        if mode & 1:
            required.add("gpu_analysis_ns")
        if mode & 2:
            required.update(("gpu_live_ns","gpu_live_copy_ns"))
        if (mode & 3) == 3:
            required.add("gpu_post_analysis_ns")
        if (mode not in paths or len(points)!=len(required) or {e["stage"] for e in points}!=required
                or any(e["aux"]!=mode or e["value"]<0 for e in points)):
            incomplete += 1
            continue
        bucket = buckets[paths[mode]]
        for e in points:
            bucket[e["stage"]].append(e["value"])
        pair = publication.get(key, ())
        if mode & 1 and [e["stage"] for e in pair] == ["analysis_selected","analysis_published"]:
            bucket["selection_to_publication_us"].append(pair[1]["end_us"]-pair[0]["end_us"])
    return dict(missing=missing, incomplete=incomplete,
                paths={p:{k:distribution(v) for k,v in fields.items()} for p,fields in buckets.items()})


def summarize(events, start, end, frames=(), trace_ok=True):
    if end <= start:
        raise ValueError("interval must have positive duration")
    history = sorted((e for e in events if e["end_us"] < end), key=lambda e:e["end_us"])
    window = [e for e in history if e["end_us"] >= start]
    counts = Counter(e["stage"] for e in window)
    readers = {r:sum(e["value"] for e in window if e["stage"] == "journal_"+r) for r in ("copy","progress")}
    # Use immutable identity only. Input has no source ID until submission.
    published, raw, decoded = {}, {}, defaultdict(list)
    origins = defaultdict(set)
    for e in history:
        k = project(e, KEY)
        prefix = project(e, ("session","generation","frame"))
        if e["stage"] == "image_queued":
            decoded[prefix].append(e["value"])
        elif e["stage"] == "input_submit":
            origins[prefix].add(k[:5])
        elif e["stage"] == "body_publish":
            published.setdefault(k, e)
        elif e["stage"] == "raw_identity" and e["body"] > 0:
            raw.setdefault(k, e)
    fresh = [e for e in published.values() if e["end_us"] >= start]
    seen = [e for e in raw.values() if e["end_us"] >= start]
    ages, unpaired = [], 0
    for e in seen:
        k = project(e, KEY)
        src = published.get(k)
        if not src or src["end_us"] > e["end_us"]:
            unpaired += 1
            continue
        prefix = project(e, ("session","generation","frame"))
        stamps = decoded[prefix]
        if len(stamps) == 1 and origins[prefix] == {k[:5]} and 0 < stamps[0] <= src["end_us"]:
            ages.append(e["end_us"]-stamps[0])
    groups = Counter(project(e, PREFIX) for e in fresh)
    times = [start]+[e["end_us"] for e in fresh]+[end]
    duration = end-start
    flows = {k:flow(history,(start,end),k) for k in FLOWS}
    # Never charge worker or render-thread lock waits to UnityMain.
    mains = {e["tid"] for e in window if e["module"] == "runtime" and e["stage"] == "unity_update"}
    waits = {e["unity_frame"]:[] for e in window if e["stage"] == "unity_update" and e["tid"] in mains}
    spans = defaultdict(list)
    for e in window:
        if e["stage"].startswith("lock."):
            if len(mains) == 1 and e["tid"] in mains and e["unity_frame"] in waits:
                waits[e["unity_frame"]].append((e["begin_us"],e["begin_us"]+e["value"]))
            spans[e["stage"]+".wait"].append(e["value"])
            spans[e["stage"]+".held"].append(e["aux"])
        elif e["begin_us"] < e["end_us"] and e["stage"] not in META:
            spans[e["stage"]].append(e["end_us"]-e["begin_us"])
    sample = [f for f in frames if start <= f["unity_us"] < end]
    if len({f["phase"] for f in sample}) > 1:
        raise ValueError("split opening and race into separate intervals")
    if any(b["unity_us"] <= a["unity_us"] or b["unity_frame"] <= a["unity_frame"] for a,b in zip(sample,sample[1:])):
        raise ValueError("out-of-order or repeated Unity frames")
    unity, present, pacing = frame_intervals(events, sample, start, end, trace_ok)
    long_counts = {str(t):sum(i>t for i in present) for t in (33300,50000,66700)}
    rates = {k: v*1000000/duration for k,v in counts.items() if k not in META}
    rates.update(fresh=len(fresh)*1000000/duration, raw_unique=len(seen)*1000000/duration)
    for field in ("native_input","native_fresh","consumed","roi0","roi1","roi2","roi3","new_texture"):
        if sample and all(f.get(field) is not None for f in sample):
            rates["game_"+field] = sum(f[field] for f in sample)*1000000/duration
    return dict(start_us=start, end_us=end, duration_us=duration, counts=counts, rates_hz=rates, flows=flows,
                journal_loss=readers, fresh=len(fresh), empty=sum(e["value"]==0 for e in fresh),
                raw_unique=len(seen), unpaired_raw=unpaired, decoded_to_raw_us=distribution(ages),
                identities=[dict(zip(PREFIX,k),fresh=n) for k,n in groups.items()],
                longest_fresh_gap_us=max(b-a for a,b in zip(times,times[1:])),
                main_wait_us=distribution(wait_union(v) for v in waits.values()) if trace_ok and len(mains)==1 else distribution([]),
                spans_us={k:distribution(v) for k,v in spans.items()},
                gpu_conversion=conversion_timing(window) if trace_ok else None,
                whole_frame=pacing, unity_interval_us=distribution(unity), present_interval_us=distribution(present),
                observed_frames=len(sample), gc_bytes=distribution(f["gc_bytes"] for f in sample if f.get("gc_bytes") is not None),
                long_counts=long_counts if present else None,
                long_per_min={k:v*60000000/duration for k,v in long_counts.items()} if present else None)


def analyse(run, start, end):
    manifest = json.loads((run/"manifest.json").read_text("utf-8-sig"))
    paths = sorted((run/"raw").glob("hv0-*.csv"))
    events = [row for path in paths for row in read(path)]
    frames = read(run/"frames.csv","frames")
    if not events and not frames:
        raise ValueError("no measured events or frames")
    faults = []
    if manifest["variant"] == "A0d" or events:
        faults = integrity(events)
        if not any(r["stage"] == "boot_sync" for r in events):
            faults.append("missing_clock_sync")
        if len(paths) != 2:
            faults.append("expected_two_native_files")
    if manifest["variant"] == "A0" and events:
        faults.append("unexpected_debug_trace")
    report = summarize(events, start, end, frames, trace_ok=not faults)
    if report["whole_frame"]["skipped_pairs"]:
        faults.append("interrupted_frame_sequence")
    if len(report["identities"]) > 1:
        faults.append("split_identity")
    if any(start <= e["end_us"] < end and e["stage"] in ("unity_pause","unity_resume") for e in events):
        faults.append("interrupted")
    if manifest.get("installed_differences") is None:
        faults.append("missing_installed_package")
    elif manifest["installed_differences"]:
        faults.append("installed_package_differs")
    if not report["observed_frames"]:
        faults.append("no_game_frames")
    if not report["present_interval_us"]["n"]:
        faults.append("no_presentation")
    elif report["present_interval_us"]["n"] != report["observed_frames"]-1:
        faults.append("incomplete_presentation")
    if report["unpaired_raw"]:
        faults.append("missing_publication")
    if report["raw_unique"] != report["decoded_to_raw_us"]["n"]:
        faults.append("missing_input_link")
    if any(f["unexplained"] or f["unmatched_exits"] for f in report["flows"].values()):
        faults.append("unbalanced_flow")
    if events and (not report["main_wait_us"]["n"] or not report["counts"]["poll_result"]):
        faults.append("missing_main_thread")
    if events and any(e["stage"] == "trace_end" and e["end_us"] < end for e in events):
        faults.append("early_end")
    if manifest["variant"] == "A0d" and (not report["fresh"] or not report["raw_unique"]):
        faults.append("no_result_chain")
    if not events:
        for field in ("raw_unique","fresh","empty","longest_fresh_gap_us","journal_loss","flows","unpaired_raw"):
            report[field] = None
        report["rates_hz"].pop("fresh")
        report["rates_hz"].pop("raw_unique")
    report.update(run_id=run.name, variant=manifest["variant"], faults=faults, baseline_frozen=False)
    if events:
        merged = run/"events.csv"
        ordered = sorted(events, key=lambda e:e["end_us"])
        if not merged.exists() or read(merged) != ordered:
            export(merged, ordered)
    with (run/f"window-{start}-{end}.json").open("x", encoding="utf-8") as stream:
        json.dump(report, stream, ensure_ascii=False, indent=2)
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", type=Path, required=True)
    parser.add_argument("--start-us", type=int, required=True)
    parser.add_argument("--end-us", type=int, required=True)
    args = parser.parse_args()
    result = analyse(args.run, args.start_us, args.end_us)
    print("Quality flags", result["faults"], "baseline remains open")
    raise SystemExit(2 if result["faults"] else 0)
