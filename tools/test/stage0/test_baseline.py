import hashlib
import json
import tempfile
import unittest
import zipfile
from pathlib import Path

import baseline as b


class BaselineTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.dir = Path(tmp.name)

    def package(self, name, files):
        path = self.dir / name
        with zipfile.ZipFile(path, "w") as z:
            for entry, data in files.items():
                z.writestr(entry, data)
        return path

    def test_split_apk_selects_exact_model_and_arm64(self):
        apk = self.package("base.apk", {b.MODEL: b"right", "assets/other/body.rknn": b"wrong"})
        split = self.package("config.arm64_v8a.apk", {"lib/arm64-v8a/libhumanvision.so": b"arm",
                                                     "lib/x86_64/libhumanvision.so": b"other"})
        report = b.inspect_packages([apk, split])
        self.assertEqual(hashlib.sha256(b"right").hexdigest(), report["entries"][b.MODEL])
        self.assertEqual(hashlib.sha256(b"arm").hexdigest(), report["entries"]["libhumanvision.so"])
        self.assertIn("librknnrt.so", report["missing"])
        self.assertFalse(report["matches_reference"])

    def test_conflicting_duplicate_is_never_silently_accepted(self):
        files = {"lib/arm64-v8a/libhumanvision_input.so": b"a"}
        one = self.package("a.apk", files)
        two = self.package("b.apk", {next(iter(files)): b"b"})
        with self.assertRaises(ValueError):
            b.inspect_packages([one, two])

    def test_changed_aar_is_visible_and_never_proves_installation(self):
        files = {("jni/arm64-v8a/" + k if k.endswith(".so") else k): k.encode() for k in b.REFERENCE}
        path = self.package("local.aar", files)
        run = self.dir / "runs" / "first"
        b.create_run(run, path)
        info = json.loads((run / "manifest.json").read_text("utf-8"))
        self.assertFalse(info["candidate"]["matches_reference"])
        self.assertEqual(5, len(info["candidate"]["changed"]))
        self.assertIsNone(info["installed"])
        self.assertIsNone(info["device"]["actual_backend"])
        self.assertFalse(info["baseline_frozen"])
        for name in ["frames.csv", "events.csv", "photos.csv", "summary.md"]:
            self.assertTrue((run / name).is_file())
        with self.assertRaises(FileExistsError):
            b.create_run(run, path)

    def test_diagnostic_install_must_match_its_own_aar(self):
        aar = self.package("diag.aar", {("jni/arm64-v8a/"+k if k.endswith(".so") else k): k.encode()
                                         for k in b.REFERENCE})
        same = {("lib/arm64-v8a/"+k if k.endswith(".so") else k): k.encode() for k in b.REFERENCE}
        apk = self.package("base.apk", same)
        ok = b.create_run(self.dir/"paired", aar, installed=[apk], variant="A0d")
        self.assertEqual(ok["installed_differences"], [])
        del same[b.MODEL]
        same["lib/arm64-v8a/libhumanvision_input.so"] = b"older"
        apk = self.package("another.apk", same)
        diff = b.create_run(self.dir/"different", aar, installed=[apk], variant="A0d")
        self.assertCountEqual(diff["installed_differences"], [b.MODEL, "libhumanvision_input.so"])
        self.assertFalse(diff["baseline_frozen"])

    def test_packaged_index_may_be_a_subset_but_changed_rows_are_not_equal(self):
        rows = [{"path": "1", "sha256": "a"}, {"path": "2", "sha256": "b"}]
        self.assertEqual(b.index_diff(rows, rows[:1]), {"source": 2, "packaged": 1, "unmatched": 0})
        self.assertEqual(b.index_diff(rows, [{"path": "1", "sha256": "x"}])["unmatched"], 1)

    def test_compare_sources_checks_extra_and_missing_files(self):
        for root in ("src", "cache"):
            (self.dir/root).mkdir()
        (self.dir/"src/A.cs").write_bytes(b"\xef\xbb\xbfabc\r\n")
        (self.dir/"cache/A.cs").write_bytes(b"abc\n")
        (self.dir/"src/B.cs").write_bytes(b"x")
        (self.dir/"cache/C.cs").write_bytes(b"x")
        self.assertEqual(b.compare_cs(self.dir/"src", self.dir/"cache")["differences"], ["B.cs", "C.cs"])
