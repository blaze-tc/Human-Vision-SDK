# Android RTSP 原画预览停止更新的修复与回归

> 本文记录首次修复 `029de4f` 的独立结果。后续增加了空槽利用、跨包同步状态及真实 4K 视频对照，当前结果见[恢复频率和现场日志复核](2026-12-15-rtsp-preview-cadence.md)。

2026-12-15，仓库 `main` 起点 `f28afdd`，初始工作树干净。**已修复可复现的采样提交停滞，未发布。** 历史 SDK 0.4.3 / Input 0.1.3 仍是原始字节。现场原因需结合新增诊断在同型号设备复核。

## 现场证据

客户环境为 RK3588、Android 13、Mali-G610、Vulkan、Unity 6000.7.0f1、SDK 0.4.3 / Input 0.1.3、NPU Mid、RTSP 3840×2160。只读复核 `导出 B` 中三个会话，按源和代次对齐。以下数字为首末计数差或呈现记录中的实际帧号。

| 会话 | 生产与分析 | Unity 呈现 |
|---|---|---|
| `073217` | 509 条统计。解码 1900→28864（+26964），原画和分析分别发布 1896→28838（各 +26942），推理新结果 1348→20052（+18704） | 537/537 次为空，记录了 `Live preview stopped advancing.` |
| `073116` | 解码 +161，原画与分析各 +161，新结果 +108 | 两次图像帧均为 60，骨骼来源帧 369→418，另三次为空 |
| `080918` | 解码 +161，原画与分析各 +161，新结果 +114 | 四次图像帧均为 59，骨骼来源帧 104→266 |

这些采样能将源发布和 Unity 实际呈现区分开。59、60 只是当时观测到的序号。现场没有足够信息确定哪次回调、命令录制或 GPU 操作没有进展。集合阶段的头像超时来自现场反馈，三个会话缺少从匹配原画、取得拷贝租约到文件保存的完整证据。仍需排查宿主暂停或停止渲染、渲染事件预留失败、原生 Retry、队列迟迟未完成、归还忙、拷贝占用以及业务侧保存失败。

## 从借用到归还

1. [Input 消费者](../../upm/com.blazetc.humanvision.input/Runtime/NativeLiveFrameConsumer.cs)的 `Tick` 取得新目标。RawImage 可能仍在采样上一个借用的纹理。旧实现的 `PumpNativeFrames` 发现需采样凭据的旧槽时让出唯一的渲染事件，只有 `AfterRendering` 的 `WaitForEndOfFrame` 且本帧计划渲染时才尝试投递。帧末持续缺席、被拒或每次收到 Retry 时，普通事件和采样都可能长期无法推进。
2. [主包桥接](../../upm/com.blazetc.humanvision/Runtime/Demo/Input/RuntimeLivePreviewConsumer.cs)的 `RecordThenReserve` 先记录 `IssuePluginEventAndData`，经原生 `Prepare` 预留后再执行。[原生实现](../../native/input/src/input_live.cpp)的 `RenderLive` 检查设备代次及命令录制条件，保留 `AccessQueue(SubmitLive,kLiveEvent,h,true)`。`SubmitSamplingOwned` 在同一队列提交 fence，`CompleteSampling` 检查状态。若启用配对路径，须由刷新后实际提交的拷贝提供相应凭据。`eventfd` 的 EAGAIN、1、2 分别表示待完成、Retry、Complete。
3. 新实现保留帧末优先。每槽在首次可退役时记录目标绑定代次、解码代次、序列及借用版本，防止主循环中 RawImage 尚未重绑就投递。后续 Unity 帧和渲染计数均变化才允许主循环补交。重复 Pump、立即拒绝或快速 Retry 不能在同一帧或同一次渲染内连续补交。重新借用会清除待重试记录，过期完成信号不能解除新借用。
4. 已投递时保留普通 Pump 以推进原生工作，不重复提交。只有匹配的 Complete 才能解除对应采样保护。原图拷贝仍由 [SourceRetirement](../../upm/com.blazetc.humanvision.input/Runtime/SourceRetirement.cs) 单独保护，`ReleaseSlot` 返回 Busy 时继续持有，退役和关闭也遵循相同规则。5 秒没有完成凭据仍报错并隔离目标。无新增主线程 GPU 等待、同步原画回读、旧帧重标、分析图代替原画或推理策略调整。
5. [诊断表](../maintenance/DEBUGGING_GUIDE.md#原画停止更新时如何读日志)说明 `[HVLive]` 的帧龄、渲染间隔、提交、占用和恢复计数。停滞约 2 秒或新增至少 3 次延后尝试时触发，同一消费者至少间隔 15 秒，只输出数字身份和状态。

## 复现与吞吐

只读执行 `git apply --check -p1 --directory=upm/com.blazetc.humanvision.input "$hostProject/Tools/input-livefix1.patch"` 通过。审阅业务补丁、Recovery、延迟票据和重启记录后，在 SDK 缓存内分别编译原始源码、临时版本和正式修改版。长期测试直接运行 SDK 自身的消费者，不依赖业务工程。

对照脚本控制生产、渲染和完成状态，每步 40 ms，共 600 步。第 60 步起注入故障，第 550 步解除。统计 [80, 550) 的 470 次观察，共 18.8 秒。更新数只计可见序号变化，帧龄为所提供序号与可见序号之差乘以 40 ms。该指标不含网络、解码、推理和屏幕扫描时间。每行的槽位峰值来自受控租约统计，最多 3 个。

| 场景 | 原版更新 | 临时版更新 | 修复后更新 | 修复后次/秒 | 修复后平均/最大帧龄（ms） | 峰值槽（前→后） |
|---|---:|---:|---:|---:|---:|---:|
| 正常或仅一次缺帧末（各自） | 470 | 470 | 470 | 25.00 | 40 / 40 | 2→2 |
| 持续缺帧末 | 0 | 235 | 235 | 12.50 | 60 / 80 | 2→2 |
| 仅帧末持续拒绝 | 0 | 235 | 235 | 12.50 | 60 / 80 | 2→2 |
| 仅帧末持续 Retry | 0 | 235 | 235 | 12.50 | 60 / 80 | 2→2 |
| 无帧末且每三步渲染一次 | 0 | 157 | 157 | 8.35 | 79.9 / 120 | 2→2 |
| 只读元数据，无帧末 | 470 | 470 | 470 | 25.00 | 40 / 40 | 1→1 |

原版 9/13，临时版和修复后均 13/13。原版正常路径的平均与最大帧龄均为 40 ms。四个失败场景在对照脚本原有 15 秒可见性配置下只有 355/470 个有效旧图样本，平均 7920 ms，最大 15000 ms，随后不可见。SDK 正式回归使用 5 秒可见性配置，采样完成期限始终为 5 秒。持续缺帧末等三种情形下的半速更新是等待后续渲染再补交的代价，保留正常路径的吞吐和保护条件。板端实际帧率未知。

无渲染、所有提交都拒绝、所有提交都 Retry 时各保留 2 槽，归还忙和已提交未完成各保留 3 槽，无数据保留 1 槽，前后均没有新图。新增的拷贝占满测试保留 3 槽。持续 Pending 在 5 秒处进入关闭并保留资源。其余可恢复场景解除故障后在 0 至 3 步内观察到新序号。

## 自动化结果与复核命令

以下为本机验证记录。`$w` 下是一次性驱动、只读对照副本、隔离项目和证据，未纳入发行。新一轮使用新目录和新的输出名。长期用例在 Input 包的 [EditMode](../../upm/com.blazetc.humanvision.input/Tests/EditMode/NativeLiveFrameConsumerTests.cs) 和 [PlayMode](../../upm/com.blazetc.humanvision.input/Tests/PlayMode/NativeLiveDefaultSamplingFenceTests.cs)，可用 Unity Test Runner 直接运行。

| 检查 | 结果与范围 |
|---|---|
| 修改前 | 原版 PlayMode 1/2，新测试预期补交 1 次，实际 0 次。旧调度接入可控时钟后 EditMode 38/44，四个持续故障及重复 Pump、重新借用与重连测试失败。旧独立打包脚本也未拒绝过时索引。 |
| Input 本地归档 | Unity 6000.7.0f1 Windows D3D11，真实插件 EditMode 126/126，含 45 个消费者用例和 V1 布局。无插件工程单跑 1/1。PlayMode 18/18，含 2 个 RawImage、12 个生命周期及 4 个 Windows 原生 RTSP 测试。XML 均无跳过。 |
| 桌面渲染和 RTSP | 用相机、RawImage 及红绿像素核验重绑与延迟完成。仅测试读回单个像素。MediaMTX 与 FFmpeg 在回环地址用 TCP 提供 640×360 测试视频，断开重连时 generation 2→3，控制调用 1960 次，记录 closeMs=0。预热上传 50 帧 managedBytes=0。该路径没有执行 Android Vulkan 队列。 |
| 主包与双包 | 主包归档中的运行时代码与四组定向测试 63/63，覆盖挂接、预览所有权、姿态历史与独立运行时。在已安装 Input 的工程增加 SDK，复跑 EditMode 46/46、PlayMode 2/2，属于重复验证。Android Player 脚本编译生成 HumanVision.Input、HumanVision.Runtime 和 HumanVision.Demo，响应文件有 UNITY_ANDROID 和安装缓存中的消费者。未生成 APK。 |
| 原生与工具 | MSVC x64 定向 18/18（生命周期、V1 契约、真实 DLL、输出推进、帧环及 GPU 生产和读回等），另编译 C11 契约。Python 包测试 71/71（含 8 个新增用例），导出 9/9，调度 4/4，提交控制 2/2。未重跑全量平台构建。 |

启动前核对可用内存，限制工作线程并串行运行验证编辑器。`AndroidInputLifecycleProbe.cs` 用版本条件适配 Unity 6.7 的 `GetEntityId`。`UnitySourceLifecycleTests.cs` 支持 `HV_INPUT_TEST_VIDEO` 指定夹具，并精确断言测试主动注入的解码错误，同时检查状态与清理。首次全量 PlayMode 17/18 的未预期错误日志经此修正后通过。

```powershell
$w = (Resolve-Path .codex/preview-sync-20261215).Path
$pkg = 'upm/com.blazetc.humanvision.input'
$env:HV_ANDROID_NDK = "$env:UNITY_EDITOR_PATH/Data/PlaybackEngines/AndroidPlayer/NDK"
$env:TMP = $env:TEMP = "$w/tmp"
pwsh -NoProfile -File "$w/probe.ps1" "$w/original.cs" before
pwsh -NoProfile -File "$w/probe.ps1" "$w/livefix1.cs" trial
pwsh -NoProfile -File "$w/probe.ps1" "$pkg/Runtime/NativeLiveFrameConsumer.cs" final
pwsh -NoProfile -File "$w/native.ps1"
pwsh -NoProfile -File "$w/verify-package.ps1"
py -3 -B -m unittest discover -s tools/package -p 'test_preview_upgrade.py' -v
py -3 -B tools/package/check_input_package.py --root $pkg
```

`verify-package.ps1` 将已有签名归档作为只读测试夹具，调用以下四组测试。

```powershell
py -3 -B -m unittest discover -s tools/package -p 'test_*.py' -v
py -3 -B -m unittest discover -s tests/reference -p test_sdk_export_authority.py
py -3 -B tests/reference/test_unity_gpu_scheduling.py -v
py -3 -B -m unittest discover -s tests/reference -p test_gpu_frame_admission.py
```

## 包来源和安装验证

主 SDK 0.4.3 精确依赖 Input 0.1.3。只读查看业务宿主工程时，清单和锁文件实际指向 `0.4.3-local-android.tgz` 和 `0.1.3-livefix1.tgz`，只检查版本号无法发现内容差异。独立开发入口 [package_input.py](../../tools/package/package_input.py) 现会校验全部非 meta 资源索引并拒绝覆盖同名包。正式入口仍为 [package_release_snapshot.py](../../tools/package/package_release_snapshot.py)。

原始 `release-043-authority.json` 在改动前通过。改动后它正确拒绝消费者、四个测试文件和 `asset-sha256.json` 的变化。只在 `.codex` 内建立标明不可发布的临时清单，核准这六处差异。本地清单验证 779 个文件、418 个 GUID、8 个 Android 库、9 个 Windows 库。下列临时归档沿用原版本号，仅作验证。

```powershell
py -3 -B tools/package/package_release_snapshot.py --authority tools/package/release-043-authority.json --verify-only
# 上一条对新源码应失败。下面只用于本地未签名回归。
py -3 -B tools/package/package_release_snapshot.py --authority "$w/local-only.json" --verify-only
py -3 -B tools/package/package_release_snapshot.py --authority "$w/local-only.json" --unsigned-local --output "$w/unsigned"
py -3 -B tools/package/package_input.py --unsigned-local --output "$w/standalone"
```

先在隔离工程安装 Input，再增加主 SDK。日志名对应 `.args`、`.mem`、`.log` 及测试 `.xml`。`Installed`、`Missing` 和 `SDKFocused` 的测试环境各自独立。Android 编译用 `PlayerBuildInterface.CompilePlayerScripts`。主要调用如下。

```powershell
$env:HV_INPUT_TEST_VIDEO = "$w/rtsp/fixture.mp4"
$edit = 'AndroidRtspOutputSizeTests;ArchiveVideoTests;FrameContractTests;InputRetirementPumpEditModeTests;NativeLiveFrameConsumerTests;RtspAnalysisSlotLedgerTests;RtspDeferredOpenTests;RtspStreamSelectionTests;UnitySourceTests;RtspSourceTests.NativeLayoutsMatchVersionOne;RtspSourceTests.InvalidSettingsFailWithoutEchoingCredentials;RtspSourceTests.FailedBufferGrowthPreservesOwnershipUntilClose'
& "$w/unity.ps1" Installed installed-edit EditMode $edit
& "$w/unity.ps1" Installed installed-play PlayMode HumanVision.Input.Tests
& "$w/unity.ps1" Missing missing-edit EditMode RtspSourceTests.MissingInputPluginIsActionable
& "$w/unity.ps1" Installed pair-import EditMode 'NativeLiveFrameConsumerTests;RtspSourceTests.NativeLayoutsMatchVersionOne'
& "$w/unity.ps1" Installed pair-play PlayMode NativeLiveDefaultSamplingFenceTests
$env:HV_TEST_RUNTIME_ROOT = (Get-Location).Path
& "$w/unity.ps1" SDKFocused sdk-focused-edit EditMode 'NativeLiveAttachmentTests;NativePreviewOwnershipTests;PresentationPoseHistoryTests;HumanVisionIndependentRuntimeTests'
& "$w/android.ps1" Installed android-compile
py -3 -B tools/package/check_preview_upgrade.py --project "$w/Installed"
py -3 -B "$w/prove.py" "$w"
```

- 新增的[升级核对脚本](../../tools/package/check_preview_upgrade.py)检查直接本地 tarball、manifest、packages-lock、主包精确依赖及关键文件在检出、归档、索引和唯一 PackageCache 中的 SHA-256。实际解析为 `com.blazetc.humanvision.input@24abc20f1573` 和 `com.blazetc.humanvision@1dd5f78b298e`。另逐一核对 Input 的 150 个和 SDK 的 624 个归档文件，全部与安装内容一致。
- 消费者 SHA-256 为 `e5e1da2db8a453bed13eda0d420d45058739019f81e1f29e5c08ffae19d99a4c`。源码、独立 Input、快照 Input、离线 unitypackage 与实际安装内容一致。旧签名包内消费者仍为 `22f5a5eb3acd5de480806c89de9cfcbcb9b0d9d3268fa19cc1c0fe7bc4919ba9`，旧版和本地快照各自的 SHA256SUMS 均通过。
- NDK `llvm-readelf -d` 显示 `libhumanvision_input.so`、公开及本地 RKNN 版 `libhumanvision.so` 均未直接依赖 `libc++_shared.so` 或 VLC。该检查仅覆盖直接 DT_NEEDED。VLC 与 Unity Swappy 的同名库冲突由公共打包流程单独处理。SDK 没有增加库或 pickFirst。
- 根目录运行 `py -3 -B tools/maintenance/check_architecture_boundaries.py` 通过公开接口项，随后因未跟踪的 `modelpacks/yolov8n-pose-512x288-ort/body.onnx` 缺失而报模型哈希错误。`py -3 -B "$w/arch.py" "$w"` 逐文件核对隔离副本，仅在副本中补入本机缓存的同一模型（SHA-256 `6c3431e00a8dace37c6a6b9546995e8d2a83c15d5fb894cc467e8c5ab5be88b3` 与 manifest 相同）。原版架构脚本、`py -3 -B tools/maintenance/generate_component_catalog.py --check` 和 `py -3 -B tools/test/verify_upm_git_newlines.py` 均通过。未变更检查程序、原目录模型或发行范围。

## 下次升级与实机验收

按[升级检查](../maintenance/RELEASE_GUIDE.md#rtsp-预览升级检查)新建配套版本并精确绑定，重新审核新清单，经授权后走签名流程。干净工程先导入 Input 再导入 SDK，确认签名、锁文件、缓存字节和测试结果后再替换业务补丁。本轮未修改业务宿主、客户工程、公共 AAR 工具和历史签名包，未签名、推送、发布或触发一键发包。

本机仅检测到 LE2120，没有同型号 RK3588 验收。板端复测须保留 Vulkan、NPU Mid、3840×2160 原画和实际宿主。持续覆盖现场故障时长，逐源记录解码、两路发布、推理、图像帧和对应骨骼来源帧以及 `[HVLive]`。验证场地布置和多人集合时逐人保存与匹配帧一致的原图头像，核对文件、时间和实际画面。重复切源、暂停恢复、断网重连、退出重入及拷贝中关闭，观察旧代隔离、资源释放和长时热状态。桌面回归与脚本编译无法确认这些结果。
