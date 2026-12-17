# ScriptableObject 配置与统一 API

Windows x64 独立 RTSP 使用 DX11 时可在配置资产的“Windows 视频”中设置解码设备、回退、纹理共享及预览尺寸。默认 LegacyCpu。先阅读[实际测试与已知问题](../reports/2026-12-17-v045-release.md)。显式选择 Auto 并重新初始化可优先使用硬解。该选项不修改识别后端或 Android 预览。

适用 SDK **0.4.5** / Input **0.1.5**。[本地 Android 完整资源部署](LOCAL_ANDROID_CPU_YOLO.md) · [公共包安装说明](../../UPM_INSTALLATION.md)

原生独立运行能力从 0.4.0 开始提供。0.4.5 使用配套的 Input 0.1.5 与 SDK 原生库，原生 RTSP 仍通过 `ExecutionPolicy` 显式启用。

## 最小接入

从 **HumanVision → Create Default SDK Configuration** 创建或选中项目启动资产 `Assets/Resources/HumanVisionSdkConfiguration.asset`。Project 右键 **Create → Human Vision → SDK Configuration** 可创建单独的场景预设。
配置图像尺寸、模型等级、CPU/GPU/NPU、人数和区域。地址可以留空，在初始化代码中提供。
菜单 **HumanVision → Create SDK** 创建总控并绑定预设。选中的预设优先，随后查找项目默认资产。也可以给空物体添加 `HumanVisionSdk`，关闭 `InitializeOnStart`，或直接使用
[完整脚本](https://github.com/blaze-tc/Human-Vision-SDK/blob/v0.4.5/docs/user-guide/examples/HumanVisionGameplayExample.cs)（自动补齐总控）。

```csharp
using System.Collections;
using HumanVision;
using HumanVision.Input;
using UnityEngine;

public class VisionStartup : MonoBehaviour
{
    public HumanVisionSdk sdk;
    public HumanVisionSdkPreset configuration;

    void Awake() { sdk.InitializeOnStart = false; }
    IEnumerator Start()
    {
        // 三种方式任选一种。摄像头为空设备名时选择默认设备。
        yield return sdk.InitializeFromPreset(configuration, InputKind.WebCamera, "");
        // yield return sdk.InitializeFromPreset(configuration, InputKind.Rtsp, "rtsp://host:554/live");
        // yield return sdk.InitializeFromPreset(configuration, InputKind.Video,
        //     Application.streamingAssetsPath + "/video-1.mp4");
        if (!sdk.IsRunning) Debug.LogError(sdk.LastError);
    }
}
```

初始化前还需修改本次人数、镜像等参数时，取得独立副本：

```csharp
var request = configuration.CreateOptionsForInput(InputKind.Rtsp, rtspAddress);
request.Recognition.MaxBodies = 4;
request.Recognition.UseRegions = true;
request.Recognition.Regions = HumanVisionSdkConfiguration.CreateEqualRegions(4);
request.Input.Mirror = true;
yield return sdk.Initialize(request);
```

也可以在总控的 `Configuration Asset` 中拖入资产，直接 `yield return sdk.Initialize()`。
启动优先级为显式初始化参数、组件绑定资产、项目默认资产、组件内嵌参数。项目默认可在 Editor 和 Player 中通过 `HumanVisionSdkPreset.LoadProjectDefault()` 读取。运行中的设置、`Configuration`、`ActiveConfiguration`
及资产 `CreateOptions()` 都是深副本，不会因修改数组/地址而污染资产。
`SetOptions()` 是显式修改资产内存的工具 API；编辑器保存还需 `SetDirty/SaveAssets`。

## 配置项

| 配置 | 含义 / 默认 | 生效方式 |
| --- | --- | --- |
| `Input.RequestedWidth/Height` | 1280×720；Inspector 提供 640×480、1280×720、1920×1080、3840×2160 | 初始化/重启 |
| `Input.RequestedFramesPerSecond` | 请求 30 FPS；不能增加上游真实帧率 | 初始化/重启 |
| `InputQuality` | 模型 Low/Medium/High；以 `GetInputQualityCapabilities()` 为准 | 重新初始化 |
| `AccelerationMode` | `Cpu` / `Graphics`（GPU）/ `Neural`（NPU） | 重新初始化；资产自动统一旧 Windows CPU 开关 |
| `Recognition.MaxBodies` | 槽位上限 1–8，默认 4；不是实际人数 | `TrySetMaxBodies`；NPU 容量变更用完整配置重新初始化 |
| `Recognition.UseRegions/Regions` | 默认关闭；开启时区域数等于容量、不可重叠 | `TryApplyConfiguration` 或区域 API |
| `MinimumJointConfidence` | 0.35；低分关节返回无效 | 应用识别配置 |
| `MaximumResultAgeMilliseconds` | 身体 1000 ms；过期不再确认有人 | 应用识别配置 |
| `MaximumHandAgeMilliseconds` | 手关节 200 ms；不是人体新结果帧率 | 应用识别配置 |
| `Input.Mirror` | 水平镜像；骨骼映射同步处理 | 重新初始化 |
| `RtspTcp` | 默认 TCP，false 为 UDP | 重新初始化 |
| `ExecutionPolicy` | 默认 `CompatibleUnityInput`；原生 RTSP 可选 `IndependentPreferred` / `IndependentRequired` | 完整重新初始化 |
| `PreviewEnabled` | 默认 true；独立路径可关闭预览而继续采集、识别和发布 | 完整重新初始化 |
| `AutoSelectRtspStream` | 默认关闭。原图SDK路径保持输入URL，不自动切码流；低层显式选流能力仅供专门调用者使用 | 打开 RTSP 时 |
| `UseModelSizedAnalysisInput` | 默认关闭；兼容路径保留 Android RTSP 分路合同，原生 RTSP 路径可按已选模型限制分析传输尺寸；不改变模型档位 | 重新初始化 |
| `InputOpenTimeoutSeconds` | 默认 15 秒；APK 视频首次缓存另有有界准备等待 | 初始化 |
| `RuntimeRoot` | 留空自动准备安装资源 | 初始化 |
| `OpenInputOnInitialize` | 默认 true；false 只准备 Runtime，成功为 Ready | 初始化 |
| `ScreenTarget` / `WorldPlane` / `WorldPlaneSize` | 显示图像矩形 / 世界映射平面及大小 | 总控属性，可运行时修改 |

相机尺寸是硬件请求；普通SDK RTSP颜色Texture使用实际解码后的可见原尺寸，请求宽高不再限制其预览；明确Analysis图像和显式正尺寸低层Input请求保留各自语义；视频按源文件尺寸播放。
这些设置与模型分析尺寸不同。Android GPU 的低/中/高通常为 512×288、640×384、960×576；
CPU 和 NPU 必须以当前模型包的能力说明为准。NPU 仅支持已接入的 RK3588 路线，
不能在 OnePlus 上验证 RK3588 NPU；不支持的模式会报错，不静默切换。
preview.8 的完整本地 Android 资源补充包使用 YOLOv8n-pose CPU 模型，固定输入 512×288，支持 1–8 人；
CPU 的人数上限不切换模型。Vulkan 保留低/中/高三个原模型，NPU 保留已恢复的低档 RKNN 模型。
Windows CPU 与 DirectML 使用同一套 YOLOv8n-pose 权重。低、中、高分别为 512×288、640×384、960×576。模型准备使用 SDK 随附的图结构与现有 NCNN 权重。Android 私有资源见[本地部署](LOCAL_ANDROID_CPU_YOLO.md)。
旧代码直接创建 `HumanVisionSdkOptions` 时仍须注意 `UseWindowsCpu` 兼容开关；推荐从资产创建副本。

### 原生独立运行

0.4.0提供原生RTSP独立运行模式，须安装配套的SDK和Input原生库；不自动改变旧项目的执行策略。
本地验收和候选库替换步骤见[独立运行验收](https://github.com/blaze-tc/Human-Vision-SDK/blob/v0.4.5/docs/maintenance/INDEPENDENT_RUNTIME_ACCEPTANCE.md)。

```csharp
var request = configuration.CreateOptionsForInput(InputKind.Rtsp, rtspAddress);
request.ExecutionPolicy = HumanVisionExecutionPolicy.IndependentRequired;
request.UseModelSizedAnalysisInput = true;
request.PreviewEnabled = true; // 测识别自主性时可关闭
yield return sdk.Initialize(request);
if (!sdk.IsRunning) Debug.LogError(sdk.LastError);

if (sdk.TryGetRuntimeProgress(out var progress))
    Debug.Log($"{progress.CapabilityLevel}: {progress.ActualBackend}, native fresh={progress.NativeFreshFrames}");
```

Windows 原生 RTSP 将解码后的 CPU 图像直接提交给现有 CPU 或 DirectML 后端。Android 原生 RTSP 使用独立 Vulkan 图像服务，供 GPU 或经原生 staging 回读供 CPU/NPU。
RGA 是后续可替换的图像服务优化，不是 NPU 获得独立输入和 worker 的前提。`UsesGpuImageService` 与 `ActualBackend` 分开报告；选择 NPU 不代表图像处理完全不使用 GPU。
这些路线复用同一调度、完成发布和结果读取合同；独立线程、独立逻辑设备/队列不提供 GPU 算力硬隔离，相同设备上的带宽、功耗和散热竞争仍然存在。

`IndependentRequired` 当前要求 RTSP 并开启 `OpenInputOnInitialize`。VideoPlayer、WebCamTexture 和游戏纹理继续使用异步兼容入口；
`IndependentPreferred` 在这些来源上保留兼容驱动，不能据此宣称输入已脱离 Unity。原生 RTSP 启动错误会明确报告，不会暗中启动第二个 Unity 解码器。

独立模式的初始化只排队控制请求，模型、设备和网络启动在原生控制线程执行。`ResultUpdated` 仍在 Unity 主线程通知；主线程停顿期间，
界面和事件不会更新，原生采集、推理及 canonical 发布可继续前进。`TryGetRuntimeProgress` 直接查询原生累计计数，重复读取或采样不增加新结果。
旧 ABI 会话没有这些计数时返回 false，不能把 unavailable 当作测得的零。`SubmittedAnalysisInputSize` 是实际已送入识别的分析图像尺寸；
`AnalysisInputSize` 是模型合同尺寸，二者可能不同。`RtspDecodedInputSize` 单独返回可用的原始解码尺寸，未知时为零。

预览是独立的可丢帧消费者，不持有原生解码图像或分析槽；关闭预览不会停止识别。基础 Demo 的实时叠加将当前预览与同一来源身份下最新仍有效的骨骼显示在一起，两者可能来自不同帧；
精确同帧模式则要求图像与骨骼的 source、generation、frame、epoch 全部匹配，二者须分别验收。

Android 独立 RTSP 预览可在初始化之前设置以下字段，也可在 SDK 预设中选择。更改配置后需重新初始化。

```csharp
options.PreviewEnabled = true;
options.RtspPreviewSize = HumanVisionRtspPreviewSize.Fit1080p;
```

`Original` 为默认值。`Fit1080p` 和 `Fit720p` 按 1920×1080 或 1280×720 等比限制预览，较小的输入不放大。该值只控制独立 RTSP 的 Vulkan 预览输出。解码仍使用原码流，识别档位和分析输入独立。需要原画照片或头像时保留 `Original`。`RuntimeDiagnostics` 中的 `[HVLive]` 会列出 `decoded`、`preview`、`limit` 及当前等待状态。

在 0.4.5 的 Android 独立运行中，`PreviewEnabled=false` 跳过 Unity Vulkan 原图桥。启用预览后，分别检查 `PreviewError`、输入状态和 `LastError`，以区分预览、输入和 SDK 初始化故障。RK3588 启动对照见[本地诊断说明](LOCAL_ANDROID_CPU_YOLO.md#rk3588-启动排查)。
原生分析缓冲未提供为 Unity 纹理时，`TryGetAnalysisInputFrame` 返回 false，使用 `SubmittedAnalysisInputSize` 查询实际分析尺寸；高清预览不会冒充分析图。
精确同帧暂缺时不拿当前画面替代。停止请求不会在 Unity 线程等待原生退出；`StopSdk()` 等待真实退役。驱动未完成时保持资源所有权，
可从 `RuntimeDiagnostics` 查看退役状态，不能强制卸载库或把超时当作完成。

Windows普通RTSP预览按实际首帧与尺寸变化配置原图缓冲，先探测元数据并避免同一帧重复像素上传。Android从同decoder提供独立有界live与analysis出口，实时Texture经GPU桥及真实fence交接，不走旧5Hz CPU高清复制。普通RTSP颜色接口在兼容和独立模式均保持实际可见原尺寸，与模型等级无关；当前每轴4096为软件上限，设备导入/分配不支持时明确报错，不静默缩图。
Android 图像服务目前仍让分析和可选高清抓拍共用一次提交的完成 fence；长抓拍或该提交失败仍可能影响分析。独立预览缓冲已隔离 Unity 慢读者，
尚不能据此承诺高清预览对识别零影响。实际设备的像素、延迟、热机吞吐及 RGA/RKNN 路线需要分别验收。

`NativeFreshFrames` 统计不同的已发布原生观察，包含明确无人结果；`NativeInputFrames` 统计原生接纳输入，`InputFrameId` 与 canonical `FrameId` 分开保存。
Unity 的 `ResultUpdated`/显示帧率受主线程消费频率限制。三者都不能替代逐人完整骨骼帧率；1–8 人、真实双手关键点和逐人 30 FPS 的产品目标仍需单独证明。

### Android RTSP 低档

```csharp
var options = configuration.CreateOptionsForInput(InputKind.Rtsp, rtspAddress);
options.Input.RequestedWidth = 1920;
options.Input.RequestedHeight = 1080;
options.InputQuality = ModelInputQuality.Low;
options.AutoSelectRtspStream = false; // 原图模式保持填写的码流URL
options.UseModelSizedAnalysisInput = true;
yield return sdk.Initialize(options);
```

配置为 RK3588 NPU 时使用 `HumanVisionAccelerationMode.Neural` 和匹配的本地资源。Android RTSP 在 GPU 或 NPU 模型为 `512×288` 时可从同一解码帧分出预览和识别，识别提交无需等待预览发布。其他档位沿用其原有输入路径。

普通SDK RTSP原图路径不自动选择低码流，即使旧配置保留AutoSelectRtspStream也保持填写的URL。需要子码流时直接填写它的地址。Input低层显式RtspStreamSelector仍可由专门调用者探测宇视通道；该工具的正尺寸缩放能力不代表普通SDK颜色Texture会缩小。

`SelectedRtspStreamLabel` 和 `SelectedRtspStreamSize` 记录选择与探测值。`RtspDecodedInputSize` 是 Android 实际解码尺寸，预览尺寸可从 `TryGetInputFrame` 读取。分别用 `InputPublicationFps`、`AnalysisInputPublicationFps` 和 `FreshResultFps` 检查预览、识别供帧与新结果。叠画使用同帧图像，业务动作可独立消费 `ResultUpdated`。

## 主要 API

所有 API 在 Unity 主线程调用。协程需 `yield return` 或 `StartCoroutine` 执行。

| API | 合同 |
| --- | --- |
| `Initialize()` / `Initialize(options)` | 准备资源、初始化并按配置打开输入；完成后检查 `IsRunning/LastError` |
| `InitializeFromPreset(asset, kind, address)` | 从资产读取默认值，代码覆盖本次源类型/地址 |
| `StartSdk()` / `RestartSdk()` | 显式启动输入（含仅准备过 Runtime 的情况）/ 按当前配置重新预检并重建；忙时拒绝重复操作 |
| `StopSdk()` / `Shutdown()` | 关闭、等待在途资源安全退役；不删除用户物体。`Destroy(sdk.gameObject)` 或禁用总控也自动清理 |
| `Configuration` / `ActiveConfiguration` | 草稿/最近成功应用配置的副本；后者未初始化为 null，停止后可用于重启 |
| `Initialized` | 成功提交配置后回调；回调内可读取 `ActiveConfiguration`。只准备为 Ready，打开输入为 Running；打开失败不触发成功事件 |
| `TryApplyConfiguration(options)` | 异步接受请求；true 不等于启动成功，观察状态和错误 |
| `GetMaxBodies()` / `TrySetMaxBodies(n)` | 容量；开启区域时建议一次提交完整人数+区域配置 |
| `GetUsersCount()` / `IsUserDetected(index)` | 当前有效人数 / 槽位是否有人；槽位可有空缺 |
| `GetUserIdByIndex()` / `GetUserIndexById()` | 稳定身份映射；未找到为 0 / -1 |
| `TryGetJointImagePosition()` | 图像像素坐标，左上原点 |
| `TryGetJointNormalizedPosition()` | 图像归一化坐标，左上原点；已包含显示变换 |
| `TryGetJointScreenPosition()` | Unity 屏幕像素，左下原点，使用实际图像 `ScreenTarget` |
| `TryGetJointWorldPosition()` | 映射到指定平面的 Unity Vector3；**不是实测人体三维深度** |
| `CopySkeleton2DByIndex()` / `CopySkeletonWorldByIndex()` | 复制 32 个坐标、有效标志、来源信息；数组预分配至少 32 项 |
| `CopySkeletonByIndex()` | 复制完整关节结构，包括置信度、观测时间、派生标志 |
| `TryGetDirectionBetweenJoints()` / `TryGetAngleAtJoint()` | 平面关节方向和角度（度） |
| `TrySetRegions()` / `TrySetRegionsEnabled()` | 复制区域 / 显式启用；不会暗中改人数或均分 |
| `GetRegionCount()` / `TryGetRegion()` / `CopyRegions()` | 读取配置区域（左上原点，0–1） |
| `TryGetRegionOccupancy(index, out occupied)` | 返回 false 表示未知；返回 true 时 occupied 区分有人/无人 |
| `IsRegionOccupied(index)` | 只能确认是否有人；未知也返回 false |
| `GetColorImageTex()` | 三种输入共用的最新预览纹理，SDK 持有，调用方不要销毁 |
| `GetColorImageWidth/Height()` | 实际纹理尺寸；无图像为 0 |
| `TryGetInputFrame(afterId, out frame)` | 最新不同预览帧及来源身份/时间/尺寸；换源后重置 afterId=-1 |
| `InputPublicationFps` / `FreshResultFps` / `Stats` | 输入发布率 / 新结果率 / 阶段统计；不等于逐人完整骨骼 FPS |
| `TryGetRuntimeProgress(out progress)` | 查询已有原生累计计数、当前 source/generation/epoch、实际图像服务/后端及能力级别；读取不推进推理，旧 ABI 无该数据时返回 false |
| `SubmittedAnalysisInputSize` / `RtspDecodedInputSize` | 实际分析传输尺寸 / 可用的原始解码尺寸；未知尺寸为零，不以请求值或高清预览尺寸代填 |
| `State/Busy/IsInitialized/IsRunning/HasFreshResult` | 生命周期与结果时效 |
| `ResultSequence/SourceFrameId/SourceTimestampUs/ResultAgeMilliseconds` | 原始结果序号及实际来源时序；不要与 Unity 渲染帧号混淆 |

`ResultUpdated` 仅新原始结果触发，包括明确无人结果；不是每个 Unity 帧回调。
此外提供 `Initialized`、`Stopped`、`ErrorOccurred`、`UserEntered/Exited`、`RegionOccupancyChanged`。
在 `ResultUpdated` 中遍历 `0..GetMaxBodies()-1`，用 `StableTrackId` 保存身份。
骨骼复制返回 true 只表示身体可用，仍要检查每点有效标志；无效/过期身体返回 false。
图像纹理和 `TryGetBodyByIndex` 的身体对象均为借用，纹理内容会更新；跨帧保存必须自己复制。
异步骨骼可能早于当前预览画面，使用结果来源帧/时间判断，不能凭一次读取假定二者同帧。
关闭区域绑定时，占用查询描述人员槽位，不代表某个空间矩形是否有人；需要空间区域判定时先配置并启用 `RegionsEnabled`。
当前 `SupportsMetric3D=false`；可返回 Vector3 平面映射，但没有真实距离/深度承诺。

## 唯一设置样例

菜单 **HumanVision → Create SDK settings demo assets** 创建 Settings 场景、Prefab 和配置资产。
已有同名场景不覆盖用户布局。设置界面第一次启动读取总控配置；已有用户保存文件优先。三种输入继承资产图像默认值，并独立保存。Settings 的应用操作始终打开输入；只准备 Runtime 的选项用于代码初始化。
SDK 仅从资产读取一次作为默认草稿；改变项目资产后，重新进入 Play Mode 或先停止后重新赋值。
旧场景可在总控上拖入新资产。只保留 Settings 样例入口，三种输入均在同一界面切换。
兼容旧公开类型与共享输入/渲染组件；删除的是其他样例资源和菜单，不改变 V1 ABI。
日志与复制日志文件夹能力继续保留，详见 [Settings 使用](SETTINGS_DEMO.md)。
