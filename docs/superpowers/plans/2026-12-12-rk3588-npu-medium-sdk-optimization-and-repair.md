# RK3588 四人跨栏游戏 · NPU 中档 SDK 优化与修复实施方案

> **执行说明**　实施时按任务使用 `superpowers:executing-plans` 或 `superpowers:subagent-driven-development`，用 `- [ ]` 记录进度。本文是 2026-12-12 的实施计划，勾选须附本次证据。尚未实施、发布或通过目标板验收。

**目标**　消除丢首帧、身份混用、同区缺人和异常退出风险，在保持 4K 原图、中档识别和四路头像的条件下，降低开场运镜与正式比赛的显示长帧。

**架构**　MediaCodec 硬解一次，Vulkan 从同一幅 AImage 为分析和 Live 独立选槽。分析图经 CPU 回读、Runtime Host、RKNN、分区和跟踪发布给 Unity，Live 原图经 AHB 进入 Unity RenderTexture。业务读取完整结果，照片按同一帧匹配，两路资源各自安全退役。

**技术栈**　C++17、C ABI V1、版本化插件、Android arm64、Vulkan、RKNN、Unity 2021.3.45f1 IL2CPP、C#、CMake / CTest、Unity Test Framework。

**依据**　随附资料包内的 `RK3588_NPU中档_SDK内部优化方案.md`（2026-12-11，简称原案）、`RK3588_NPU中档_SDK代码审计与新增风险_2026-12-12.md`（简称审计）和 `RK3588_NPU中档_审计证据与复现源码_2026-12-12.zip`。仓库依据为 `AGENTS.md`、`docs/plans/040-v2/`、`docs/maintenance/START_HERE.md`、`docs/maintenance/CHANGE_MAP.md`、`docs/maintenance/RELEASE_GUIDE.md` 及 `docs/DEVELOPMENT_STATUS.md`。实施前重读当前版本并比对差异。

## 一页决策

**第一批交付只处理结果可信度、换人、重连、故障退出和同帧照片。** 通过后冻结修复版 A1，用它评价每个性能变量。原案的三处共享锁与 4K 复制仍是待测假设。只有长帧时间线指向对应环节才改动它，达到目标就停止增加变量。

| 阶段 | 优先级及任务 | 交付物 | 进入下一步的条件 |
|---|---|---|---|
| 0　基线与观测 | P0 前置 · T01–T03 | 原版 A0、同逻辑诊断版 A0d、逐帧证据 | 确认实际包、后端、输入与计数口径，量化诊断开销 |
| 1　识别结果可信 | P1 必修 · T11–T14 | 首帧、单次发布、一致快照、分区换人四组独立修复 | 受控反例转绿，标注回放中无额外串人、误跳或漏跳 |
| 2　输入与生命周期 | P1 必修 · T21–T25，含 P2 几何预检 | 新代次隔离、故障定位、可观察的停止结果 | 过期内容可见次数为零，故障有明确归宿，资源无提前复用 |
| 3　拍照与修复版 | P1 必验 · T31–T32 | 请求级匹配验证、必要的短时保留、A1 配对包 | 同一人同一帧 40/40，设置页、开场、比赛、恢复与稳定性通过 |
| 4　轻量优化 | P2 按测量选 · T41–T43 | 统计去重、只读元数据、按需 CPU 预览 | 单项指标有可重复收益，守住全部体验底线 |
| 5　CPU 热路径 | P2 按归因选 · T51–T56 | 回读、缓冲所有权、快照读取、遮罩及张量候选 | 锁等待或对应阶段长尾下降，像素与送模张量一致 |
| 6　渲染与 GPU | P2 条件试验 · T61–T65 | 回调拆锁、空事件合并、可回退 GPU 候选 | 板上证明收益，所有完成信号、色彩及重配回归通过 |
| 7　关联维护与交付 | P3 独立维护 · T71–T73，必做收口 T74 | 兼容回归、证据、成对候选及回退包 | 按修复或性能两类结论放行，未测项明确保留 |

P0 是新增的比较前提。P1–P3 沿用审计影响等级，和现场概率分开。T21 中会导致目标配置持续拒帧、拉伸或重绑失败的路径随阶段 2 处理。P3 其他平台工作可单独排期。**最短交付路径为 0 → 1 → 2 → 3 → T74**。主机用例可以先实施，缺真机时只能标记“主机通过、板上待验”。阶段 4–6 允许跳项，跳项须写依据。

## 全局约束

- 冻结 SDK `567a77c90b3f4e2b7cdeafca651fd6fee4563ee2` 的本地候选与实际运行包的差异。保留 SDK 0.4.2 本地 RKNN-ON、Input 0.1.2、游戏场景、宿主调用和原 V1 结构、大小、符号及错误语义。公开版仍为 RKNN-OFF。实验模型、厂商库、AAR 和用户视频仅限本地受控验证。
- 固定 `Vision_NPU_Mid → android-rknn-npu-quality-medium`，非量化、`core_mask=7`、`backend.rknn`、手部关闭、全图多人、`body_fps=30`。`output.hz=60` 是输出配置。保留阈值、NMS、滤波、动作和区域配置。仅 T14 单独评审换人规则。支持可配置 1–8 人，禁止写死四人容量。
- 维持 `IndependentRequired`、`UseModelSizedAnalysisInput` 和 Live 开启。保留原 RTSP 连接、实际硬解路径与原图像素。禁止私换子码流、降分辨率、限预览帧率、切 CPU 或以历史骨骼补新结果。用户提供的连接信息在日志内脱敏。
- 继续异步提交、最新待处理帧优先、固定容量、预热后热路径无新增逐帧分配或 JSON。旧调用者交付的指针按原借用期复制。Unity 对象由主线程更新，图形命令只在允许的渲染回调执行。主线程不等推理、GPU 或循环重试。
- 公共层不暴露算法或厂商类型。新能力限双方可探测的内部版本化接口，必须验证新旧插件组合和导出边界。无能力时沿用安全兼容实现。Busy、NoData、失败、合法无人分别处理。
- 任何候选必须同时保留生产者完成、Unity 复制完成、帧尾采样完成及全部额外复制租约。固定帧数、超时、逻辑取消、停止展示均不能证明 GPU 已完成。禁止主线程 `WaitIdle` 或同步读回 4K 兜底。

## 重点复核

1. 切区后仅发布一帧就停流，读者正好读到旧修订，另有手部日志和环绕。T11 保证新帧仍可定位，真正覆盖有计数。
2. Raw 已写入，Sample 返回正状态或 SDK 拒收新结果。T13 保证旧骨骼连同嵌套关节和身份仍一致。
3. 四区满员、同区换人和同人短遮挡相邻发生。T14 同时防止新人被压住和原人 ID 无故变化。
4. 同尺寸重连后旧回调晚到，接着换成 4∶3 源。T21、T22 只允许同代可用内容展示，明确拒绝不支持的几何。
5. 预留事件后立刻暂停或停止，回调可能丢失，纹理又被借用。T24、T25、T61 必须区分可撤销与必须隔离的操作。

---

## 落点和执行约定

下表的短名拼接文件名即仓库相对路径。正文点名的文件均为现有入口。各任务中要求新增的测试名和下表的私有接口是建议设计。没有点名新增源文件的任务，在相邻模块内完成，避免建立第二套管线。

| 短名 | 根目录 | 责任 |
|---|---|---|
| I / A | `native/input/src/` / `native/input/src/android/` | 输入会话、Live 桥、硬解、图像槽与 Vulkan |
| C / N | `runtime/composition/` / `native/src/core/` | 来源绑定、控制器、会话、最新帧槽、原始统计 |
| S / H | `runtime/services/` / `runtime/host/` | 区域遮罩、跟踪、调度与错误传播 |
| Y / K | `runtime/plugins/pipeline/yolo/` / `runtime/plugins/backend/rknn/` | 张量、解码、后端执行 |
| U / V | `upm/com.blazetc.humanvision/Runtime/` / `upm/com.blazetc.humanvision.input/Runtime/` | SDK 运行时及 Input 消费者 |
| R / J / L | `tests/runtime/` / `tests/input/` / `tests/native/` | 主机 C++ 回归。表内 `R/x` 展开为 `tests/runtime/test_x.cpp`，J、L 同理 |
| E / P | `upm/com.blazetc.humanvision/Tests/EditMode/` / `upm/com.blazetc.humanvision/Tests/PlayMode/` | SDK 测试。如 `E/X` 对应上列目录中的 `XTests.cs`，P 同理 |
| IE / IP | `upm/com.blazetc.humanvision.input/Tests/EditMode/` / `upm/com.blazetc.humanvision.input/Tests/PlayMode/` | Input 测试，同上补 `Tests.cs` |

托管改动同时核对 `unity/HumanVisionDemo/Assets/HumanVision/` 中相应 `Runtime/`、`Demo/`、`Tests/` 源。共享改动按实际打包映射同步并比较差异，保留有意的产品差异、GUID 与私有入口。不得整树覆盖或直接修改游戏 `Library/PackageCache`、正式场景、宿主和现有样例诊断工作。包内测试以候选 UPM 实际导入结果为准。

**每项都执行下列闭环**。后文复选框中的用例名是待加入的断言规格，命令组见附录。阶段验收比单测多一层，不能以通过单测替代。

1. 先在列出的测试文件加入用例，用指定命令组筛选运行，留存修复前失败断言或基线数字。纯观测、已满足的合同和性能项记录现状，不制造失败。
2. 只实现当前任务，按文件行分别构建，按相同命令与数据复跑。新增测试必须真实被发现，0 项、跳过、复用旧 XML 都不能算成功。
3. 回归邻接路径、错误返回、旧插件和相应黄金回放。更新对应组件 README 和 `docs/DEVELOPMENT_STATUS.md`，记录命令、提交、包哈希、结果和未验项。每项通过后单独提交相关文件。失败保留反例，撤回这个变量，不夹带无关修改。

### 跨任务接口约定

优先复用现有类型。以下为建议新增的私有实现签名与责任边界，放在各任务列出的现有模块内。跨包能力要独立探测，缺少扩展时仍执行下表的语义。不得给既有 V1 表附加字段、修改布局或要求游戏改调用。

| 任务 | 建议私有入口 | 调用者可依赖的保证 |
|---|---|---|
| T11、T13 | `HumanVisionRuntimeControl` 内部 `bool TryResolveBodyIdentity(in BodyKey key, out RuntimeObservationHeaderNative header)` | `BodyKey` 由三个 ulong 来源字段、long 修订/帧号/身体序号组成，见 T03。只返回 Body 身份，失效与真实读取错误分开处理 |
| T13、T54 | `RuntimeSession` 内部 `bool TryCopyPair(int64_t sample_us, ReadPair& out)` | `ReadPair` 含有效状态、原始和采样两份 `BodySnapshot`、完整身份与同版本统计。仅在整份可读时提交，合法零人成功。旧接口双读路径同样要过版本校验 |
| T22、T23 | `HumanVisionRuntimeControl` 内部 `SourceReadState ReadSourceProgress(out HumanVisionSourceProgress progress)` | 状态为 Ready、NoData、Busy、Unsupported、Failed。原 bool 包装保持兼容，内部决策保留原始错误和阶段 |
| T24、T25 | `HumanVisionSdkLifetime` 内部 `RetirementState PollRetirement()` | Pending、Retry、Released、Quarantined 四种内部状态，仅 Released 对应释放完毕。错误须能由现有诊断路径观察到，隔离后不以正常完成继续重开 |
| T31 | `NativeLiveFrameConsumer` 内部 `bool TryReserveCandidate(ulong requestId, ulong generation, long frameId)` 与 `void EndCandidate(ulong requestId)` | 仅在本源实例内处理图像保留，外层请求另存来源、配置、区域修订和人员条件。结束请求只撤销逻辑保留，不代替实际 GPU 完成 |
| T51、T53、T61 | 读者计数、帧所有者和提交操作号各自独立 | 读者归零是回收 CPU 映射的必要条件，帧所有权转移允许处理独占像素，GPU 完成证明确认纹理可归还。任何单项都不能代替其他两项 |

## 阶段 0　锁定真实基线并让长帧可追溯

### T01　建立包、设备与片源清单 · 原案 1、审计基线

- [ ] 核对游戏 `Packages/manifest.json`、`Assets/SensoryAarTool/Configuration/Vision_NPU_Mid.asset`、`Assets/StreamingAssets/HumanVision/Runtime`、AAR 与宿主实际安装的 APK（包括拆分包）。逐个提取下列条目的字节并算 SHA-256，核对实际加载的路径和后端。原审计校对过本地包缓存的 SDK 85 个和 Input 23 个运行 C# 文件，实施时须重做。
- [ ] 每次建立独立 `run-id` 目录，存 `manifest.json`、`events.csv`、`frames.csv`、`photos.csv`、`summary.md`、原始跟踪与测试 XML。清单含 Git 提交与工作树差异、宿主/AAR、驱动、RKNN 运行库、固件、Vulkan 设备标识、刷新率、温度、功耗模式、画质、开关、人数、片段起止及网络条件。
- [ ] 以本地 `Games_NPU_Mid_20261211-1/sensoryMovementGames.aar` 为比对起点。任一不符则建立客户真实 A0，另列差异后重采。实际 NPU 未确认、片源不同或没有安装包证据时不得声称完成客户基线。

| 本地候选内条目 | SHA-256 |
|---|---|
| 640×384 非量化模型目录的 `body.rknn` | `d2c1d88ed6402ac250cf0f5f1372d7493c25e191f9eb4f655cea27d423f4e0fb` |
| `android-rknn-npu-quality-medium.json` | `6a2757efb8f9758b51e9475516ec45e7e3f22af75d64f726a8dc745e802a6627` |
| `libhumanvision.so` | `a68b3209804b422beffc272c4a1d11b6bef31a23b7e32f11d014ab3613881b83` |
| `libhumanvision_input.so` | `a53148c75ca9117e9ba1f98be3d9e5e3633e9e297014cb36f9c3ce3c375d673f` |
| `librknnrt.so` | `07a8398be5caed21a1998ffa313e0425bb9e76b154a8dbbc667d71722c009351` |

### T02　先把计数和观测时钟对齐 · 原案 2、审计 9

**落点**　`A/mediacodec_source.cpp`、`I/input_output_pump.h`、`C/source_binding.cpp`、`C/session.cpp`、`H/runtime_host.cpp`、`N/stats_collector.cpp`、`U/HumanVisionRuntimeControl.cs`。测试 `J/input_output_pump`、`J/input_diagnostic_sampling`、`R/native_source_binding`、`L/stats_collector`，跑 M1、I1。

- [ ] 加 `RateLimitedIsNotReplaced`，回放 600 个 60 Hz 时间点，30 Hz 调度应为 `admit=300, rate_skip=300, replaced=0`。另测无槽、覆盖、失败、日志环绕、无人、暂停和计数重置，分别检查计数。旧 `RecordSourceArrival(false)` 发生在 `Admit` 前，不能从 `DroppedFrames` 反推限频。
- [ ] 诊断构建分别计视频输出、控制输出、成功取图、待转换覆盖、两路参与/无槽、有效提交、限频、队列替换、失败、新观测、读者覆盖和消费。每级按同代同窗做“进入 + 期初在途 = 成功 + 各互斥去向 + 期末在途”核账，两分支独立对账。每个读者保留自己的 `lost_count`。
- [ ] 按唯一来源身份和结果序号去重，跨重置分窗。速率用有效窗口内新增次数除以同一窗口秒数，另报最长停更。源 PTS 保留原时钟域，测得偏移后才能与单调时钟相减。取到 AImage 后的 `decoded_us` 到消费的年龄不含摄像机和网络。分别列出采集、发布、消费时间与不可测项。
- [ ] 用三个对照排除误读。`InputFps` 在该桥中可固定为 0，`body_fps` 是源时间差平滑值，停更时仍可保留。24 ms 的释放间隔单一规则折合约 41.7 次/秒，不能断言 30 帧源被限。`inference_total_ms`、Unity 兼容桥的 `CpuReadbackStats` 分别不能代表主线程锁等待和独立输入原生回读。

### T03　记录能定位责任线程的时间线 · 原案 2、审计 9

**落点**　沿 T02 增补 `A/native_vulkan_image_service.cpp`、`A/native_vulkan_context.cpp`、`I/input_live.cpp`、`C/runtime_controller.cpp`、`K/rknn_backend.cpp`、`U/HumanVisionRuntimeSession.cs`、`U/HumanVisionManager.cs`、`V/NativeLiveFrameConsumer.cs`。测试 `R/runtime_control`、`J/input_diagnostic_sampling`、`E/HumanVisionIndependentRuntime`，跑 M1、I1、U1、D。

- [ ] 用 `TraceOverflowDoesNotBlock` 检查写满、并发、停流和关闭。固定容量分线程环，写满计数，后台导出，关闭时有界收尾。热路径仅写定长数值。详细采集默认关，保留无诊断 A0。关键帧链断裂时重采，不用缺记录的样本作归因。
- [ ] 定义逻辑结果键 `K = (source_id, generation, config_epoch, region_revision, frame_id, body_sequence)`。日志另记会话、手部序号、来源时间、稳定 ID、区域、线程、设备代次、RT 代次、槽、操作序号、借用版本、请求号、Unity 帧号。帧还未推理时用已知前缀和源帧号关联，禁止以时间就近假配。
- [ ] 对齐 Android 系统跟踪、Unity 帧与实际呈现时间。锁分“尝试→获得”和“获得→释放”，记录持有者。采集下表三条链，拆开 CPU 提交耗时、CPU 观察到完成的时间和 GPU 时间戳。无 GPU 时间戳就标缺失。后台 `Run` 的 50 ms 等帧上限及 `RunFence` 自身不能直接归到 Unity 长帧。

| 线程链 | 记录点 | 进入优化的证据 |
|---|---|---|
| 解码、转换、搬运 | MediaCodec、AImage、两路选槽、提交与完成、失效、`Copy`、字节数、`Submit` | 先查断流和上游积压。若同一长帧中 `Copy` 阻塞几何或领取，选 T51 |
| 识别与 UnityMain | 遮罩、预处理、RKNN、后处理、分区、发布、`LiveGeometry / FillProgress / PollLatestResult / ReadObservations / RefreshStats` | 排队须能对应同一把锁和持有者。重算走 T41，像素复制走 T53，读取发布竞争走 T54 |
| 渲染与显示 | `Prepare / Poll / RenderLive / AccessTexture / AccessQueue / SubmitLive / QueueSubmit`、复制、采样、空回调、GC、调度和降频 | 驱动调用与锁重叠走 T61，空事件有成本走 T62，预览 GPU 与呈现同时恶化才进 T64 |

**阶段出口**　A0 与 A0d 同片同温交错，报告诊断自身带来的 P99、长帧、GC、借用、采样提交和采集缺口差异。开销超过基线自然波动就降低采样密度、缩小采集区间后重测。正式性能比较用相同诊断级别，另跑关闭诊断的交付配置。确认关联可靠后冻结基线，禁止把诊断版变慢算作修复收益。

## 阶段 1　先让游戏拿到可信结果

### T11　切区后第一份新结果仍能找到 · 审计 2

**落点**　`C/session.cpp` 的 `SetRegions`、`C/runtime_controller.cpp` 的 `ReadObservations`、`runtime/common/observation_journal.h`、`U/HumanVisionRuntimeControl.cs` 的 `FindIdentity`、`U/HumanVisionRuntimeSession.cs` 的 `PollLatestResult`。测试 `R/observation_journal`、`R/runtime_control`、`E/HumanVisionIndependentRuntime`，跑 M1、U1。

- [ ] 写 `ResetLookupKeepsFirstNewBody`。发布 42/1，切区使 revision=1，读到失效状态后插入 43/2 再查旧身份。停流，不发 44，断言 `lookup(43,2) == true` 且重试仍命中。审计中旧版两次均失败。加先查后发的 45 帧对照、超过 64 条环绕、手部记录、双读者及原帧号跨代复用。
- [ ] 区分“本修订未发布”和“已发布零人”。失效时立即清旧可见性，不查旧身份。兼容模式用修订、有效发布记录和既有状态共同判断，禁止全局过滤 `frame_id=0`。有匹配记录的合法首帧和无人都要接受。读取错误先于 `Written==0` 分支处理，注入负错误验证真实上报。
- [ ] 保持控制器日志序号单调，保留 copy、progress 独立游标和每读者最多 64 个身份头。即使未命中也保存扫过的更新记录，按完整 K 复核，切代清理索引且不倒退游标。进度仅有帧号时用当前来源/修订限界，歧义返回暂不可用。真实覆盖可计数，不能把错误、丢失或 Hand 记录当新 Body。
- [ ] 通过条件为未被覆盖的有效首帧无法寻址次数为 0，重查不重复发事件，错误不推进未确认的游标。复跑 `identity-probe.log` 同时序，但必须换用新编译的程序集和原生库。

### T12　一次观测只发布一次 · 审计 9.2

**落点**　`C/session.cpp` 的 `AcceptBodyObservation / PublishObservation`，`N/stats_collector.h/.cpp` 的 `CanPublish / Publish`。测试 `R/runtime_session`、`R/runtime_gpu_composition`、`R/frame_envelope`、`L/stats_collector`，跑 M1。

- [ ] 加 `DuplicateFrameDoesNotAdvanceBody`。42→43→重复 43 且时间增加→44。重复项不得推进公开序号、修改跟踪或追加 Body 日志，V2 fresh 按 `1,2,2,3` 前进。允许内部作业号有空洞。再测倒序时间、合法源重启、不同时间域、姿态帧号不一致和无效耗时。
- [ ] CPU 交付像素的 NPU 路径和 GPU 路径共用身份校验原则。在协调线程先校验来源、修订、帧序、时间域及发布条件，再提交跟踪、Raw、统计和日志。区分“已处理的作业号”和“对外接受的序号”。检查 `Publish` 返回值，预校验和提交间不得有并发写入或半提交。
- [ ] 合法旧接口的外部时间域与单调时钟分开。无法计算本地年龄只记统计不可用和原因，不得因时钟不可比吞掉合法输入。验证同一代次的可比较数据中 V1、V2、日志、动作去重无矛盾，失效后历史统计仍有明确来源。

### T13　Raw、Sample、身份和 C# 查询作为整体提交 · 审计 3、原案 4.1

**落点**　`C/session.h/.cpp`、`C/runtime_controller.cpp`、`U/RuntimeControlBindings.cs`、`U/HumanVisionRuntimeSession.cs`、`U/HumanVisionManager.cs`、`U/HumanVisionSkeletonQueries.cs`、`U/Demo/Sdk/HumanVisionSdk.cs` 的 `OnResult`。测试 `E/HumanVisionIndependentRuntime`、`E/HumanVisionSdkQuery`、`E/PresentationPoseHistory`、`P/HumanVisionSdkRuntime`，跑 M1、U1、U2。

- [ ] 加 `RejectedPollKeepsAcceptedGraph`。已接受 101/7、区 0、ID 11，再写入 102、区 1、ID 22，分别让 Sample 返回 NoData/Busy/错误、进度失败和 `OnResult` 拒绝。旧区只可返回完整 101/11 或明确失效，绝不出现 101/22。逐字段修改嵌套关节检测别名。成功接受 102 后旧区消失。
- [ ] 加 `RawAndSampleShareBase`，在两次 Copy 之间发布新结果，强制 Raw=43/2，Sample=44/3。分配可复用写入区和已接受区，含身体、关节、区域、身份、统计。先完整读取到写入区，核对返回码、K、手部版本和当前有效性，通过后整体交换。查询缓存自行持有已接受数据，避免 Manager 下次轮询覆盖，公开属性与查询同源。
- [ ] 新版本优先在一次原生读取临界区内取得 Raw、身份头、采样基准及统计，按已有扩展规则探测。旧插件分次读后比对版本，交错时放弃整次并在下次轮询重取，不在本帧自旋。无法证明一致时不发布新内容。T54 只改变读写临界区成本。
- [ ] 用当前单调时间在同一基准上计算 Sample，保留 CPU/GPU 各自时钟、插值、过期和手部独立时间。允许采样关节对应较早观测。只有新 Body 可计为新动作，保持原手部事件约定。无新数据时不刷新来源时间或重复触发。连续拒收后旧值按原时效失效，不得永久保鲜。

### T14　分区入选者不被旧轨迹占位 · 审计 1，独立行为变更

**落点**　`C/region_assignment.cpp`、`C/session.cpp`、`S/body_services.h/.cpp`、`U/HumanVisionSkeletonQueries.cs`。测试 `R/region_assignment`、`R/common_services`、`R/runtime_session`、`E/HumanVisionSdkQuery`，跑 M2、U1、D。

- [ ] 加 `FullSpareZeroAndReentry`，复用 `native-probe.log` 的 640×360 四等区、64×110 框，单区 y 从 30 变为 205，其余三区不动。逐点查 0/34/100/400/799/800/834 ms。旧版满员在 34–800 ms 入选 4 但 Raw 3，有余位时同区 Sample 可同时出现两人。另测同人短遮挡、连续空帧、近距离交叉、跨区、边缘抖动和 1/2/4/6/8 人。
- [ ] 将短遮挡的轨迹记忆和本帧对外占位分离。先沿用关联条件恢复可信原 ID。已有可靠新观测时优先发表，旧轨迹只保留有界关联信息，禁止新 ID 继承速度、滤波、手部和动作历史。按区去重时优先当帧有效 Raw，显示保持不能盖过新观测。不改全局 800 ms 过期条件，不挤掉其他区，不动无分区或有 GPU 裁剪 ID 的既有语义。
- [ ] 建议首版以通过既有分区与置信校验的唯一候选为准。确定性替换样例在 34 ms 应有 4 个 Raw，其他三人 ID 不变，每区 Raw、Sample 各至多一人。真正无人时 Raw 立即为 0，短暂显示保持按原规则衰减，不能进入动作。若真实回放增加 ID 切换，撤回该策略另测连续观测确认，禁止放宽通过标准。
- [ ] 标注真实四人跳跃回放，逐区列出入选、Raw、游戏有效、实际消费、最长连续缺失、换人首帧延迟、ID 切换及跨区数。每一段“持续入选但 Raw 为空”都要解释并验证。该项单独过审，不得把改变换人逻辑造成的计数增益报为性能收益。

**阶段出口**　T11–T13 各自验证负例、阳性对照、合法无人和旧插件。T14 另作开关前后业务回放。K 冲突、首帧误吞、混合身份、同槽双身份、重复动作均为零。任何一项失败，保留前一通过版本并记录尚未修复的风险。

## 阶段 2　重连、停更和退出有明确结果

### T21　解码、分析、模型与原图几何分开校验 · 审计 8

**落点**　`I/input_dimensions.h`、`A/mediacodec_source.cpp`、`A/native_vulkan_context.cpp`、`I/input_live.cpp`、`C/source_binding.cpp`、`U/Demo/Sdk/HumanVisionSdk.cs`、`U/Demo/Input/DemoModeSettings.cs`、`U/Demo/VideoPlayerFrameSource.cs`。对照 `native/input/shaders/input_yuv_to_rgba.comp` 和 `Y/yolo_tensor_pipeline.cpp`。测试 `J/native_decoder_format`、`J/native_source_metadata`、`J/android_input_capabilities`、`IE/AndroidRtspOutputSize`、`E/AnalysisContract`、`R/yolo_tensor_pipeline`，跑 I1、M3、U1、D。

- [ ] 写 `VisibleCropDrivesContract`，逐行执行下表。先记录 `ResolveInputDecoderHint` 在 4K 源、显式分析尺寸时返回 640×360 的现状。提示尺寸不等同于实际输出，不能直接断言原图被缩小。
- [ ] 连接前校验可知设置。取得流信息、格式变更和每次重连后再校验真实裁剪、旋转、比例及用途。解码提示优先来自码流/SPS，分析尺寸独立计算。记录请求、硬解器、实际解码、AHB、可见区、Live、分析和张量尺寸，附镜像、色域及范围。无法确认前不得发布错误变换。
- [ ] Live 按真实宽高预检现有 RGBA8 的外部内存、`SAMPLED + TRANSFER_DST + TRANSFER_SRC` 与两端导入。确认换代导致的绑定失败时按 T22 有界重绑。真实设备或格式错误明确标记预览不可用，保留独立分析的状态。

| 用例 | 期望 |
|---|---|
| 3840×2160 可见区、正常横屏中档 | 原图 Live 3840×2160，分析 640×360 RGBA，送模 640×384 RGB UINT8 NHWC，上下各 12 行、值 114。颜色、方向、坐标反变换正确 |
| 请求 1024×768 推出 512×384，或直接提交 640×384 分析图 | 当前严格 16∶9 分析合同明确拒绝，指出请求值、实际值与所需比例。640×384 是填边后的模型输入 |
| 实际 4∶3 而请求 16∶9，旋转或裁剪变化 | 按有效方向检查，禁止拉伸或隐式裁切。暂不扩展新比例，重建失败明确反馈 |
| `RtspTcp=false`、首路视频非 H.264、Live 任一轴超过当前 4096 上限 | 仅在不支持的 Android 路径给出具体能力错误，不改用户 URL、传输或自动降档。可选 Live 与必需分析的失败分开报告 |

### T22　统一可见代次，单独识别预览停更 · 审计 4、8

**落点**　`I/input_session.cpp`、`A/mediacodec_source.cpp`、`A/native_vulkan_image_service.cpp` 的 `DrainReader / Queue`、`C/source_binding.h/.cpp`、`C/runtime_controller.cpp`、`U/RuntimeLiveBindings.cs`、`U/HumanVisionRuntimeControl.cs`、`U/Demo/Sdk/HumanVisionSdk.cs`、`U/Demo/Input/HumanVisionNativeFrameSource.cs`、`V/NativeLiveFrameConsumer.cs`。测试 `R/native_source_binding`、`R/runtime_control`、`J/rtsp_session`、`IE/NativeLiveFrameConsumer`、`E/NativeLiveAttachment`、`P/HumanVisionSdkRuntime`，跑 M1、I1、U1、U2、D。

- [ ] 加 `ReconnectedBeforeQueue` 和 `LiveStallsWhileAnalysisAdvances`。暂停在 Streaming 已发未 Queue、新图入队未提交、旧推理刚完成、旧 RT 回调晚到、尺寸查询与绑定之间。分别跑同尺寸、不同尺寸及同帧号重启。先验证现有路径是否能读到旧状态。
- [ ] 在重连起点先撤销旧来源的可见性。用短锁发布同一份只读进度，含源、代次、状态、几何有效位及解码、分析接收、推理发布、Live 就绪各自最后成功帧与时间。各字段从同一版本拷出，禁止拼接多个时点。Streaming 只标明输入状态。每一路拿到新代有效数据才恢复该路，旧完成仅回收。
- [ ] `TryGetSourceProgress` 内部分流 Unsupported、Busy、NoData、失败。只有确认不支持才回退 Runtime 进度。`OnResult`、头像取图与同帧请求发布前再次校验。切区只撤销相关骨骼、动作和匹配，仍有效的同源 Live 可继续显示。
- [ ] 对 Live 维护独立最后前进时间。建议测试起点 `Tlive = max(3 × 实测源帧周期, 2 × A0 正常 Live 间隔 P99)`，只用有效稳态样本。无基线先保留现有超时策略并补采。上线阈值须经低帧率与正常抖动对照确认。测试阈值前、达到、超过及恢复。过期后取图不可用并回到占位，禁止用重复借用续期。仍在前进的分析不误判为断流。
- [ ] 断言跨代可见次数、旧人触发动作、旧尺寸 RT 发布、新代引用旧配置均为 0，首个有效新帧可恢复。真实停流与单路停更能从日志明确区分。

### T23　识别停更时定位到真实阶段 · 审计 7

**落点**　`K/rknn_backend.cpp`、`H/runtime_host.cpp`、`C/session.cpp` 的 `Diagnostics`、`C/source_binding.cpp` 的 `Run`、`C/runtime_controller.cpp`、`U/HumanVisionRuntimeControl.cs`。测试 `R/rknn_backend`、`R/plugin_host`、`R/native_source_binding`、`R/runtime_control`、`E/HumanVisionSdkLifecycle`，跑 M1、M3、U1、D。

- [ ] 写 `DecodeHealthyInferenceStopped`。维持解码前进，分别注入单帧错误、持续拒帧、领取/释放错误、搬运线程退出、`OutputsRelease` 失败使会话 `poisoned`。另用连续零人、仅 Live 停更和真实 RTSP 断流作反例。
- [ ] 后端报告通用故障类别和恢复能力，Host 保存阶段、错误码、最近成功 K、连续失败数和工作线程存活状态，控制器与托管端沿现有诊断/错误路径可见。不得靠上层解析厂商字符串决定恢复。
- [ ] 可恢复错误丢本帧、记原因，下一有效帧复位。连续无进展时按 T02 记录的最后成功时间撤销过期值。确定线程退出或后端永久失效时停止无效投递，报告须重建，安全退役后仅按原 NPU 配置重建。重建失败显式返回错误，禁止无界重启。
- [ ] 验收要求故障归类与注入逐项一致，永久失败后对失效上下文的新增提交为 0，旧结果不冒充新结果，正常无人持续发表，无静默 CPU 回退。恢复后的第一份身份通过 T11。

### T24　GPU 故障能结束宿主的无提示等待 · 审计 6

**落点**　`A/native_vulkan_context.cpp` 的 `RunFence`、`A/native_vulkan_image_service.cpp`、`A/mediacodec_source.cpp`、`I/input_session.cpp`、`C/source_binding.cpp` 的 `Close`、`C/runtime_controller.cpp`、`U/HumanVisionRuntimeControl.cs`、`U/Demo/Sdk/HumanVisionSdkLifetime.cs` 与 `HumanVisionSdk.cs`。测试 `J/native_gpu_producer`、`J/native_readback`、`J/input_gpu_sync`、`R/runtime_control`、`E/HumanVisionSdkLifecycle`，跑 I1、M1、U1、U2。

- [ ] 加 `RetireWithoutFenceProof`，用可控驱动边界分别注入确定未提交、提交不确定、设备丢失、等待失败、等待永不返回、已完成但 invalidate 失败。检查 `working=true / done=false`、`DrainReader`、Close 和托管退役链。故障注入在隔离进程执行，真实业务板只跑允许的恢复场景。
- [ ] 将工作线程是否存活、GPU 是否完成、内容是否有效分为三个事实。等待使用可检查停止的有界轮询，并在不依赖该线程返回的控制路径保留超时上报。已完成但失效失败只丢内容并安全退役。无法证明完成则隔离整组相关资源、设备和所有者，禁止重用、解映射或卸载。
- [ ] 在现有约 5 秒 `ERROR_RETIRING` 检查点验证宿主可见的阶段、请求号、代次、槽位、最后错误和处理意见。区分正常释放、仍可重试、终止性隔离。让 `StopSdk` 调用方收到明确失败或待退役状态，保留实际清理所有者。未安全释放不发 Stopped，不以每 1 ms 无限重试掩盖终止错误。无法在进程内恢复时明示需重启进程。
- [ ] 断言晚到真实信号只完成一次退役，未知完成状态下释放次数为 0，不占主线程等待。终止故障隔离单独记账并限制继续开新会话，禁止把隔离资源算成正常回收或正常稳定性通过。

### T25　覆盖事件未投递、通知失效和托管接管失败 · 审计 6、原案 5.2

**落点**　`I/input_live.cpp`、`I/live_bridge_state.h`、`U/Demo/Input/RuntimeLivePreviewConsumer.cs`、`V/NativeLiveFrameConsumer.cs` 的构造、`Tick / BeginClose`。测试 `J/live_bridge_lifetime`、`J/live_api`、`J/input_gpu_sync`、`E/NativeLiveAttachment`、`IE/NativeLiveFrameConsumer`、`IE/InputRetirementPumpEditMode`、`IP/NativeLiveDefaultSamplingFence`，跑 I1、U1、U2、D。

- [ ] 加 `ReservedEventInterrupted`、`BrokenSamplingSignal`、`AttachThenThrow`。在预留前后、录制后、投递不确定、暂停不再渲染、晚到回调、重复借用、消费者已绑定而构造失败、Close 抛异常等点中断。覆盖 eventfd 创建失败、描述符超限、读写不足、永久错误和可重试状态。
- [ ] 预留绑定操作号，只能对**确定未投递**且号相同的预约撤销。可能执行的回调保留全部引用直到真实完成或 T24 隔离。按读写方向处理 EINTR、EAGAIN 和不可恢复错误，永久错误不得恒为 Pending。采样通知失败不能让退役无声停住。
- [ ] 工厂接管失败时由当前所有者关闭，`BeginClose` 即使异常也在清理路径安排 `InputRetirementPump.Watch`，重复关闭幂等。真实采样沿用帧尾 `AccessQueue(flush:true)` 顺序，核对设备/目标代次、槽、帧序号和借用版本。再次借用后旧证明失效，所有 `SourceCopyLease` 完成且同帧保护已解除才允许归还。
- [ ] 断流后无下一帧也能推进退役。检查消费者、注册表、纹理、AHB、fd 和在途请求数。正常及可恢复场景回到基线，终止场景按 T24 记录，不发生双释放或未完成即覆盖。

**阶段出口**　按“故障点 × 最后成功帧 × 可见状态 × 清理所有者 × 是否可重开”逐格交证。可恢复场景必须实测恢复，不得以进程重启替代。不能安全恢复的场景必须明确失败且资源不再使用。

## 阶段 3　守住同帧拍照，建立修复版 A1

### T31　匹配前先测可用窗口，必要时保护一个候选 · 审计 5、原案 6

**落点**　`A/native_output_slots.h`、`I/live_bridge_state.h`、`C/source_binding.cpp`、`U/Demo/Input/HumanVisionNativeFrameSource.cs`、`U/Demo/Sdk/HumanVisionRuntimeView.cs` 的 `LateUpdate`、`V/NativeLiveFrameConsumer.cs`。测试 `J/native_live_contract`、`J/live_bridge_lifetime`、`R/native_live_bridge`、`E/NativePreviewOwnership`、`IE/NativeLiveFrameConsumer`、`P/HumanVisionRuntimeView`、`IP/NativeLiveDefaultSamplingFence`，跑 M2、I1、U1、U2、D。

- [ ] 写 `PhotoBeforeOldSlotReused`，让分析分别落后 0/1/2/3 个源帧，另测单路跳过、三槽压力、四人同时请求、换人、取消、超时和切源。每请求记候选、两路是否都接收、入 RT、结果到达、首次保护、回收、拒绝原因及成功裁剪。三张 RT 是在途保护容量，不能当作三帧历史。
- [ ] 若基线和延迟试验均满足有效请求，在本项保留验证即可。若同一人有效请求持续漏配，则只在已有 `MatchedColor` 请求窗口内，在旧图可归还**之前**暂留一个两路均接收且分析仍有效的源帧。以源、代次、配置、修订、帧号及请求号登记，结果到达再校验完整 K、最小序号、区域与稳定 ID。四人可共享同一底图、各自独立核对和释放。
- [ ] 若现有入口仅能获知匹配模式，先由 `HumanVisionRuntimeView` 在进入匹配模式时启用有界保留，消费者从首个可用共同候选开始。未传入 SDK 的人员条件仍由原游戏作最终核对。分析被替换或确认无相应观测时立即换下一个候选。超时、退出模式、换人、切源、取消结束逻辑保留，物理复用仍过 T25。禁止占满三槽、阻塞 Live、用最近图补拍或新增常驻 4K 历史池。
- [ ] 分别报告共同候选覆盖率、保留时长、成功率、等待 P50/P95/最大值和每种取消原因。在原请求时限内，正常受控有效请求必须同人同帧。无共同候选须明确失败且不出错片。原生 CPU 快照的 1080p 字节预算不能限制本路 4K Live。

### T32　按玩家实际操作冻结 A1 · 原案 6、7，审计 12

- [ ] **设置页**　经 `VenueSettingsController` 对照实物或色卡与标定点，检查原图尺寸、可见裁剪、原色、镜像、骨骼与画面对齐。保留可复核的同源帧号和图像样本，避免暴露用户影像。
- [ ] **开场和比赛**　`TrackingCameraManager.Update` 继续用 `TryGetInputFrame(-1)` 获取最新原图，各区用对应人员头部。新纹理或仅裁剪中心变化均更新。`HurdleKingManager` 动作以 Raw 唯一结果为准。检查四路头像无黑帧、串人、闪回、冻结、残留。禁止为追求同帧而阻塞比赛。
- [ ] **准备页**　按 `ReadyPhotoCapture.CaptureMatchedAsync` 走 `MatchedColor → TryGetMatchedFrame → 同帧人体 → 原图裁入 500×500`，在原异步等待前完成所需复制。四人各连续 10 次，固定分母 40，全部同人同帧。真实取消另建用例，不得把错误或超时改记为取消。
- [ ] **阶段判定**　A1 与 A0 按附录 D 交错，同样跑功能、回放与 30 分钟稳定性。正确性修复要求反例消失、体验底线通过、显示长尾无超出自然波动的恶化。单独报告换人策略差异。流畅度增益未达最终目标时仅可标“修复候选”，不能标“性能达标”。保留 A0、A1 的 SDK/Input 成对包、设置、清单及回退记录。

## 阶段 4　先做低成本、可单独撤回的优化

每个子项以当前通过包为 A，B 只加一项。先复现成本，记录相应工作量减少和板上变化。无稳定收益就关闭或撤回，不能因理论工作量下降自动纳入交付。

### T41　轻量进度、统计缓存与日志读取 · 原案 4.1、审计 9.1–9.2

**落点**　`N/stats_collector.h/.cpp`、`C/session.cpp`、`C/runtime_controller.cpp`、`U/HumanVisionRuntimeControl.cs`、`U/HumanVisionRuntimeSession.cs`、`U/HumanVisionManager.cs`。测试 `L/stats_collector`、`R/observation_journal`、`R/runtime_control`、`E/HumanVisionIndependentRuntime`，跑 M1、U1、D。

- [ ] 加 `ProgressWithoutRepeatedSort`。对 0/32/512 样本窗口分别连续读取 20,000 次，验证 P50/P95 与原算法一致。多读者在同一 Unity 帧读四次，插入失效、失败、重启和无新结果。记录排序次数、跨语言调用、持锁和等待 P99。旧主机 512 项单次均值约 35–38 微秒，仅作复现参考。
- [ ] **41a**　同会话同一 Unity 帧只复用成功的刷新。`PollLatestResult` 成功后取消 Manager 重复定时刷新，首次、失败、失效、状态变化必须重取。轻量进度不触发重型分位数。
- [ ] **41b**　一个已变化窗口只复制一次、排序一次，同时取 P50 和 P95。以窗口版本缓存，固定大小工作区，锁内只取一致数据，锁外计算后复核版本才提交。年龄和滑动速率按当前时钟更新。稳定版本重复查询新增排序为 0。
- [ ] **41c**　优先复用 T13 身份头。仍需追日志时按 T11 的独立游标用现有批量接口和小块预分配缓冲，保留未消费项。12,952 字节/条，64 条约 809.5 KiB/读者，避免无条件整环跨语言复制。若仍是热点才评估内部只读头接口。比较同一积压量下调用次数和总字节，回归手部插入、覆盖和末帧静默。

### T42　尺寸与诊断查询不额外借用纹理 · 审计 9.2

**落点**　`U/Demo/Sdk/HumanVisionSdk.cs` 的 `GetColorImageWidth / GetColorImageHeight`、`U/Demo/Input/HumanVisionNativeFrameSource.cs`、`V/NativeLiveFrameConsumer.cs`。测试 `IE/NativeLiveFrameConsumer`、`E/NativePreviewOwnership`、`IP/NativeLiveDefaultSamplingFence`，跑 U1、U2、D。

- [ ] 写 `MetadataDoesNotBorrow`，同帧反复查询宽高、可用性和序号，记录 `Borrow` 及采样证明版本。写入后、未发布、过期和换尺寸时均测。
- [ ] 从当前可见已发布帧读元数据，建议内部接口 `bool TryGetLiveMetadata(out int width, out int height, out ulong sequence)`，无效时保持原不可用返回。只读查询增量借用及新增采样提交为 0，不得用源提示尺寸冒充已就绪纹理。
- [ ] 真实 `GetColorImageTex / TryGetInputFrame(-1)` 仍执行借用与重借保护。现有游戏 `HurdleVisionMetrics` 真实取图造成的借用单列，保留现有取图语义。以同配置开关诊断对照采样次数和锁等待。

### T43　Live 正常使用时延后 CPU 快照分配 · 审计 10.1

**落点**　`C/source_binding.cpp` 的 `Open` 和预览线程、`C/preview_mailbox.h/.cpp`。测试 `R/preview_mailbox`、`R/preview_allocation_progress`、`R/native_source_binding`，跑 M2、M1、D。

- [ ] 加 `LiveOnlyDoesNotAllocateCpuMailbox`。核对 Live-only、首个 CPU 快照、多请求竞争、分配失败、请求中关闭、超预算、取消和不支持 `query_live` 的旧插件。
- [ ] **43a**　仅对 Live 可用且无需常规 CPU 预览的会话按需初始化 CPU 邮箱。首次真实请求由单一所有者分配，成功后整体可用，失败不留半初始化状态。保留旧插件启动行为及 CPU 快照原预算。
- [ ] **43b**　以请求、配置变化和关闭事件唤醒，消除无请求约 10 ms 周期轮询，检查丢唤醒。无 CPU 请求时该池分配与周期唤醒均为 0。记录启动峰值、稳态、换尺寸峰值、首次 CPU 快照和同帧头像等待，不能让延迟转移到首拍。
- [ ] 内存对账按 4K 临时图 1 + AHB 3 + Unity RT 3，以及 1080p CPU 缓冲 3 + 1，合计约 253.13 MiB 逻辑容量。CPU 部分约 31.64 MiB。共享导入视图不重复计，物理节省以实际分配计数和进程/图形内存同窗采样为准。

## 阶段 5　只改长帧证据指向的 CPU 路径

640×360 RGBA 紧排约 900 KiB。回读、`input_`、遮罩、`body_` 四次整图复制合计约 3.52 MiB/完整帧，30 帧约 105.47 MiB/s 逻辑载荷。每一步标实际次数、字节、竞争时间、是否被提前替换和最终消费情况。不得把它直接当作 DDR 实测值。

### T51　回读复制移出图像服务锁 · 原案 3.1

**触发**　Unity 获取几何或渲染领取被 `Copy` 持锁阻塞。**落点**　`A/native_vulkan_image_service.cpp` 的 `Copy / Release / Retired / DrainReader`、`A/native_output_slots.h`、`A/native_vulkan_context.cpp`。测试 `J/native_readback`、`J/native_gpu_producer`、`J/live_bridge_lifetime`、`R/native_source_binding`，跑 I1、M1、D。

- [ ] 加 `ReleaseDuringUnlockedCopy`。在读者登记后暂停，交错 Release、双读、Stop、Drain、重配、目标容量不足、失效失败和旧代返回。验证并发几何查询无需等整图复制，槽在最后一个读者退出前不能被覆盖、解映射或销毁。
- [ ] 保留 GPU 写→主机读屏障、真实生产者完成及工作线程等待。非一致性内存在完成后按完整合法映射范围执行 `vkInvalidateMappedMemoryRanges`，失败不发布。锁内验槽、代次、序号、租约、映射、容量、停止状态，增加在途读取计数并保存地址与 `rgba_bytes`。
- [ ] 锁外复制到预分配目标，使用作用域守卫逐路径归还读者。短锁复核代次、序号和停止状态，过期返回原无帧语义，上层仍按合同先归还租约再处理 `NO_FRAME`。并发释放只注销一次，等待不占用该互斥锁。要求逐字节一致，读者及租约归零，相关等待长尾可重复下降。

### T52　独立选择主机可缓存内存 · 原案 3.1

**落点**　`A/native_vulkan_context.cpp` 的 `MakeStaging / RunFence`。测试 `J/native_readback`、`J/input_conversion_api`，跑 I1、D。

- [ ] 写 `CachedMappingStillInvalidatesWhenRequired`，记录原内存类型和允许的类型掩码。若已含 `HOST_CACHED` 或无可用候选，跳过并记录。
- [ ] 分别测试可映射且缓存一致、可映射可缓存但须显式失效的类型。缓存性和一致性独立判断。用写入至可读、失效和复制总时长 P95/P99 与显示长帧决定取舍，验证 T51 所有错误分支。无收益或申请失败走旧选择。

### T53　会话只交换完整帧所有权 · 原案 3.2、审计 10.2

**落点**　`C/source_binding.cpp` 的 `Run`、`C/session.h/.cpp` 的 `Submit` 和协调线程、`N/latest_frame_slot.h/.cpp`、`H/runtime_host.cpp`。测试 `L/latest_frame_slot`、`R/native_source_binding`、`R/runtime_session`、`R/plugin_host`，跑 M1、M2、D。

- [ ] 加 `LatestReplacesPendingOnly`。用输入线程快于推理的序列验证池满、写入中换源、提交后调用者立即改写原内存、慢读者、遮罩、关闭和最后一帧静默。断言正在使用的图像校验和不变，最后一份可接纳任务可被处理。
- [ ] **53a**　尺寸确定后按并发所有者数配置有限自有池，标记空闲、写入、待处理、处理中。锁外完成必要复制，锁内只复核来源、代次、配置、区域修订并交换完整帧与元数据。最多替换未开始任务，池满分类计数。
- [ ] **53b**　仅内部可接管路径将回读直接写入独占缓冲，随即归还 Input 槽。遮罩只写独占帧，推理完成才归还。RKNN 不持有 AImage、回读槽或借用的外部指针。保持公开提交返回前复制、其他模型及旧后端路径。逐点记录减少的复制与会话锁等待，确认在途上限和内存不随时间增长。

### T54　只在读取仍有竞争时隔离原生快照 · 原案 4.1

**依赖**　T11–T13 已保证一次提交一致。**落点**　`C/session.h/.cpp`、`C/runtime_controller.h/.cpp`、`C/runtime_control_c.cpp`、`U/RuntimeControlBindings.cs`。测试 `R/runtime_session`、`R/runtime_control`、`R/observation_journal`、`E/HumanVisionIndependentRuntime`，跑 M1、U1、D。

- [ ] 加 `PinnedReadersDoNotLoseFinalState`。固定慢读者占满槽位，写入新结果、零人、切区和停止，最后一次发布后停止输入。验证旧版本不混写、有效末帧最终可读、撤销可见性即时生效、关闭不悬空。
- [ ] 可从 3 个预分配只读槽和 1 份有界待发布状态起测。协调线程组装 K、Raw、采样历史、关联统计。控制器短锁取得会话存活凭据并固定版本，读者锁外复制后归还，不持图像。写者用空闲槽切换发布索引，拥塞时仅合并尚未显示的状态并计数，读者释放时唤醒发布。
- [ ] 完整观察日志仍按原容量独立写入，失效和合法无人不得被合并吞掉，旧代不再可见。回归旧插件、日志丢失计数和无新推理时的采样更新。若收益小于波动，保留 T13 的一致性修复即可。

### T55　遮罩与输入张量快速路径 · 审计 10.2

**落点**　`S/region_mask.h/.cpp`、`C/session.cpp`、`Y/yolo_tensor_pipeline.cpp`。测试 `R/common_services`、`R/region_assignment`、`R/plugin_host`、`R/yolo_rgb_preprocess`、`R/yolo_tensor_pipeline`，跑 M2、M3、D。

- [ ] 新增 `MaskAndTensorByteOracle`，同帧同时间戳逐字节比对遮罩后有效像素和送模缓冲。覆盖无区、重叠、间隙、边缘、尺寸变化、奇数步长、通道、镜像、裁剪与非整数映射。先证明主机和 ARM64 参考路径一致。
- [ ] **55a**　无区且允许复用时跳过整图复制。按尺寸和修订缓存每行保留区间并集，保持原边界取整，遮罩不可写到共享帧。暂不前移限频。若另测提前限频，须逐帧证明手部、修订、调度信用及丢帧语义一致。
- [ ] **55b**　仅当有效区确实 1∶1 且格式与变换支持时，上下各填 12 行 114，有效区按行去 Alpha 写 RGB。其余走通用双线性路径。任一有效字节偏差即退回参考实现。

### T56　减少重复输出校验与诊断开销 · 审计 10.2

**落点**　`K/rknn_backend.cpp`、`Y/yolo_decoder.cpp`、`Y/yolo_tensor_pipeline.cpp`。测试 `R/rknn_backend`、`R/yolo_decoder`、`R/yolo_tensor_pipeline`，跑 M3、D。

- [ ] 写 `RejectNonFiniteOnEveryRoute`，在两组输出首、中、尾注入 NaN、正负 Inf、截断与错误形状。测 5040×(65+51) 个 FP32 每次约 2.23 MiB 的真实扫描时长，统计字符串格式化开销。
- [ ] **56a**　热路径缓存结构化数值，按需生成诊断文本，保持错误细节。**56b** 单独评估同一所有者、同一版本、同一不可变输出上的校验结果复用。无法证明来源与不变性就保留两处检查，通用插件入口必须继续拦截非法数据。
- [ ] 非法输出接受数为 0，张量、合法解码结果与错误传播合同一致。以端到端耗时和板上波动决定去留，禁止只按扫描次数计收益。

## 阶段 6　保留原图与全部同步条件的渲染优化

T61、T62 依据各自证据选择。T63 与 T64 是两条独立的可选路径。T65 必须单独立项，默认不进入首版。每次切换只允许在新会话或安全重建点，禁止在途热切换。

### T61　把驱动调用移出共享状态锁 · 原案 4.2

**落点**　`I/input_live.cpp` 的 `Prepare / Poll / RenderLive / SubmitLive`、`I/live_bridge_state.h`、`V/NativeLiveFrameConsumer.cs`。测试 `J/live_bridge_lifetime`、`J/live_api`、`J/native_live_contract`、`IE/NativeLiveFrameConsumer`、`IP/NativeLiveDefaultSamplingFence`，跑 I1、U1、U2、D。

- [ ] 加 `InlineAndDeferredSubmitVsStop`，模拟 `AccessQueue` 同步回调和延后回调，在预留、录制、提交和完成之间分别执行 Stop、Poll、换尺寸、设备变化。现有 `AccessQueue` 入口已在锁外，重点测回调重入锁及导入、`AccessTexture` 和 `QueueSubmit`。
- [ ] 短锁预留唯一操作号，固定句柄、设备/目标代次、帧、槽、命令资源、纹理和租约。避免持 Live 锁长等图像锁。Unity 允许的回调在共享锁外访问驱动，由唯一所有者串行化队列、命令池和 fence。`Poll` 不查正在重置的 fence。
- [ ] 短锁复核操作号和代次，仅发布仍有效的已完成结果。过期只回收，提交不确定按 T24 隔离。无新图直接返回既有状态。通过条件为无双提交、无越代、无主线程等待 GPU，且回调相关锁等待明显低于 A。

### T62　合并纯空回调 · 原案 5.1

**落点**　`V/NativeLiveFrameConsumer.cs` 的 `Tick`、`I/input_live.cpp` 的 `Prepare / Poll`。测试 `J/native_live_contract`、`J/live_bridge_lifetime`、`IE/NativeLiveFrameConsumer`、`IP/NativeLiveDefaultSamplingFence`，跑 I1、U1、U2、D。

- [ ] 加 `NoNewImageStillRetires`。统计每帧事件、获得新图、仅推进采样、回收、重配、关闭及纯空回调。分别验证同一序号重复 Tick、生产者恰好更新、断流、无新图但采样或复制刚完成。
- [ ] 只有无新图、无采样请求、无在途或完成通知、无重配/回收/关闭工作才合并。发布序号只作提示，领取仍核对真实槽位。保留三张 Unity RT 和两路独立调度。
- [ ] 证明纯空调用及其 CPU 开销下降，唤醒无漏失，断流后不需要新视频才能完成关闭。头像新纹理率、延迟、同帧成功率和退役满足附录 D。

### T63　仅对内部 CPU 消费路径试省分析 AHB 复制 · 审计 10.2

**落点**　`A/native_vulkan_context.cpp` 的 `RecordOutput / ConvertBranches`、`A/native_vulkan_image_service.cpp`、`C/source_binding.cpp`。测试 `J/native_readback`、`J/native_gpu_producer`、`J/input_conversion_api`、`R/native_source_binding`、`R/native_input_gpu_source`，跑 I1、M1、D。

- [ ] 加 `ReadbackOnlyRequiresNegotiation`，核对当前帧实际是否仅用于 staging。覆盖原生图像消费者、旧插件、未协商、混合消费、设备变化及失败重试。没有明确内部能力时维持原路径。
- [ ] 只在双方能证明该分支无任何图像或同步 fd 消费者时，单独试验省掉无消费者的分析 AHB 写入及相应导出。保留 GPU 到主机同步和失效，不能产生半有效的公开图像或伪造 fd。AImage 生命周期覆盖所有读取。
- [ ] 公开图像内容、句柄、完成信号及释放合同不变。检查读回每字节、fd 数、Live 质量和分析发布年龄。无可量收益或协商不完整即关。

### T64　Live 直接写入共享 AHB · 原案 5.2、审计 8、10

**落点**　`A/native_vulkan_context.cpp` 的 `MakeOutput / PrepareLive / RecordOutput / ConvertBranches`、`I/input_live.cpp` 的 `Import`。测试 `J/android_input_capabilities`、`J/ahb_image_cache`、`J/input_conversion_api`、`J/native_live_contract`、`R/vulkan_device_identity`、`IP/NativeLiveDefaultSamplingFence`，跑 I1、M4、U2、D。

- [ ] 仅当 GPU 时间线证明 4K 中间复制限制显示时进入。加 `DirectLiveCapabilityAndFallback`，按真实 4K extent、RGBA8 UNORM、外部内存，验证现有全部用途再加 `STORAGE` 的组合，核对 AHB usage、格式、视图、内存类型、两端导入、设备标识与驱动。逐点注入不支持和分配/导入失败。
- [ ] 默认关闭。只将 Live 转换目标从临时图换成可写 AHB。保持 YUV 颜色、范围、裁剪、旋转、镜像、图像布局、写入屏障及队列族所有权交接。保留 AHB→Unity RT 最后一次复制，校验 Linear/sRGB 工程无二次编码。T25 全部保护逐项重跑。
- [ ] 初始化任一检查失败继续用原临时图。运行中失败先隔离，确认安全后下一次重建回退。对同源色卡、运动帧和逐人头像核对通道、色差、方向、边缘及裁剪位置，结果有不可解释差异即关闭。
- [ ] 3840×2160×4 约 31.64 MiB，若每秒实际转换 30 张，少一次复制约减少 949 MiB/s 逻辑载荷。按实际转换次数计，不承诺帧率。仅凭省掉复制不能放行，必须有真实显示收益且满足 D。

### T65　共用提交仍拖慢分析时再拆分 · 原案 5.2 后续实验

**落点**　`A/native_vulkan_context.cpp`、`A/native_vulkan_image_service.cpp`、`A/native_output_slots.h`。测试 `J/input_split_schedule`、`J/native_gpu_producer`、`J/native_readback`、`J/native_live_contract`，跑 I1、U2、D。

- [ ] 加 `BothBranchesKeepSourceUntilLastRead`，先测单路与双路 GPU 时间、分析发布时间和预览等待。仅当同帧等待关系清楚、早先方案仍不能达到目标才继续。
- [ ] 同源有序提交、各自命令与完成通知，最后一次 GPU 读取完成才归还 AImage。覆盖仅一路有空槽、两种完成顺序、第二路提交失败、关闭和限频。未知完成一律按 T24 隔离。
- [ ] 验收分析发布年龄确实下降，预览无饥饿、两路均可前进、共同候选覆盖和拍照不下降。无收益就保留现有同源一次提交和分支独立选槽。

## 阶段 7　隔离其他平台维护，按证据交付

### T71　设置往返 · P3，审计 11

**落点**　`U/Demo/Settings/HumanVisionSettingsData.cs`、`U/Demo/Sdk/HumanVisionSdkOptions.cs`、`U/Demo/Input/DemoModeSettings.cs`。测试 `E/HumanVisionSettingsDemo`、`E/HumanVisionPreset`、`E/DemoSettings`，跑 U1。

- [ ] 加 `SettingsRoundTripPreservesExecutionPolicy`。逐字段对照新建、保存、重开、旧版缺字段、显式 false 与自定义传输。重点核对执行策略、预览、按模型尺寸、来源和配置名，不能依赖游戏 `VisionGameSettings` 再补写。
- [ ] 补齐双向转换，缺字段按历史默认兼容，显式设置不被覆盖。旧文件、新文件、新旧插件和游戏现行显式配置均通过，单独提交，不夹入 Android 性能包。

### T72　Windows 与兼容输入 · P3，审计 11

- [ ] **72a**　`I/input_session.cpp`，`J/rtsp_session`、`J/input_frame_ring`，跑 I1。测 Windows CPU 预览复制和 Stop 竞争，确有影响时采用 T51 的只读固定与短锁复核。复制期间旧帧不复用、关闭有界，Windows 另报 P99。
- [ ] **72b**　`runtime/plugins/backend/ort/ort_plugin.cpp`，`R/backend_plugin`、`L/onnx_runtime_backend`、`R/yolo_tensor_pipeline`，跑 M3。测张量副本，增加调用者提前改写和异步持有用例。仅当整个使用期可证明拥有稳定输入才省复制，其他保留，结果及生命周期与参考一致。
- [ ] **72c**　`U/Demo/VideoPlayerFrameSource.cs`，`E/InputAdapter`、`P/HumanVisionSdkRuntime`，跑 U1、U2。关闭兼容输入时保留在途读回目标，验证暂停、切场景、失败、晚到完成。只有确认本源请求完成才释放，评估移除阻塞其他请求的全局等待。三项独立建基线，不作为 RK3588 长帧归因。

### T73　构建可重现 · P3，审计 11

- [ ] **73a**　`tests/native/CMakeLists.txt`、`native/input/CMakeLists.txt`、`tools/test/run_native_tests.ps1`。用缺 `vk_video` 的旧 NDK、完整 NDK、无效显式路径及全新构建目录测试。按实际头依赖检查所需文件，显式失败给出缺项，自动探测仅选完整候选。记录 Runtime 的 `ANDROID_NDK_ROOT` 与 Input 的 `HV_INPUT_VULKAN_ANDROID_HEADER`，禁止悄悄少注册测试。
- [ ] **73b**　按构建日志的文件、行、告警号去重，先处理有截断或符号风险的生产路径，再处理遮蔽、旧接口、编码和测试告警。审计增量日志 64 条告警不等于 64 个缺陷。各组分别跑 M 全量、I1 和架构检查。保持 V1 结构及对外类型，不全局关告警。

### T74　所有候选均需完成的交付检查 · 原案 7、审计 12–13

- [ ] 在独立干净目录生成同一提交对应的 SDK/Input 配对包。核对 V1 ABI、旧插件、新旧交叉组合的能力与明确拒绝路径、Android arm64 装载、Windows x64 及 Unity 2021.3.45f1 导入。禁止把诊断 DLL、错误 RKNN 开关或旧包缓存用于最终验收。
- [ ] 完成附录的 M 全量、I1、U1、U2、Q、相关黄金回放和 D。保留版本、源码差异、构建命令、各库与模型哈希、实际后端、测试计数、原始证据、未通过项、风险与开关默认值。无板上证据时只签主机结论。
- [ ] 按 A0、A1、最后通过包、最终候选分别保存配置和 SDK/Input 全对。实际演练回退一次，复核启动、首帧、四区和一轮拍照。出现跨代、错误动作、串人、颜色异常、提前复用或泄漏立即停止候选，先安全退役再恢复上一完整配对，禁止热替换在途库。
- [ ] 对最终提交给出“修复已验证 / 性能达标 / 证据不足 / 拒绝”分项结论。公共 RKNN-OFF 与本地 RKNN-ON 分目录、分哈希、分验收，历史发布清单不覆盖。此计划不包含对外发布、改客户工程、换模型或上传私有资源。

## 附录 D　RK3588 同板验收单

本节沿用原案的建议性能目标。新增的 A1、换人首帧、停更阈值试验、自然波动计算和故障判据是本方案的工程建议。以下均为待验证标准，不能据此推算设备已达到的 FPS 或故障频率。

### D1　对照设计

1. 固定同一台客户 RK3588、实际宿主与相同构建选项的 AAR，固定固件、驱动、刷新率、温度区间、供电、网络及同一四人 4K 片段的帧率、码率、时间轴和动作。先用可重复 RTSP 回放，再以现场摄像头走真实操作。记录实际硬解器、`actual_backend` 和原图/张量几何。设备、配置或片段变化另建组。
2. 每组先单记冷启动到加载完成、首个 Live、首个新结果、四区首次有效，再同温预热。每轮按 **A → B → B → A**，至少三轮，共至少 12 跑。分开开场运镜和正式比赛，原录屏 15–25 秒只是开场定位参考，以相同场景事件切窗。同一比较不得混入设置页、拍照等待、断流或故障注入时段，异常窗口另报。
3. 顺序为 A0 对 A0d 查开销，A0 对 A1 查修复影响，上个通过包对单变量 B 查局部收益。保留的组合再对 A1 查累计收益，最终包还须对 A0 查整体达标。身份修复若令旧指标不可信，按同一逐帧定义重算 A0，无法重算就标证据不足，禁止把阈值逐级乘 97%。
4. 分阶段汇总原始呈现间隔样本算 P95、P99 和最大值，不取各轮 P99 的平均。长帧次数按 `60 × 超阈值数 / 有效秒数` 计算。每轮保留原始数、分母、温度和中断记录。建议用各轮首尾 A 同项差的最大绝对值作自然波动带，报告各轮方向。差值未超波动、方向相反或样本过少就扩样，结论暂缓。
5. 最终配置关闭详细诊断，完成至少 30 分钟连续运行。期间重复设置、四路头像、拍照、断流、同尺寸/变尺寸重连、切场景、暂停恢复和关闭重开。建议可恢复切换每类至少 10 次，另记切换前、峰值、稳态与安全退役后的资源数。终止性故障用隔离用例验证。

### D2　放行表

| 指标 | 计算与目标 | 拒绝或暂缓条件 |
|---|---|---|
| 实际显示 | 每阶段列 P95、P99、最大值和每分钟 >33.3、>50、>66.7 ms 次数。最终相对 A0 的 P99 降低 ≥15%，>50 ms 次数/分钟降低 ≥30%，且超出波动 | 两个阶段分别判定，禁止以比赛平均掩盖开场。基线异常数为 0 要保持 0，不算百分比。无实际呈现数据只能报 Unity 指标 |
| Unity 主线程 | 同一 Unity 帧中 SDK 同步读取的锁等待去重求和，再算 P99，目标 <1 ms。另报 Unity 帧间隔 | 逐个回看 >50 ms 帧，标注持锁者、渲染、GPU、调度、GC 或未定位，禁止用推理总时长代替等待 |
| 结果正确性 | K 冲突、跨代可见、首帧误吞、同槽双身份、同区重复、重复动作均为 0。区分有效无人、未就绪、过期和失败 | 错误身份、失效后冒出旧人或无证据地报告新结果，直接拒绝 |
| 识别质量 | 同一输入帧/时间/区域的遮罩有效像素与送模张量逐字节一致。标注回放逐人比对关键点、轨迹断裂、ID 切换、漏跳、误跳和跨区。非行为优化保持相同解码与分区结果 | 不新增漏判、误判、身份切换和未解释轨迹断裂。T14 的预期差异逐帧单列，由真实片段验证 |
| 实际消费 | 原生新结果率、游戏实际消费率、四区各自有效骨骼率分别 ≥ 对照的 97%。结果年龄 P95 增幅 ≤5 ms | 有人在场的同一标注时间窗逐区统计，分别报最长连续缺失和入选→Raw→有效→动作消费。某区不达标不能用整体平均补偿 |
| 头像和照片 | 原图尺寸与四路显示保持。新纹理率 ≥97%，各路画面更新间隔 P95、头部与画面时间差绝对值 P95 各增幅 ≤5 ms。受控照片同人同帧 40/40，均为 500×500 | 错位、色变、黑帧、闪回、串人、冻结或有效请求超时均拒绝。照片同时报告延迟与取消原因 |
| 稳定性 | 正常使用与可恢复故障无新增崩溃、死锁、GPU 校验错误、租约泄漏或持续内存增长。终止性注入有可见结论且无提前释放 | 即便长帧改善，任一正确性、图像、资源安全条件失败也撤回。实际资源趋势缺失时不得写“无泄漏” |

**日志核对**　同窗口对照 `[HurdleVisionFps]` 的 `actual_backend / native_input_fps / native_fresh_fps / consumed_pose_fps / roi_valid_pose_fps / unity_texture_fps`。预览、推理、游戏消费与逐区有效骨骼分列，不把重复采样、重复借用或轮询次数计入新帧。比赛中 RuntimeView 通常禁用，`exact_matched_fps=0` 可正常，拍照单验。SDK 看不到的游戏实际消费与显示时点由已有游戏日志、受控验证程序和系统跟踪补证。无数据、跨时钟未对齐、速率基线为零或标注窗内没有相应人员时，注明不可比并补采，不能判通过。

**停止条件**　已达到性能目标并通过所有底线就交付最小改动集。若长帧时 SDK 读取、渲染回调及 GPU 工作均平稳，停止扩改 SDK，保留证据并将游戏渲染、GC、系统调度和显示节奏列为下一调查范围。若解码先停顿，转查源端、传输、硬解和取图积压。任何缺证据的原因保持未定位。

### D3　每次评审只填一行结论并链接原始数据

| 任务/版本/开关 | 证据目录与哈希 | 复现输入及前后结果 | 同板阶段与 A/B 数值、波动 | 逐区最差值、照片、退役 | 决定与回退包 |
|---|---|---|---|---|---|
| 填一个变量 | manifest、日志、XML、trace | 断言、失败数、原因 | 开场和比赛分行 | 各项标通过/失败/未测 | 保留、撤回、跳过或补证 |

## 附录 M、I、U、Q　自动验证入口

审计时 Windows x64 Release 运行记录为 Runtime **576/576**、Input **74/74**，早先筛选的 200 项已包含在 576 内。证据文件为 `runtime-tests-all.log`、`input-tests.log`。当时 `HV_ENABLE_RKNN=OFF`。这些是历史参考，新用例加入后核对实际注册项和执行明细，不能把原数字当作本次结果。合成框、可控时钟和故障注入只验证边界，禁止替代真实识别验收。

### M 与 I　原生测试

在独立 SDK 验证副本的源码根目录使用 PowerShell 7、MSVC 14.44 x64、已锁定依赖。以下是本机路径示例。在新 PowerShell 进程中指定完整的 Windows 测试声明头，避免污染 Android 工具链。Input 使用其单独锁定的 NDK 和 FFmpeg 依赖。先检查所有命令的退出码，失败立即停止本组。

```powershell
$ErrorActionPreference = 'Stop'
$env:ANDROID_NDK_ROOT = 'D:/Developer/AndroidStudioSDK/ndk/28.2.13676358'
$bin = 'D:/Microsoft Visual Studio/Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin'
$ctest = Join-Path $bin 'ctest.exe'
$groups = @{
  M1 = 'RuntimeControl|RuntimeSession|RuntimeHost|RuntimeGpuComposition|ObservationJournal|FrameEnvelope|FrameRateCredit|StatsV2|StatsCollector|NativeSourceBinding|NativeGpuProducer'
  M2 = 'CommonServices|RegionGpu|YoloRegionCandidate|LatestFrameSlot|NativeLiveBridge|PreviewMailbox|PreviewAllocationProgress|RuntimeSession|RuntimeHost|FrameRateCredit'
  M3 = 'Rknn|YoloTensorPipeline|YoloRgbPreprocess|YoloDecoder|YoloCpu|FiniteTensor|BackendPlugin|OnnxRuntimeBackend|OnnxBackendDiagnostics'
  M4 = 'UnityVulkanAndroidAdapter|UnityVulkanBridgeContract|VulkanDeviceIdentity|Ahb|PluginAbi|CApi|api_contract'
}
$group = 'M1'
pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter $groups[$group]
if ($LASTEXITCODE) { throw 'SDK build or tests failed' }
& $ctest --test-dir build/windows-test -C Release --no-tests=error --output-on-failure -R $groups[$group]
if ($LASTEXITCODE) { throw 'Selected SDK group failed' }

$ndkInput = (Resolve-Path 'out/exercise11-bottleneck-20261126/native-trace/android-ndk-r23b').Path
pwsh -NoProfile -File tools/package/build_input_native.ps1 -Platform Windows -AndroidNdk $ndkInput -RunTests
if ($LASTEXITCODE) { throw 'Input build or tests failed' }
& $ctest --test-dir out/input-native/windows -C Release --no-tests=error --output-on-failure -R '^input[.]'
if ($LASTEXITCODE) { throw 'Input suite failed' }
```

- **M1–M4**　将 `$group` 设成相应组，M 和 I 两段按需执行。筛选脚本已跑一次，直接 CTest 复核用于防止空匹配。新增用例放入对应已有套件或显式扩充筛选器，核对新增名称确实出现。**M 全量** 在重新构建后执行 `pwsh -NoProfile -File tools/test/run_native_tests.ps1`，再核对完整日志、注册清单、跳过数和新增用例。
- **I1**　执行 Input 部分。上方示例的 r23b 是本机已有 23.1.7779620，异机用相同受控来源替换。首次配置须让 `native/input/CMakeLists.txt` 的 `HV_INPUT_VULKAN_ANDROID_HEADER` 指向同一 NDK 内的 `toolchains/llvm/prebuilt/windows-x86_64/sysroot/usr/include/vulkan/vulkan_android.h`。现有脚本的 `-AndroidNdk` 会复制核心头，不能代替该独立缓存项。若默认目录不存在，在隔离的构建脚本中给对应 CMake 配置显式传入该 FILEPATH 并记录。不得混用不同版本头或默默跳过 Vulkan 测试。
- **复现旧反例**　将证据 ZIP 解压到独立目录，阅读 `复现说明.md` 后运行 `pwsh -NoProfile -File ./Run-AuditProbes.ps1`。脚本默认加载原游戏 `Library/ScriptAssemblies`，只能用作原始对照。候选复测以含对应新包的隔离工程通过 `-Game` 指定，并核对实际加载路径。脚本运行成功仍须检查日志中的输出是否符合新断言。

### U1、U2　Unity 包与生命周期

先用 `pwsh -NoProfile -File tools/package/compile_managed.ps1` 检查对应 Demo 源编译。再准备隔离的 Unity 2021.3.45f1 测试工程，明确引用成对候选，`Packages/manifest.json` 的 `testables` 包含 `com.blazetc.humanvision` 和 `com.blazetc.humanvision.input`。核对包解析路径、插件导入设置、测试程序集和模型依赖。设置 `HV_UNITY_TEST_PROJECT` 为该隔离工程的绝对路径，不指向客户工程。启用图形设备，不加 `-nographics`，确保结果 XML 为新生成。

```powershell
$unity = 'D:/Developer/2021.3.45f1/Editor/Unity.exe'
$project = (Resolve-Path -LiteralPath $env:HV_UNITY_TEST_PROJECT).Path
$run = New-Item -ItemType Directory -Path ("out/sdk-verify-" + [guid]::NewGuid().ToString('N'))
foreach ($mode in 'EditMode','PlayMode') {
    $xml = Join-Path $run.FullName "$mode.xml"
    $log = Join-Path $run.FullName "$mode.log"
    $arguments = '-batchmode -projectPath "{0}" -runTests -testPlatform {1} -testResults "{2}" -logFile "{3}"' -f $project,$mode,$xml,$log
    $process = Start-Process -FilePath $unity -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $xml)) { throw "$mode execution failed" }
    [xml]$report = Get-Content -LiteralPath $xml -Raw
    $result = $report.'test-run'
    if ([int]$result.passed -lt 1 -or [int]$result.failed -ne 0 -or $result.result -ne 'Passed') { throw "$mode tests failed" }
}
```

**U1** 对应 EditMode，**U2** 对应 PlayMode。聚焦时在参数串加入 `-testFilter` 和目标测试完整名称。全量后检查 XML 中每个指定类和用例的实际结果，显式记录平台限定、跳过和不确定项。设备阶段另跑真实采样和重借路径，Editor 空设备或不满足前置的跳过项不能代替 Android 验收。

### Q　架构、打包与真机候选

```powershell
py -3 tools/maintenance/check_architecture_boundaries.py
py -3 tools/maintenance/generate_component_catalog.py --check
py -3 tools/package/check_input_package.py --root upm/com.blazetc.humanvision.input
py -3 tools/test/verify_upm_git_newlines.py
py -3 -m unittest discover -s tools/package -p test_package_release_snapshot.py
```

逐条检查退出码。若涉及模型工具，再跑 `py -3 -m unittest discover -s tests/reference -p "test_rknn*.py"`。架构边界在每项任务后执行，组件目录有变化时同步核验，完整包检查在阶段收口执行。历史 `release-042-authority.json` 只用于核对原始版本，不得修改它去适配候选。

**Android 私有构建条件**　使用 T01 锁定的依赖、NDK 和构建参数，独立输出目录，arm64-v8a、API 26、Release。Input 入口 `pwsh -NoProfile -File tools/package/build_input_native.ps1 -Platform Android -AndroidNdk $ndkInput`。在隔离构建副本执行并核对生成的着色器、哈希和构建记录。SDK 按 `tools/package/build_live_native.ps1` 的 Android 配置复用依赖参数，另设私有构建目录和 `-DHV_ENABLE_RKNN=ON`，按 `runtime/CMakeLists.txt` 校验锁定的 RKNN 头与运行库。默认公开脚本不会自动打开该选项。检查 CMakeCache、库、模型及 profile 后，重建隔离 AAR 和宿主测试包，安装包再复核 T01。禁止仅替换本地 .so 就判定实际加载成功。

## 来源与任务对照

| 来源 | 任务与验收 |
|---|---|
| 原案 1、2 固定基线，定位长帧 | T01–T03、D1 |
| 原案 3.1、3.2 回读与重复复制 | T51–T53、T55、D2 |
| 原案 4.1 结果快照与统计 | T11–T13、T41、T54 |
| 原案 4.2、5.1、5.2 渲染、预览、完成条件 | T24–T25、T61–T65 |
| 原案 6、7 头像、精度与交付 | T14、T31–T32、T74、D1–D3 |
| 审计 1、2、3 满员、身份和缓存 | T14、T11、T13，重复发布另见 T12 |
| 审计 4、5、6、7 跨代、拍照、退役、停更 | T22、T31–T32、T24–T25、T23 |
| 审计 8、9 几何、口径和诊断开销 | T21–T22、T02–T03、T12、T41–T42 |
| 审计 10 内存、复制、遮罩、张量和扫描 | T43、T51–T53、T55–T56、T63–T64 |
| 审计 11、12、13 维护、排序和证据边界 | T71–T74、阶段总表、附录 D/M/I/U/Q |

**最终判断原则**　先证明每个人拿到谁、哪一帧、哪一代的结果，再证明哪些等待拖慢了实际显示。修复可独立交付，性能项逐个选取，任一安全或体验底线失败就退回最近通过的配对版本。
