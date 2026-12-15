import json
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "tools/test"))
from analyze_rtsp_preview_log import analyze


def sample(t, generation=1, enabled=True, error=True, live=None, epoch=1):
    stale = 'Live preview stopped advancing.' if error else ''
    return (f'+{t}.00s [statistics] previewEnabled={enabled} previewError={stale} '
            f'source=1/{generation} sourceEpoch={epoch} sourceDecoded={25*t} '
            f'sourceLivePublished={25*t if live is None else live} sourceAnalysisPublished={25*t} '
            f'runtimeSource=1/{generation} runtimeEpoch={epoch} nativeFresh={17*t} '
            'url=rtsp://sensitive.invalid/path')


class PreviewLogTests(unittest.TestCase):
    def test_stalled_consumer_and_older_logs(self):
        result = analyze([sample(1), sample(3)])
        self.assertEqual(1, result['consumer_stall_intervals'])
        self.assertEqual(50, result['decoded'])
        self.assertEqual(50, result['live_published'])
        self.assertEqual(34, result['fresh'])
        self.assertEqual({}, result['wait_samples'])
        self.assertNotIn('sensitive', json.dumps(result))

    def test_do_not_bridge_missing_counters_resets_or_disabled_preview(self):
        for middle in (sample(3, 2), sample(3, epoch=2), sample(3, enabled=False),
                       '+3.0s [statistics] sourceProgress=unknown'):
            self.assertEqual(0, analyze([sample(1), middle, sample(5)])['intervals'])
        self.assertEqual(0, analyze([sample(3), sample(1)])['intervals'])
        self.assertEqual(0, analyze([sample(1), sample(3, live=10)])['intervals'])

    def test_static_producer_is_separate_and_empty_is_not_a_stall(self):
        rows = [sample(1, error=False), sample(3, error=False),
                '+3.1s [presented.frame] display=empty', sample(5, live=75)]
        result = analyze(rows)
        self.assertEqual(1, result['empty'])
        self.assertEqual(0, result['consumer_stall_intervals'])
        self.assertEqual(1, result['decode_without_live_intervals'])

    def test_detect_repeated_image_before_timeout_without_crossing_generations(self):
        def frame(s, generation=1, stamp=6):
            return (f'+{s}.0s [presented.frame] display=live_skeleton toggle=True source=3 generation={generation} '
                    f'imageInputFrame=44 skeletonSourceFrame={s * 12} sourceTimeUs={stamp}')
        rows = [frame(3), frame(5), frame(7, 2), frame(9, 2, 12),
                '+9.2s [presented.frame] display=empty', frame(11, 2, 12)]
        self.assertEqual(1, analyze(rows)['image_held_while_pose_advanced'])

    def test_wait_samples_whitelisted_for_inline_and_split_logs(self):
        lines = [sample(1) + ' [HVLive] wait=retry', sample(3),
                 '[HVLive] source=1 generation=1 wait=completion',
                 '[HVLive] wait=rtsp://sensitive.invalid', '[HVLive] wait=none']
        self.assertEqual({'completion': 1, 'retry': 1}, analyze(lines)['wait_samples'])

    def test_compare_previous_live_only_and_live_skeleton_logs_by_display_size(self):
        def frame(fid, gen=1, size='3840x2160', mode='live'):
            return (f'[app] [presented.frame] display={mode} toggle=True source=1 generation={gen} '
                    f'imageInputFrame={fid} sourceTimeUs={fid*500} displaySize={size} skeletonSourceFrame=-1')
        result = analyze([frame(4), frame(20, mode='live_skeleton'), frame(20), frame(3, gen=2),
                          frame(30, size='1920x1080'), frame(31, size='1920x1080'),
                          '[app] [presented.frame] display=empty', frame(32, size='1920x1080'),
                          frame(33, size='secret.invalid'), frame(34, mode='matched')])
        self.assertEqual({'3840x2160': {'samples': 4, 'advanced': 1, 'repeated': 1, 'regressed': 0},
                          '1920x1080': {'samples': 3, 'advanced': 1, 'repeated': 0, 'regressed': 0}},
                         result['visible_by_size'])
        self.assertNotIn('secret.invalid', json.dumps(result))

    def test_visible_regression_is_not_a_stalled_producer(self):
        line = ('[app] [presented.frame] display=live toggle=True source=1 generation=3 '
                'displaySize=1920x1080 imageInputFrame=')
        result = analyze([line + '100', line + '99'])
        self.assertEqual(1, result['visible_by_size']['1920x1080']['regressed'])
        self.assertEqual(0, result['consumer_stall_intervals'])


if __name__ == '__main__':
    unittest.main()
