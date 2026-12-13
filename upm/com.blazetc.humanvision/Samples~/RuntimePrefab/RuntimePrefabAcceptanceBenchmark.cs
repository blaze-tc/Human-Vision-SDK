using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using HumanVision;
using HumanVision.Demo;
using HumanVision.Input;
using UnityEngine;
using UnityEngine.UI;
using Mode = HumanVision.HumanVisionEvaluationMode;
using Kind = HumanVision.HumanVisionAccelerationMode;

namespace HumanVisionAcceptance
{
    public sealed partial class RuntimePrefabAcceptance
    {
        [Header("性能对照")]
        [SerializeField] private Button labOpen, labSchedule;
        private Text scheduleLabel;
        private int scheduleIndex;
        private static readonly string[] ScheduleNames = { "自适应", "仅缩图", "渲染优先", "原尺寸不限速" };
        private bool SupportsPacing => MobileGpu && interactive != null &&
            (startup.InputQuality == ModelInputQuality.Medium || startup.InputQuality == ModelInputQuality.High) &&
            (startup.SourceKind != InputKind.Rtsp || interactive.Execution == HumanVisionExecutionPolicy.CompatibleUnityInput);

        private void ConfigureGpuSchedule(HumanVisionSdkOptions options)
        {
            if (!IsAndroid || options.AccelerationMode != Kind.Graphics ||
                options.ExecutionPolicy != HumanVisionExecutionPolicy.CompatibleUnityInput ||
                (options.InputQuality != ModelInputQuality.Medium && options.InputQuality != ModelInputQuality.High)) return;
            options.UseModelSizedAnalysisInput = scheduleIndex != 3;
            options.GpuScheduling = scheduleIndex == 0 ? HumanVisionGpuScheduling.Adaptive :
                scheduleIndex == 2 ? HumanVisionGpuScheduling.RenderPriority : HumanVisionGpuScheduling.Unrestricted;
        }
        [SerializeField] private GameObject labDialog;
        [SerializeField] private Text labTitle, labSummary;
        [SerializeField] private Button[] labButtons;
        private Text[] labLabels;
        private Text labEntry;
        private readonly int[] labWarm = { 24, 5, 10, 30, 60 };
        private readonly int[] labDuration = { 20, 30, 60, 180, 600, 10 };
        private readonly string[] labGroups = { "当前配置", "本档 A/B", "三档 A/B", "本档全模式", "三档全模式" };
        private readonly string[] labOrders = { "顺序 A → B", "反向 B → A", "往返 ABBA" };
        private int labGpu, labCore, warmIndex, lengthIndex, groupIndex, orderIndex;
        private bool labDirect, labOrdered, labMonitor, labActive, labCancel, labRecording;
        private Mode? labOverride;
        private PoseBenchmark labWindow;
        private string labLast = "", labProgress = "";
        private double labRefresh;
        private bool MobileGpu => IsAndroid && startup.AccelerationMode == Kind.Graphics;

        private void BindBenchmark()
        {
            // 旧样例没有面板引用时仍可使用原有验收流程。
            if (!labOpen || !labDialog || labButtons == null || labButtons.Length != 12) return;
            labDialog.SetActive(false);
            labEntry = labOpen.GetComponentInChildren<Text>(true);
            labOpen.onClick.AddListener(() => {
                if (interactive == null || operating && !labActive) return;
                labDialog.SetActive(true);
                RefreshBenchmark();
            });
            if (labSchedule) {
                scheduleLabel = labSchedule.GetComponentInChildren<Text>(true);
                labSchedule.onClick.AddListener(() => {
                    if (operating || labActive || !SupportsPacing) return;
                    scheduleIndex = (scheduleIndex + 1) % ScheduleNames.Length;
                    RefreshBenchmark();
                });
            }
            labLabels = new Text[labButtons.Length];
            for (int i = 0; i < labButtons.Length; ++i) {
                int index = i;
                labLabels[i] = labButtons[i].GetComponentInChildren<Text>(true);
                labButtons[i].onClick.AddListener(() => OnBenchmarkButton(index));
            }
        }
        private void OnBenchmarkButton(int index)
        {
            if (index == 11) { labDialog.SetActive(false); return; }
            if (labActive) {
                if (index == 10) { labCancel = true; labDialog.SetActive(false); }
                return;
            }
            if (operating || interactive == null) return;
            switch (index) {
                case 0:
                    if (MobileGpu) labGpu = (labGpu + 1) % 3;
                    else if (startup.AccelerationMode == Kind.Neural) labCore = (labCore + 1) % 6;
                    else labDirect = !labDirect;
                    break;
                case 1: labOrdered = !labOrdered; break;
                case 2: labMonitor = !labMonitor; break;
                case 3:
                    interactive.Execution = interactive.Execution == HumanVisionExecutionPolicy.CompatibleUnityInput
                        ? HumanVisionExecutionPolicy.IndependentRequired : HumanVisionExecutionPolicy.CompatibleUnityInput;
                    break;
                case 4: interactive.Preview = !interactive.Preview; break;
                case 5: warmIndex = (warmIndex + 1) % labWarm.Length; break;
                case 6: lengthIndex = (lengthIndex + 1) % labDuration.Length; break;
                case 7: groupIndex = (groupIndex + 1) % labGroups.Length; break;
                case 8: orderIndex = (orderIndex + 1) % labOrders.Length; break;
                case 9:
                    labDialog.SetActive(false);
                    if (view != null && view.Sdk.IsRunning) Run(ConnectInteractive());
                    else status = "已选择对照模式，连接输入时生效";
                    return;
                case 10:
                    if (!view || !view.Sdk.IsRunning) { labSummary.text = "请先连接输入。"; return; }
                    labDialog.SetActive(false);
                    Run(CollectBenchmark()); return;
            }
            RefreshBenchmark();
        }
        private Mode SelectEvaluationMode(HumanVisionSdkOptions options)
        {
            if (labOverride.HasValue) return labOverride.Value;
            Mode value = labMonitor ? Mode.Measure : Mode.Off;
            if (labOrdered) value |= Mode.BoundedOrder;
            if (options.AccelerationMode == Kind.Neural) value |= (Mode)(labCore * 32);
            else if (IsAndroid && options.AccelerationMode == Kind.Graphics)
                value |= labGpu == 1 ? Mode.HalfStorage : labGpu == 2 ? Mode.HalfArithmetic : Mode.Off;
            else if (labDirect) value |= Mode.DirectPlanar;
            return value;
        }
        private void RefreshBenchmark()
        {
            labTitle.text = "骨骼识别  /  性能对照     " + startup.AccelerationMode + " · " + startup.InputQuality + " · " + maxBodies + " 人";
            labLabels[0].text = MobileGpu ? new[] { "GPU · 原始 FP32", "GPU · 半精度存储", "GPU · 半精度计算" }[labGpu] :
                startup.AccelerationMode == Kind.Neural ? new[] { "NPU · 默认", "NPU · 自动", "NPU · 核心 0", "NPU · 核心 1", "NPU · 核心 2", "NPU · 三核" }[labCore] :
                labDirect ? "输入 · 直接归一化" : "输入 · 原始预处理";
            labLabels[1].text = labOrdered ? "后处理 · 局部排序" : "后处理 · 原始排序";
            labLabels[2].text = labMonitor ? "分段监控 · 开" : "分段监控 · 关";
            labLabels[3].text = startup.SourceKind != InputKind.Rtsp ? startup.SourceKind.ToString() :
                interactive.Execution == HumanVisionExecutionPolicy.CompatibleUnityInput ? "RTSP · 兼容" : "RTSP · 独立";
            labLabels[4].text = interactive.Preview ? "预览 · 开" : "预览 · 关";
            labLabels[5].text = "预热 · " + labWarm[warmIndex] + " 秒";
            labLabels[6].text = "采集 · " + labDuration[lengthIndex] + " 秒";
            labLabels[7].text = labGroups[groupIndex];
            labLabels[8].text = labOrders[orderIndex];
            if (labSchedule && scheduleLabel) {
                labSchedule.interactable = SupportsPacing && !labActive;
                scheduleLabel.text = SupportsPacing ? "调度 · " + ScheduleNames[scheduleIndex] : "调度 · 兼容 GPU 中高档";
            }
            labLabels[10].text = labActive ? "停止采集" : "开始采集";
            for (int i = 0; i < 10; i++) labButtons[i].interactable =
                !labActive && (i != 3 || startup.SourceKind == InputKind.Rtsp) && (i != 8 || groupIndex != 0);
            labSummary.text = labActive ? labProgress + "\n" + labLast :
                "A 为原始配置，B 为所选优化。采集自动开启分段监控并保存 JSON。\n" +
                (labLast.Length == 0 ? "全模式逐个测试当前后端，三档仅测试已安装的档位。" : labLast);
        }
        private void ObserveBenchmark(HumanVisionSdk sdk)
        {
            if (!labEntry) return;
            if (labRecording && sdk != null && sdk.IsRunning)
                labWindow.Frame(sdk, Time.realtimeSinceStartupAsDouble, Time.unscaledDeltaTime * 1000d);
            if (Time.unscaledTimeAsDouble < labRefresh) return;
            labRefresh = Time.unscaledTimeAsDouble + .5;
            labEntry.text = labActive ? labProgress : labLast.Length > 0 ? "性能对照 · 查看结果" : "性能对照";
            if (labDialog.activeSelf && labActive) RefreshBenchmark();
        }
        private List<Mode> BenchmarkModes(HumanVisionSdkOptions options)
        {
            var selected = SelectEvaluationMode(options) | Mode.Measure;
            var modes = new List<Mode>();
            if (groupIndex == 0) { modes.Add(selected); return modes; }
            modes.Add(Mode.Measure);
            if (groupIndex < 3) {
                if (selected != Mode.Measure) modes.Add(selected);
            } else {
                if (MobileGpu) {
                    modes.Add(Mode.Measure | Mode.HalfStorage);
                    modes.Add(Mode.Measure | Mode.HalfArithmetic);
                } else if (options.AccelerationMode == Kind.Neural) {
                    // 默认合同已固定为三核，避免把同一设置作为独立收益。
                    foreach (var mode in new[] { Mode.AutoCore, Mode.Core0, Mode.Core1, Mode.Core2 })
                        modes.Add(Mode.Measure | mode);
                } else modes.Add(Mode.Measure | Mode.DirectPlanar);
                modes.Add(Mode.Measure | Mode.BoundedOrder);
                if (!modes.Contains(selected)) modes.Add(selected);
            }
            if (orderIndex == 1) modes.Reverse();
            if (orderIndex == 2 && modes.Count > 1)
                for (int i = modes.Count - 1; i >= 0; --i) modes.Add(modes[i]);
            return modes;
        }

        private IEnumerator CollectBenchmark()
        {
            var requested = view.Sdk.Configuration;
            var modes = BenchmarkModes(requested);
            if (groupIndex > 0 && modes.Count < 2) {
                labLast = "请先选择一项优化，或选「全模式」。";
                labDialog.SetActive(true); RefreshBenchmark(); yield break;
            }
            var levels = new List<ModelInputQuality>();
            if (groupIndex == 2 || groupIndex == 4) {
                foreach (var q in new[] { ModelInputQuality.Low, ModelInputQuality.Medium, ModelInputQuality.High })
                    if (HasManualQuality(requested.AccelerationMode, q)) levels.Add(q);
            } else levels.Add(requested.InputQuality);
            if (levels.Count == 0) { labLast = "没有可用的模型档位"; yield break; }
            string id = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            string directory = Path.Combine(Application.persistentDataPath, "PoseBenchmark");
#if UNITY_EDITOR
            directory = UnityEditor.SessionState.GetString("HumanVision.BenchmarkOutput", directory);
#endif
            labActive = true; labCancel = false; labLast = "";
            if (labWindow == null) labWindow = new PoseBenchmark();
            int run = 0, total = modes.Count * levels.Count;
            try {
                foreach (var level in levels) foreach (var mode in modes) {
                    if (labCancel) yield break;
                    string step = (++run) + "/" + total;
                    labProgress = step + " · 正在连接";
                    labOverride = mode;
                    var opt = requested.Clone(); opt.InputQuality = level;
                    opt.UseModelSizedAnalysisInput = true;
                    yield return Initialize(opt);
                    var sdk = view.Sdk;
                    if (labCancel) yield break;
                    if (!sdk.IsRunning || !string.IsNullOrEmpty(sdk.LastError) ||
                        sdk.Configuration.EvaluationMode != mode || sdk.Configuration.InputQuality != level) {
                        labLast = "启动失败，请检查日志和已安装的后端。"; yield break;
                    }
                    double begin = Time.realtimeSinceStartupAsDouble;
                    int warm = labWarm[warmIndex], length = labDuration[lengthIndex];
                    while (Time.realtimeSinceStartupAsDouble - begin < warm || !sdk.HasFreshResult) {
                        if (labCancel) yield break;
                        double elapsed = Time.realtimeSinceStartupAsDouble - begin;
                        if (elapsed > warm + 20 || !sdk.IsRunning) { labLast = "预热期间未收到新结果，已停止"; yield break; }
                        labProgress = step + " · 预热 " + Math.Max(0, warm - (int)elapsed) + "s";
                        yield return new WaitForSecondsRealtime(.25f);
                    }
                    UpdateActualBackend(sdk);
                    var size = sdk.AnalysisInputSize;
                    var copy = sdk.SubmittedAnalysisInputSize;
                    var r = new PoseBenchmark.Report {
                        gpuScheduling = MobileGpu && opt.ExecutionPolicy == HumanVisionExecutionPolicy.CompatibleUnityInput &&
                            (level == ModelInputQuality.Medium || level == ModelInputQuality.High) ? opt.GpuScheduling.ToString() : "N/A",
                        copyWidth = copy.x, copyHeight = copy.y,
                        utc = DateTime.UtcNow.ToString("o"), sdk = HumanVisionSdk.Version, unity = Application.unityVersion,
                        platform = Application.platform.ToString(), device = SystemInfo.deviceModel,
                        operatingSystem = SystemInfo.operatingSystem, profile = sdk.RuntimeProfile,
                        backend = actualBackend, source = opt.SourceKind.ToString(), inputPolicy = opt.ExecutionPolicy.ToString(),
                        flags = (int)mode, width = size.x, height = size.y, capacity = sdk.GetMaxBodies(),
                        preview = opt.PreviewEnabled, skeleton = showSkeleton, targetFps = Application.targetFrameRate,
                        group = id, run = run, warmupSeconds = warm
                    };
                    double start = Time.realtimeSinceStartupAsDouble;
                    if (!labWindow.Begin(r, sdk, start, diagnostics.AcceptedResults, diagnostics.ValidSkeletonResults)) {
                        labLast = "原生监控与所选配置不一致，本组不计入结果。"; yield break;
                    }
                    Debug.Log($"HV_POSE_BEGIN group={id} run={run} flags={r.flags} profile={r.profile} seconds={length}");
                    labRecording = true;
                    double sample = start;
                    labProgress = step + " · 采集中";
                    while (true) {
                        yield return null;
                        if (labCancel) yield break;
                        double now = Time.realtimeSinceStartupAsDouble;
                        if (now - sample < 1 && now - start < length) continue;
                        if (!sdk.IsRunning || sdk.RuntimeProfile != r.profile ||
                            !labWindow.Tick(sdk, now, previewFps, diagnostics.AcceptedResults,
                                diagnostics.ValidSkeletonResults, diagnostics.LastHardware)) {
                            labLast = "数据源或计数器已变化，本组不计入结果。"; yield break;
                        }
                        sample = now;
                        labProgress = $"{step} · {labWindow.RecentFps:F1} FPS · {Math.Max(0, length - (int)(now - start))}s";
                        if (now - start >= length) break;
                    }
                    labRecording = false;
                    var finished = labWindow.End(sdk);
                    if (finished.calls <= 0 || finished.publications <= 0 || finished.delivered <= 0) {
                        labLast = "没有新的推理或交付，不计入结果。"; yield break;
                    }
                    string file = Path.Combine(directory, id + "-" + run.ToString("D2") + ".json");
                    var saved = Task.Run(() => {
                        labWindow.Complete(finished);
                        Directory.CreateDirectory(directory);
                        File.WriteAllText(file + ".tmp", JsonUtility.ToJson(finished, true));
                        File.Move(file + ".tmp", file);
                    });
                    while (!saved.IsCompleted) yield return null;
                    if (saved.IsFaulted) { labLast = "写入失败，检查存储权限与可用空间"; Debug.LogException(saved.Exception); yield break; }
                    labLast = $"{level}  推理 {r.inferenceFps:F1} FPS  有效 {r.validFps:F1} FPS  年龄 P95 {r.metrics[12].p95:F0}ms\nPoseBenchmark/{Path.GetFileName(file)}";
                    Debug.Log(FormattableString.Invariant($"HV_POSE_END group={id} run={run} flags={r.flags} fps={r.inferenceFps:F2} valid={r.validFps:F2} file={file}"));
                }
            } finally {
                labOverride = null;
                labRecording = labActive = false;
                if (labCancel) labLast = "本次采集已停止，已完成的报告保留。";
                status = labLast;
                if (labDialog && labDialog.activeSelf) RefreshBenchmark();
                Debug.Log("HV_POSE_STATUS " + labLast);
            }
        }
    }
}
