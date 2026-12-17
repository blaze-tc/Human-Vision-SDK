# Human Vision SDK 更新记录

## 0.4.5 · Input 0.1.5 · 2026-12-17

- 新增可选 Windows 独立 RTSP 硬解、同卡 DX11 共享、六种设备策略及分档预览。默认保留 LegacyCpu。压力测试曾出现画面块状破损，至下一关键帧恢复。启用前需验证目标设备和码流。

## 0.4.4 · Input 0.1.4 · 2026-12-15

- 修复 Android 独立 RTSP 的纹理停更。增加 Vulkan 预览上限、同步诊断和升级核验。默认保持原画，降低上限也会影响同帧照片。

## 0.4.3 · Input 0.1.3 · 2026-12-14

- 优化中高档图像处理、Unity 轮询与 Android GPU 调度。修复区域跟踪、重连和骨骼显示问题，增加验收面板并启用组织签名。高档持续识别仍有慢帧，RK3588 待板端验证。

## 0.4.2 · Input 0.1.2 · 2026-11-30

- 修复 Android Vulkan 独立 RTSP 的采样 fence 提交与纹理槽回收。原图、Ready 同帧拍照和公开接口沿用既有路径。

## 0.4.1 · Input 0.1.1 · 2026-11-24

- Android Vulkan 原图桥在进入渲染前验证 Vulkan 实例、设备、队列、函数入口及 Unity 目标图像。设备重置或退出使旧代次失效，延迟回调保留必要资源直至完成。
- 独立 RTSP 关闭预览时跳过 Android 原图桥，预览故障从 `PreviewError` 查看。增加 RK3588 Neural/Low 启动 A/B/C 诊断，用预览开关和兼容输入路径定位故障阶段。
- **Runtime Prefab Acceptance** 使用场景中预先搭建的 UGUI。连接弹窗支持 RTSP 和本地相机，成功连接后保存。实时预览叠加骨骼由场景相机渲染，点和线可在 Scene 中选中。
- Demo 可一键采集日志并复制保存路径，日志底部显示设备可读的 CPU、GPU、NPU 和电池温度。

[本版验证与限制](docs/reports/2026-11-24-v041-release.md) · [安装与升级](docs/UPM_INSTALLATION.md)

## 0.4.0 · Input 0.1.0 · 2026-11-24

原生 RTSP 独立执行、可见原尺寸纹理、分析与预览分路、`Update` 直接取点和按需精确配对。[0.4.0 发布报告](docs/reports/2026-11-24-v040-release.md)
