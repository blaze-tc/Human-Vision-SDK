"""Arithmetic and group-isolation checks, no hardware claims."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]/'tools/benchmark'))
from summarize_pose_reports import compare, validate


class ReportTests(unittest.TestCase):
    def report(self, run, flags, calls, age):
        result = dict(sdk='test', unity='test', platform='test', operatingSystem='test',
                      device='test', profile='test', backend='test', source='test', inputPolicy='test',
                      group='unit', run=run, flags=flags, width=640, height=384, capacity=4, targetFps=60,
                      warmupSeconds=5, seconds=10., preview=True, skeleton=True,
                      frames=600, delivered=calls, validSkeletons=calls, publications=calls, calls=calls,
                      framesOver50Ms=0, framesOver100Ms=0, dropped=0, firstFrameId=1, lastFrameId=400,
                      metrics=[dict(name='resultAgeMs', count=calls, p95=age, mean=age)])
        for name in ('inferenceFps','validFps','outputFps','publishedFps'):
            result[name] = calls/10.
        result['gameFps'] = 60.
        return result

    def test_pair_rates_and_missing(self):
        rows = [self.report(1,1,100,100),self.report(2,3,150,90)]
        item, = compare(rows)
        self.assertAlmostEqual(item['inferenceFps_change_pct'], 50.)
        self.assertAlmostEqual(item['resultAgeMs_mean_saving_pct'], 10.)
        self.assertIsNone(item['nativeExecuteMs_mean_saving_pct'])
        self.assertEqual(item['trials_B'], 1)

    def test_no_cross_configuration_merging(self):
        for key,changed in [('group','other'),('preview',False),('profile','other'),('capacity',2),('height',448),
                            ('gpuScheduling','Adaptive'),('copyWidth',640),('copyHeight',360)]:
            rows = [self.report(1,1,100,100),self.report(2,3,150,90)]
            rows[1][key] = changed
            self.assertEqual(compare(rows), [])

    def test_invalid_or_duplicate(self):
        one = self.report(1,1,100,100)
        for key,bad in [('seconds',0.),('inferenceFps',120.),('flags',0),('calls',0),('gameFps',float('nan'))]:
            with self.assertRaises(ValueError):
                validate(dict(one,**{key:bad}))
        with self.assertRaises(ValueError):
            compare([one,one])


if __name__ == '__main__':
    unittest.main()
