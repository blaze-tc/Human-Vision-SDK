#if UNITY_EDITOR_WIN
using HumanVision.Demo;
using NUnit.Framework;
using UnityEngine;

namespace HumanVision.Tests
{
    public sealed class WindowsVideoTests
    {
        [TestCase(1920, 1080, 3840, 2160, false)]
        [TestCase(1280, 720, 3840, 2160, false)]
        [TestCase(3840, 2160, 3840, 2160, true)]
        [TestCase(640, 480, 640, 480, true)]
        [TestCase(1920, 1080, 0, 0, false)]
        public void MatchedPhotoRequiresDecodedExtent(int w, int h, int sourceWidth, int sourceHeight, bool allowed)
        {
            Assert.AreEqual(allowed, HumanVisionNativeFrameSource.IsOriginalWindowsFrame(w, h, new Vector2Int(sourceWidth, sourceHeight)));
        }

        [Test]
        public void OldSettingsDoNotEnableHardware()
        {
            var settings = new HumanVisionSettingsData();
            JsonUtility.FromJsonOverwrite("{\"Version\":1,\"UseWindowsCpu\":false}", settings);
            Assert.AreEqual(WindowsVideoAccelerationMode.LegacyCpu, settings.ToOptions().WindowsVideo.Mode);
            Assert.IsFalse(settings.ToOptions().UseWindowsCpu);
            Assert.AreEqual(WindowsVideoAccelerationMode.LegacyCpu, JsonUtility.FromJson<WindowsVideoSettings>("{}").Mode);
        }

        [Test]
        public void EachModePersistsWithoutChangingAnalysis()
        {
            var preset = ScriptableObject.CreateInstance<HumanVisionSdkPreset>();
            try
            {
                foreach (WindowsVideoAccelerationMode mode in System.Enum.GetValues(typeof(WindowsVideoAccelerationMode)))
                {
                    var options = new HumanVisionSdkOptions { UseWindowsCpu = false, AccelerationMode = HumanVisionAccelerationMode.Graphics };
                    options.WindowsVideo.Mode = mode;
                    options.WindowsVideo.PreferredAdapterId = "pnp1-xyz";
                    options.WindowsVideo.AllowHardwareFallback = false;
                    options.WindowsVideo.PreviewSize = HumanVisionRtspPreviewSize.Fit720p;
                    preset.SetOptions(options);
                    options.WindowsVideo.Mode = WindowsVideoAccelerationMode.LegacyCpu;
                    var saved = HumanVisionSettingsData.FromOptions(preset.CreateOptions()).Clone().ToOptions();
                    Assert.AreEqual(mode, saved.WindowsVideo.Mode);
                    Assert.AreEqual("pnp1-xyz", saved.WindowsVideo.PreferredAdapterId);
                    Assert.IsFalse(saved.WindowsVideo.AllowHardwareFallback);
                    Assert.AreEqual(HumanVisionRtspPreviewSize.Fit720p, saved.WindowsVideo.PreviewSize);
                    Assert.IsFalse(saved.UseWindowsCpu);
                    Assert.AreEqual(HumanVisionRtspPreviewSize.Original, saved.RtspPreviewSize);
                }
            }
            finally { Object.DestroyImmediate(preset); }
        }
    }
}
#endif
