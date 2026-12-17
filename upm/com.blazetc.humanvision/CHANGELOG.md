# Changelog

## 0.4.5 · Input 0.1.5 · 2026-12-17

- 新增可选 Windows 独立 RTSP 硬解、同卡 DX11 共享、六种设备策略及分档预览。默认保留 LegacyCpu。压力测试曾出现画面块状破损，至下一关键帧恢复。启用前需验证目标设备和码流。

## 0.4.4 · Input 0.1.4 · 2026-12-15

- 修复 Android 独立 RTSP 的纹理停更。增加 Vulkan 预览上限、同步诊断和升级核验。默认保持原画，降低上限也会影响同帧照片。

## 0.4.3 · Input 0.1.3 · 2026-12-14

- 优化中高档图像处理、Unity 轮询与 Android GPU 调度。修复区域跟踪、重连和骨骼显示问题，增加验收面板并启用组织签名。高档持续识别仍有慢帧，RK3588 待板端验证。

## 0.4.2 — 2026-11-30

- 运行时独立预览通过已有插件事件接入有效渲染帧的 Vulkan 采样完成。配套 Input 0.1.2。

## 0.4.1 — 2026-11-24

- Harden Android Vulkan live preview initialization and device-reset retirement. Disabled preview skips the optional bridge.
- Ship Runtime Prefab Acceptance with a scene-authored UGUI, RTSP/local camera tabs and selectable scene skeletons driven by SDK points in `Update`.
- Add one-click diagnostic snapshots and temperatures where the device exposes them. RK3588 startup A/B/C instructions and the short OnePlus test are in the [release report](Documentation/reports/2026-11-24-v041-release.md).

## 0.4.0 — 2026-11-24

- Add opt-in native independent RTSP execution shared by CPU, GPU and NPU backends, while retaining Unity input compatibility and the existing C ABI.
- Keep ordinary RTSP color textures at the stream's decoded visible resolution. Model-sized analysis and latest live preview use separate outputs.
- Read the latest valid skeleton coordinates directly in Unity `Update`; demonstrate region boxes, skeleton points and lines in one live preview.
- Add runtime backend/model controls, separate source/Texture/inference rates, configuration, regions, lifecycle checks and exact matched-frame photo capture to Runtime Prefab Acceptance.
- Release matched-frame retention after photo copy completion so a completed photo does not keep live preview targets occupied.
- Include Windows x64 CPU/DirectML and Android ARM64 API 26 CPU/Vulkan native builds. Android RKNN and additional local models require the matching private addon; RGA and RK3588 hardware performance remain unverified.

The previous public release was 0.4.0-preview.17. Device evidence and remaining acceptance limits are recorded in the release report. Existing model distribution and hardware qualification markers are preserved.
