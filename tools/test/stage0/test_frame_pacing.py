import csv
import json
import tempfile
import unittest
from pathlib import Path
from baseline import HEADERS
import timeline as tl
from test_timeline import row


def marker(number, t):
    return row("unity_update", t, unity_frame=number)


def frame(number, t, present=None, gc=None):
    return dict(phase="race", unity_frame=number, unity_us=t, present_us=present, gc_bytes=gc)


def profile(events, frames=()):
    return tl.summarize(events, 0, 200000, frames)["whole_frame"]


class FramePacingTests(unittest.TestCase):
    def test_update_fallback_preserves_unknown_present_time(self):
        s = tl.summarize([marker(10, 50), marker(11, 50050), marker(12, 100051)], 0, 200000)
        self.assertIsNone(s["present_interval_us"]["p99"])
        self.assertIsNone(s["long_counts"])
        self.assertEqual(s["unity_interval_us"]["p99"], 50001)
        self.assertEqual(s["observed_frames"], 0)
        p = s["whole_frame"]
        self.assertEqual(p["clock"], "unity_update")
        self.assertEqual(len(p["details"]), 1)
        self.assertEqual(p["details"][0]["unity_frame"], 11)
        self.assertIsNone(p["details"][0]["present_delta_us"])

    def test_real_present_can_be_long_while_unity_is_short(self):
        p = profile([], [frame(1, 100, 4000, 80), frame(2, 18000, 78000)])
        detail, = p["details"]
        self.assertEqual(detail["present_delta_us"], 74000)
        self.assertEqual(detail["unity_delta_us"], 17900)
        self.assertEqual(detail["gc_bytes"], 80)
        self.assertIsNone(detail["main_wait_us"])
        self.assertIsNone(detail["render_overlap_us"])

    def test_same_lock_holder_and_nested_intervals(self):
        events = [marker(17, 10000), marker(18, 80000),
                  row("poll_result", 76000, begin_us=12000),
                  row("refresh_stats", 74000, begin_us=60000),
                  row("lock.controller_stats", 59000, begin_us=14000, value=40000, aux=5000, version=31),
                  row("lock.controller_copy", 53000, begin_us=9000, tid=18, value=0, aux=44000, version=31),
                  row("lock.other_module", 57000, begin_us=9000, tid=19, module="input", aux=48000, version=31),
                  row("lock.other_token", 57000, begin_us=9000, tid=20, aux=48000, version=77),
                  row("render_live", 92000, begin_us=67000, module="input", tid=9),
                  row("access_texture", 76000, begin_us=68000, module="input", tid=9),
                  row("rknn_call", 90000, begin_us=30000, tid=21)]
        detail, = profile(events)["details"]
        self.assertEqual(detail["main_wait_us"], 40000)
        self.assertEqual(detail["main_observed_us"], 64000)
        self.assertEqual(detail["render_overlap_us"], 13000)
        self.assertEqual(detail["worker_overlap_us"], 50000)
        owner, = detail["holder_overlaps"]
        self.assertEqual((owner["holder"],owner["tid"],owner["overlap_us"]),
                         ("lock.controller_copy",18,39000))

    def test_converter_wait_and_repeated_fresh_results_cannot_block_by_assumption(self):
        events = [marker(1, 0), marker(2, 80000),
                  row("analysis_wait", 50000, begin_us=0, tid=8),
                  row("convert_fence_cpu", 95000, begin_us=40000, tid=9),
                  row("lock.image_copy", 70000, begin_us=25000, tid=11, value=42000, aux=3000)]
        detail, = profile(events)["details"]
        self.assertEqual(detail["main_wait_us"], 0)
        self.assertEqual(detail["worker_overlap_us"], 80000)
        self.assertEqual(detail["holder_overlaps"], [])
        self.assertEqual(detail["main_observed_us"], 0)

    def test_missing_update_or_pause_cannot_create_fake_stalls(self):
        events = [marker(1, 100), marker(3, 68000), row("unity_pause", 70000),
                  row("unity_resume", 154000), marker(4, 155000), marker(5, 166000)]
        p = profile(events)
        self.assertEqual(p["details"], [])
        self.assertEqual(p["skipped_pairs"], 2)
        self.assertEqual(p["valid_pairs"], 1)
        f = [frame(2, 100, 200),frame(4, 70000, 72000)]
        s = tl.summarize([],0,200000,f)
        self.assertIsNone(s["present_interval_us"]["p99"])
        self.assertEqual(s["whole_frame"]["skipped_pairs"], 1)

    def test_do_not_join_different_sessions_or_two_main_threads(self):
        marks = [marker(5, 100), marker(6, 70100)]
        for extra in (row("lock.session_stats", 40000, begin_us=500, value=35000, session=99),
                      row("unity_update", 60000, tid=12, unity_frame=1)):
            p = profile(marks+[extra])
            self.assertIsNone(p["clock"])
            self.assertEqual(p["details"], [])

    def test_broken_trace_preserves_independent_timing_without_attribution(self):
        data = [frame(1, 1000, 12000),frame(2, 80000, 99000)]
        with tempfile.TemporaryDirectory() as tmp:
            run = Path(tmp)
            (run/"raw").mkdir()
            (run/"manifest.json").write_text(json.dumps(dict(variant="A0d")))
            with (run/"frames.csv").open("w") as f:
                writer = csv.DictWriter(f, fieldnames=HEADERS["frames"].split(","))
                writer.writeheader()
                writer.writerows(data)
            events = [marker(1, 1200),marker(2, 82000),row("boot_sync", 30),
                      row("lock.session_stats", 50000, begin_us=6000, value=39000, aux=5000),
                      row("trace_lost", 85000, value=1),row("trace_end", 300000, value=3)]
            tl.export(run/"raw/hv0-runtime-1.csv",events)
            tl.export(run/"raw/hv0-input-1.csv",[row("trace_end",300000,module="input")])
            result = tl.analyse(run, 0, 200000)
            self.assertIn("trace_lost",result["faults"])
            detail, = result["whole_frame"]["details"]
            self.assertEqual(detail["present_delta_us"], 87000)
            self.assertIsNone(detail["main_wait_us"])
            self.assertIsNone(result["main_wait_us"]["p99"])
            self.assertFalse(result["baseline_frozen"])

    def test_invalid_lock_splits_are_not_valid_evidence(self):
        events = [row("lock.session_stats", 10, begin_us=1, value=12, aux=4)]
        self.assertIn("invalid_lock",tl.integrity(events))

    def test_wait_is_clipped_at_frame_boundaries_even_with_late_label(self):
        events = [marker(2, 15000),marker(3, 85000),marker(4,150000),
                  row("lock.session_copy", 170000, begin_us=78000, value=80000, aux=12000,
                      unity_frame=4, version=10)]
        details = profile(events)["details"]
        self.assertEqual([d["main_wait_us"] for d in details],[7000,65000])
