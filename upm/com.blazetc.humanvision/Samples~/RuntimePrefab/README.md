# Runtime Prefab Acceptance

请使用同一套发行包中的 Human Vision SDK 和 Input。在 Unity Package Manager 的 **Human Vision SDK → Samples** 导入 **Runtime Prefab Acceptance**，打开 `RuntimePrefabAcceptance.unity`。离线安装后，在 `Assets/HumanVision/Samples/RuntimePrefab` 打开同一场景。

## 连接和使用

1. 进入 Play Mode，等模型和后端检查结束。点击左侧「输入连接」。
2. **RTSP** 填写设备可访问的完整地址，按需选择 TCP、镜像和执行方式。Unity 或 Android 上的 `localhost` 指运行 Demo 的设备本身。独立执行仅用于 RTSP，具体能力以平台和安装资源为准。
3. **本地相机** 刷新并选择 WebCamTexture 设备，设置请求宽高、帧率及镜像。Android 需要相机权限，实际采集规格由设备协商。
4. 点击「应用并连接」。成功后在当前应用保存输入配置。取消弹窗会继续当前会话。分享诊断时使用导出的 JSONL，该应用保存的输入配置可能含相机地址和认证信息。
5. 在左侧选择可用的 CPU、GPU、NPU 和模型档位。Android 构建使用 ARM64、IL2CPP、Vulkan，RTSP 构建将 Internet Access 设为 Require。RK3588 NPU 还需要配套的本地资源和双模式构建。以日志的实际后端、Profile 和输入状态为准。

「识别与显示设置」可编辑人数、区域、置信度、结果时效、预览及 Unity 限帧。「一键测试」重新连接当前输入，等取得有效结果后记录 180 秒。结束时导出 JSONL，分别记录解码、预览、推理和有效骨骼。

## 拖动识别区域

在「识别与显示设置」中启用识别区域。直接拖动预览中的彩色框可以移动区域，拖动右下角的手柄可改变宽高。初始等分的区域已铺满画面，需要先缩小再移动。松手后一次应用，框重叠时会还原。按 Esc 取消本次拖动。全屏裁切挡住边角时先选择「恢复等比」。

调整后打开「识别与显示设置」可核对坐标，使用保存功能保留设置。调整不会自动保存连接地址。人数上限变化时按新人数重新均分。

## 预览、点线与日志

右侧只显示一份颜色预览，并在同一区域叠加识别框和点线。普通 RTSP 颜色纹理使用所填码流的可见原尺寸。分析图像及被采样的有效骨骼独立更新。业务可在 `Update` 直接读取有效关节坐标，例如 `Sdk.TryGetJointNormalizedPosition`。

「拍照（精确同帧）」临时启用 `MatchedColor`，等待同一来源的新鲜精确配对，保存匹配原色帧至应用目录下的 `runtime-photos`，再恢复实时模式。此功能需要图形栅栏和异步 GPU 回读。全屏支持等比显示和填满裁切。

UGUI、弹窗、EventSystem、骨骼相机和 8 组场景点线在场景中预先配置。可在 Scene 中选中 `Live Skeleton Scene/Body N` 子节点的 GameObject 或 LineRenderer。场景的 `RuntimePrefabAcceptance` 控制器在 Inspector 引用一个 `HumanVisionRuntime` 和所有控件。

「一键采集日志」导出脱敏 JSONL、显示实际路径并复制到剪贴板。Android 优先写入公共下载目录的 `HumanVisionLogs`，不可用时写入应用目录。日志底部显示系统可读取的 CPU、GPU、NPU 和电池温度，缺少相应读数时显示「不可读」。

[完整接入说明](https://github.com/blaze-tc/Human-Vision-SDK/blob/v0.4.1/docs/user-guide/UNITY_RUNTIME_PREFAB.md)

## 骨骼识别性能对照

在「输入连接」下选择视频源，确定实际支持的后端、低中高档与人数后打开「性能对照」。首项随平台切换。手机 GPU 可选原始 FP32、半精度存储、半精度运算。桌面及手机 CPU 可选直接写入平面张量。带板端资源的 NPU 可选默认、自动、三个单核或三核。原始排序与局部排序独立控制。测量时保持预览、输入方式、人数、目标帧率、识别区域和画幅一致。

- 应用并重启只运行当前选择。开始采集会按设置重新连接、预热、计时。选择本档或三档 A/B 时先选择 B 的优化项。全模式按后端逐项运行。往返顺序会把整个列表再反向执行一遍。再次打开面板可停止采集。
- 采集期间自动打开原生计时。成功的每组报告独立写入 persistentDataPath 下的 PoseBenchmark。面板显示最近一组名称，Android 可从应用外部 files 目录读取，日志搜 HV_POSE_END。测试结束停留在最后一个实测模式，重新连接时按面板选择生效。关闭实验开关并应用即可回到原始路径。
- inferenceFps 为原生执行数差值除以实测秒数，publishedFps 为发布次数，outputFps 为去重后交付，validFps 为有效骨骼交付。均不将插值计数。native 开头的分段是每个采样间隔内的均值。RTSP 的采集时钟不可用时仅展示本机计时。GPU 执行时间含回读，不能当成纯着色器时间。-1 代表未获得。详见 docs/PerformanceReport.md。
