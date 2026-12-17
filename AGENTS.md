# AGENTS.md

## Project Goal

### Active user-approved plan (2026-09-10)

The 0.4 v2 plan in `docs/plans/040-v2/` supersedes earlier stage restrictions.
Read `SDK_040_PLUGIN_ARCHITECTURE_ADDENDUM.md`, the master-v2 plan and maintenance
documentation contract first; LEGACY plans apply only where they do not conflict.
Target: stable Unity/C ABI, Runtime Host, versioned C plugin ABI, replaceable
pipeline/backend plugins, model packs/profiles, common services and batched renderer.
Automated non-hardware testing is required; physical device acceptance belongs to
the user. Publish v0.4.0-preview.1 only after implementation, maintenance docs and
architecture/package checks pass. Preserve the existing V1 ABI exactly.
Future maintenance starts at `docs/maintenance/START_HERE.md` once created.

### Active user-approved plan (2026-09-07)

The user has prioritized independent SDK skeleton acceptance before
AzureKinectExamples integration, targeting Windows and RK3588 Android, 1-8
people at 30 fresh complete skeleton FPS per person, including real Hand,
Handtip and Thumb points for both hands. Read `docs/SDK_SKELETON_REQUIREMENTS.md`
and `docs/SDK_SKELETON_EXECUTION_PLAN.md` in addition to the mandatory documents
below. `docs/DEVELOPMENT_STATUS.md` identifies the sole active milestone.

The historical D0/D1 scope below remains the regression baseline. The active
S-series plan supersedes its RTSP-first ordering and permits model/schema and
platform acceleration work only in the corresponding S milestone. It does not
authorize segmentation, vendor sensor rewrites, or early Azure integration.

Build HumanVisionSDK in two layers:

1. **Immediate goal:** a testable Windows x64 Unity vertical-slice Demo for multi-person RGB-camera vision.
2. **Long-term goal:** a reusable cross-platform Unity Human Vision SDK.

The immediate goal always has priority until `docs/DEVELOPMENT_STATUS.md` explicitly advances to the productization stage.

## Mandatory read order

Before changing code, read:

1. `docs/DEVELOPMENT_STATUS.md`
2. `docs/DEMO_SCOPE.md`
3. `docs/ARCHITECTURE.md`
4. `docs/MODEL_MANIFEST.md`
5. `docs/SDK_API.md`
6. `docs/TOOLCHAIN.md`
7. `docs/CODEX_DEMO_EXECUTION_PLAN.md`

`docs/LONG_TERM_ROADMAP.md` is background only. Do not implement later-stage features early.

## Current Demo target

Windows x64 + Unity 2022.3 LTS:

- local MP4 / Unity VideoPlayer frame input
- RTMDet-tiny person detection
- runtime-configurable `MaxBodies`, default 4
- COCO-17 RTMPose-s pose
- lightweight tracker with stable `track_id`
- latest-frame asynchronous processing
- Unity overlay: video, boxes, IDs, skeleton
- debug HUD: input/inference FPS and per-stage timing
- RTSP IPC input after local-video Demo is verified

## Architecture rules

- C++17 core; C ABI across Unity/native boundary.
- HumanVisionCore must not depend on Unity.
- The public Unity API must not expose RTMDet, RTMPose, ONNX Runtime, FFmpeg, RKNN, or model-specific types.
- ONNX is the canonical deployable model format for the generic backend.
- `MaxBodies` is runtime configurable. Never hard-code a body capacity of 4.
- A single body may contain a fixed COCO-17 joint array because that is a skeleton schema, not a body-count limit.
- Use asynchronous `HV_SubmitFrame()` semantics. Never block the Unity main thread waiting for detector + pose inference.
- Latest frame wins. Old unprocessed frames may be dropped to keep latency bounded.
- No per-frame JSON in the native/managed hot path.
- Avoid per-frame heap allocations after warm-up; reuse frame/body/result buffers.
- Track ID and display index are separate concepts.
- Unity objects are updated on the Unity main thread only.

## Demo scope guard

Until `DEVELOPMENT_STATUS.md` changes stage, do **not** implement:

- Android/iOS/Linux/macOS packaging
- RKNN/RK3588
- TensorRT/CUDA/DirectML optimization
- segmentation/matting/cutout
- interaction/action recognition
- polished UPM release packaging

If a future feature would require a small interface hook now, define the narrow interface only; do not implement the feature.

## Milestone discipline

Implement only the current milestone from `docs/DEVELOPMENT_STATUS.md`.

For each milestone:

1. write or update the acceptance test first
2. run it and confirm the expected failure when applicable
3. implement the minimum change
4. build all affected targets
5. run unit tests
6. run the relevant integration/golden test
7. run the milestone benchmark if applicable
8. update `docs/DEVELOPMENT_STATUS.md` with exact commands/results
9. commit only verified changes

Do not use fake fixed boxes, fake joints, forced success codes, or hard-coded sample results to satisfy acceptance tests.

## Error handling

- Missing model: fail initialization with an actionable error string.
- Unsupported pixel format: reject the frame; do not crash.
- Frame queue pressure: increment dropped-frame stats and keep latest frame.
- RTSP disconnect: enter reconnect/error state without crashing Unity.
- Inference exception/native error: preserve previous valid result only if the result metadata clearly shows its source frame; never mislabel stale data as current.

## 2026-12-16 Windows 4K RTSP、DX11 与候选包

- 2026-12-17 正式包清单原先固定九个 Windows DLL，无法覆盖新增的视频模块。0.1.5 起校验独立 Input 的 Win64 路径、依赖、十个 DLL 和清单全集，旧版仍按九个检查。不得替换原 Input 库的构建记录。验证 release-045-authority.json 和 74 个打包测试通过。压力帧问题按后续发行决定暂缓，保持主动启用，见[发行说明](docs/reports/2026-12-17-v045-release.md)。

- 0.4.4 正式输入在跨栏王四路视图下先提交分析再复制 CPU 预览。4K RGBA 每幅 31.64 MiB，超过 20 ms 时旧邮箱可降到约 1 Hz。对照实际渲染、预览更新、原生新结果和限频计数，不能用游戏单计数判断恢复。保留旧预算与默认 LegacyCpu，新增独立可选 D3D11VA 模块，详见 [维护说明](docs/maintenance/WINDOWS_RTSP_VIDEO.md)。同卡走事件查询和共享，异卡用显式兼容传输或报错。分析仍有 NV12/P010 读回。
- RC1 首轮 Ready 卡住。两次线程栈见业务缓存 winvideo-1216/evidence/hang-stacks*.txt，生产者停在 ReleaseSync，Unity 等待呈现。切到共享资源、生产者查询和渲染完成事件轮转，禁用跨设备阻塞握手。RC2 的缩小预览曾进入匹配拍照，交接时须等原画尺寸与来源、连接代、帧号共同匹配。复测原图、1080p、720p，记录各道 [ReadyPhoto]，检查 inputFrame、sourceFrame 与原图尺寸。
- Unity 2021 的外部对象需要纹理指针，早期构建传入 SRV 或不兼容的格式产生警告。Unity 6 用 SRV，旧引擎线性空间用额外 GPU 拷贝落到 sRGB 纹理，Gamma 使用 UNORM。RC6 两代 Windows Player 各完成 11 组读图和切换，复测日志无上述警告。每次再查关闭后外部纹理数量和图像内容变化。
- RC5 故障注入发生访问冲突，堆栈落在 Video::Fail，日志 packets 为零但 decoded 递增。定位到 Ninja 中文包含依赖识别异常，内部布局更新后旧 demux 对象仍按原偏移写计数。已补显式头依赖与零包计数断言。必须空目录全量构建，禁止复用 RC1 至 RC5。RC6 同类故障各复测两次，允许回退时换代继续，严格模式报告错误并关闭。故障注入不等价于物理拔卡。
- 画质样本 four-c6 在压力下 RTX 丢失一段 PTS，出现逐像素不一致。保留异常样本和时间戳，禁止仅挑相同散列。改用独立节拍的 four-d6，按 PTS 交集对照正式解码两轮及两卡，41 帧四人数据一致。前一异常尚不能归因于硬解、输入或测试发布器。实际精度、遮挡与交叉需另验。2026-12-17 把源片 four.mp4 的第 50 至 105 帧（从 0 计）独立解码后逐帧核对。第 64 帧在时间戳间断前就不一致，至第 100 帧关键帧处恢复一致。第 90 帧可见局部块状错位，轨迹 8 的右腕两次输出相差 85.71 像素。正式版、AMD 和两轮 RTX 复测的该帧散列均与源片一致。该采样未开启纹理共享。见 .codex/winvideo-1216/pixel-evidence/index.html、source-check.csv。下一次需保留从发布到解码的连续包序、参考帧和错误信息，不从时间间断单独推断因果。
- Android 防回归检查发现旧 NCNN 测试桩缺少 pose_lab.h 和 lab_precision_，仅补测试桩。原固定 NDK 目录和外部 NCNN 源码不齐，保留跳过项。Unity 6.7 独立 Android 试包遇到 SDK 用户目录冲突和 Ninja 长路径，隔离 Gradle 工作目录并沿用生成工程构建，未改业务配置或正式 AAR。以后需分开核对实际 APK、设备、裁剪、原生库和签名，静态通过不能代替实机验收。
- 2026-12-16 至 17 补测。LE2120 Vulkan 后台 31 秒后有一次独立测试预览不再前进。按业务已有条件复测，短切 4 秒、长切 31 秒直接恢复，8 秒一轮出现 completion-proof-timeout，重开一次，约 0.89 秒取得新 4K 纹理。不能用停止无报错判断前台预览已恢复。对照 APK 核对每档内容散列、结果序号和设备回执。Android 匹配照片在 1080p 和 720p 随预览缩小，正式与候选 24 张同帧核对通过。Windows 新通道缩放时照片仍要求原画。两版 APK 的 SDK 库与模型相同，Unity 生成的 IL2CPP 和帧同步库有差异。RK3588、正式宿主与现场长跑待验。
- 2026-12-16 23 时 20 分，独立 AMD 编辑器进入 Play 与 Android 对照构建并行时系统意外重启，事件 1001 为 0xEA，见 .codex/winvideo-1216/restart-evidence.txt。转储不可读，不能认定具体驱动或 SDK 原因。不要在本机重复该组合。串行恢复后核对两卡持久标识、会话 LUID 和驱动，LUID 均改变。PDH 须按本次启动匹配，避免统计静默漏项。AMD 同卡 Player 通过不代表编辑器通过。需在隔离设备分析内核转储。
- 2026-12-17 补齐原指定 NDK 23.1.7779620 和 NCNN 20260526，在隔离目录核验压缩包、补丁、来源后重测。工具链测试读 HV_ANDROID_NDK，主套件 53 项通过，按默认路径跳过的下载边界类在隔离目录另过 6 项。新构建目录 78/78，Unity 三套 127/127、131/131、18/18。启动独立 smoke 须提供正式 FFmpeg DLL 搜索路径。640×360 在两档上限和两卡均未放大，4:4:4 严格模式拒绝，允许回退收到 114 帧。不得把测试程序无帧退出视为已解码成功。
- 2026-12-17 跨栏王共 20 个主性能组。4K Auto 合格局 58.48 / 25.01 / 24.99 FPS，依次为游戏、预览、新结果。32 分钟同会话 16 局。早期辅助准备两版均见相邻道重复人物，站定后另验四张原画。自然局起跳数存在差异。压力样本 four-c6 中 20 个对齐帧的 4 帧结果不一致，关键点位置偏差峰值 85.71 像素，2 处有效性变化。独立重播 four-e6 未复现，仍须逐包与带标注数据确认。禁止据均值转默认。详见[候选报告](docs/reports/2026-12-16-windows-rtsp.md)。
- 2026-12-17 恢复签名包后，check_preview_upgrade.py 在开发树按设计拒绝已改动的 HumanVisionSdkPresetEditor.cs。应对完整发布提交的原始文件执行同一脚本，不改预期，不改缓存。git archive 在此机可改换行，改用 git cat-file 核对原始对象。签名、正式验证与发布源码预览校验通过，业务文件差异 0。
- 2026-12-17 补测 test_runtime_mirrors 发现 Windows 改动只在 UPM 生效。依照 UNITY_STABLE_API.md 对照基线后同步权威 Demo 源码和测试，补齐新文件及 meta 的一致性测试。Demo 另有两个旧测试在 Unity 6.7 因 GetInstanceID 出现 10 个 CS0619，沿用签名版测试中的对象引用断言及分版本诊断。仅放托管源时有 5 个预览用例无法调用 HV_RuntimeClockUs，隔离工程补齐原生插件后 34/34，参考与调度 49/49。下次改动必须同时核验权威源码和 UPM，见 .codex/winvideo-1216/unity-source-final.json。
- 2026-12-17 tools/test/test_analyze_android_input_gate.py 的 7 项在读取 20261002T1111585811869Z/device-logcat.txt 时失败。清理清单和 work-output.out 记录 12 月 14 日旧工作树 out 目录已移除。本轮设备日志不是同一测试协议，未代用或生成日志。待取得原始归档后在隔离树按原路径重跑。今后清理前须检查回归对历史实机样本的依赖。
