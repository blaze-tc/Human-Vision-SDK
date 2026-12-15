# RTSP 原画恢复频率与现场日志复核

2026-12-15 · 基于首轮修复 `029de4f` 的本地验证。使用已启动的 RTSP Server 和 `Exercise-11-2.mp4`。保留 4K 原画，未修改识别策略、原生库、V1 接口、宿主工程和历史发行物。数据来自三个不同环境，不能互相换算。

## 客户日志可以定位到哪一步

两个导出目录 `导出 A` 和 `导出 B` 各有 13 个会话，其中 12 个逐字节相同。最后一个会话的短文件是长文件的前缀，长文件多 3 条记录。以较完整的一份计算。8 个旧会话为 0.4.1，12 月 15 日的 5 个会话为 0.4.3。下面使用当天会话名的时间部分。

| 会话 | 证据 | 结论 |
|---|---|---|
| `073116` | 进程运行约 17.86 秒与 19.86 秒时，原画均为 60，骨骼来源 369→418。约 20.53 秒时原画为空并开始报超时 | 可观察到图像停止、骨骼继续、旧图超时隐藏的顺序 |
| `080918` | 6.91 到 13.36 秒的 4 次采样均为图像 59，来源时间戳也相同。骨骼来源 104→266 | 有真实旧图停留。59、60 不能作为固定阈值 |
| `073217` | 首次统计已是进程运行 79.073 秒，首个画面记录已超时。到 1157.601 秒共计 1078.528 秒，同源同代。解码 +26964，原画、分析各 +26942，原生新结果 +18704，537 次呈现记录全部为空 | 解码约 25.00 次/秒，两路发布各约 24.98 次/秒，NPU 新结果约 17.34 次/秒。509 次统计均为 fresh，其中 458 次有人。原生新结果包括无人结果 |
| `072456`、`075107` | 分别为第 4、9 代，10 次和 2 次呈现为空，未见相同的停止更新错误 | 不能把这些空帧一并判为同一故障 |

**故障范围明确。** 在有错误的会话，原画生产端持续发布，Input 消费者未能在时限内发布新的可见纹理。`Live preview stopped advancing.` 由消费者检查最后一次发布的时间触发。宿主场地设置在无法取得有效原图时清空画面。原画发布计数、实际可见图像、骨骼新结果和头像文件落盘分别需要证据。

**精确触发点仍需区分。** 客户设置的可见性超时为 15 秒。提交后无完成凭据的隔离期限为 5 秒，走独立报错分支。长会话没有相应完成超时报错，单次采样长期 Pending 的解释较弱。帧末入口未到、提交被拒、原生 Retry、槽位被拷贝或归还占住等都可以产生相同的停止更新提示。原版受控回放能用多种条件得到同一句提示。没有当时的槽位、提交和完成计数，无法事后唯一判别。三份重点日志也缺少头像匹配、拷贝完成及文件写入的闭环证据。日志均来自修复前，不能据此证明客户设备已恢复。

## 两次主循环一次更新是如何产生的

首轮修复保留真实渲染边界。在持续缺失帧末且视频每次主循环都有新图的模拟中，A 刚被 B 替换时，Unity UI 仍可能绘制 A。第一轮登记 A 的退役请求，让出唯一事件给帧末。帧末没有到达，空闲槽也没有接到普通生产事件。下一轮观察到渲染前进才补交 A 的采样，成功的同一渲染事件可带动下一次原画复制。再下一轮取得新图，又进入同样的等待。首轮模拟的时钟都是 25 Hz，所以 470 次观察有 235 次变化。

本轮仅当连续两次补交都已收到匹配的 Complete，且都在紧接着的下一次渲染后的下一帧观察到时，才可以多做一次普通生产。完成跨多帧时保留原有空槽余量。只有本轮出现新的待退役借用、没有可立即补交的采样、主循环与渲染均前进并且仍有空槽时才尝试。关闭、切代、匹配保护、候选帧、拷贝或归还忙时不做这次额外尝试。最终由原生槽位状态决定能否写入。普通生产事件不能完成采样，不能归还旧借用。没有增加纹理数，也没有让主线程等待 GPU。额外使用的第三槽原先就已经分配。

当第三槽也被借用时，新一次采样可能只能提交完成凭据。需要等到匹配的真实完成信号及拷贝结束才有空槽。因此在这组同频模拟中约为每三轮两次更新。单次偶发丢失不会提前启用这条路径。

### 受控时钟与回归

与[首轮实验](2026-12-15-rtsp-preview-sampling.md)相同的 470 次观察。新增对照要求生产提交时就有空槽，不能等到后续 Poll 才假定之前复制成功。

| 条件 | 旧正式版 | 首轮修复 | 本轮 | 本轮平均 / 最大帧龄 | 本轮峰值槽数 |
|---|---:|---:|---:|---:|---:|
| 正常、单次缺帧末，各自 | 470 | 470 | 470 | 40 / 40 ms | 2 |
| 持续缺帧末、帧末拒绝或仅帧末 Retry，各自 | 0 | 235 | 313 | 53.4 / 80 ms | 3 |
| 每三次主循环仅渲染一次且无帧末 | 0 | 157 | 157 | 79.9 / 120 ms | 2 |
| 所有机会均拒绝或均 Retry、无渲染、无新数据、归还忙、完成信号不回 | 0 | 0 | 0 | 超时后不可见 | 按场景保留 1 到 3 个 |

持续缺失、拒绝、Retry 三组平均帧龄此前为 60 ms，最大 80 ms。新结果多 78 次（+33.2%）。持续 Pending 仍在 5 秒处报错并隔离，拷贝全部占满时仍保留 3 个槽。原测试先收到 4 个预期失败，包括 3 个 235 次及 1 个空槽没有被推进。新测试还验证了迟到凭据不能释放重新借用的旧图。首个优化候选在跨两帧才完成时多占了第三个槽，新增测试先观察到占用 3，加入快速完成条件后保持 2。

将固定 25 Hz 视频和渲染时钟拆开后，持续缺帧末的 20 秒稳定窗口如下。这里假定每轮渲染且下一轮可观察完成，实际驱动耗时会改变上限。

| 每秒主循环和渲染次数 | 首轮更新/秒 | 本轮更新/秒 | 正常帧末更新/秒 |
|---:|---:|---:|---:|
| 25 | 12.50 | 16.65 | 25 |
| 30 | 15 | 20 | 25 |
| 40 | 20 | 25 | 25 |
| 60 | 25 | 25 | 25 |

## 实际 RTSP 视频与性能

`ffprobe` 经 TCP 打开的流为 H.264，3840×2160，平均 25 帧/秒。Unity 6000.7.0f1 Windows Editor、D3D11、RTX 2060，Windows CPU 中档，最多四人，不分区。各窗口人物数随片段变化。Unity 更新次数、RawImage 换图次数和 SDK 新结果分开计数。Unity 编辑器的循环频率不代表客户游戏实际屏幕刷新率。

### Windows 独立输入，开启和关闭原画的成本

以相同本地双包依次关闭、开启、开启、关闭原画。每轮预热 5 秒，统计 18 秒。读取独立输入实际计数。该测试用于看原画的资源开销，未注入帧末异常。Windows 会读取 CPU 预览副本、调整行序并上传纹理，Android 的 Vulkan 直连路径不同。

| 轮次 | Unity 更新/秒 | 原生输入/秒 | 预览换图/秒 | 原生新结果/秒 | Unity 帧间隔 P95 | 结果年龄中位数 |
|---|---:|---:|---:|---:|---:|---:|
| 关 1 | 59.92 | 25.05 | 0 | 19.77 | 17.28 ms | 102.31 ms |
| 开 2 | 31.74 | 24.92 | 18.70 | 13.87 | 53.02 ms | 142.68 ms |
| 开 3 | 26.72 | 24.89 | 22.67 | 13.36 | 56.40 ms | 150.07 ms |
| 关 4 | 59.95 | 24.98 | 0 | 20.48 | 17.17 ms | 98.86 ms |

启用预览两轮合计约 29.23 次 Unity 更新和 13.62 次原生新结果/秒，关闭时约 59.93 与 20.13。四轮都观察到过四人，未出现输入或推理错误。说明独立输入仍存在共享资源成本。不能用这两组之差推算 NPU 的损失，也不能把关掉预览当成解决方案。没有标注真值，未测骨骼准确率。

### 实际 4K 帧，主动缺失帧末

为验证消费者，隔离测试工程使用 Windows 兼容输入接收同一 RTSP 流并运行真实人体识别，向实际 `NativeLiveFrameConsumer` 提供三张 4K 目标。测试桥接层用 `Graphics.Blit` 复制源纹理，RawImage 显示，生产与采样均查询 D3D11 `GraphicsFence.passed`。没有调用帧末入口，没有用时间、序号或固定返回值代替 GPU 完成。初次使用的异步计算 fence 在当前 D3D11 环境不支持查询，测试失败并保留引用。随后改用当前平台支持、可非阻塞查询的 `CPUSynchronisation` 类型，不等待 GPU。只改了隔离夹具。

该实验使用真实视频和桌面 GPU，替代了 Android 的硬件缓冲导入、插件事件和 Vulkan 队列。切勿将速度解读为 Android 真机帧率。每次启动先测 30 再测 60 的目标更新频率，每档预热 4 秒、记录 14 秒。下表的预览为 RawImage 收到不同图像序号的次数，P95 为两次换图间隔的第 95 百分位。新结果按实际 SDK 结果序号统计。不同轮次的起始视频位置不保证一致，人物数也不固定。

| 目标循环 | 版本 | 实际渲染/秒 | 输入新图/秒 | 预览换图/秒 | 换图间隔 P95 | 新结果/秒 | 峰值槽数 |
|---:|---|---:|---:|---:|---:|---:|---:|
| 30 | 首轮修复 | 30.00 | 23.36 | 8.54 | 151.17 ms | 21.07 | 2 |
| 30 | 首个空槽候选 | 29.98 | 23.42 | 8.81 | 165.33 ms | 19.36 | 3 |
| 30 | 最终版 | 29.78 | 23.32 | 8.42 | 154.36 ms | 18.12 | 2 |
| 60 | 首轮修复 | 52.06 | 25.03 | 12.25 | 105.45 ms | 21.46 | 2 |
| 60 | 首个空槽候选 | 51.82 | 25.04 | 13.16 | 117.98 ms | 21.01 | 3 |
| 60 | 最终版 | 49.98 | 24.97 | 11.99 | 107.67 ms | 19.19 | 2 |

首轮修复和首个空槽候选按旧、新、新、旧的顺序测试。首个候选在两次补交成功后就尝试利用空槽，虽然平均换图增加，但两个档位的换图间隔 P95 都变长，故未采用。追加快速完成条件后又跑两轮。各版本按总事件数除以总时长计算频率，P95 合并同条件内的相邻间隔，不计算窗口之间的空档。各版本每档约 28 秒。每次运行都验证关闭成功且所有已投递的采样凭据均已实际完成。

**最终版在这台桌面 GPU 上没有测出加速。** 四个最终窗口内最多持有两槽，各次诊断采样均为 `sparePumps=0`。最终版 30 档两轮新结果频率分别为 15.19、21.05 次/秒，60 档分别为 18.06、20.33 次/秒。30 档最多观察到一人，60 档最多四人。测试环境有其他工作负载，最终版两轮也未与前两版随机交错。观察到的频率下降不能忽略，仅凭这组数据不能区分程序差异和运行条件的影响，也不能保证识别性能不退化。受控模拟的增益只在及时收到真实完成凭据时成立。
### 自动化回归结果

| 项目 | 本轮结果 |
|---|---|
| 单装 Input EditMode | 131/131，其中 50 项直接覆盖消费者 |
| 单装 Input PlayMode | 18/18，含实际 RTSP 回环重连、原画和借用生命周期 |
| 主包定向 EditMode | 64/64，覆盖晚启动诊断、挂接、预览归属、姿态历史和独立推理 |
| Android Player 脚本 | Input、Runtime、Demo 编译通过 |
| 打包、导出、GPU 调度与提交控制 | 72/72、9/9、4/4、2/2 |
| 源码与实际安装 | 临时清单 779 项、418 个 GUID 通过。双包中 Input 150 个文件、SDK 624 个文件均与安装缓存一致。独立 Input 及离线包的消费者字节也一致，原历史包校验通过 |
| 架构与包结构 | 隔离副本中的架构、公开表面、组件目录、Git 换行检查通过 |

新 Input 消费者的 SHA-256 为 `a48e0a1d08fd9ba9df27add2d0bd5bb1f38db1b472849c7152f49ab9f548ffbc`。该字节与已发布的 Input 0.1.3 不同。正式组包脚本把 `RuntimeData/` 变更为 `RuntimeData~/`，主包索引按该规则核对，291 项资源哈希均相符。未调整原生 ABI，不涉及原生库重编译。

## 可维护性与复核

- [Input](../../upm/com.blazetc.humanvision.input/Runtime/NativeLiveFrameConsumer.cs) 现在可在诊断请求到达时只读输出当前槽、代次、帧龄、渲染和凭据计数。`sparePumps` 表示尝试次数。已有警告仍按原频率输出。场地设置记录器订阅运行期间的 Unity 警告，同时把 `sdk.RuntimeDiagnostics` 写入 `statistics`，因此也能在日志晚启动时采集当前情况。主包的 [桥接](../../upm/com.blazetc.humanvision/Runtime/Demo/Input/HumanVisionNativeFrameSource.cs) 在无原画消费者时保持原文。未改变 `PreviewError` 的界面提示。旧包不会自动具备新字段。
- [升级核对脚本](../../tools/package/check_preview_upgrade.py) 现覆盖两包的调度、诊断与对应测试。旧版 authority、标签、签名文件均未改动。两包仍沿用原版本号，仅在仓库缓存目录生成未签名的验证件。下次正式升级按[配套流程](../maintenance/RELEASE_GUIDE.md#rtsp-预览升级检查)递增和精确绑定两包。
- 初选双包工程先跑 Input EditMode 130 项，含真实插件和当时的 49 个消费者测试。完整 PlayMode 首次在双包下运行时，`PreviewWithoutInferencePackage` 检测到已安装主包而按预期拒绝，另 17 项通过。改在只有 Input 的环境执行全部用例，保留原断言。GPU 调度检查还发现 SDK 内置 Demo 镜像差异，已同步两个运行时镜像并扩展比对。未更改外部游戏。
- 仓库主目录缺少被 Git 忽略的 512×288 ONNX 文件。沿用首轮的隔离架构检查，在文件内容比对通过的副本中补入与 manifest SHA-256 完全一致的缓存模型，未更改架构校验逻辑或向源码及包添加文件。

### 本机执行记录

`$w` 下保留一次性测试驱动和证据，不进入包。重做时使用新的项目名与日志名。`cadence` 下的 CSV、`cadence-final/metrics.txt`、`final-*` 的 Unity XML 和 `cadence-final/proof.log` 分别保存测量、汇总、测试和双包核对结果。长期回归独立于业务工程和 RTSP 服务。以下命令在 SDK 仓库根目录运行，本机的 `.ps1` 封装脚本限制并发、监视内存并拒绝覆盖已有运行记录。

```powershell
$w = (Resolve-Path .codex/preview-sync-20261215).Path
$v = "$w/cadence-final"
$pkg = "upm/com.blazetc.humanvision.input"
$env:HV_CADENCE_SOURCE = 'rtsp://127.0.0.1:554/Exercise-11-2.mp4'
$env:HV_CADENCE_DATA = "$w/cadence"
$env:HV_CADENCE_RUNTIME = (Resolve-Path upm/com.blazetc.humanvision/RuntimeData).Path
$env:HV_ANDROID_NDK = "$env:UNITY_EDITOR_PATH/Data/PlaybackEngines/AndroidPlayer/NDK"
$env:HV_INPUT_TEST_VIDEO = "$w/rtsp/fixture.mp4"
$env:TEMP = $env:TMP = "$w/tmp"
ffprobe -v error -rtsp_transport tcp -timeout 5000000 -select_streams v:0 -show_entries stream=width,height,codec_name,r_frame_rate,avg_frame_rate:format=duration -of json $env:HV_CADENCE_SOURCE
$env:HV_CADENCE_TAG = 'abba'
$env:HV_CADENCE_MODES = 'off,on,on,off'
$env:HV_CADENCE_DURATION = '18'
& "$w/unity.ps1" cadence abba-rtsp PlayMode LiveSourceCadence
& "$w/cadence-mixed/probe.ps1" "$w/cadence-mixed/baseline.cs" prev
& "$w/cadence-mixed/probe.ps1" "$pkg/Runtime/NativeLiveFrameConsumer.cs" guarded
# 记录每轮使用的源码。对应版本另有配套的 EditMode 测试，不能只改输出标签。
# old 使用 cadence/baseline.cs.txt，new 使用 cadence-check/spare-first.cs，guard 使用最终源码。
$env:HV_CADENCE_DURATION = '14'
$env:HV_CADENCE_TAG = 'old2'
& "$w/unity.ps1" cadence gpu-old2 PlayMode RealFramesNoTail
$env:HV_CADENCE_TAG = 'new2'
& "$w/unity.ps1" cadence gpu-new2 PlayMode RealFramesNoTail
# reverse 在首个候选仍在工作树时执行，顺序为 new3、old3
& "$w/cadence-check/reverse.ps1"
$env:HV_CADENCE_TAG = 'guard1'
& "$w/unity.ps1" cadence gpu-guard1 PlayMode RealFramesNoTail
$env:HV_CADENCE_TAG = 'guard2'
& "$w/unity.ps1" cadence gpu-guard2 PlayMode RealFramesNoTail
py -3 -B "$v/metrics.py" "$v" "$diagnosticsRoot"
py -3 -B tools/package/package_release_snapshot.py --authority "$v/local-only.json" --verify-only
py -3 -B tools/package/package_release_snapshot.py --authority "$v/local-only.json" --unsigned-local --output "$v/unsigned"
py -3 -B tools/package/package_input.py --unsigned-local --output "$v/standalone"
$edit = ([regex]::Match((Get-Content "$w/installed-edit.args" -Raw), '-testFilter "([^"]+)"')).Groups[1].Value
& "$w/unity.ps1" Red final-input-edit EditMode $edit
& "$w/unity.ps1" Red final-input-play PlayMode HumanVision.Input.Tests
& "$w/android.ps1" 'cadence-final/Installed' final-android
$env:HV_TEST_RUNTIME_ROOT = (Get-Location).Path
& "$w/unity.ps1" SDKFocused final-sdk EditMode 'NativeLiveAttachmentTests;NativePreviewOwnershipTests;PresentationPoseHistoryTests;HumanVisionIndependentRuntimeTests'
py -3 -B tools/package/check_preview_upgrade.py --project "$v/Installed"
py -3 -B "$w/prove.py" "$v"
& "$v/check-tests.ps1"
py -3 -B tests/reference/test_unity_gpu_scheduling.py -v
py -3 -B "$w/arch.py" "$w"
```

### RK3588 验收判据

本机连接的 LE2120 与客户板型不同。没有生成 APK 或操作客户设备。下次在相同 RK3588、Android 13、Mali-G610、Unity 6000.7.0f1 Vulkan、NPU Mid、4K 25 Hz 和相同业务流程下做前后对照。先核对安装包与 `[HVLive]` 标记，覆盖原先的启动后几秒、场地布置、集合、多人头像、切源、重连、退出重入及至少原长会话的持续时长。

- 查看原画发布、`last`、呈现图像序号与骨骼来源各自是否持续更新。观察帧间隔长尾和停滞，逐人核对原画配对和头像落盘。
- 对照相同工作负载下的 NPU 新结果频率、结果年龄和实际游戏呈现。若采样待完成、归还忙或拷贝占用，按[诊断表](../maintenance/DEBUGGING_GUIDE.md#原画停止更新时如何读日志)继续区分。真实 GPU 不完成时必须继续保留纹理。
- 仅凭旧日志和桌面测试无法证明客户板端已经通过，也无法评估逐人关键点准确度或给出游戏 GPU 的性能保证。
