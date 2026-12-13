using System.Collections;
using System.Threading.Tasks;
using HumanVision.Demo;
using HumanVision.Input;
using UnityEngine;

namespace HumanVision
{
    // Runtime host 独立于用户场景对象。退役时即使场景卸载/总控禁用，也会继续等待复制完成。
    internal sealed class HumanVisionSdkLifetime : MonoBehaviour
    {
        internal bool Complete { get; private set; }
        internal string RetirementDiagnostics { get; private set; } = "";
        private bool retiring;
        private double retirementStart;
        internal static bool WaitExpired(bool retiring, bool complete, double elapsed) =>
            retiring && !complete && elapsed >= 5;
        internal bool TimedOut => WaitExpired(retiring, Complete, Time.realtimeSinceStartupAsDouble - retirementStart);
        internal void Retire(HumanVisionManager manager, VideoPlayerFrameSource bridge,
            IHumanVisionFrameSource source, System.Action complete)
        {
            if (retiring) return;
            retirementStart = Time.realtimeSinceStartupAsDouble;
            retiring = true; bridge?.DetachUnifiedSource();
            StartCoroutine(WaitAndRelease(manager, bridge, source, complete));
        }
        private IEnumerator WaitAndRelease(HumanVisionManager manager, VideoPlayerFrameSource bridge,
            IHumanVisionFrameSource source, System.Action complete)
        {
            // 等待的是帧复制/读回退役，不是在主线程等待推理。
            while (bridge != null && bridge.UnifiedRetirementPending) yield return null;
            source?.Close();
            var deferred = manager != null ? manager.DetachDeferredRuntimeSession() : null;
            if (deferred != null) {
                deferred.RequestClose();
                double nextDiagnosticAt = 0;
                while (!deferred.TryCompleteClose()) {
                    if (Time.realtimeSinceStartupAsDouble >= nextDiagnosticAt) {
                        RetirementDiagnostics = deferred.Diagnostics; nextDiagnosticAt = Time.realtimeSinceStartupAsDouble + .25;
                    }
                    yield return null;
                }
            }
            // 兼容 GPU 路径必须先等输入复制、源纹理和事件退役。一般由 adapter 完成；
            // 无 adapter 的直接租约也必须拿到退役凭据，不能在渲染线程等待原生 worker。
            if (manager != null && manager.UsesAndroidGpuFrames) {
                HumanVisionAndroidSourceRetirement token;
                while (!manager.TryRetireAndroidGpuSourceCopies(out token)) yield return null;
                while (token != null && !token.IsComplete) yield return null;
            }
            var native = manager != null ? manager.DetachRetiredGpuSession() ?? manager.DetachNeuralRuntimeSession() : null;
            if (native != null) {
                // 此时会话已与 Unity 对象脱离。join、驱动资源和模型销毁在工作线程完成。
                var release = Task.Run(() => native.Dispose());
                while (!release.IsCompleted) yield return null;
                if (release.IsFaulted) Debug.LogException(release.Exception.GetBaseException());
            }
            manager?.Shutdown();
            // Android RTSP retains the process-wide native input owner until
            // its decoder and GPU resources have retired. Keep the host alive
            // and delay Stopped so immediate reinitialization can acquire it.
            while (source != null && source.State == InputSourceState.Closing) yield return null;
            Complete = true;
            complete?.Invoke();
            Destroy(gameObject);
        }
    }
}
