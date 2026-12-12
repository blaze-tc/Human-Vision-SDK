# RK3588 阶段 0 采集

在独立分支运行，所有生成文件放在主工程的 `.codex/rk3588-stage0/` 内。Python 3.11+，仅标准库。先设置 PowerShell 的 `$cache`、`$aar` 和 `$game` 为该目录、实际 AAR 和隔离游戏工程路径。

```powershell
py -3 -B -m unittest discover -s tools/test/stage0 -p "test_*.py" -v
py -3 -B tools/test/stage0/baseline.py --run "$cache/runs/A0-001" --aar $aar --game $game
```

每次用新的运行目录。用已获授权的目标板执行 `adb -s <serial> shell pm path <宿主包名>`，将它返回的 base 和所有拆分 APK 按文件名分别取到该轮的本地目录。重新建立一轮清单时加 `--installed <base路径> <split路径> ...`。诊断版另加 `--variant A0d`。五项 SHA-256 比较的是历史 A0，A0d 的诊断库应有新的构建哈希，核对安装包和自己生成的 AAR 是否一致。重复载荷相互冲突会中止，缺失和变更逐项记录。索引本身的字节差异和索引条目的包含关系分开核对。多份包缓存不能默认选第一份。

清单不会自动批准基线。设备固件、驱动、实际加载的库与运行后端、片段、网络、功耗、温度等需附同一轮证据。不要保存口令、摄像机 URL、客户影像或上传 APK。空 CSV 是采集模板。未采到的数据保持空缺。

## 配对构建

仅在隔离工程中使用。生产默认关闭。使用原中档 RKNN、ncnn、ORT、FFmpeg、Android API 26 与原始模型，保持包版本、显示配置、分析分辨率和四人区域不变。分别配置顶层 CMake 的 `humanvision` 和 `native/input` 的 `humanvision_input`。Runtime 需要私有 `HV_ENABLE_RKNN=ON` 和已校验的 `HV_RKNN_INCLUDE`。对照版两处均传 `-DHV_STAGE0_TRACE=OFF`，Unity 不定义该符号。诊断版两处均传 `-DHV_STAGE0_TRACE=ON`，Unity 的 Android Scripting Define Symbols 加 `HV_STAGE0_TRACE`。只替换隔离包内匹配的两个 arm64-v8a 库和配套托管代码。不要从其他包混用新版和旧版。确认 `librknnrt.so`、模型及配置保持原 SHA-256，重新构建完整宿主及 AAR，保留安装包集合与实际加载证明。

本次工作站的复现命令保存在 `E:/Project/Human Vision SDK/.codex/rk3588-stage0/recipes/`。控制版是同源重编的开关对照，客户 A0 仍以安装包为准。`installed_differences` 逐项比对本轮 AAR 和拆分 APK 的五个载荷，未提供 APK 时为 null。任何不同都需解释并建立独立基线。仅按文件名、包版本或运行声明不能断定实际使用了 NPU。

## 取数与对账

1. 先测冷启动。预热到约定温度后，同板同源同功耗，每轮按 A0 → A0d → A0d → A0，至少三轮。分开开场和比赛，暂停、断流和配置切换处切窗。保留同机系统跟踪、呈现记录与 Unity Profiler 数据。对照帧号、线程和时间基准后再判断长帧。
2. 诊断启动日志 `HV stage 0 session` 给出会话号和 Android 的 `Application.persistentDataPath`。正常退出请求异步收尾。每个库每进程只启动一次，32 个通道各 512 条，按线程分配，争用或满时丢弃并记账。每批检查 400 万行上限。将同一会话 `hv0-runtime-*.csv` 和 `hv0-input-*.csv` 原样复制到该轮 `raw/`。进程被杀可能没有尾标，出现丢记录、截断、达到上限或缺少尾标都要缩短区间重采。正常退出也要核实尾标。
3. 用独立测量填写 `frames.csv`。每行对应一帧，`phase` 填同一段名称，`unity_frame` 为 Unity 帧号，`unity_us` 和 `present_us` 均用已对齐的单调时钟绝对微秒。实际呈现须有系统证据。GC 按字节填。后七列及 `native_input` 均为逐帧新增量，不能填平滑 FPS 或累计值。四区按各自有人标注窗统计。缺失留空。原始结果复制、游戏实际消费和有效骨骼各有口径，严禁互相代填。`photos.csv` 单独记录请求和配对身份。
4. 从 SDK 分支根目录执行以下命令。两个时间来自同一段的场景事件，开始包含，结束不包含。不同区间写出独立 JSON，拒绝覆盖已有结果。原始 CSV 不改写。

```powershell
py -3 -B tools/test/stage0/timeline.py --run $run --start-us $begin --end-us $end
```

- `events.csv` 保留模块、线程、会话、帧身份和原始数值。时长为微秒。结果按会话、来源、代次、配置代次、区域修订、帧号和身体序号去重。手部单独更新不会重复计数。空观察保留。多个来源无法唯一关联时不估算年龄。首次 Raw 到达只说明 SDK 已将快照读入托管层。
- `image_queued.value` 是本地解码取图时间，`aux` 保存原 PTS。年龄不含相机和网络。`boot_sync` 的起止读数包围 BOOTTIME 读数，供系统跟踪逐段对钟。PTS 不直接参与单调时钟减法。GPU 时间戳缺失时仅报告 CPU 提交和观察到完成的耗时。
- `lock.*` 中 version 为进程内的锁标记，value 为等待，aux 为持有。以模块、标记、线程及区间核对持有者。只合并 UnityMain 同一帧重叠的同步等待。后台等帧、GPU fence 及推理时间分别列出。`live_ready/borrow/sample_submit/sample_complete` 依次记录就绪、借用、采样提交、确认完成。slot 为目标槽，version 为借用代次，value 为目标代次。原生 `live_target` 的 version 为目标代次，value 为设备代次。
- `flows` 核算输入队列、调度、待转换和两路输出的期初在途、进入、互斥去向及期末在途。检查 `unexplained` 和 `unmatched_exits`。读者覆盖和采集缓冲丢失分开报告。不可从 DroppedFrames、平滑 body_fps 或兼容桥读回时间推测独立输入的限频或锁等待。
- 返回码 2 表示采集缺口，查看 JSON 的 `faults`。返回 0 仅说明自动检查未命中。汇总时合并同阶段原始样本，不能平均各轮 P99。对比 P99、每分钟超 33.3/50/66.7 ms 的次数、GC、借用、采样和缺口，和首尾 A 的波动带比较。超出波动先复测。脚本始终保留 `baseline_frozen=false`，硬件证据和人工复核通过前不进入下一阶段。

## 整个游戏画面停顿的复查顺序

以跑道、角色和镜头同时停顿为首要症状。固定中档识别和原图，开场运镜与四人比赛分别采样。屏幕文字的游戏帧率约每秒统计一次，分析输入和新骨骼按 Unity 实际观察到的新序号计数。三者不能替代系统呈现时间和逐帧等待证据。

- 查看 `whole_frame.details`。相邻 Unity 帧间隔或已匹配的真实呈现间隔大于 50 ms 就列一行，标明前后帧号、时间及 GC 分配字节。两项分别计数。无 `frames.csv` 实测行时，仅在诊断记录完整、会话唯一且 Unity 主线程唯一的条件下，使用 Runtime 的 `unity_update` 间隔。它测量 Manager 更新间隔，不能补填真实呈现。无系统呈现证据仍报 `no_presentation`。
- 帧号不连续、暂停、恢复跨界时排除该对，检查 `skipped_pairs`。SDK 主线程区间与帧对不匹配、日志缺损或多个会话混用时，相关字段为 null。0 仅表示已记录区间没有测到对应耗时。时间戳和 Unity 帧号必须来自同一轮。不得把录像 PTS 伪装成设备呈现时间。
- `main_wait_us` 是同步等待区间并集。`holder_overlaps` 仅列同一会话、库和锁标记，且不同线程的持有时间与主线程等待实际相交的记录。锁标记是哈希，需结合代码和系统跟踪复核。`main_observed_us` 包含 SDK 记录到的主线程调用，含嵌套回调与可能执行的业务代码。不能再加上等待时间。
- `render_overlap_us` 和 `worker_overlap_us` 是其他线程上的时间重叠。看 `stage_us` 复核 AccessTexture、提交、回读、RKNN 等区间。各组可重叠，不相加。CPU 区间属于前一个 Unity 采样点到后一个采样点，呈现间隔另算，不能仅凭相邻时刻认定二者有因果关系。
- 优先调查同一长帧上可重复观察的主线程等待。锁持有者对应回读才试 T51，对应会话提交或快照才试 T53/T54。渲染提交和呈现同时受阻时检验 T61。若游戏长帧仍在但这些区间都短，检查四路相机、冲刺特效、GC、GPU 排队和系统调度。后台等帧或 13–15 FPS 的新骨骼速率无法单独解释整屏停顿。

### 阶段 5 的 Vulkan 转换计时

只有 `HV_STAGE0_TRACE=ON` 的 Android Input 会尝试创建时间戳池。没有时间戳能力、可选入口或查询池时继续使用原有转换。每次仍由转换工作线程等待原来的完成栅栏。之后读取带可用标记的 64 位查询结果，不加 WAIT，不在 Unity 线程查池。时间戳记录本身可能改变 GPU 并行度，最终对照还要关闭诊断。

- 查看 `gpu_conversion.paths` 内的 `analysis`、`live`、`both`，单列带拍照请求的 `analysis_capture` 和 `both_capture`。原始事件的 `aux` 位 1、2、4 分别表示提交分析、提交 Live、请求拍照。`value` 是经过有效位回绕处理并乘设备周期后的纳秒差。
- `gpu_total_ns` 覆盖整次转换。`gpu_analysis_ns` 包含源图获取屏障至分析尾标记。`gpu_live_ns` 从前一段结束至 Live 尾标记。`gpu_live_copy_ns` 是 Live 复制前至输出交接屏障后的间隔，包含依赖和屏障。`gpu_post_analysis_ns` 从双路分析尾标记到整次转换结束。区间互有包含，不能相加，也不能把它们直接当成可节省的显示时间。
- 同一会话、代次、帧、工作线程下，从选中分析槽到发布的 CPU 时间单独用 `selection_to_publication_us` 表示。对照原有 `convert_fence_cpu`、`readback_copy`、`whole_frame` 及有实际呈现数据的长帧。GPU 没有和 CPU 做绝对时钟对齐。只比较相同设备、源、档位、场景和热状态。
- `missing` 记录没有可用时间戳的转换，`incomplete` 记录窗口边缘、缺项、重复或模式不符的事件组。整段跟踪无效时结果为空。没有观测值不能按零耗时计。`live_storage_probe` 仅查询现有外部格式增加 STORAGE 后的导入支持与 usage，不能证明实际分配、两端导入、颜色与采样安全。
