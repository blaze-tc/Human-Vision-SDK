# Android 独立 RTSP 的 Vulkan 预览分辨率与回归验证

2026-12-15 · 本地开发验证，基于 `1f97db8`。不变更版本、原生 V1 接口、原生发布库、已发布签名或客户工程。

## 如何使用

针对使用独立输入的 Android 工程，在现有 RTSP 配置上设置，随后按宿主原有流程重新初始化。也可在 SDK Preset 的 RTSP 设置中选档。热切换不能直接改 `ActiveConfiguration`，该属性返回副本。

```csharp
options.SourceKind = InputKind.Rtsp;
options.ExecutionPolicy = HumanVisionExecutionPolicy.IndependentRequired;
options.OpenInputOnInitialize = true;
options.PreviewEnabled = true;
options.RtspPreviewSize = HumanVisionRtspPreviewSize.Fit1080p;
```

| 设置 | 3840×2160 输入的彩色纹理 | 单帧 RGBA8 有效数据 | 相对原画少写的目标像素 |
|---|---:|---:|---:|
| `Original`（缺省值 0） | 3840×2160 | 31.64 MiB | 0% |
| `Fit1080p` | 1920×1080 | 7.91 MiB | 75% |
| `Fit720p` | 1280×720 | 3.52 MiB | 88.89% |

以上按可见宽高计算，未计对齐、临时纹理、读写次数或其他分支。保持宽高比，不放大小画面。旧版预设和设置文件没有该字段时继续输出原画。关闭 `PreviewEnabled` 后，独立 RTSP 仍可继续识别，SDK 不提供这路彩色纹理，也不会自动将模型分析图作为 Unity 的摄像机画面。需要 4K 同帧照片或头像裁剪时保留 `Original`。从预览纹理取图的照片和头像会随预览一起降低分辨率。

### 实际控制点

- `HumanVisionSdkOptions.RtspPreviewSize` 经过设置序列化、初始化和 `HumanVisionNativeFrameSource.ConfigureLive`，进入已有的 `RuntimeLiveConfigNative.MaxWidth/MaxHeight`。历史实现对预览传入 0、0。`Input.RequestedWidth/Height` 和 `UseModelSizedAnalysisInput` 仍独立控制分析输入的选择，模型档位不变。仅在 Android 独立 RTSP 路径生效。兼容输入、Windows、其他输入源保持原行为。
- `native/input/src/android/native_vulkan_image_service.cpp` 用 `FitNativeLive` 计算目标尺寸，按槽位退役状态调用 `PrepareLive`。`native_vulkan_context.cpp` 的 `RecordOutput` 用目标宽高发起转换和后续拷贝。`input_yuv_to_rgba.comp` 按目标像素中心从解码图采样，直接写小尺寸 RGBA。没有增加全尺寸转换后再缩小的渲染步骤。
- URL 和 MediaCodec 解码尺寸保持原样。4K 输入仍解码为 4K。缩小的部分包括预览采样、写出和后续纹理处理。不能将像素数的下降换算为硬解、骨骼或 Unity 帧率的提升。
- Rockchip MPP 的 [RK3588 映射](https://github.com/rockchip-linux/mpp/blob/9b56348cc61393c84662e6d6dd78feae67773a36/osal/mpp_soc.c#L985-L997) 和 [硬件能力表](https://github.com/rockchip-linux/mpp/blob/9b56348cc61393c84662e6d6dd78feae67773a36/osal/mpp_soc.c#L338-L353) 标有降采样能力。其 [VDPU382 缩略图实现](https://github.com/rockchip-linux/mpp/blob/9b56348cc61393c84662e6d6dd78feae67773a36/mpp/hal/rkdec/common/vdpu382_com.c#L190-L214) 展示了半宽半高的附加输出。该信息不足以证明客户固件通过 Android MediaCodec 开放了任意 1080p、720p 输出，也没有表明 4K 码流可以省去原尺寸参考帧的重建。本改动未调用这些厂商接口。

## 客户日志和版本对照

对较完整的 `导出 B` 按会话逐份解析。比较 `[presented.frame]` 的有效彩色帧时要求来源、代次及尺寸一致，空画面会中断比较。判定旧图伴随骨骼前进时还要求来源时间戳一致。统计区间要求两端都已启用预览，同源同代、计数未重置并且都有相应字段。统计记录的采样间隔不能直接当作 Unity 帧间隔。

| 版本和会话 | 观测 | 证据含义 |
|---|---|---|
| 0.4.1，8 个会话中的 3 个 4K 会话 | `030630`、`063352`、`082343` 分别有 9、7、97 条可见记录，各自相邻的 8、6、96 次比较全部前进 | 同一批客户日志有 4K 正常对照。其他 5 个会话是 1080p，不合并推算帧率 |
| 0.4.3，`073116` 和 `080918` | 画面分别停在 60 和 59。骨骼来源分别从 369 到 418、104 到 266。1 次及 3 次连续比较命中旧图 | 日志捕捉到了超时隐藏之前的画面停滞。59 和 60 仅是观测值 |
| 0.4.3，`073217` | 1078.528 秒内 508/508 个统计区间两端都超时，原生 Live 计数仍增加。解码 +26964，原生预览和分析各 +26942，原生新结果 +18704。537 条呈现均为空 | 解码约 25.00 次/秒，两路发布各约 24.98 次/秒，新结果约 17.34 次/秒，包含无人结果。故障落在原生发布之后、Unity 消费者交付新纹理之前 |
| 0.4.3，`072456` 和 `075107` | 分别 10、2 条空画面，无同样的持续超时证据 | 单独出现空帧不判定为此故障 |

**版本变化。** 对比 `v0.4.1`、`v0.4.2` 和 `v0.4.3` 的 `NativeLiveFrameConsumer.cs`。`567a77c` 对应的 0.4.2 引入了采样提交的帧末依赖。当仍需提交时，`PumpNativeFrames` 可以停止推进。0.4.3 保留了这一条件。`b75fbd0` 又调整了竞争和围栏处理。没有 0.4.2 的客户会话，不能把引入风险的版本当作客户首次复现的版本。

**已验证的缺陷。** 原实现遇到持续缺帧末、帧末提交拒绝或返回 Retry 时都能停更。`029de4f` 在确认渲染推进后补交，`1f97db8` 在有空闲纹理时继续推进，仍须匹配完成凭据并结束拷贝才归还。参见[故障注入与初次修复](2026-12-15-rtsp-preview-sampling.md)和[后续节奏验证](2026-12-15-rtsp-preview-cadence.md)。本次尺寸控制没有改动采样提交、回收、超时和分析调度。即使新配置始终为原画，以上同步修复也独立生效。

**旧日志的盲区。** 旧错误只记录末次发布超时，不能分辨哪一次回调未到、提交被拒还是返回 Retry。新版 `RuntimeDiagnostics` 在宿主已有统计记录中提供 `[HVLive]`。对照 `decoded`、`preview`、`limit` 核对尺寸，对照 `sourceLivePublished` 和 `polls/published/last` 判断生产、轮询和交付。连续采样 `missedTail/submitBusy/retry/deferred/recovered` 以及 `pendingMs/copyHeld/returning` 区分阻塞环节。`wait` 是观测到的等待状态，长时间未更新按 2 秒诊断阈值归类，独立于安全超时。`render` 表示未观测到渲染推进，`submit/retry/completion` 表示提交被拒、需要重试或等待凭据，`copy/return` 表示拷贝或归还占用，`poll` 表示未见新发布且没有更具体的阻塞证据。初始化另有 `attaching/attachFailed/geometry/bind/firstFrame` 状态。读取快照不借用纹理，不改变所有权。仅凭单个等待状态不推断驱动内部行为。

## 性能证据与限制

### Windows Vulkan 单项实验

在 RTSP Server 上读取 `Exercise-11-2.mp4` 的 3840×2160 帧，先解出一帧 NV12，再作为 Vulkan 两平面图像上传。使用仓库同一份 `native/input/shaders/input_yuv_to_rgba.comp`，线性 YCbCr 采样，完整视野，输出 RGBA8。RTX 2060 上预热后按原画、1080p、720p、720p、1080p、原画顺序重复 36 组，每档每组两批、每批 12 次。以 Vulkan 时间戳计时，转换后回读三张纹理，逐像素检查 Alpha 为 255，每档亮度范围 0 至 255，平均 RGB 通道值接近。

| 输出 | 次数 | GPU 中位数 | GPU P95 | 中位数较 4K 下降 |
|---|---:|---:|---:|---:|
| 3840×2160 | 864 | 255.17 µs | 277.92 µs | 基线 |
| 1920×1080 | 864 | 83.42 µs | 89.57 µs | 67.3% |
| 1280×720 | 864 | 70.66 µs | 76.64 µs | 72.3% |

复用同一输入帧，计时范围为 GPU 着色器派发，未包含 RTSP、硬解、Android 外部图像导入、跨纹理复制、Unity 呈现和推理。只证明该台桌面 GPU 上目标尺寸缩小时这项工作减少。1080p 在本实验中已取得大部分降幅，可作为真机首个对照档。手机和 RK3588 的 GPU、驱动、带宽和推理设备各不相同，两者都需要独立基线。

### Android 验收状态

从已开启的 `Human-Vision-SDK-Test` 复制 Assets、Packages、ProjectSettings 到 SDK 根目录下的 `.codex` 隔离工程。沿用 Runtime Prefab Acceptance 场景和 URP，按锁文件取所需依赖。旧测试工程引用的是集成版。公共主包不含该场景校验所需的全部本地配置，首次构建因此失败。用既有本地 Android 完整配套资源和当前托管源码重新构建。原工程 251 个文件的 SHA-256 复核一致。未覆盖已有应用。

Unity 6000.7.0f1、IL2CPP、arm64、Vulkan。普通测试 APK 和带时间戳的测试 APK 均构建成功。核对 APK 中 Input 及主库的 ELF `.text`，分别与对应输入库一致。仅计时版 Input 以 `HV_STAGE0_TRACE=ON` 单独编译。两个 APK 都只供本机验收，均未进入发行包。

| 本地文件 | SHA-256 |
|---|---|
| `device3.apk` | `490993cb230bcf1daa8680b66eaa617dedbd1d6b47fb4e3e0e93843958e4f004` |
| `perftime.apk` | `953f371ea0308b05a92797eae98e445d7d66eb449cb8980e6539d9755a7a403f` |

一加 9 Pro（LE2120，Android 14，Adreno 660）首次安装时 ADB 中断，恢复在线后通过 USB 转发读取 `Exercise-11-2.mp4`，测试应用用独立包名。日志确认使用 `c2.qti.avc.decoder`、`native-vulkan` 和 `android-ncnn-vulkan`。屏幕 2412×1080。没有修改客户摄像机或码流。

### 一加 9 Pro 无计时版本

每档两个独立窗口，共约 48 秒，频率按总增量除以实际窗口总时长。Unity 更新按每次协程恢复计数，预览按 Sample 取到的不同 `input.FrameId` 计数。原生新结果含无人结果，有骨骼的新结果要求序号更新且有可见关节。均不代表屏幕实际扫描次数、单人骨骼帧率或识别准确率。四个区域中各轮最多实测到 3 人。

| 预览上限 | 解码/秒 | 原生预览及分析各自/秒 | Unity 更新/秒 | Unity 预览新帧/秒 | 原生新结果/秒 | 含可见骨骼的新结果/秒 |
|---|---:|---:|---:|---:|---:|---:|
| 原画 | 25.01 | 25.01 | 34.10 | 13.37 | 18.16 | 12.66 |
| 1080p | 24.97 | 24.95 | 57.08 | 20.08 | 19.66 | 13.62 |
| 720p | 24.99 | 24.99 | 59.29 | 22.35 | 19.28 | 13.47 |

| 轮次 | 纹理 | Unity 更新/秒 | Unity 间隔 P95 / P99（ms） | 预览新帧间隔 P95 / 最大（ms） | 结果帧龄 P50 / P95（ms） |
|---|---|---:|---:|---:|---:|
| 1 | 4K | 37.75 | 48.29 / 54.03 | 119.50 / 145.53 | 89.57 / 127.78 |
| 2 | 1080p | 59.91 | 18.69 / 19.85 | 97.02 / 123.52 | 76.77 / 100.05 |
| 3 | 720p | 60.05 | 18.70 / 19.80 | 83.58 / 132.97 | 77.60 / 105.62 |
| 4 | 720p | 58.53 | 19.36 / 21.15 | 74.58 / 101.73 | 80.48 / 107.66 |
| 5 | 1080p | 54.26 | 20.85 / 24.44 | 90.69 / 134.49 | 77.13 / 103.31 |
| 6 | 4K | 30.46 | 55.51 / 59.03 | 141.19 / 186.45 | 96.19 / 135.13 |

1080p 相比原画，Unity 更新率提高 67.4%，预览新帧率提高 50.2%，原生新结果率提高 8.3%。720p 分别提高 73.8%、67.2%、6.2%。在这两轮样本中 720p 没有进一步提高新识别结果率。首末两轮 4K 的差异反映了运行顺序和设备状态的影响。电池温度从 28.5°C 升到 35.7°C，系统报告的热状态为 0，不能排除芯片调频。优先试 1080p，极端注重预览流畅度时可用 720p，必须保留原图细节时仍用原画。

六轮解码均为 3840×2160，分析 640×360，模型 640×384。Unity 实际取得的纹理、原生预览尺寸、`limit` 一致。采样窗口没有输入空帧、错尺寸或错代次、帧号倒退、原生 Live 槽位丢帧和运行错误。六张 PNG 均核对了来源、代次、图像与结果帧号、实际尺寸、CRC 和拍照后继续出帧。所有窗口结束快照均为 `wait=none`，`missedTail/submitBusy/retry` 均为零。出现过短暂的归还忙，六次快照中均未遗留待归还槽位。手机没有触发客户原来的永久停更故障，受控回归测试单独覆盖该缺陷。

**验收口径。** 固定同一条 4K H.264 25 Hz 流、四分区、GPU 中档、独立输入、目标 60 Hz。普通包顺序 012210，计时包反向 210012，数字对应枚举值。每轮独立启动，预热 8 秒后采样 24 秒，窗口外拍同帧照片，关闭后重新打开。用 `TryGetSourceProgress`、实际纹理、`RuntimeDiagnostics` 三方核对尺寸。解码应始终是 3840×2160，分析输入和模型尺寸应与原画组相同。分别看解码、预览发布、唯一显示帧、原生新结果、有骨骼的结果、帧龄和 Unity 更新间隔 P95/P99。每轮检查来源、代次、旧帧倒退、超时和照片结果。GPU 计时仅对同时处理预览和分析的样本（`aux=3`）做同口径对照，`gpu_live_ns` 含复制，减去 `gpu_live_copy_ns` 可估算转换和相关同步时间。没有有效 GPU 时间戳时记为缺失。RK3588 仍需以客户的 NPU 中档、四人和正式宿主复测。

### 一加 9 Pro 计时版本

从 Input 的 Vulkan 查询池取硬件时间戳，以每轮标记的开始、结束时间切出稳定区间。6 轮共 3603 帧，全部为分析和预览同批（`aux=3`）。6 次启用 GPU 时间戳均成功，缺失计时为 0，`trace_lost` 记录的丢失数为 0。下表均为每帧毫秒，先对每帧做减法再计算分位数，各列分位数不能直接相加。

| 目标纹理 | 有效样本 | 转换及相关同步 P50 / P95 | 拷贝段 P50 | 预览合计 P50 / P95 | 分析段 P50 | 两路 GPU 总计 P50 |
|---|---:|---:|---:|---:|---:|---:|
| 4K | 1202 | 1.7478 / 3.2989 | 0.9594 | 2.7107 / 4.7719 | 0.2024 | 2.9128 |
| 1080p | 1200 | 0.4448 / 0.4966 | 0.2017 | 0.6512 / 0.7173 | 0.1801 | 0.8347 |
| 720p | 1201 | 0.2310 / 0.2490 | 0.0871 | 0.3174 / 0.3509 | 0.1801 | 0.4980 |

相对原画，1080p 与 720p 的转换及相关同步中位耗时分别下降 74.6%、86.8%，含拷贝的预览中位耗时分别下降 76.0%、88.3%。这部分计时不含硬解、Unity 另一次采样或完整游戏渲染。不能用省出的单项毫秒直接解释 Unity 整帧的全部差值。

计时版顺序为 720p、1080p、4K、4K、1080p、720p。计时版开始与结束时电池温度为 35.7°C 和 40.2°C，热状态在第 2 轮结束附近从 0 上升到 3。第 3 至 6 轮在热状态 3 下，预览 GPU 中位耗时依次为 2.6802、2.7495、0.6565、0.3228 ms，Unity 更新为 28.92、27.72、49.15、49.81 次/秒。原生新结果为 17.90、15.17、18.66、17.78 次/秒。升温后降低分辨率仍有明显收益，无法保证稳定 60 次更新。没有合并两份 APK 的运行率。设备在测试结束后回到热状态 0。

**回归复核。** 两个包共 12 次开关流与同帧拍照，12 个窗口共解码 7203 帧。同一素材在每次连接后从头播放，不能要求所有照片哈希互不相同。实际有 8 组不同的尺寸和帧号，4 组跨包重复组合对应的 PNG 逐字节相同。12 张均通过尺寸、文件 CRC、来源代次和输入帧号等于结果帧号的检查，拍照后预览均继续推进。两次完整运行的 Sample 诊断文件中实际落盘 399 条 `[HVLive]`，其中 396 条为 `wait=none`，1 条等待几何信息，2 条等待首帧，无 `Live preview stopped advancing.`。验收窗口无错代、帧号倒退、空帧、Live 丢帧和运行错误。测试结束后已卸载本次专用应用并撤销端口 18554 的转发，未替换原测试应用。

此手机使用 GPU 推理，客户 RK3588 使用 NPU，不能按同一百分比估计游戏或骨骼表现。尚未覆盖客户板卡、整场游戏、四人全程同时可见、长时温升、实际客户头像流程和实地网络断开重连。

## 回归结果与命令

- 尺寸选项与接入测试在旧实现中 2 项失败，等待状态断言 14 项失败。修复后 Unity 定向 118/118，单独安装 Input 的 EditMode 131/131、PlayMode 18/18，均无跳过。双包导入后的 Android Player 编译验证覆盖 HumanVision.Input、HumanVision.Runtime 和 HumanVision.Demo。
- 原生 18/18，覆盖 4K 到两档、非 16:9、旋转、小图不放大和槽位生命周期。打包 73/73（含预览升级 10 项）、导出 9/9、GPU 调度 4/4、提交 2/2、现场日志 7/7。旧配置、重复附加、设置往返、同版本旧缓存和双包不配套纳入测试。
- `release-043-authority.json` 对新字节按预期返回失败。本地开发清单校验 779 个文件、418 个 GUID、8 个 Android 库、9 个 Windows 库和 32 个运行时索引文件。本地未签名归档、导入后缓存、独立 Input、离线消费者和正式源码逐项复核。首次历史对照缺 `original.cs`，从 `v0.4.3` 读取原文件、与旧缓存逐字节核对后重跑通过。旧发行物哈希不变。下一版遵守[双包升级检查](../maintenance/RELEASE_GUIDE.md#rtsp-预览升级检查)。
- 公共 API、架构和文档、组件目录、检出换行检查通过。根目录缺少被忽略的 512×288 模型，沿用隔离副本检查，先比对源文件，再校验本机模型与 manifest 哈希。未向源码或发行物添加模型。

以下在 SDK 根目录执行。`$w` 和 `$p` 指向这次会话保留的本地验证目录，脚本与二进制均不进入 Git。Unity 批处理使用独立工程，每次运行需要新日志名。脚本输出中的 `distribution_qualified` 和 `hardware_fps_acceptance` 均为 false。

```powershell
$w = (Resolve-Path .codex/preview-sync-20261215).Path
$p = "$w/preview-size"
$unity = $env:UNITY_EDITOR_PATH
$env:ANDROID_HOME = "$unity/Data/PlaybackEngines/AndroidPlayer/SDK"
$env:HV_ANDROID_NDK = "$unity/Data/PlaybackEngines/AndroidPlayer/NDK"
$env:TEMP = $env:TMP = "$w/tmp"
$env:HV_INPUT_TEST_VIDEO = "$w/rtsp/fixture.mp4"
$env:DOTNET_CLI_HOME = "$w/dotnet"
$env:NUGET_PACKAGES = "$w/nuget"
$env:NuGetAudit = 'false'
& "$w/unity.ps1" SDKFocused limit-green EditMode 'NativeLiveAttachmentTests;NativePreviewOwnershipTests;PresentationPoseHistoryTests;HumanVisionIndependentRuntimeTests;NativeLiveFrameConsumerTests'
& "$w/native.ps1"
py -3 -B -m unittest discover -s tools/package -p test_preview_upgrade.py -v
py -3 -B tests/reference/test_rtsp_preview_log.py -v
py -3 -B tools/test/analyze_rtsp_preview_log.py "$session/diagnostics-0.log"
py -3 -B tests/reference/test_unity_gpu_scheduling.py -v
py -3 -B tools/package/package_release_snapshot.py --authority tools/package/release-043-authority.json --verify-only
& "$p/package.ps1"
& "$p/full-regression.ps1"
py -3 -B tools/package/check_preview_upgrade.py --project "$p/Installed"
py -3 -B "$w/prove.py" "$p"
py -3 -B "$w/arch.py" "$p"
```

`$session` 是单个现场会话的目录。旧发行清单的拒绝是负向检查，`package.ps1` 仅调用本地清单的验证和未签名输出。分阶段构建时先准备普通版，在构建完成后另行注入本地计时库。桌面实验的逐次时间戳在 `$p/vk/gpu.csv`。

```powershell
& "$env:HV_ANDROID_NDK/shader-tools/windows-x86_64/glslc.exe" --target-env=vulkan1.1 -O native/input/shaders/input_yuv_to_rgba.comp -o "$p/vk/live.spv"
ffmpeg.exe -loglevel error -threads 2 -rtsp_transport tcp -timeout 8000000 -i rtsp://127.0.0.1:554/Exercise-11-2.mp4 -an -frames:v 1 -pix_fmt nv12 -f rawvideo -y "$p/vk/source.nv12"
& "$p/vk-run.ps1"
py -3 -B "$p/board.py"
& "$p/build.ps1" device3
& "$p/trace26.ps1"
py -3 -B "$p/trace-apk.py"
& "$p/build.ps1" perftime
& "$env:ANDROID_HOME/platform-tools/adb.exe" devices -l
```

真机数据保留在 `$p`。普通版和计时版分别使用 `py -3 -B "$p/device.py" device3 real5 012210` 和 `py -3 -B "$p/device.py" perftime traced1 210012`，使用本机指定手机、专用应用及独立的 USB 反向端口。以下命令只复核已拉回的文件，不安装应用。

```powershell
py -3 -B "$p/measure.py" real5
py -3 -B "$p/measure.py" traced1 trace.csv
py -3 -B "$p/summarize.py"
py -3 -B "$p/verify_photos.py" photos-all real5 traced1
```
