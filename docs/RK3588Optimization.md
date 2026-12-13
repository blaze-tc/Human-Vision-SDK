# RK3588 专项验证与优化

本轮设备为 OnePlus LE2120，SoC 为 SM8350。未连接 RK3588。Windows 和 Android 已构建，RKNN 启用和禁用两种原生目标均通过构建。仅在手机上执行探针错误路径，不提供 NPU 实测值。

## 当前候选

- 本地 `delivery7.rk3588` 含 SDK、Input 专用 tgz。低中高 profile 分别为 `android-rknn-npu-quality-low`、`android-rknn-npu-quality-medium`、`android-rknn-npu-quality-high`。核验实物文件名和 manifest，以文件为准。三档 512×288、640×384、960×576，均为非量化候选，禁止静默 CPU 回退。手机归档 `delivery7` 不携带 RKNN 模型。
- 测试面板提供模型原设置、自动、单核 0/1/2 和三核。运行时通过内部模式选择，不改 V1 结构。配置文件自动值使用字符串 `auto`，数字仅允许 1、2、4、7。离线命令行探针另外用数字 0 表示自动。设置被驱动接受只证明调用成功。
- `tools/models/rknn/device_probe.cpp` 和 `run_device_probe.py` 已支持 0、1、2、4、7，默认仍测 1、7。现有 Python bundle 验证绑定 512×288 与 3024 候选，不能直接把其他尺寸文件改名塞入。中高档用正式场景，底层探针单独传入实际宽高并提供对应验证样本。

## 上板顺序

1. 记录板型、Android 版本、内核、驱动、runtime、实际模型与 profile 哈希。按项目配置导入同版本的一对专用 tgz，安装打包模型并导入 Runtime Prefab Acceptance，确认 CPU/GPU/NPU 选项与授权范围一致。采用原 Player Settings 和当前 Build Profile，执行一次 Build And Run。
2. 先测单路、单上下文。固定同一段四人视频，选择 NPU、中档、默认、监控开。观察实际后端与执行数。无结果、只见 CPU 或模型校验失败就记录阻塞。先跑预热和短测，再逐项切核心与后处理，按 ABBA 交替采集。检查人框、膝踝、序号、区域、重连及低中高互切。设备若允许读取核心利用率，另存驱动统计和频率。缺权限标为未获取。
3. 如有已签核低档 bundle，可运行 `python tools/models/rknn/run_device_probe.py --adb <adb> --serial <序列号> --bundle <已核验目录> --output <新目录> --warmup 30 --iterations 300 --cores 0 1 2 4 7`。核对输入时间、执行时间、取回、释放、运行版本和对应的数值对照。重复一张图的执行率不计入游戏实际识别率。
4. 另用至少 30 FPS 的可观察源测试新鲜结果与有效交付，验证一、二、四、六、八人，高机位和远距离、相互遮挡、交叉、快动作、横竖屏。再连续运行至少 30 分钟并分窗观察资源、错误、丢帧、P95/P99 与尾部退化。
5. 每次只推进一个通过精度验证的变体。通过条件和回退顺序见 [性能计划](PerformanceOptimizationPlan.md)。三档目标不变，无时钟时不能签收采集到结果总时延。

## 后续实验与边界

| 候选 | 必须先解决的问题 | 何时放弃 |
|---|---|---|
| RGA 旋转、裁切、缩放与色彩转换 | 根据 [RGA 评估](maintenance/RK3588_RGA_ASSESSMENT.md) 检查实际 buffer 导入、stride、UV 排列、色域、围栏和硬件对齐。与参考逐像素对齐 | 发生 CPU 中转、坐标偏移、越界、预览降质或等待抵消收益 |
| RKNN 原生输入、绑定与零拷贝 | 查询真实 tensor 属性和 padding，复用内存，区分所有权、读写完成与异常释放。验证生产者提供的格式和生命周期 | 设备不支持、回绕覆盖、输出漂移或占用失控。保留现有安全复制 |
| 二至三上下文 | 单核对照后分别绑核，按源帧号淘汰迟到结果，只保留最新待处理帧，限制在途数量和内存，记录 P99 与首帧 | 只提高模型吞吐却增加有效结果年龄或主线程长帧。现有 SDK 未打开并发 |
| 图内解码、量化及降低回传量 | 拆分计算与传输，核对输出布局与关键点误差，逐次确认算子归属 | 发生 CPU 回退、INT8 踝点缺失或多人小目标下降 |

参考 [Rockchip RKNN Toolkit2 与 Runtime](https://github.com/airockchip/rknn-toolkit2) 和 [librga](https://github.com/airockchip/librga)。板端支持范围必须以目标系统实测为准。
