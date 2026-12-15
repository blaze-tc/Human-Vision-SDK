# Symptom-first debugging

## Android startup and preview

For SDK 0.4.1 / Input 0.1.1, check `PreviewError`, input state and SDK `LastError`
separately. Confirm installed native library identity against the APK and verify
actual backend in the running session. A cold-start fault requires startup logcat,
the crash buffer, any accessible tombstone and the matching ELF BuildIds.

For RK3588, compare three cold starts using the same RTSP stream, Neural/Low and
matching local resources. Run independent input with preview on, independent
input with preview off, then compatible input with preview on. The preview-off
case skips Unity's Android Vulkan live bridge. Capture source progress, first
texture where enabled, valid skeleton results and restart behavior. [Startup probe instructions](../../tools/test/NPU_STARTUP_DIAGNOSTICS.md)

The Runtime Prefab Acceptance Demo can capture a JSONL snapshot while waiting
for input, on error or during recognition. Record native decode, live publication,
Unity texture updates, completed inference and valid skeleton delivery separately.
Device sensor availability is reported with each reading. [Demo instructions](../user-guide/UNITY_RUNTIME_PREFAB.md)

### 原画停止更新时如何读日志

按同一 source、generation、配置代次对齐解码计数、分析发布、原画发布、推理新结果、Unity 呈现的图像帧与骨骼来源帧。原画发布增长只证明生产端有输出。拍照还要逐项核对匹配原画、拷贝租约、完成通知和保存结果。只看某一个固定帧号无法定位故障。

含本次修复的 Input 在已发布纹理停滞约 2 秒，或新增至少 3 次延后提交尝试时输出 `[HVLive]`，同一消费者两次警告至少间隔 15 秒。配套主包还会在调用 `HumanVisionSdk.RuntimeDiagnostics` 时按需追加实时预览快照。即使开启日志较晚，也可在宿主已有的 `statistics` 中搜索 `[HVLive]`。无原画消费者或使用旧版 Input 时不会追加。结合 `source`、`generation`、`target`、`last`、`ageMs` 和各槽序列 `slots` 阅读。计数在该消费者生命周期内累计，比较相邻采样的增量。诊断文本供低频采集，避免每帧读取。

| 观察 | 下一步 |
|---|---|
| `frame` 增长，`rendered` 不变，`renderIdleMs` 增长 | 检查暂停、渲染频率和窗口生命周期。没有新渲染时继续保留旧借用。 |
| `missedTail` 增长 | 从可退役到主循环重试未观察到帧末提交入口。结合 `tail` 和渲染计数查协程与按需渲染。 |
| `submitBusy` 或 `retry` 增长 | 前者表示事件预留被拒绝，后者表示收到原生 Retry。查共享回调、设备代次和命令录制状态。 |
| `pending=True` 且 `pendingMs` 增长 | 已投递，尚无完成凭据。检查原生事件、队列和 fence。5 秒超时仍隔离目标。 |
| `releaseBusy` 增长或 `returning` 非零 | 原生归还仍忙，查看对应槽的序列和退役状态。 |
| `copyHeld` 非零 | 统计仍有拷贝引用的槽。核对原画拷贝 fence 和未提交租约，采样完成不能解除拷贝引用。 |
| `deferred` 与 `recovered` | 前者统计主循环重试批次，后者只统计收到 Complete 且至少一张票据仍匹配的重试批次。结合呈现帧判断屏幕是否恢复。 |
| `sparePumps` 增长 | 连续两次补交都在紧接着的下一帧及下一次渲染观察到匹配完成凭据，且此时没有更优先的采样、没有拷贝或匹配占用，尝试用空槽推进生产。一次尝试不保证取得新图，也不能作为 GPU 完成凭据。完成跨多帧时不增加这项工作。 |

若 `last` 和呈现图像帧均停滞，先看 `frame`、`rendered`、`tail` 和凭据状态。如果 `last` 持续前进而呈现图像帧停止，检查宿主取图、重绑及匹配窗口。图像帧与骨骼来源帧用各自的时钟和身份核对。取图超时由输入设置决定，已提交采样的 5 秒完成期限另算。

预览快照不含流地址。若 Unity 主循环本身停止，也可能没有后续警告。参见[初次回归](../reports/2026-12-15-rtsp-preview-sampling.md)与[双时钟及实际视频对照](../reports/2026-12-15-rtsp-preview-cadence.md)。

## OnePlus performance follow-up

See [the measured CPU/Vulkan report](../reports/2026-10-09-oneplus-performance.md).
Android ORT CPU uses a bounded intra-op pool (up to four); accelerator pools
remain unchanged. Capture the PID-scoped HumanVisionCpu initialization line in
native logs before interpreting CPU usage. Distinguish Low512x288 from
Medium640x384 and RTSP published dimensions; compare source/generation groups
after warmup. Completion polling reads a signaled Vulkan fence without waiting,
while cache/pipeline destruction remains on render callbacks. A root-suite-only
UnitySkills test result is zero executed leaf tests, not passing evidence.

| Symptom | First evidence | Inspect / focused test | Likely cause; do not change first |
|---|---|---|---|
| Unity FPS drops | render FPS, allocations, GPU readback | Unity Demo/Runtime; managed tests | main-thread copies or per-object drawing; not model weights |
| Camera smooth, skeleton slow | raw body FPS, age, inference ms | pipeline/backend; RuntimeSession | expensive inference or fallback; not camera orientation |
| Detector slow | stage timings, actual provider | pipeline.simcc/backend; SimccPlugin | full detection cadence or unsupported EP; not overlay smoothing |
| Pose cost grows with people | inference ms, configured capacity | pipeline choice/profile; Profile | TopDown per-person cost; not renderer |
| IDs swap | raw positions, track IDs | services/body_services; CommonServices | crossings/association ambiguity; not model filenames |
| Wrong region | region revision, normalized preview coords | region_mask/BodyServices; CommonServices | orientation/ROI mismatch or old revision; not backend |
| HandTip/Thumb missing | valid wrist/elbow, hand job FPS, own timestamps | hand pipeline/HandRequests; SimccPlugin/CommonServices | crop confidence, shared budget or occlusion; never fabricate tips |
| Wrong topology | semantic IDs, valid/derived flags | pipeline mapping or renderer parents | index mapping or wrong parent; not camera decoder |
| Result age too high | source timestamp vs monotonic now, dropped frames | Host/composition; RuntimeHost | slow jobs, mixed clocks or input backlog; not relabel timestamps |
| QNN requested, CPU actual | diagnostic fallback string | backend/profile; BackendFactory | unsupported custom ORT/QAIRT/model; not claim acceleration from build |
| Android builds, phone slow | actual provider, raw FPS, thermal trace | backend/profile | build cannot prove hardware speed; not increase smoothing |
| RTSP differs from WebCam | source status, input orientation/readback | native/input and Demo/Live | reconnect/decode/clock geometry; not tracking first |

The HUD refreshes four times per second and separates render/raw body/hand job
rates. It reports raw, tracked and sampled body counts, the observation-period
EWMA, adaptive render hold, sample age/state and separate input/body drops. The
hand worker is shared; the configured limit is per hand. Sampled output predicts
for at most 25 ms, then holds the filtered body until the adaptive 300-800 ms
render window expires. Hand endpoints retain their independent 200 ms validity.
For runtime initialization inspect the index extraction/hash error first. UPM source
model metadata must have independent GUIDs from StreamingAssets copies.

Per-session diagnostics label the profile, pipeline, requested/actual backend and
last tensor inference duration. RTMO adds raw/accepted detections and maximum score;
TopDown adds detector execution cadence and pose-person cost. These are execution
timings, not proof of accelerator graph coverage.

For the actual Human-Vision-SDK-Test settings scene, the optional project diagnostics
add a public Downloads session folder, hardware samples and sparse six-stage native
wall timings. See [device performance logs](../user-guide/DEVICE_PERFORMANCE_LOGS.md)
for availability/status fields and measurement boundaries. Analyze a plain folder
with `python tools/benchmark/analyze_settings_device_log.py SESSION OUTPUT --warmup 30`.
Do not interpret missing GPU/NPU metrics as idle, GPU render-frame time as utilization,
or the difference between mismatched SDK/native frame samples as CPU overhead.

For the user-approved RK3588 acceleration experiment, start at
[RKNN offline/device tools](../../tools/models/rknn/README.md) and the
[verified offline report](../reports/2026-10-09-rknn-offline-validation.md).
The fixed non-quantized model passed three PC simulator controls; INT8 was rejected.
The standalone device probe records input delivery, run call, output wait, release,
runtime/driver and raw-output errors with no CPU fallback. Repeated static model runs
are not fresh SDK skeleton FPS. OnePlus SM8350 cannot validate the Rockchip route;
physical RK3588 driver/model timing remains the next gate before mode integration.
