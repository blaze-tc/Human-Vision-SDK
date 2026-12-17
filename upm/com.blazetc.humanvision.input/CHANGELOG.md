# Changelog

## 0.1.5 · 2026-12-17

- 增加独立的 Windows x64 D3D11VA 视频插件。旧 Input DLL 和 Android 库保持原构建。压力测试曾出现画面块状破损，至下一关键帧恢复。启用前需验证目标设备和码流。

## 0.1.4 · 2026-12-15

- 修复 Android 独立 RTSP 帧末未成功提交时的纹理停更。增加安全重试、空闲槽利用和预览等待诊断。原生库沿用 0.1.3 的已验证构建。

## 0.1.3 · 2026-12-14

- 优化 Android Vulkan 图像读回、预览复用与资源退役，减少 Unity 轮询的锁等待，更新 ARM64 原生库、Unity 6 兼容和发布签名。

## 0.1.2 — 2026-11-30

- Android Vulkan 采样 fence 在有效渲染帧尾发出。按目标、帧和借用代次回收槽，保留原生写入 fence 和现有拷贝租约。

## 0.1.1 — 2026-11-24

- Validate the Unity Vulkan context, function resolver and imported live-preview target before issuing live commands.
- Keep delayed queue callbacks and GPU fences bound to the current device generation. Surface live errors without routing the analysis path through preview.
- Preserve existing Input ABI exports and all non-Android-Input native payloads.

## 0.1.0 — 2026-11-24

- Add a native-owned RTSP decode and image-service path with independent live and analysis output pools, GPU synchronization and explicit lease retirement.
- Define paired zero width/height bounds as the decoded visible source resolution. Reject a partially zero request; retain explicit positive bounds for scaled analysis or legacy capped output.
- Preserve visible crop dimensions instead of decoder padding, including 1920×1080 and supported 4K layouts. Report unsupported original-size output without silently substituting a smaller image.
- Expose source decode, acquisition, live publication and analysis counters independently of Unity's frame loop and inference throughput.
- Keep Input independent of SDK inference, models and backend libraries; preserve existing ABI layouts and entry points.

The previous public release was 0.1.0-preview.10. Device-specific sustained throughput and RK3588 acceptance are documented separately.
