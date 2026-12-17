"""Exercise the Unity compatible-input pacing code without a GPU or synthetic pose data."""
import pathlib
import subprocess
import tempfile
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[2]
PACKAGE = ROOT / "upm/com.blazetc.humanvision"
RUNTIME = PACKAGE / "Runtime"
DEMO = RUNTIME / "Demo"
ADAPTER = DEMO / "Input/HumanVisionInputAdapter.cs"


def read(path):
    return path.read_text(encoding="utf-8-sig")


class UnityGpuSchedulingTests(unittest.TestCase):
    def test_production_pacing(self):
        source = read(ADAPTER)
        self.assertIn("internal struct GpuRenderPacing", source)
        policy = source[source.index("internal struct GpuRenderPacing"):source.index("// Optional SDK consumer")]
        with tempfile.TemporaryDirectory() as folder:
            project = pathlib.Path(folder)
            (project / "Probe.csproj").write_text(
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
                '<TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>')
            (project / "Program.cs").write_text("using System;\n" + policy + HARNESS, encoding="utf-8")
            proc = subprocess.run(["dotnet", "run", "--project", str(project), "-c", "Release"],
                                  capture_output=True, text=True, timeout=90)
            self.assertEqual(proc.returncode, 0, proc.stdout + proc.stderr)

    def test_no_render_sync_on_every_copy(self):
        bridge = read(RUNTIME / "Android/HumanVisionAndroidGpuFrameBridge.cs")
        submit = bridge.split("internal bool SubmitCopy(")[1].split("internal string Diagnostics")[0]
        self.assertNotIn("GetNativeTexturePtr()", submit)
        adapter = read(ADAPTER)
        self.assertIn("TargetPointer", adapter)
        self.assertIn("TargetPointer=IntPtr.Zero", adapter)
        self.assertLess(adapter.index("pacing.CanSubmit("), adapter.index("source.TryAcquireSourceCopyLease("))
        self.assertGreater(adapter.index("pacing.Accept("), adapter.index("if(accepted){"))
        self.assertIn("!free.Target.IsCreated()", adapter)

    def test_gpu_ownership(self):
        lifetime = read(DEMO / "Sdk/HumanVisionSdkLifetime.cs")
        self.assertLess(lifetime.index("UnifiedRetirementPending"), lifetime.index("DetachRetiredGpuSession"))
        self.assertLess(lifetime.index("DetachRetiredGpuSession"), lifetime.index("Task.Run("))
        session = read(RUNTIME / "HumanVisionRuntimeSession.cs")
        self.assertIn("ReleaseRetiredGpuBridge", session)
        self.assertIn("AttachGpuBridge", session)
        sdk = read(DEMO / "Sdk/HumanVisionSdk.cs")
        self.assertLess(sdk.index("while (retirement != null"), sdk.index("deferGpuBridge: true"))
        self.assertIn("Task.Run(() => HumanVisionModelInputQualities.Load(root))", sdk)

    def test_runtime_mirrors(self):
        demo = ROOT / "unity/HumanVisionDemo/Assets/HumanVision"
        for path in (ADAPTER, DEMO / "VideoPlayerFrameSource.cs", DEMO / "Input/SharedRecognitionSettings.cs",
                     DEMO / "Settings/HumanVisionSettingsData.cs", PACKAGE / "Editor/HumanVisionSdkPresetEditor.cs",
                     DEMO / "Input/HumanVisionNativeFrameSource.cs",
                     DEMO / "Sdk/HumanVisionSdk.cs", DEMO / "Sdk/HumanVisionSdkOptions.cs",
                     DEMO / "Sdk/HumanVisionSdkLifetime.cs", RUNTIME / "HumanVisionRuntimeSession.cs",
                     RUNTIME / "HumanVisionManager.cs", RUNTIME / "Android/HumanVisionAndroidGpuFrameBridge.cs"):
            mirror = demo / path.relative_to(RUNTIME if DEMO in path.parents else PACKAGE)
            self.assertEqual(read(mirror), read(path), path.name)

    def test_windows_video_runtime_mirrors(self):
        demo = ROOT / "unity/HumanVisionDemo/Assets/HumanVision"
        for path in (DEMO / "Sdk/HumanVisionSdkPreset.cs", PACKAGE / "Editor/HumanVisionSdkEditor.cs",
                     DEMO / "Sdk/WindowsVideoSettings.cs", DEMO / "Input/HumanVisionNativeFrameSource.Windows.cs",
                     PACKAGE / "Editor/WindowsVideoSettingsDrawer.cs", PACKAGE / "Tests/EditMode/WindowsVideoTests.cs"):
            with self.subTest(path=path.name):
                mirror = demo / path.relative_to(RUNTIME if DEMO in path.parents else PACKAGE)
                self.assertEqual(read(mirror), read(path), path.name)
                if path.name.startswith("WindowsVideo") or path.name.endswith(".Windows.cs"):
                    self.assertEqual(read(mirror.with_suffix(".cs.meta")), read(path.with_suffix(".cs.meta")))


HARNESS = r"""
class Probe {
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    static int Count(double ms, int fps, int target, bool priority) {
        var gate = new GpuRenderPacing();
        int accepted = 0;
        for (int i=0; i<fps*10; ++i) {
            double now = (double)i/fps;
            gate.Observe(now, target, i/6+1, ms);
            if (!gate.CanSubmit(now)) continue;
            Check(gate.CanSubmit(now), "a rejected reservation spent credit");
            gate.Accept(now, priority);
            ++accepted;
            Check(!gate.CanSubmit(now), "burst on same tick");
        }
        return accepted;
    }
    public static void Main() {
        Check(GpuRenderPacing.CopyWidth(640,384)==640 && GpuRenderPacing.CopyWidth(960,576)==960, "model geometry");
        Check(GpuRenderPacing.CopyWidth(512,288)==0 && GpuRenderPacing.CopyWidth(384,224)==0 &&
              GpuRenderPacing.CopyWidth(640,640)==0, "unrelated routes");
        foreach (var ms in new double[]{72,128}) {
            var smooth = Count(ms,60,60,false);
            var busy = Count(ms,30,60,false);
            var priority = Count(ms,30,60,true);
            Check(smooth > busy && busy >= priority && priority > 0, "pressure response");
            Check(Count(ms,30,30,false)>busy, "a deliberate 30 Hz target is not pressure");
            Check(smooth >= 10000/ms, "smooth render should retain inference throughput");
        }
        var p = new GpuRenderPacing();
        p.Observe(10,60,1,150); p.Accept(10);
        p.Observe(10.01,60,1,1);
        Check(!p.CanSubmit(10.01), "repeated sequence updated estimate");
        p.Observe(0,60,1,0);
        Check(p.CanSubmit(0), "clock rollback");
        p.Observe(1,60,2,double.NaN);
        Check(p.CanSubmit(1), "resume starvation");
        p.Observe(2,60,3,999999); p.Accept(2,true);
        Check(p.CanSubmit(2.5), "long spike permanently stalled admission");
        p = default;
        Check(p.CanSubmit(0), "first frame");
    }
}
"""

if __name__ == "__main__":
    unittest.main()
