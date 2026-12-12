import json
import tempfile
import unittest
from pathlib import Path

from baseline import HEADERS
import timeline as tl


def row(stage, at, **kw):
    r = dict.fromkeys(HEADERS["events"].split(","), 0)
    r.update(stage=stage, session=42, tid=7, module="runtime", begin_us=at, end_us=at, generation=1)
    r.update(kw)
    return r


class TimelineTest(unittest.TestCase):
    def test_conversion_timing_separates_paths_and_photos(self):
        events = []
        def point(frame, mode, stage, ns):
            return row("gpu_"+stage+"_ns", 100+frame, module="input", frame=frame, aux=mode, value=ns)
        for i,mode in enumerate((1,2,3,7),1):
            events.append(point(i, mode, "total", 3000000))
            if mode&1:
                events += [point(i,mode,"analysis",1000000),
                           row("analysis_selected",10,module="input",frame=i),
                           row("analysis_published",200+i,module="input",frame=i)]
            if mode&2:
                events += [point(i,mode,"live",1600000),point(i,mode,"live_copy",400000)]
            if mode&3==3:
                events.append(point(i,mode,"post_analysis",2000000))
        s = tl.summarize(events,0,1000)["gpu_conversion"]
        self.assertEqual(s["incomplete"],0)
        self.assertEqual(s["paths"]["both"]["gpu_live_copy_ns"]["p99"],400000)
        self.assertEqual(s["paths"]["both"]["gpu_post_analysis_ns"]["n"],1)
        self.assertEqual(s["paths"]["both"]["selection_to_publication_us"]["p95"],193)
        self.assertEqual(s["paths"]["both_capture"]["gpu_total_ns"]["n"],1)
        self.assertNotIn("gpu_analysis_ns",s["paths"]["live"])
        self.assertNotIn("gpu_live_ns",s["paths"]["analysis"])

    def test_conversion_timing_rejects_missing_duplicate_and_cross_generation(self):
        points = [row("gpu_time_missing",1,frame=1,aux=3,module="input"),
                  row("gpu_total_ns",2,frame=2,aux=1,module="input",value=100),
                  row("gpu_analysis_ns",3,frame=2,aux=1,module="input",value=10,generation=2),
                  row("gpu_total_ns",4,frame=3,aux=1,module="input",value=90),
                  row("gpu_total_ns",5,frame=3,aux=1,module="input",value=95),
                  row("gpu_analysis_ns",6,frame=3,aux=1,module="input",value=60)]
        s = tl.summarize(points,0,100)["gpu_conversion"]
        self.assertEqual(s["missing"],1)
        self.assertEqual(s["incomplete"],3)
        self.assertFalse(s["paths"])
        self.assertIsNone(tl.summarize(points,0,100,trace_ok=False)["gpu_conversion"])

    def test_rate_and_replacement_are_independent(self):
        events = []
        for i in range(600):
            at = i * 1000000 // 60
            events += [row("input_taken", at, frame=i+1), row("rate_skip" if i%2 else "admit", at+1, frame=i+1)]
        s = tl.summarize(events, 0, 10000000)
        self.assertEqual(s["counts"]["admit"], 300)
        self.assertEqual(s["counts"]["rate_skip"], 300)
        self.assertEqual(s["counts"].get("input_replaced", 0), 0)
        self.assertEqual(s["flows"]["admission"]["unexplained"], 0)
        self.assertEqual(s["rates_hz"]["admit"], 30)

    def test_dedup_empty_result_reset_and_exact_identity(self):
        key = dict(source=9, frame=5, body=11, epoch=6, revision=1)
        events = [row("image_queued", 5, module="input", frame=5, value=3, aux=99999999),
                  row("input_submit", 6, **key), row("body_publish", 10, **key),
                  row("raw_identity", 12, **key), row("raw_identity", 13, hand=3, **key),
                  row("body_publish", 30, generation=2, value=2, **key),
                  row("body_publish", 40, generation=2, value=1, **dict(key, epoch=7)),
                  row("raw_identity", 41, **dict(key, revision=3))]
        s = tl.summarize(events, 0, 100)
        self.assertEqual((s["fresh"], s["empty"], s["raw_unique"]), (3, 1, 2))
        self.assertEqual(s["unpaired_raw"], 1)
        self.assertEqual(s["decoded_to_raw_us"]["p95"], 9)
        self.assertEqual(len(s["identities"]), 3)
        self.assertEqual(s["longest_fresh_gap_us"], 60)
        self.assertEqual(tl.summarize(events, 45, 100)["longest_fresh_gap_us"], 55)

    def test_reader_losses_control_and_conservation(self):
        events = [row("codec_control", 1), row("codec_video", 2), row("analysis_selected", 3),
                  row("analysis_failed", 8), row("live_no_slot", 8), row("input_replaced", 9),
                  row("journal_copy", 10, value=11), row("journal_progress", 11, value=4)]
        s = tl.summarize(events, 5, 15)
        self.assertEqual(s["flows"]["analysis"]["in_flight_start"], 1)
        self.assertEqual(s["flows"]["analysis"]["unexplained"], 0)
        self.assertEqual(s["journal_loss"], {"copy": 11, "progress": 4})
        self.assertEqual(tl.summarize(events, 0, 15)["rates_hz"]["codec_video"], 1000000/15)
        with self.assertRaises(ValueError):
            tl.summarize(events, 4, 4)

    def test_lock_union_and_separate_display_intervals(self):
        events = [row("unity_update", 1, unity_frame=2),
                  row("lock.a", 11, begin_us=2, value=6, aux=3, unity_frame=2),
                  row("lock.b", 14, begin_us=7, value=4, aux=3, unity_frame=2),
                  row("lock.c", 99, begin_us=5, value=89, tid=8, unity_frame=2)]
        frames = [dict(phase="opening", unity_frame=i, unity_us=t, present_us=p, gc_bytes=0)
                  for i,t,p in [(1, 0, 1), (2, 40000, 70001), (3, 80000, None)]]
        s = tl.summarize(events, 0, 100000, frames)
        self.assertEqual(s["main_wait_us"]["p99"], 9)
        self.assertEqual(s["unity_interval_us"]["p99"], 40000)
        self.assertEqual(s["present_interval_us"]["p99"], 70000)
        self.assertEqual(s["long_per_min"]["50000"], 600)
        self.assertIsNone(tl.summarize([], 0, 10)["present_interval_us"]["p99"])

    def test_trace_integrity_and_time_domain(self):
        events = [row("trace_end", 20), row("trace_end", 26, module="input")]
        self.assertIn("trace_lost", tl.integrity(events+[row("trace_lost", 5, value=1)]))
        self.assertIn("trace_limit", tl.integrity(events+[row("trace_limit", 5)]))
        self.assertIn("missing_end", tl.integrity(events[:1]))
        self.assertIn("mixed_session", tl.integrity(events+[row("admit", 1, session=2)]))
        self.assertIn("invalid_span", tl.integrity(events+[row("admit", 1, begin_us=2)]))
        self.assertIn("row_count", tl.integrity(events+[row("admit", 1)]))

    def test_window_requires_matching_sources_and_active_phase(self):
        s = tl.summarize([row("input_submit",1,frame=10),row("input_submit",2,frame=11),
                          row("input_replaced",3,frame=10),row("input_taken",4,frame=11)], 2, 6)
        self.assertEqual(s["flows"]["queue"]["unexplained"], 0)
        self.assertEqual(s["flows"]["queue"]["in_flight_start"], 1)
        game = [dict(phase="opening", unity_frame=1, unity_us=3),
                dict(phase="race", unity_frame=2, unity_us=4)]
        with self.assertRaises(ValueError):
            tl.summarize([], 1, 5, game)

    def test_missing_game_and_unclosed_trace_cannot_freeze_run(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root/"raw").mkdir()
            (root/"manifest.json").write_text(json.dumps({"variant":"A0d"}))
            (root/"frames.csv").write_text(HEADERS["frames"]+"\n")
            (root/"events.csv").write_text(HEADERS["events"]+"\n")
            tl.export(root/"raw/hv0-runtime-1.csv",[row("unity_update",6)])
            output = tl.analyse(root, 1, 8)
            self.assertIn("missing_end",output["faults"])
            self.assertIn("no_game_frames",output["faults"])
            self.assertIn("no_presentation",output["faults"])
            self.assertFalse(output["baseline_frozen"])
            with self.assertRaises(FileExistsError):
                tl.analyse(root, 1, 8)

    def test_ambiguous_generation_and_pause_cannot_be_pooled(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root/"raw").mkdir()
            (root/"manifest.json").write_text(json.dumps({"variant":"A0d"}))
            (root/"frames.csv").write_text(HEADERS["frames"]+"\n")
            events = [row("body_publish", 3, body=1, frame=1, generation=1),
                      row("body_publish", 5, body=2, frame=1, generation=2),
                      row("unity_pause", 4)]
            tl.export(root/"raw/hv0-runtime-1.csv",events)
            output = tl.analyse(root, 1, 8)
            self.assertIn("split_identity",output["faults"])
            self.assertIn("interrupted",output["faults"])

    def test_csv_roundtrip_and_no_clobber(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "events.csv"
            tl.export(path, [row("trace_end", 42)])
            self.assertEqual(tl.read(path)[0]["end_us"], 42)
            with self.assertRaises(FileExistsError):
                tl.export(path, [])
            path.write_text("tid,wrong\n1,2\n", encoding="utf-8")
            with self.assertRaises(ValueError):
                tl.read(path)
