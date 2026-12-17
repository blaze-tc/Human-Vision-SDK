# 平台测试效果文档

[0.4.5 / Input 0.1.5 验证范围](../reports/2026-12-17-v045-release.md)

[0.4.4 / Input 0.1.4 验证范围](../reports/2026-12-15-v044-release.md)

[0.4.3 / Input 0.1.3 验证范围](../reports/2026-12-14-v043-release.md)

[0.4.1 / Input 0.1.1 历史验证记录](../reports/2026-11-24-v041-release.md)覆盖一加 9 Pro 1080p30 RTSP 的 Vulkan GPU 低档测试，并说明 RK3588 上仍待验收的项目。以下保留 SDK `0.4.0-preview.4` / Input `0.1.0-preview.2` 的历史测量与复测方法。[文档首页](README.md)

## 1. 怎样理解测试结果

| 标记 | 可以说明什么 |
| --- | --- |
| 安装/初始化通过 | 该环境能导入包并创建会话；不代表持续识别性能 |
| 自动验证通过 | 指定测试/构建/导入已覆盖该项；不能替代真机性能 |
| 测量有效、目标未达标 | 报告限定边界内统计有效，但未满足30FPS等要求 |
| 待验收/不覆盖 | 缺少该设备、能力或构建组合的证据 |

显示FPS、相机FPS、身体结果FPS、每个人有效完整关节点FPS是不同指标。容量8、一帧看到7人、创建32点数组都不能代替持续8人每人30FPS。

## 2. SDK 历史 Android 真机基线

以下是 SDK 统一示例 在 Snapdragon888 上的历史测量，**不是本次文档更新重新运行的测量**。报告分别绑定测试 APK/模型哈希；不能将它们直接归到安装版本相同但内容未比对的新 APK。

统计窗口固定为10秒预热后 `[10s,50s)` 的40秒，完整保留零身体/部分身体结果，不挑“最好的一段”。FPS为 Manager 收到的新完整结果快照数/40秒，完整快照不等于每人每关节全部有效。

| 2026-10-04历史场景 | 容量与实际负载 | 新完整结果率 | 源发布率 | 本地发布至结果接收年龄P50/P95 | 判定与来源 |
| --- | --- | --- | --- | --- | --- |
| Camera固定设置 | MaxBodies4；窗口身体数1:36帧、2:622、3:15 | 673/40 = **16.825FPS** | 29.525FPS | 99.374/100.7746ms | Manager测量VALID，原生覆盖INCONCLUSIVE，30FPS FAIL；[原报告](https://github.com/blaze-tc/Human-Vision-SDK/blob/v0.4.1/docs/reports/2026-10-04-formal-demo-camera-observation.md) |
| Video原视频 | MaxBodies8、无区域；零/单/多人混合 | 627/40 = **15.675FPS** | 25.0FPS | 100.106/133.6298ms | Manager测量VALID，原生覆盖INCONCLUSIVE，30FPS FAIL；[原报告](https://github.com/blaze-tc/Human-Vision-SDK/blob/v0.4.1/docs/reports/2026-10-04-formal-demo-observation-recorder.md) |
| Video HD七人素材 | MaxBodies8；实际1920×1080；7人583帧、6人52、0人1 | 636/40 = **15.9FPS** | 29.8FPS | 100.6115/134.0155ms | Manager测量VALID，原生覆盖INCONCLUSIVE，30FPS FAIL；[原报告](https://github.com/blaze-tc/Human-Vision-SDK/blob/v0.4.1/docs/reports/2026-10-04-formal-demo-hd-video-observation.md) |
| 真H.264/TCP RTSP | MaxBodies8、无区域；0人71帧、1人169、7人350、8人1 | 591/40 = **14.775FPS** | 18.075FPS | 99.899/133.676ms | Manager测量VALID，原生覆盖INCONCLUSIVE，30FPS FAIL；[原报告](https://github.com/blaze-tc/Human-Vision-SDK/blob/v0.4.1/docs/reports/2026-10-04-formal-demo-rtsp-observation.md) |

限制：

- Camera为混合负载，不能写成单人或4人性能；RTSP容量8，实际并非连续8人。
- 年龄从本地发布开始，不是摄像头曝光/拍摄到屏幕显示延迟；RTSP流PTS不能直接与Unity单调时钟相减。
- RTSP在受控服务器/adb转发环境测试，不能证明任意远程IPC/公网/无线网络兼容与延迟。
- 历史 `inference_fps` 某些运行值为0，因此测量用实际结果序号/接收记录，没有用HUD该字段作为吞吐依据。
- 历史可见多人骨骼不证明所有点、ID连续性、真实手端点、持续跑跳精度。当前随包Profile禁用真实手部推理。
- HD测试前后电池温度快照不是持续热稳定证明。
- 低/中/高有模型合同与包验证，不存在同设备同条件完整三等级性能对比结论。

## 3. 自动化与发布验证

preview.4发布报告已记录以下结果，本次未重新运行这些原生/Unity/设备测试；[完整报告](https://github.com/blaze-tc/Human-Vision-SDK/blob/v0.4.1/docs/reports/2026-10-05-preview4-release-verification.md)保留失败与修复过程。

| 验证范围 | 报告结果 | 边界 |
| --- | --- | --- |
| 干净源码原生回归 | CTest376/376 PASS | 自动功能回归，不是手机持续性能 |
| Python架构回归 | 33 PASS / 24条件SKIP | 不把SKIP算作平台验证 |
| 质量合同回归 | 4/4 PASS | 合同正确不代表高等级更快 |
| Unity完整测试 | 有原生库时218/219；缺库场景单独1/1 PASS | 两个环境的覆盖并集，不写成同次219/219 |
| Git UPM实际导入 | SDK325 + Input127 = 452缓存文件精确一致；20运行数据hash；3 Demo；Windows初始化 | 是导入/闭包验证 |
| 顺序离线双包导入 | Unity2021.3.45f1实际Input→SDK导入与初始化通过 | 不替代新项目独立程序与真机性能测试 |
| 发布资产 | 8/8远端下载SHA-256匹配 | 发布完整性 |

## 4. 当前平台覆盖

| 平台 | 安装/构建依据 | 实际效果依据 | 当前缺口 |
| --- | --- | --- | --- |
| Windows x64 / Unity2021.3 | preview.4干净项目Git/离线导入及初始化报告 | 本页发布报告不提供持续多人实测吞吐 | 新项目独立EXE、连续多人有效点、FPS/年龄/稳定性 |
| Android ARM64 API26+ Vulkan / Snapdragon888 | SDK历史示例构建/真机报告 | Camera/Video/RTSP有历史观察率和多人结果记录 | 当前APK重新测量、严格30FPS、每人完整点、持续热行为 |
| RK3588 Android | 本页没有建立该设备闭包 | 无该设备实测效果 | 部署、驱动、能力和全部设备验收；不能作为RKNN证书 |
| iOS/macOS/Linux | 本发布资料不覆盖 | 不覆盖 | 无对应发布与验收 |

当前身体RGB识别提供图像平面骨骼；不承诺米制3D。当前随包配置关闭真实Hand/Handtip/Thumb推理，真实手端点验收仍未完成。模型评估/分发标记见[第三方说明](../../THIRD_PARTY_NOTICES.md)。

## 5. 新项目怎样复测

1. 记录设备CPU/GPU、系统、Unity版本、双包tag/lock hash、构建模式、EXE/APK与运行数据hash、实际Profile、质量、容量、区域、源编码/实际尺寸/FPS与镜像。
2. 按[新手引导](FIRST_INSTALL.md)先验证单人Camera，再分别验证Video/RTSP和1/2/4/6/8人。使用实际人数，不用容量替代。
3. 检查框与骨骼可见性；记录每个StableTrackId必需点的Valid/Confidence/观察时间，并测遮挡、出画面、换人、左右方向和ID连续性。
4. 配置固定后预热10秒，至少采集连续40秒完整窗口；另做长时间稳定性/热测试。期间切源/质量/区域时标记窗口失效，重新开始。
5. 在ResultUpdated边界采集，每个新的身体ResultSequence最多计一次；零身体/部分点结果也保留。Bodies复用，历史记录复制值，检查采集队列溢出/丢弃。
6. 计算源FPS、新完整结果FPS、每人有效完整FPS、年龄P50/P95、阶段耗时、掉点、ID变化和丢帧。有效完整点集合应先声明；显示采样/保持不能增加观察数。
7. Android测试权限拒绝、前后台、Vulkan失败、停止/重连；RTSP测试网络断开重连。Windows测试相机占用、文件缺失、目标机器上的独立构建。验证保存与重启。
8. 将同窗口录屏/截图、构建/配置hash、日志绑定。结论写通过/不通过/证据不足，并明确时钟与采集边界。

[Reader示例](https://github.com/blaze-tc/Human-Vision-SDK/blob/v0.4.1/docs/user-guide/examples/SdkSkeletonReader.cs)为约1Hz日志演示，不能直接充当无损全速性能采集器。严格性能采集应在回调复制每个新观察并记录溢出，避免逐帧Debug.Log干扰性能。

| 平台/设备 | 模式/Profile/质量 | 实际人数/容量 | 源FPS | 新结果FPS | 每人有效完整FPS | 年龄P50/P95 | ID/掉点/稳定性 | 证据与判定 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 待填 | 待填 | 待填 | 待测 | 待测 | 待测 | 待测 | 待测 | 待验收 |

## 6. SDK统计字段的边界

`ResultSequence`用于身体序号去重，`SourceFrameId`用于结果来源，不同于显示帧号。某些启用独立手任务的配置可以在同一身体序号下发手更新，手观察应按独立关节时间判断。

`DetectionMs/PoseMs/TrackingMs`在Runtime模式映射预处理/推理/后处理，`ProcessedFrames`映射BodySequence；不要据V1旧字段名推断当前模型有独立检测阶段。`InferenceFps`历史部分运行值为0，不能据它替代实际结果接收测量。

本次更新只核对文档、SDK API和示例；没有新跑设备性能。当前可以说明发布安装闭包与历史测量可追溯，不能说明所有设备通过、连续8人每人30FPS或真实手点已验收。
