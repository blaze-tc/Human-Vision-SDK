# Windows 独立 RTSP 视频

SDK 0.4.5 与 Input 0.1.5 已将此功能作为可选项，旧配置仍为 LegacyCpu。正式安装、已知问题与回退见[发行说明](../reports/2026-12-17-v045-release.md)。下方 RC6 归档与导入步骤仅供历史实验复现，不作为正式安装入口。

2026-12-16 本地测试用。正式包仍为 SDK 0.4.4 与 Input 0.1.4。候选包从本机带 Android GPU、RKNN 的签名归档派生，使用独立版本号，去掉原签名，没有重新签名。不要把本地候选放进发布渠道。公开包的 RKNN-OFF 配置不能代替本次基线。

## 配置与回退

Windows x64，Unity Editor 或 Player，DX11。沿用现有独立 RTSP 配置、输入地址、模型资源与标定。选择配置资产 HumanVisionSdkPreset，在 Inspector 展开“Windows 视频”，选择解码模式。“枚举本机显卡和 4K 解码能力”显示本次设备、显存、驱动和能力，手动模式从中选定一张。序列化的是设备标识，列表下标、会话 LUID 和显示名称不能持久化代替它。更换插槽或驱动后重新核实。软件适配器不参加硬解。探测值只用于筛选，必须核实实流解码和 Unity 实际采样。

旧配置缺少 WindowsVideo 字段或模式为 0 时沿用 LegacyCpu。读取不写回配置。场景引用资产优先于项目默认资产，显式初始化参数可单独覆盖。HumanVisionSettingsData.FromOptions 和 ToOptions 在 Windows 深复制该字段。程序切换不保存资产，若需跨启动保留，显式保存配置资产或沿用原设置存储。WindowsVideo.PreviewSize 只控制新模式，已有 RtspPreviewSize 和 Android 的设置不变。旧配置资产不要在非 Windows 编辑器反复重存跨平台专有字段。

| Mode | 选择与限制 |
|---|---|
| LegacyCpu | 原生旧输入库、原始预览和 20 ms 邮箱预算保护 |
| Auto | 优先与渲染设备可共享的硬解，兼容时倾向独显，集显可独立使用。允许回退时继续兼容传输，再用软解 |
| PreferDiscreteGpu / PreferIntegratedGpu | 指定类别优先。允许回退时可兼容传输、换类或软解。严格模式限本类 |
| Manual | 先按 PreferredAdapterId 精确匹配。禁止回退时，设备缺失或无法按要求共享会报错。启用回退会保留请求值 |
| Cpu | 始终使用旧库的软件解码。预览允许额外缩放，不会切换到硬解 |

同卡 DX11 才启用本实现的共享路径。Unity 在 RTX 上时，手动指定 AMD 且禁止回退，需显式关掉“GPU 纹理共享”才可走 AMD 硬解与 CPU 兼容传输。该路径没有直接跨卡共享。优先集显并允许回退时也可能使用兼容上传。关闭允许回退可用来验证实际设备，不可把 CPU 兼容传输当成共享测试。各项设置都不改变识别选项 UseWindowsCpu、AccelerationMode、模型档位、区域或人数。

Windows 预览上限有 Original、Fit1080p、Fit720p。按比例缩小，输入较小时不放大，匹配拍照期间等待原画更新。上限不能节省 4K 解码或分析的开销。LegacyCpu 按旧语义处理。Cpu 或硬解兼容传输可含整图上传和显示侧缩放。共享路径在原生 GPU 侧缩放。

运行中在总控查看“Windows 视频请求”和实测信息。更改资产后点击“重新初始化并应用配置资产的视频选项”。切换会停止原输入并初始化新会话，有短暂空窗，宜在准备阶段执行。初始化失败时尝试重建上一次可用配置，恢复也可能因源离线失败。核实错误、状态与新的 session 后再开始业务。不要在 Update 每帧调用。

## 可运行示例

将文件保存为 WindowsVideoExample.cs，挂到已配置独立 RTSP 的 HumanVisionSdk 所在对象。按项目原有方式启动 SDK，启动完成后从该组件的菜单执行。手动模式先执行“枚举”，把目标行的 ID 填进 adapterId。若 Unity 运行于另一张卡，按上文决定是否关闭 share。示例只更新视频配置。适用于有该候选包的项目。

~~~csharp
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using System.Collections;
using HumanVision;
using UnityEngine;

[RequireComponent(typeof(HumanVisionSdk))]
public sealed class WindowsVideoExample : MonoBehaviour
{
    [SerializeField] private string adapterId;
    [SerializeField] private bool share = true;
    [SerializeField] private HumanVisionRtspPreviewSize size = HumanVisionRtspPreviewSize.Original;

    [ContextMenu("枚举")]
    public void ListAdapters()
    {
        foreach (WindowsVideoAdapter device in WindowsVideoSettings.EnumerateAdapters())
        {
            Debug.Log($"{device.Id}  {device.Name}  {device.DeviceType}  {device.RendererMatch}");
        }
    }

    [ContextMenu("自动")]
    public void UseAuto() => Apply(WindowsVideoAccelerationMode.Auto);

    [ContextMenu("优先独显")]
    public void PreferDiscrete() => Apply(WindowsVideoAccelerationMode.PreferDiscreteGpu);

    [ContextMenu("优先集显")]
    public void PreferIntegrated() => Apply(WindowsVideoAccelerationMode.PreferIntegratedGpu);

    [ContextMenu("手动严格")]
    public void SelectAdapter() => Apply(WindowsVideoAccelerationMode.Manual);

    [ContextMenu("强制 CPU")]
    public void ForceCpu() => Apply(WindowsVideoAccelerationMode.Cpu);

    [ContextMenu("旧版兼容")]
    public void UseLegacy() => Apply(WindowsVideoAccelerationMode.LegacyCpu);

    private void Apply(WindowsVideoAccelerationMode mode)
    {
        HumanVisionSdk sdk = GetComponent<HumanVisionSdk>();
        if (!Application.isPlaying || !sdk.IsRunning || sdk.Busy) return;
        if (mode == WindowsVideoAccelerationMode.Manual && string.IsNullOrWhiteSpace(adapterId))
        {
            Debug.LogError("先枚举并填写设备标识。");
            return;
        }

        var requested = new WindowsVideoSettings
        {
            Mode = mode,
            PreferredAdapterId = adapterId,
            EnableGpuTextureSharing = share,
            AllowHardwareFallback = mode != WindowsVideoAccelerationMode.Manual,
            PreviewSize = size
        };
        StartCoroutine(SwitchAndInspect(sdk, requested));
    }

    private IEnumerator SwitchAndInspect(HumanVisionSdk sdk, WindowsVideoSettings requested)
    {
        yield return sdk.SwitchWindowsVideo(requested);
        Debug.Log($"运行 {sdk.IsRunning}  {sdk.WindowsVideoDiagnostics}");
    }
}
#endif
~~~

首次初始化时可直接在已有 HumanVisionSdkOptions 上设置 options.WindowsVideo.Mode = WindowsVideoAccelerationMode.Auto，再按原流程 yield return sdk.Initialize(options)。确保 SourceKind 为 InputKind.Rtsp，ExecutionPolicy 为 HumanVisionExecutionPolicy.IndependentRequired，已设置有效的 Input.RtspUrl。地址按原项目安全配置，不打印凭据。设置文件、预设和程序显式参数应由应用选择一个启动来源。

## 数据流和观测

原路径为单路 RTSP、FFmpeg CPU 解码、原生 RGBA、分析提交、PreviewMailbox、CPU 复制与 Unity 纹理上传。原生预览复制耗时超过 20 ms 时限频，三次合格采样恢复。阈值和恢复规则未调。高游戏 FPS 可能伴随预览降到 1 Hz。每帧 3840×2160 RGBA8 占 31.64 MiB，25 次每秒的单次传输即 791.02 MiB/s。

新增库通过插件边界接入原生独立输入，连接、源帧和识别只有一份。C ABI V1 不扩字段。SDK 静态源码保留正式版版本常量，打候选包时在内存中写入候选常量及依赖版本。原生控制器通过扩展模块的私有会话标识接管 RTSP，实际地址仅留在会话中。Windows 扩展未启用时不加载该库。Android 不编译 Windows 平台入口。

- DXGI 枚举和 D3D11 视频能力探测后，在选定适配器独立设备上做 FFmpeg D3D11VA 解码。只对已验证的硬件帧宣称硬解。测试格式包括 AVC、HEVC 与 HEVC Main10。支持取决于驱动、尺寸、位深和实流。暂未提供 DX12、Vulkan 或跨适配器直接共享。
- 同卡显示分支用 GPU 拷贝解码表面，计算着色器完成 YUV 转色、方向处理和预览缩放，复用共享纹理。原画 7 个 RGBA 槽约 221.5 MiB，另有中间纹理、解码池和驱动开销。Unity 6 使用 SRV，旧 Unity 用 ID3D11Texture2D。线性空间旧引擎多一次 GPU CopyResource。通过查询和渲染事件回收，生产者或渲染者尚未完成时不覆写槽，不在主线程等推理。无空槽跳过显示并计数。不要恢复跨设备阻塞式 keyed mutex。
- 分析保留原模型和原生 RGBA 提交。通过 av_hwframe_transfer_data 读回 NV12 或 P010 后做既有颜色与预处理。4K 8 位约 11.87 MiB/帧、296.63 MiB/s，10 位约 23.73 MiB/帧、593.26 MiB/s，不含行对齐和后续转换。共享路径消除额外整幅 RGBA 预览往返，分析读回仍在。兼容传输还有 CPU 翻转与 Unity 上传。DirectML 的实际物理适配器若无身份信息，一律记为未知。
- 按 session、generation、epoch 和 sequence 验证帧。匹配照片同时核对原始尺寸，缩放切回原图时排除旧小图。预览时序与识别新结果时序分别观测。断流、换源或故障后核对新代号。读取 WindowsVideoDiagnostics 和 [HVWin] 只需低频采样，不要放进每帧字符串热路径。

| 判断 | 证据 |
|---|---|
| 硬解 | adapter、name、codec、bits、source、generation、packets、decoded 和 hw_frames 同时看。实际帧递增才算 |
| 直接共享 | same=yes、transfer=event-shared、gpu_published、delivered、renderer_completed 递增，preview_cpu_bytes 和 compat_upload_bytes 不增长，另核实 Unity 采样内容随帧更新 |
| 兼容传输 | transfer=cpu。分别看 preview_cpu_bytes、compat_upload_bytes、readback_us 与原因 reason |
| 拥塞 | no_slot、producer_busy、superseded、pending_polls 为累计值或查询次数，不能直接认定冻结。结合当前预览 FPS、延迟和图像检查 |
| 端到端 | decode_to_delivery_us 只到 Unity 取帧，未测相机曝光至屏幕出光。dispatch_cpu_us 只计 CPU 提交，不能解释为 GPU 耗时。没有 PDH 实例或传感器时填未知 |

## 复现候选与恢复

使用 64 位 Windows、Visual Studio MSVC 14.44、CMake、Ninja、Unity 6000.7.0f1 的 Data/PluginAPI、FFmpeg 7.1 对应头文件、Vulkan 测试头文件及与签名包一致的 FFmpeg DLL。脚本默认本机缓存路径，可传 -VisualStudio、-UnityData、-FfmpegHeaders 和 -VulkanHeaders。Vulkan 头根目录应包含 vulkan/vulkan_android.h。用新目录全量构建，发布 ABI 和 Android 库均不替换。若工具链时间戳不同，重编的二进制摘要不一定与已有归档相同。新实验另选修订号和空输出目录。

设置 HV_GAME_WORKSPACE 为测试工作区、HV_GAME_PROJECT 为测试工程绝对路径，在 SDK 根目录执行。安装与恢复命令分别用于两次关闭编辑器后的操作，确认业务工程无未保存改动、构建工具和回调均已停止。示例以独立的新实验编号 100 为例，验证已有候选可直接把 $out 指到 .codex\winvideo-1216\rc6 并跳过构建和打包。

~~~powershell
$business = $env:HV_GAME_WORKSPACE
$game = $env:HV_GAME_PROJECT
$out = '.codex\winvideo-local100\packages'
$receipt = Join-Path $business '.codex\winvideo-local100\backup'
powershell.exe -NoProfile -File tools/package/build_windows_video_candidate.ps1 -BuildName winvideo-local100
if ($LASTEXITCODE) { throw 'Native build failed' }
py -3 -B tools/package/windows_video_candidate.py --original "$game\Tools" --dll .codex\winvideo-local100\native\humanvision_winvideo.dll --output $out --revision 100
if ($LASTEXITCODE) { throw 'Package failed' }
py -3 -B tools/package/windows_video_candidate.py --output $out
~~~

1. 核对签名基线及本地归档摘要。关闭 Unity 后执行下方安装命令。脚本只替换 manifest 的两个本地依赖并保存原字节。启动同一工程，用 DX11，等 UPM 完成解析，检查日志和 PackageInfo，再执行第二行校验。不要向 PackageCache 复制 DLL。

~~~powershell
py -3 -B tools/package/install_windows_video_candidate.py install --project $game --output $out --backup $receipt
py -3 -B tools/package/windows_video_candidate.py --output $out --project $game
~~~

2. 要临时恢复视频行为，选 LegacyCpu 重新初始化。要恢复签名版本，退出 Play，等待资源释放，按原始摘要核对配置和场景，关闭 Unity。从同一目录执行还原。检测到外部改动时保留现场，先对比备份，不能强制覆盖。重新打开工程等解析后执行两项正式校验。第二个工具会比较其自身所在源码树、包、索引和安装文件。必须使用与正式包一致的发布源码。开发树改动过预览代码时直接执行会报出差异，不要修改散列预期。

~~~powershell
py -3 -B tools/package/install_windows_video_candidate.py restore --project $game --backup $receipt
py -3 -B ".codex\release-044-final\跨栏升级\verify_hurdle.py" --project $game
$releaseSource = '.codex\winvideo-1216\baseline-f948913-blobs'
py -3 -B "$releaseSource\tools\package\check_preview_upgrade.py" --project $game
~~~

3. 上例使用本机发布提交 f948913ea26878f9035c99f38cb94a4a2a86596a 的 Git 原始对象快照，由 .codex/winvideo-1216/release-source.py 提取。其他环境使用同一提交的未修改发布源码，核对换行和文件散列。对照备份检查正式包、manifest、锁文件、实际加载路径、场景、字体、调试配置、Addressables 链接文件和 meta。另查停止后的解码会话、外部纹理与未完成引用。两项包校验只覆盖本身检查内容。严禁将本轮 RC1 至 RC5 作为回滚版本。

## 相关源码

Unity 端的权威源码在 unity/HumanVisionDemo/Assets/HumanVision，按 [Unity 接口维护约定](UNITY_STABLE_API.md) 同步到 upm/com.blazetc.humanvision。Demo 对应 Runtime/Demo，Editor 与 Tests 对应各自同名目录。改动后在 SDK 根运行 `py -3 -B -m unittest discover -s tests/reference -p test_unity_gpu_scheduling.py -v`。独立验证源码工程时还需装入配套 Input 包和 SDK 的 Runtime/Plugins，预览测试要用原生时钟。

- native/input/src/windows 下的 adapters.cpp 和 video_policy.h 负责枚举与选择，decoder.cpp、convert.cpp、video.h 和 bridge.cpp 分别负责解码、转色、状态及 Unity 接口。native/input/include/humanvision_winvideo.h 定义独立 API。
- native/input/CMakeLists.txt 构建可选目标。input_internal.h、input_session.cpp 和 ffmpeg_rtsp_demux.cpp 仅在对应宏下启用新分支。tests/input/test_windows_video_policy.cpp 与 windows_video_smoke.cpp 覆盖策略及实流。
- SDK 的 WindowsVideoSettings、两份 Inspector、自定义绘制器、Options、Preset 和 SettingsData 管理配置。HumanVisionSdk 与 HumanVisionNativeFrameSource 负责启动、匹配和清理。WindowsVideoTests 覆盖兼容和序列化。
- tools/package 下三个 Windows 视频脚本分别完成全新构建、内存生成候选及校验、离线切换及恢复。tests/architecture 下 ncnn_producer_wait 补齐测试依赖，两个 Android 工具链测试支持用 HV_ANDROID_NDK 指定原固定版本位置，不修改生产 NCNN。详见[本轮实测与放行风险](../reports/2026-12-16-windows-rtsp.md)。
