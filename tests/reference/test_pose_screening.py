"""Guard static pose contracts and calibration partitions using public tools."""
from pathlib import Path
import sys
import tempfile
import unittest

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT/"tools/benchmark"), str(ROOT/"tools/models/rknn")]


class PoseScreeningTests(unittest.TestCase):
    def test_shapes_fail_closed(self):
        from pose_graph_matrix import unmap
        for bad in [[np.zeros((1, 56, 50))], [np.zeros((1, 2, 57))],
                    [np.zeros((1, 65, 5040)), np.zeros((1, 5040, 51))],
                    [np.full((1, 56, 5040), np.nan)]]:
            with self.assertRaises(ValueError):
                unmap(bad, 640, 384)

    def test_single_empty_scene(self):
        from pose_graph_matrix import unmap
        self.assertEqual(unmap([np.zeros((1, 300, 57))], 640, 384), [])
        self.assertEqual(unmap([np.zeros((1, 56, 5040))], 640, 384), [])
        self.assertEqual(unmap([np.full((1, 5040, 65), -10.), np.zeros((1, 5040, 51))], 640, 384), [])

    def test_letterbox(self):
        from prepare_pose_calibration import fit
        rgb = np.full((54, 96, 3), [151, 41, 22], dtype=np.uint8)
        out = fit(rgb, 640, 384)
        self.assertEqual(out.shape, (384, 640, 3))
        self.assertTrue(np.all(out[:12] == 114))
        self.assertTrue(np.all(out[12:-12] == rgb[0, 0]))
        self.assertTrue(np.all(out[-12:] == 114))
        uneven = fit(np.zeros((55, 96, 3), dtype=np.uint8), 640, 384)
        self.assertEqual(np.count_nonzero(uneven[:, 0, 0] == 0), 366)
        with self.assertRaises(ValueError):
            fit(rgb, 641, 384)

    def test_duplicate_and_holdout(self):
        import cv2
        from prepare_pose_calibration import prepare
        with tempfile.TemporaryDirectory() as name:
            tmp = Path(name)
            src = tmp/"source.png"
            im = np.full((48, 20, 3), [0, 42, 128], dtype=np.uint8)
            self.assertTrue(cv2.imwrite(str(src), im))
            out = tmp/"calibration"
            records = prepare([src, src], out, 640, 384, 1, 2, [])
            self.assertEqual(len(records), 1)
            self.assertEqual((out/"dataset.txt").read_text().strip(), records[0]["file"])
            np.testing.assert_array_equal(cv2.imread(str(out/records[0]["file"]))[191, 318], im[0, 0])
            with self.assertRaises(FileExistsError):
                prepare([src], out, 640, 384, 1, 2, [])
            with self.assertRaises(ValueError):
                prepare([src], tmp/"overlap", 640, 384, 1, 2, [out/"manifest.json"])
            self.assertFalse((tmp/"overlap"/"dataset.txt").exists())


if __name__ == "__main__":
    unittest.main()
