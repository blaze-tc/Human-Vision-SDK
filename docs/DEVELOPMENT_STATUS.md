## 2026-12-17 · SDK 0.4.5 / Input 0.1.5 正式发行

本次发行按后续确认纳入可选 Windows DX11 视频通道。旧配置及默认值使用 LegacyCpu。保留候选期压力流花屏、动作与设备验证限制，详见[发行说明](reports/2026-12-17-v045-release.md)。以下 RC6 记录对应发行决策前的测试阶段。

- 以 0.4.4 为基线，SDK 精确锁定 Input 0.1.5。公开通道使用 RKNN-OFF，双后端替代包仅限本地。新增插件为 RC6 验证过的二进制，原有 17 个原生文件逐项核对通过。
- 执行 `py -3 -B tools/package/package_release_snapshot.py --authority tools/package/release-045-authority.json --verify-only`，核验 793 个文件、425 个 GUID、8 个 Android 库、10 个 Windows 库和 32 个公开运行资源。签名准备使用同一清单及 `--prepare-signing`。签名与回下载证据保留在本轮独立发行目录。
- 使用本机签名样本执行 `py -3 -B -m unittest discover -s tools/package -p 'test*.py' -v`，74/74 通过。维护测试 25/25 通过。

## 2026-12-17 · Windows 4K RTSP 本地候选 0.4.5-winvideo.6 / Input 0.1.5-winvideo.6

- 本轮仅为开发分支 codex/windows-rtsp-d3d11-1216 上的可选视频通道。[完整实测](reports/2026-12-16-windows-rtsp.md)和[维护与恢复](maintenance/WINDOWS_RTSP_VIDEO.md)记录交付、原始数据和风险。签名版本与 LegacyCpu 默认不变。未提交、未推送、未发布，未出正式 AAR。
- 复核空目录编译使用 `powershell.exe -NoProfile -File tools/package/build_windows_video_candidate.ps1 -BuildName winvideo-recheck1216 -Jobs 3`，Release 原生 CTest 78/78。另运行 `pwsh -File .codex/winvideo-1216/abi.ps1` 核验原生接口 18/18。实测包使用 fresh6 全新构建产物。运行 `py -3 -B tools/package/windows_video_candidate.py --output .codex/winvideo-1216/rc6` 核验本地归档，安装阶段增加 `--project` 指向业务项目。不要把重新链接的 DLL 混入已测试包。
- SDK 根目录执行 `./.codex/winvideo-1216/run-unity.ps1 6 sdk`、`./.codex/winvideo-1216/run-input.ps1 6 input`、`./.codex/winvideo-1216/run-input.ps1 6 play` 对应 127、131、18 通过。仓库根运行 `pwsh -File .codex/winvideo-1216/check-pinned.ps1`，隔离的原指定 NDK 与 NCNN 补测见报告。维护回归使用 `py -3 -B -m unittest discover -s tests/maintenance -p 'test*.py' -v`。组件和架构核验使用原发布散列对应的隔离模型，未向开发树添加忽略模型。
- 20 个主要性能组合，最短 179.53 秒。跨栏王 4K 原画 5 局对 5 局，正式 23.93 / 19.81 / 25.00 FPS，Auto 58.48 / 25.01 / 24.99 FPS，依次为游戏、预览、原生新结果。业务工程恢复正式包和原配置，5,815 个文件零差异。等待压力流精度、动作与身份、AMD 编辑器内核异常、完整客户宿主及 RK3588 设备验收。未放行。
- 补齐权威 Unity Demo 和 UPM 的源码、元数据及测试同步。原生插件齐备的隔离 Demo 在 6000.7.0f1 下通过 34/34。另跑 `py -3 -B -m unittest discover -s tools/package -p 'test*.py' -v`，使用本机现成签名样本，73/73。参考与调度 49/49，独立运行工具 88/88，维护 25/25。旧 Android 计数测试 7 项缺原始日志，详见本轮报告。最终业务复核另查 763 份备份，散列全部吻合。

## 2026-12-15 · SDK 0.4.4 与 Input 0.1.4 发布基线

- Unity 6000.7.0f1 同时在 `testables` 启用两包，发现主包两份旧测试脚本的 10 处 `GetInstanceID()` 编译错误。对象复用断言改为比较引用，诊断标识在 6.7 起使用 `GetEntityId()`。设置 `$env:HV_TEST_RUNTIME_ROOT=(Get-Location).Path` 指向含 `profiles/cpu.json` 和 `tests/testdata` 的 SDK 源码根目录，运行 `-runTests -testPlatform EditMode -testFilter "HumanVisionSkeletonObjectTests.LayerReconfigurationRetainsNestedPrefabPoolAndRestoresForegroundMask;HumanVisionSkeletonObjectTests.SixBodiesPoolAllCanonicalMeshPointsAndLineBonesAndReuseThem;NativeLiveAttachmentTests;NativePreviewOwnershipTests;PresentationPoseHistoryTests;HumanVisionIndependentRuntimeTests;NativeLiveFrameConsumerTests"`，120/120 通过，零跳过。
- [变更与实测范围](reports/2026-12-15-v044-release.md)覆盖独立 RTSP 纹理同步恢复、预览上限和诊断。保持历史 V1 ABI 和已有原生库，Input 的原生构建记录保留 0.1.3。今后升级使用两个新包，SDK 依赖精确锁定 Input 0.1.4。此前的“本地未发布”描述各自的开发阶段。
- 执行 `py -3 -B tools/package/package_release_snapshot.py --authority tools/package/release-044-authority.json --verify-only`，核对 781 个文件、419 个 GUID、8 个 Android 库、9 个 Windows 库和 32 个主索引文件。独立 Input 检查、原生 18/18、公开接口、架构与文档、组件目录和 Git 检出换行检查通过。架构检查沿用下文的隔离模型验证。
- [发布流程](maintenance/RELEASE_GUIDE.md)要求双包同组织签名、干净安装、预览升级和下载哈希复核。公开包不含 RKNN 专用资源。设备数据来自变更前后相同运行逻辑的发布前候选，正式包与目标主板需要分别验收。

## 2026-12-15 · Android 独立 RTSP 的 Vulkan 彩色纹理上限（本地未发布）

- 新增 `HumanVisionSdkOptions.RtspPreviewSize`，旧配置保留原画，可显式选择等比的 1080p、720p。沿用现有原生接口，在采样时按目标尺寸生成纹理。RTSP 码流、4K 解码、分析与模型尺寸、纹理安全回收不变。同帧照片和基于该纹理的头像会跟随降档。具体用法、数据、限制和完整命令见[验证报告](reports/2026-12-15-rtsp-vulkan-preview-size.md)。
- 一加 9 Pro 上使用 Human-Vision-SDK-Test 的隔离场景和 `Exercise-11-2.mp4`。普通版每档两轮，原画 / 1080p / 720p 的 Unity 更新为 34.10 / 57.08 / 59.29 次每秒，实际取到的预览新帧为 13.37 / 20.08 / 22.35 次每秒，原生新结果为 18.16 / 19.66 / 19.28 次每秒。四分区、最多检测到三人。RK3588 实机仍需单独验收。
- 另用计时版反向复验，共 3603 个有效 GPU 样本。预览转换及相关同步中位数为 1.7478 / 0.4448 / 0.2310 ms，含拷贝为 2.7107 / 0.6512 / 0.3174 ms。手机升温后两种降档仍缩短 GPU 时间，Unity 更新率下降。两份 APK 共验证 12/12 次同帧照片，399 条同步状态实际写入两次完整运行的诊断文件。已清理手机测试应用和专用端口转发。
- 复核客户 13 个会话。0.4.1 的 3 个 4K 会话中，110 次连续可见比较全部前进。0.4.3 两个会话有 4 次相邻比较画面不变、骨骼前进，长会话 508 个相邻区间均为原生发布继续且消费者超时。增加 `[HVLive]` 的尺寸、轮询、交付和等待状态。运行 `py -3 -B tools/test/analyze_rtsp_preview_log.py "$session/diagnostics-0.log"`，`$session` 逐个指向现场会话目录。
- 运行 `py -3 -B tests/reference/test_rtsp_preview_log.py -v` 通过 7/7。Unity 定向 118/118、Input EditMode 131/131、PlayMode 18/18、Android Player 三程序集、两份测试 APK 构建、原生 18/18、打包 73/73、导出 9/9、GPU 调度与提交 6/6 均通过。使用 `$p = (Resolve-Path .codex/preview-sync-20261215/preview-size).Path`，执行 `py -3 -B tools/package/check_preview_upgrade.py --project "$p/Installed"` 和 `py -3 -B "$p/../prove.py" "$p"`，确认安装内容与本地未签名归档一致。原 0.4.3 发布清单拒绝新字节。原工程和历史发行物保持不变。

## 2026-12-15 · RTSP 原画恢复节奏与晚启动诊断（本地未发布）

- 续接首轮修复 `029de4f`。只有连续两次补交都在下一次渲染后的下一帧观察到匹配完成凭据，才尝试用空闲第三槽提前复制。桌面测试中始终尝试提前复制会拉长换图间隔 P95，故在完成跨多帧时保留原调度。无额外纹理、无强行回收、无 GPU 阻塞等待。保持正常路径和 5 秒采样完成期限。主 SDK 的 `RuntimeDiagnostics` 按需附加 `[HVLive]`，同步仓库自带 Unity Demo 镜像，扩展升级哈希校验。详见[现场日志、两组实流对照、命令与验收边界](reports/2026-12-15-rtsp-preview-cadence.md)。
- 25 Hz 同频模拟下，持续缺帧末、帧末拒绝、帧末 Retry 三种情况各从 235/470 提至 313/470，平均帧龄 60→53.4 ms，最多用 3 槽。正常和单次丢失均 470/470。分开时钟后，25 Hz 视频在 30、40、60 Hz 受控渲染下分别得到 20、25、25 次更新/秒。客户既有长会话在原画不可用时仍有约 17.34 次 NPU 新结果/秒，无法唯一确定当时哪个同步步骤未推进。
- 用已启动的 RTSP Server 和 Exercise-11-2.mp4 运行 Windows D3D11 4K 测试。独立输入关闭/开启原画各两轮，按时长加权的 Unity 更新约 59.93/29.23 次每秒，原生新结果约 20.13/13.62 次每秒。另以三槽桌面 GPU 夹具对比缺帧末时的两版消费者。Windows 桌面开销及故障注入结果不外推至 RK3588。实际宿主长时流畅度、头像与图像骨骼配对仍待板端复验。
- 最终版 30 / 60 两档桌面故障注入的预览更新为 8.42 / 11.99 次每秒，首轮修复为 8.54 / 12.25。桌面 GPU 完成较慢，未观察到空槽加速，最终测试中识别频率也有波动和下行。没有目标机性能改善或无退化结论。
- Unity 6000.7.0f1 串行验证，单装 Input EditMode 131/131、PlayMode 18/18 和主包定向 64/64，Android Player 三程序集编译通过。Python 打包 72/72、导出 9/9、GPU 调度与提交 6/6。使用 `$w = (Resolve-Path .codex/preview-sync-20261215).Path`，`$v = "$w/cadence-final"`，执行 `py -3 -B tools/package/check_preview_upgrade.py --project "$v/Installed"` 和 `py -3 -B "$w/prove.py" "$v"`，双包安装、离线原画消费者、历史签名包字节校验通过。未发布或替换任何历史包。

## 2026-12-15 · Android Vulkan RTSP 原画采样恢复（源码已修复，未发布）

- 基于 `main` 的 `f28afdd`，只修改 Input 的预览运行时。保留帧末优先提交，在后续主循环和渲染均已前进时有界重试。必须收到匹配的完成凭据且拷贝已结束才能归还。未调整 5 秒完成超时、识别、配对、公开 API、原生库、版本或历史发行清单。详见[现场证据、修复前后数据与实际命令](reports/2026-12-15-rtsp-preview-sampling.md)。
- 原版受控回放通过 9/13，修复后 13/13。470 次观察中，正常路径均更新 470 次。持续缺失帧末、帧末拒绝或返回 Retry 各从 0 增至 235 次，每三次主循环渲染一次时从 0 增至 157 次。保留不可安全推进时的引用及错误。无 RK3588 实测，4K 持续呈现、同帧配对、头像保存与设备生命周期仍待板端验收。
- Unity 6000.7.0f1 串行验证，真实插件 Input EditMode 126/126、PlayMode 18/18，独立缺插件 1/1，主包定向 63/63。双包再验 46/46 和 2/2，Android Player 三个程序集编译通过。原生定向 18/18，打包 71/71，导出 9/9，GPU 调度与提交 6/6。
- 在仓库根目录设置 `$w = (Resolve-Path .codex/preview-sync-20261215).Path`，运行 `pwsh -NoProfile -File "$w/verify-package.ps1"`、`pwsh -NoProfile -File "$w/native.ps1"`、`py -3 -B tools/package/check_preview_upgrade.py --project "$w/Installed"`。旧 authority 按预期拒绝新字节，本地未签名双包、离线包、独立 Input 与实际安装的预览源码一致。下次按[升级检查](maintenance/RELEASE_GUIDE.md#rtsp-预览升级检查)递增并绑定双包。
- 根目录运行 `py -3 -B tools/maintenance/check_architecture_boundaries.py` 时缺少被忽略的 512×288 ONNX 文件。用 `py -3 -B "$w/arch.py" "$w"` 在逐文件核对的隔离副本中补入与 manifest 哈希相符的本地模型，原版架构、公开接口、组件目录和 Git 换行检查通过。未向源码目录或发行物添加该模型。

## 2026-12-14 · SDK 0.4.3 / Input 0.1.3 正式版

- 以 `eb8c986` 为运行时代码基础，更新版本常量、UPM 依赖和原生镜像。见[发行范围与限制](reports/2026-12-14-v043-release.md)。公共 Android ARM64 API 26 库显式关闭 RKNN 和诊断跟踪，使用 16 KB 对齐。RK3588 对应的 SDK 在本地单独交付。未改变冻结的 V1 接口，未宣称板端验收或高档持续慢帧已解决。
- 使用 `tools/package/release-043-authority.json` 核验 779 项文件、418 个 GUID、8 个 Android 库和 9 个 Windows 库。Unity 6000.7.0f1 为两包签名，独立工程导入两包和 Runtime Prefab Acceptance，签名均有效。场景检查 910 个对象，缺失脚本 0，缩放角 8。首次检查把提示文字也计入角标，改用精确对象名及实际的中文调度控件复核通过。
- Windows Release CTest 596/596，DirectML 子集 2/2，架构、组件目录和 Git 换行检查通过。包测试 63/63，导出检查 9/9，GPU 调度和提交控制 6/6。实机数据沿用下方候选版记录。本次验证不涉及再次发布手机 APK。
- 复核命令见[签名发行流程](maintenance/RELEASE_GUIDE.md)。本地使用 `py -3 -B tools/package/package_release_snapshot.py --authority tools/package/release-043-authority.json --prepare-signing --output "$work/pub-in"` 准备签名输入，使用同一清单、已核对的组织 ID 和两份签名归档生成发布快照。测试命令为 `py -3 -B -m unittest discover -s tools/package -p test_*.py` 和 `py -3 -B -m unittest discover -s tests/reference -p test_sdk_export_authority.py`。校验值以本次发布附件为准。

## 2026-12-13 · .8 版 Android 中高档持续识别冷机对照

- 在研发检出 `eb8c986` 上验证 SDK 0.4.3-integration.8 及 Input 0.1.3-integration.7。详见 [持续识别对照](PerformanceReport.md#android-持续识别冷机对照)。中高档识别效率提升，高档持续运行的整屏流畅度仍未通过。保留研发候选，不改默认策略。
- 先在 Human-Vision-SDK-Test 的 Runtime Prefab Acceptance 运行 Windows DirectML 中高档。Unity 6000.7.0f1 原工程 File / Build And Run 一次成功，约 568 秒。沿用工程 PlayerSettings、Android 构建参数及包名，启用场景沿用同一 GUID，指向 .8 样例。输出放入项目 .codex，结束后恢复原输出路径。构建后校验两包签名、65 个插件及运行资源、APK 签名与对齐。构建后另发生的启动图引用变更未回退。
- 同一 LE2120 上旧版两轮与新版十轮共 12 个独立进程。四种策略均用原面板操作，每档追加一次较低温自适应复测。12 轮 GPU 配置、帧时间戳覆盖和连续结果检查通过，两版 APK 内 57 个运行时文件一致。未在完整宿主游戏或 RK3588 板上验证。
- 本机证据在 SDK 主目录 `.codex/rk3588-integration/pose8`。构建前后校验使用 `py -3 -B receipt-final.py`、`py -3 -B installed-signed8-final.py` 和 `pwsh -NoProfile -File real-check.ps1`。实测命令为 `py -3 -B round8.py new8HA:125:34.3 new8MA:125:34.3`、`py -3 -B controls8.py new8HP:125:34.4 new8MP:110:34.4 new8MS:95:34.4 new8HS:110:34.4 new8HU:110:34.4 new8MU:95:34.4`、`py -3 -B matched8.py`。已完成目录会拒绝覆盖。
- 研发检出另运行 `py -3 -B tests/reference/test_unity_gpu_scheduling.py -v` 和 `py -3 -B -m unittest discover -s tests/reference -p test_gpu_frame_admission.py -v`，4 项调度测试和 2 项提交控制测试全部通过。`git diff --check` 通过。
- 在 pose8 目录复核记录时执行下列命令。最后四步可离线重算数据和文档。

```powershell
py -3 -B audit8.py
py -3 -B comparison.py
py -3 -B trend.py
node verify_chart.cjs
py -3 -B make_notes.py
```

## 2026-12-13 · Runtime Prefab Acceptance 复测与正式 UPM 签名

- 在 `codex/rk3588-sdk-integration` 继续验证 `5e3bc74` 的 SDK 0.4.3-integration.7 和 Input 0.1.3-integration.7。未修改稳定 main，未发布 GitHub。见 [实测与逐轮解释](PerformanceReport.md#unity-项目和安装验收)、[待办](OptimizationTasks.md)、[签名发布步骤](maintenance/RELEASE_GUIDE.md)。
- Unity 6000.7.0f1 在原项目以 Package Manager 完成导入后，先运行验收场景做三个档位的顺序对照。原 Build And Run 生成 1 个 APK 并覆盖安装，包名 `com.yuexinhuyu.HumanVisionSDKTest`，原输出位置已恢复。PlayerSettings、质量和图形配置保持不变，场景 GUID 不变，路径随样例 .6 → .7 调整。构建记录为 `Succeeded` 495 秒。APK 与手机哈希相同，Gradle、APK 证书签名、归档对齐与 14 个 64 位库 16 KB 对齐通过，65 个模型及插件文件核验一致。
- 一加 LE2120 通过性能面板三档 ABBA 加高档独立 ABBA，完整 16 轮。编辑器追加反向三档，共 12 轮。手机低、中、高有效结果分别 −1.0%、+32.1%、+25.9%。中高档显示 P99 仍在约 33.6 ms。11 段主测试切换最大呈现间隔 1.70–3.13 秒，对应 Stopping。高档独立复测有效结果平均 +39.0%，受热状态及顺序影响。未修改 SDK 默认算法，不作为业务游戏、精度、长稳或 RK3588 签收。
- SDK 和 Input 通过 Unity Editor 的 `Client.Pack` 三参数 API 以已确认的 yuexinhuyu-unity 组织签名。工程短名签名被拒绝，使用 Unity Cloud 数字组织编号成功。初次演练识别外层 Git 提交号污染和 package.json 重排问题，已隔离打包源目录，校验原文件摘要后统一清单排版并同步内部摘要，再签名。签名和时间戳通过 OS 信任链及 RFC 3161 绑定验证。只允许匹配组织、发布通道、包身份、归档摘要及审核文件集合的两包成套输出。旧的本地打包器要求显式 `--unsigned-local`。
- 在 `E:/UnityProject/Human-Vision-SDK-Test` 使用 `Client.AddAndRemove` 成套替换为 `pose7/signed7-final` 中的两份 tarball。实际 Unity PackageInfo 两项均由 `ERR_ATTESTATION_NOT_FOUND` 变为 `Signature is ok`，错误数为 0，组织已核对。播放、退出后复核保持有效，包安全策略、其他依赖、场景列表未改变。SDK 671 和 Input 150 个文件逐字节核对，内部索引 313 + 68，运行数据 57，Sample 55，8 个缩放角，缺失脚本 0。留存 `signed-live.png` 和 `runs/results12.png`。签名前构建的单个 APK 与签名版的程序、模型、资源相同。本次未测试 CI 服务账号的在线签名权限。
- 先复现缺失签名模块、未提供待签目录、旧入口缺少门槛与索引摘要错误。真实 Unity 测试包中修改时间戳可通过单独 SignedCms 检查，增加时间戳校验后被拒绝。旧导出器测试原先混入当前版清单、旧版依赖和错误的 Sample 目录，现按其历史版本和 Settings 资源构造独立样本。最终 63 项打包测试和 9 项导出测试通过。实际签名双包正向、错组织、缺凭证、缺签名、篡改内容和时间戳、第二包失败不留下半套产物均已覆盖。正式版 0.4.2 仅作只读来源核对及待签目录演练，771 个文件通过，未重发。

以下命令在研发检出目录执行。原始结果与本机辅助脚本留存于项目 .codex 内。回放采集时先用设备包名和已验 APK 哈希核对，使用界面启动测量，切换时间按独立系统日志对齐。测试签名样本需要本机缓存，组织编号从已验证回执读取。

```powershell
$main = 'E:/Project/Human Vision SDK'
$lab = "$main/.codex/rk3588-integration"
$p7 = "$lab/pose7"
Set-Location "$lab/sdk"
$env:TEMP = "$lab/tmp"
$env:TMP = $env:TEMP
$env:HV_ANDROID_NDK = 'D:/Developer/6000.7.0f1/Editor/Data/PlaybackEngines/AndroidPlayer/NDK'
$env:HV_UPM_SIGNED_TEST_PACKAGE = "$main/.codex/rk3588-stage0/UPM/npm/packages.unity.com/com.unity.package-manager.metadata-2021.3/0.0.199/package.tgz"
$env:HV_UPM_TEST_INPUT_DIR = "$p7/signing-input"
$env:HV_UPM_TEST_SIGNED_DIR = "$p7/signed7-final"
$env:HV_UNITY_ORGANIZATION_ID = (Get-Content "$p7/signed7-final/candidate.json" -Raw | ConvertFrom-Json).organization_signatures.PSObject.Properties.Value[0].organization
py -3 -B tools/package/package_release_snapshot.py --source-root "$main" --authority "$main/tools/package/release-042-authority.json" --verify-only
py -3 -B tools/package/package_release_snapshot.py --source-root "$main" --authority "$main/tools/package/release-042-authority.json" --prepare-signing --output "$p7/stable-release-signing-042-final"
py -3 -B -m unittest discover -s tools/package -p 'test_*.py'
py -3 -B -m unittest discover -s tests/reference -p test_sdk_export_authority.py
py -3 -B tools/maintenance/check_architecture_boundaries.py
py -3 -B tools/maintenance/generate_component_catalog.py --check
py -3 -B tools/test/verify_upm_git_newlines.py
py -3 -B "$p7/receipt-final.py"
py -3 -B "$p7/installed-signed7-final.py"
py -3 -B tools/benchmark/summarize_pose_reports.py "$p7/editor-data" "$p7/editor-summary.json"
py -3 -B tools/benchmark/summarize_pose_reports.py "$p7/editor-reverse" "$p7/editor-reverse-summary.json"
py -3 -B tools/benchmark/summarize_pose_reports.py "$p7/phone-data" "$p7/phone-summary.json"
py -3 -B tools/benchmark/summarize_pose_reports.py "$p7/phone-high" "$p7/phone-high-summary.json"
py -3 -B "$p7/summarize_present.py" phone-data sf7
py -3 -B "$p7/summarize_present.py" phone-high sfHigh
```

## 2026-12-13 骨骼专项 · 单次安装对照与端侧筛选

研发候选 `5e3bc74`，仅限内部测试。稳定 main 未改。详细结论见 [性能报告](PerformanceReport.md)，当前状态见 [任务清单](OptimizationTasks.md)。调用方式、公开 V1 ABI 与原有默认值保留。新增实验开关、分段指标、预先布置的性能面板及自动多档采集。所有本轮归档、样本、离线测试与报告原始数据都在 `.codex/rk3588-integration/pose7`。研究权重未随包分发。

### 证据与命令

以下是候选检出目录与本机缓存中执行的主要命令。默认使用新输出目录并保留已有证据。Windows 环境依赖与 Android NDK 路径沿用本机 native.ps1。

```powershell
$lab='E:/Project/Human Vision SDK/.codex/rk3588-integration'
$p7="$lab/pose7"
$refpy='E:/Project/Human Vision SDK/.codex/legacy/.venv-reference/Scripts/python.exe'
Set-Location "$lab/sdk"
pwsh -NoProfile -File "$p7/native.ps1"
py -3 -B tools/maintenance/check_architecture_boundaries.py
py -3 -B tools/maintenance/generate_component_catalog.py --check
py -3 -B "$p7/compile.py"
py -3 -B "$p7/package7.py"
py -3 -B "$p7/package7.py" board
py -3 -B "$p7/installed7.py"
& $refpy -B tests/reference/test_pose_screening.py
py -3 -B tests/reference/test_pose_report_summary.py
& $refpy -B -m unittest discover -s tools/package -p test_unity_runtime_payload.py
& $refpy -B -m unittest discover -s tools/package -p test_windows_yolo_release.py
& $refpy -B tools/models/rknn/prepare_pose_calibration.py --source "$lab/stage6/model-runs/active-frames/frames.rgb" --output "$p7/holdout640" --size 640 384 --stride 1
py -3 -B tools/benchmark/pose_output_comparison.py "$p7/model-runs/quality" "$p7/drift.json"
```

- 原生测试先失败于缺少实验能力。清理过期编译对象并修复非法 core_mask 检查后，Release Windows CTest 596/596、指定的 DirectML 构建回归子集 2/2，Android arm64 RKNN OFF/ON 均构建通过。检查 `ctest.xml`、`dml.xml`、`arch7.log` 和 `catalog7.log`。独立 C# 编译复用工程实际响应文件，编辑器与 Android 各 3 个程序集，均零错误。发布包与 Windows YOLO 测试合计 4 项通过。
- `test_pose_screening.py` 初次缺校准工具且未拒绝错误布局，修复后 4 项通过。补充 55×96 短边取整用例，初测 367 对 366 失败，修复为向下取整后重跑通过。`test_pose_report_summary.py` 3 项通过。首次全量 RKNN Python 测试 32 项中有 6 项环境错误，本地补齐原哈希约束的 folded-fp 工件后，排除 Linux 专用 test_rknn_device_probe.py 的 28 项通过。该 Linux 模块仍未在 Linux 执行。另在 Android 直接运行同一 C++ 探针的错误路径。修改前掩码 2/4 被参数校验拒绝，修改后 0/1/2/4/7 均通过参数校验并正确拒绝缺失输入。缺参数、错尺寸、掩码 3、错误字节数和缺少运行库均返回预期失败。未执行 NPU。
- `pose7/CheckMeter.cs` 用 Unity 的 Mono 分别加载两套实编程序集，读取 LE2120 的 4 组 PoseLab/PoseCalls 计数，验证错误模式、缺项、负数与非有限值、5000 项环形窗口、滚动均值、分位数和重置。两套均通过，非 Play Mode 实测。

```powershell
Set-Location $p7
$env:PYTHONPATH='E:/Project/Human Vision SDK/.codex/legacy/out/hlk-cpu-384x224/model-root-yolo26/packages'
& $refpy -B ../sdk/tools/benchmark/pose_graph_matrix.py --weights assets --digests assets.json --sdk ../stage6/staging6/upm/com.blazetc.humanvision/RuntimeData/modelpacks/yolov8n-pose-rectangle640x384-fp32-local --frames ../stage6/model-runs/active-frames/frames.rgb --out matrix1
$env:PYTHONPATH=''
py -3 -B screen_results.py
py -3 -B ../sdk/tools/benchmark/pose_runtime_replay.py --dll staging7/upm/com.blazetc.humanvision/Runtime/Plugins/x86_64/humanvision.dll --runtime staging7/upm/com.blazetc.humanvision/RuntimeData --rgb ../stage6/model-runs/active-frames/frames.rgb --output desktopSlow.jsonl --backends cpu directml --warm 8 --repeats 2 --interval-ms 180
py -3 -B compile_report.py
```

- 60 个图全部执行并校验哈希。首版回放未按 profile 频率间隔提交，第二帧被限速。修正测试端等待，保持 SDK 调度不变。另以 `--warm 8 --repeats 4` 分别传 `--backends cpu` 和 `--backends directml` 测量最小 50 ms 间隔。固定 180 ms 测量三档四轮结果摘要一致，CPU 与 DirectML 高档未稳定改善。
- 实机 Android 14 LE2120，NDK 28.2.13676358，`hv_mobile_ncnn_probe` 每组预热 10 次，`screen_on.py` 亮屏每组实测 48 次，ABBA 各档两两交错。中档 140.37 → 122.83 ms，高档 279.67 → 231.99 ms，低档 87.31 → 87.11 ms。另用相同画面 72 次输出对照膝踝，未验证真实精度。`pose_device_replay RuntimeData frames.rgb 110` 亮屏对照实际 CPU C ABI，四组各预热 8 次、测量 16 次，整体变化 +0.83% 与 −0.61%。临时探针与输入已从手机清理，记录在 pose7。
- 当时 .7 本地归档停在签名提示，后续已完成发布签名、正式导入复核和真机测试，见本文首节。

## 2026-12-13 阶段 6 · Unity 6.7、Android 运行数据及骨骼相机

候选源代码 `f6fe964`，SDK `0.4.3-integration.6`，Input `0.1.3-integration.6`。仅本机评估。稳定 main、公共 C ABI、识别模型、分析档位及图像与姿态配对语义保持不变。

- Android 的模型摘要校验移到后台。复用已验证内容前检查预期哈希和 ARM64 文件身份、长度及纳秒级修改和状态变更时间。文件身份不可用时重新验证。张量的有限值检查采用 ARM64 NEON，仍拒绝非有限值。
- Unity 6 使用对应 API，原生模型使用 UPM 的 `RuntimeData~` 避免 ONNX 被托管导入器接管。修正安装时间戳，防止确定性压缩包的纪元时间导致增量构建保留上版索引。Unity 6 生成的权限库保留命名空间和权限，同时移除重复的包名声明，Android 库基线对齐 API 26。
- 分开验证手机 CPU/Vulkan 与 RK3588 双加速包。手机包 55 项索引，不含 RKNN。板端包 74 项，含三档 RKNN 模型和独立的候选模型。Android SDK、Input 和 FFmpeg 按 16 KB 对齐重建。RKNN 运行库仍受厂商二进制限制，不将手机的检查结果外推到板端。
- 设备半屏和骨骼空白分别验证。横屏 Vulkan 在渲染比例 1 下只显示右侧，保持 integration.4 的 65 项模型和插件校验结果相同，关闭测试工程的 Vulkan 旋转预处理后恢复完整画面。Android 还记录了 55 组深度附件及 RenderPass 错误。只为实时骨骼相机添加 16 位深度，保留目标复用和预览尺寸。新增相机测试先在原实现报错，再验证 4K 到 1080p、相同尺寸复用、切换竖屏及有效深度。
- 在真实工程按 UPM 流程安装 Input、SDK、Packaged Models 和 Runtime Prefab Acceptance。导入检查 68 + 311 项、运行资源 57 项、样例 51 项、缺失脚本 0、缩放手柄 8。Unity 6000.7.0f1、URP 17.7.0。DirectML 中档四人画面可见 96 个点和 92 条线，高档也启用带深度的相机输出。6 个程序集以 Unity 实际响应文件和警告级别 4 复查，编译警告从 10 条降至 0 条。Unity 自带 Inference 的着色器警告另记。
- 本地数据位于 `E:/Project/Human Vision SDK/.codex/rk3588-integration/stage6`。不保留虚拟盘映射。工程位于 `E:/UnityProject/Human-Vision-SDK-Test`。独立副本构建与多编辑器并行曾使系统可提交内存接近耗尽，编辑器在包管理器分配内存处崩溃。停止副本构建后恢复，复核导入的原始文件。正式验收改为从实际工程执行 Unity 自带的 File → Build And Run，使用工程的 Player Settings、启用场景及 Android 平台配置，包名 `com.yuexinhuyu.HumanVisionSDKTest`。

本次在候选代码目录执行以下命令。构建脚本、运行数据和测试 XML 位于本机项目缓存，导入脚本只用于本次受控安装。

```powershell
$s = 'E:/Project/Human Vision SDK/.codex/rk3588-integration/stage6'
pwsh -NoProfile -File "$s/native.ps1"
pwsh -NoProfile -File "$s/page16/rebuild.ps1"
pwsh -NoProfile -File "$s/stamp2.ps1"
pwsh -NoProfile -File "$s/target-check.ps1" camera-green
py -3 -B tools/package/test_unity_runtime_payload.py
py -3 -B tools/package/test_windows_yolo_release.py
py -3 -B tools/maintenance/check_architecture_boundaries.py
py -3 -B tools/maintenance/generate_component_catalog.py --check
py -3 -B "$s/package6.py"
py -3 -B "$s/package6.py" board
py -3 -B "$s/installed6.py"
py -3 -B "$s/checkactual.py" installed6warn
```

Windows CTest 595/595，DirectML 2/2。无图形运行失败 2 项、跳过 29 项，启用 D3D11 后 Unity 2021.3 EditMode 212/212。相机测试从失败到通过。两组打包单测 3/3、1/1，架构、API 及组件目录检查通过。Android API 26 依赖检查和两个候选包内摘要检查通过。LE2120 每档 12 对张量检查微基准，低、中、高档逐对中位耗时降幅 41.6%、38.4%、39.0%，只适用于这一小段代码。CPU、Vulkan 研究配置没有获得足以更改默认配置的跨档收益。


正式包由实际项目的 `File → Build And Run` 生成，构建与部署 954 秒。签名、65 项资源、插件及清单、14 个 ELF、APK ZIP 16 KB 对齐检查通过，安装后 base.apk 的摘要和输出文件一致。Windows PowerShell 复核使用 `pwsh -NoProfile -File "$s/real-check.ps1"`。APK SHA-256 为 `3caffe9efcfba40acf989f84fd73d7c47fd7b7aad9849cdbade67663da19cc5e`。

LE2120，Android 14，4 KB 页。Exercise-11-2.mp4，RTSP TCP，4K 25 FPS，四区，骨骼与预览开启。通过正式 UI 操作，`py -3 -B "$s/device_live.py" measure M01` 及 `py -3 -B "$s/measure_app.py" H02` 采集真实 SurfaceView 呈现时间戳和应用日志。每轮稳定窗口约 28 秒，GPU 低、中、高档依次使用 L03、M01、H02，呈现 60.08、60.04、60.02 FPS，最大帧间隔 17.18、17.36、33.32 ms，超过 50 ms 共 0 帧。新结果各为 23.86、13.33、7.78 次/秒。三档截图均有实际四人彩色骨骼，旧的半屏与深度附件报错未复现。CPU 固定 512×288 在热状态 3 时仅以应用日志记录 12.10 次/秒，不参加呈现对比。详情见本机 `stage6/阶段6_Unity67与移动端实测.md`。

剩余风险包括手动切换入口 `SelectCompute` 重新初始化和打开输入时的长帧。用 `py -3 -B "$s/switch_live.py" H05 638 505` 低切高最长 83.23 ms，随后 `py -3 -B "$s/switch_live.py" M06 397 502` 高切中最长 133.15 ms。后者出现在设备已报告热状态 3 的轮次。需分段追踪资源退役、图形线程、解码器重新打开和首帧发布。现有结果不能代表完整游戏、RK3588 NPU 或真实 16 KB 设备验收。未将本地包发布或合并到 main。

高档复测 H05 和中档复测 M07 的结束热状态均为 3，最长呈现间隔分别为 17.34 和 17.31 ms，新结果分别为 7.50 和 12.88 次/秒，未并入上述主要窗口。中档持续运行至热状态 3，末段 30 份应用秒报均值为游戏 56.92 FPS、预览 24.57 FPS、新结果 9.26 次/秒，应用报告最长 33.34 ms。此段未采集系统呈现数据。

## 2026-12-12 Runtime Prefab Acceptance 区域交互与本地 UPM 验收

在 `codex/rk3588-sdk-integration` 的 `9023e3c` 基础上修复 UPM 样例。8 个识别区域在场景内预置右下角手柄，按实际预览平面换算坐标。拖动仅更新显示，松手再校验并应用整份配置，支持取消、重叠回退和全屏。界面读取 SDK 版本。API、V1 ABI、模型及分析规格未改。

- 旧工程 `E:/UnityProject/Human-Vision-SDK-Test` 的基线为 SDK 0.4.1-local-android 和 Input 0.1.1。先采集旧版，再校验备份、移出指定旧资源，按 UPM 本地压缩包流程先安装 Input 0.1.3-integration.1，再安装 SDK 0.4.3-integration.1，随后通过 Package Manager 的 Sample.Import 导入 Runtime Prefab Acceptance。两个版本号仅供本地验收。未发布。
- `CheckAcceptance` 修复前 0/8，场景写入后 8/8。Play 中使用 EventSystem 验证缩放、移动、松手前不提交、回退、取消、数值同步与全屏边界，连接不重启。去除临时采样包后重启，用场景输入弹窗连接本地 RTSP，高档 DirectML 收到新预览与骨骼。安装包文件核验 Input 68、SDK 332，运行时 76、示例 51。Windows 专项测试 2/2，Android API 26 与 Windows 依赖核验通过。
- Unity 2021.3.45f1 Windows Editor，RTX 2060，1920×1080，目标 60 FPS。Exercise-11-2.mp4，RTSP TCP 4K 预览，4 区，骨骼开启。每版按中、高、高、中各轮预热 5 秒、采集 25 秒，共 11,586 帧。中档平均 57.387 → 58.647 FPS，P99 26.88 → 24.93 ms，超过 33.33 ms 的帧 6 → 2。高档 57.691 → 57.926 FPS，P99 26.27 → 27.22 ms，超过 33.33 ms 的帧 6 → 9。两档超过 50 ms 的帧各 1 → 0。高档尾部退化仍需跟踪，短测未对齐逐帧内容。无 RK3588、真机或宿主游戏验收结论。

本机复查使用下列命令。首次检查的失败记录和场景生成后的通过记录分别保存在 `author-CheckAcceptance.log` 和 `author-BakeHandles.log`。打包时在隔离目录执行 `pwsh -NoProfile -File build.ps1` 和 `py -3 -B package.py`，保留原始包供测试工程解析。CSV 重算不需要重建包。

```powershell
$acceptance = 'E:/Project/Human Vision SDK/.codex/rk3588-integration/acceptance'
py -3 -B "$acceptance/compare.py"
py -3 -B "$acceptance/verify-installed.py" --final
Set-Location -LiteralPath "$acceptance/../sdk"
py -3 -B tools/maintenance/check_architecture_boundaries.py
py -3 -B tools/maintenance/generate_component_catalog.py --check
```

## 2026-12-12 阶段 0–5 集成审查 · 中高档 Unity 整屏顿挫

基于阶段 5 的 `cae02b5`，本地独立分支 `codex/rk3588-sdk-integration`。沿用中档分析 640×360 / 模型 640×384 和高档分析 960×540 / 模型 960×576。V1 布局、识别阈值、公开查询语义、预览和拍照像素规格不变。未替换正式插件或客户包，未推送。

- `3b1dd81` 解决阶段 1 的进度和尺寸查询仍会等阶段 3–5 的 Android 图像服务的问题。把硬件缓冲区描述、旧图归还和缓存销毁移出元数据锁。写槽仍由生产线程独占，发布前复核代次和配置。归还结束前保持工作标记，排空等待在途工作和读者。GPU 完成无法证明时继续隔离。跟踪版可用 `decoded_return` 和查询锁等待对照。
- `0ccec52` 保持 250 ms 能力刷新和逐次统计读取。原始 UTF-8 文本未变时不再重复解码，数字标志始终刷新。补测中文等长替换、终止符、满长字段、恢复原值和单独切换 GPU 标志。UPM、Demo 同步。
- `5fe417e` 处理原图复制时发生重连、排空或关闭的竞态。复制结束复核请求及代次。无效请求须丢弃，Runtime 只取消对应截图并归还预览写槽，保留后续预览。其他永久错误仍报错。

以下为本机隔离目录的复测命令。依赖阶段 0–5 保留的模型、工具和对照记录，Unity 2021.3.45f1、MSVC 14.44、NDK r23b 及本地 RTSP。实际先执行 input、windows、clean-android、matrix 清理构建，再对最后的截图修复执行 regress 和 incremental-android 重编并复跑。下列命令可直接从当前版本清理复测，重写本阶段复测日志。

```powershell
Set-Location -LiteralPath 'E:/Project/Human Vision SDK/.codex/rk3588-integration/recipes'
foreach ($step in 'fixtures','input','windows','clean-android','matrix','service','stress','probe','paired-probe','edit','play','rtsp','sizes','managed') {
    & pwsh -NoProfile -File "./$step.ps1" *> "../checks/run-$step.log"
    if ($LASTEXITCODE) { throw $step }
}
py -3 -B ./verify.py *> ../checks/verify.log
if ($LASTEXITCODE) { throw 'verify' }
```

- Windows Release CTest 最终 SDK 595/595、Input 77/77。隔离 Unity EditMode 178/178、PlayMode 11/11，离线 26/26。Android API 26 arm64 10 个 Input、4 个 RKNN Runtime 配置编译及导出核验通过。9 份托管镜像、兼容编译、架构和组件目录通过。独立 Demo 编译仍有 114 条 CS0649，MSVC 仍有既有转换警告。
- 主机用真实图像服务和替代的 NDK/Vulkan 边界做受控暂停。两档与两种读回共 16 组，修复前全部阻塞，修复后均在放行前返回。额外 20 轮共 320 次查询通过，240 个已撤销截图全部拒绝，80 个正常截图全部成功。Runtime 预览恢复测试修复前超时，修复后连续通过 10 次。
- 同一原生 DLL 的 Windows CPU 对照，预热 1.5 秒后 `GC.Alloc` 记录的运行进度查询分配从 126 次降到 0。最终版另测两档分析尺寸，中档 3299 次轮询，199 次变化和事件，高档 3294 次轮询，202 次变化和事件。预热后管理器刷新 P99 分别为 0.2592、0.3431 ms。仅限手动调用 Update 的 EditMode 回环，未开 Live，未测游戏整帧。
- `Exercise-11-2.mp4` 本地 H.264 3840×2160、25 fps。Windows CPU 连续 12 秒中档输入 298、新结果 201，高档输入 300、新结果 206。分别切断测试客户端后代次均从 1 变为 2，新结果继续增加，输入和运行时错误均为零。
- 本轮不做真机测试。Android 构建和 Windows 尺寸对照无法确认 RK3588 真实推理、Unity Vulkan 预览、驱动队列或游戏呈现时间。三个实验开关默认关闭，T64 和 T65 保留原路径。完整记录在同级集成目录的《阶段0至5_中高档Unity集成审查与修复.md》。

## 2026-12-12 阶段 5 · 中高档的 Vulkan 读回、预览同步与分段计时

按整屏顿挫专项顺序，从阶段 4 的 `c4e443a` 在独立本地分支 `codex/rk3588-sdk-p5` 评估 T52、T63–T65 和上一阶段留下的 Unity 队列提交。编号沿用专项路线图，原总计划中的条目编号保持不变。中档分析 640×360 / 模型 640×384，高档分析 960×540 / 模型 960×576。未改模型、识别阈值、预览像素、客户工程、已发布包和 main。

- `1ae5d60` 默认仍按原内存类型顺序选择，初始化调整为映射成功后再绑定，允许安全回退。`HV_INPUT_PREFER_CACHED_READBACK` 默认关。打开后仅对分析读回优先选可缓存类型，申请或映射资源失败可退回原类型。非一致类型仍须在完成栅栏后执行失效操作。
- `226b872` 仅有 Live 输出时，默认省掉无人接收的信号量导出和文件描述符关闭，仍以原生产者完成栅栏为准。T63 的 `HV_INPUT_CPU_READBACK_ONLY` 默认关。仅在 Runtime 和 Input 同时打开、内部接口匹配、RKNN 中高档且走 CPU 读回时省掉分析共享图、图像复制与同步文件描述符。保留 staging、拍照、Live 及其生命周期。旧插件维持原路径。私有会话拒绝公开图像借用和图像池查询。
- `3e121b7` 的 `HV_INPUT_PAIR_LIVE_FENCE` 默认关。仅在同一轮 Unity 刷新后，新的同队列复制可同时确认先前采样。保留 `AccessQueue(..., true)`。不能借用早先已提交的复制，提交前失败仍单独确认，未知完成时隔离资源。
- `970f65c` 只在诊断构建中试查原尺寸外部 RGBA 图像增加 STORAGE 的能力，记录分析、Live、复制与共同尾段 GPU 时间。沿用已有完成栅栏，查询结果不带 WAIT。离线按帧身份及提交组合分别统计分位数。T64 直写和 T65 拆分提交的条件尚无硬件证据支撑，保留原同源单次提交和最后一次 GPU 读取完成后才归还源图的约束。

复测依赖本机阶段 0–4 的缓存、Unity 2021.3.45f1、MSVC 14.44、NDK r23b 和已启动的本地 RTSP 服务。脚本及产物均在本阶段 .codex 目录内。按以下命令复跑会重写本阶段的测试日志。

```powershell
Set-Location -LiteralPath 'E:/Project/Human Vision SDK/.codex/rk3588-stage5/recipes'
foreach ($step in 'fixtures','windows','input','clean-android','cache','readback','paired','probe','paired-probe','edit','play','rtsp','sizes','managed') {
    pwsh -NoProfile -File "./$step.ps1" *> "../checks/run-$step.log"
    if ($LASTEXITCODE) { throw $step }
}
py -3 -B ./verify.py *> ../checks/verify.log
if ($LASTEXITCODE) { throw "verify" }
```

验证通过。351 个依赖文件校验，Windows Release SDK 594/594、Input 77/77、Unity EditMode 174/174、PlayMode 11/11、离线 26/26。Android arm64 API 26 的 Runtime 启用 RKNN，两个库均完成诊断开关两种构建。三个候选另做单变量构建并核对 ELF、开关及 HV_ 导出。默认 Input 56 个、Runtime 58 个导出符号与阶段 4 对应构建相同。仅 CPU 专用试验的 Input 增加私有查询符号。托管条件编译、新旧 Input 兼容编译、8 对 UPM/Demo 源文件、公开表面、架构边界和目录检查均通过。托管条件编译保留 114 条 CS0649 字段未赋值警告。

受控 Vulkan 调用测试中，双路转换的图像复制从 2 降至 1，导出从 1 降至 0，读回的 921600 和 2073600 字节均与注入数据一致。共用栅栏的 15 种就绪组合和 3 种提交失败通过。符合条件的同队列回调少 1 次空提交。以上仅为调用和寿命测试。

本地 Exercise-11-2.mp4 通过 TCP 输入 H.264 3840×2160、25 FPS，Windows CPU 两种尺寸约 12 秒分别观察 301 / 196 和 301 / 207 次输入 / 新结果，均无输入或运行时错误。各切断一次客户端连接后代次从 1 到 2，新结果分别从 73 增至 234、73 增至 239。首次高档重连断言把无图初值当首帧，按首张有效图和非零结果修正测试且保留首次日志。Unity 回环 3230 次轮询均命中同帧配对和单次刷新，206 次结果变化与通知一一对应，正常释放。未做 RK3588 真机、真实 NPU 执行、实际游戏显示帧间隔或功耗验收。候选开关不得据此默认启用。

## 2026-12-12 阶段 4 · 中档和高档的 Unity 预览、故障恢复与退役

按整屏顿挫分析的 T21–T25、T31、T43、T61、T62，从阶段 3 的 `f4a184e` 在本地 `codex/rk3588-sdk-p4` 实施。未改正式包、公开 V1 布局、游戏工程和发布分支。中档保持分析 640×360 / 模型 640×384，高档保持分析 960×540 / 模型 960×576。仅完成源码和非硬件回归，两个 Android 库及托管包须配套构建使用。

- `ad03c52` 将 Live 导入、Unity 纹理访问和队列提交移出共享状态锁。回调独占期间不等驱动，轮询可返回 Busy，延后执行退役请求。保留采样、在途提交、重配与关闭。空闲时省去一次无事可做的普通刷新。解码提示优先取码流尺寸，代次变化撤销旧图。转换工作线程分段检查完成信号，超时及完成情况不明时隔离资源。
- `6cdc9b2` 对两个 RKNN 档位检查填边前的 16∶9 分析合同和旋转后的可见区。Live 支持的 Android 路径按需初始化 CPU 快照邮箱，不再空闲轮询。有请求才分配的预算为四张 1080p RGBA，约 31.64 MiB 逻辑容量。诊断记录推理线程数、尝试帧、成功帧、连续失败数和返回码。RKNN 输出释放失败时阻止后续调用并提示重建。保持无 CPU 回退。
- `b75fbd0` 绑定繁忙且几何未变时复用三张 RT，换代或变尺寸走退役。仅在 MatchedColor 下额外保护一个候选，按源和帧身份核对。Live 使用输入超时设置，借用旧图不续时。独立解码进度与识别来源交叉检查。旧版 Windows 通过已确认的 native-cpu-rgba 能力识别缺少独立进度的情况。停止等待超过 5 秒返回 Error，原所有者继续退役，完成后才通知 Stopped。

在本机项目缓存中复测，使用阶段 0 依赖、前序阶段测试工程资源、Unity 2021.3.45f1、MSVC 14.44、Android NDK r23b 和已启动的本地 RTSP 服务。下列命令按顺序运行会覆盖本阶段复测日志。旧版 DLL 兼容测试先跑，随后 edit 和 play 恢复候选 DLL。

```powershell
Set-Location -LiteralPath 'E:/Project/Human Vision SDK/.codex/rk3588-stage4/recipes'
pwsh -NoProfile -File ./fixtures.ps1
pwsh -NoProfile -File ./input.ps1
pwsh -NoProfile -File ./windows.ps1
pwsh -NoProfile -File ./clean-android.ps1
pwsh -NoProfile -File ./live.ps1
pwsh -NoProfile -File ./legacy-loop.ps1
Copy-Item -LiteralPath ../rtsp/unity.txt -Destination ../rtsp/legacy.txt -Force
pwsh -NoProfile -File ./edit.ps1
pwsh -NoProfile -File ./play.ps1
pwsh -NoProfile -File ./rtsp.ps1
pwsh -NoProfile -File ./sizes.ps1
pwsh -NoProfile -File ./managed.ps1 *> ../checks/run-managed.log
py -3 -B ./verify.py | Tee-Object -FilePath ../checks/verified.txt
Set-Location -LiteralPath ../sdk
py -3 -B tools/maintenance/check_architecture_boundaries.py
py -3 -B tools/maintenance/generate_component_catalog.py --check
git diff --check f4a184e
```

| 项目 | 本轮结果 |
|---|---|
| Windows Release 清理后构建 | Runtime 593/593，Input 74/74。初次 Windows 兼容测试返回 NoData，去掉触发本地代码页警告的注释后，同一原生用例和 Unity 重试通过。 |
| Unity D3D11 隔离工程 | EditMode 174/174，PlayMode 11/11，另测阶段 3 Runtime 兼容 1/1。实际验证了超时报错、延后释放、只触发一次 Stopped 和重新初始化。配对读取 3377 次，结果变化和事件各 223，无重复。 |
| Android arm64-v8a API 26 | RKNN 开启，阶段 0 跟踪开关各清理构建一次，两种配置下的 Runtime 和 Input 均通过。托管代码含旧 Input 编译、8 个镜像、24 项离线测试、公共契约、架构及目录检查均通过。Demo 独立编译仍有 CS0649 字段警告。 |
| 锁等待和空回调模拟 | 控制回调最长暂停约 80 ms，比较旧锁作用域与生产代码中的新独占保护。各五次，读取等待中位数 92.60 ms / 0.2 µs。120 次调度中两组均处理 24 次有图和 8 次通知，纯空事件 88 / 0，最终均完成关闭。该数值不能用于推算游戏帧时间。 |
| 本机 RTSP | Exercise-11-2.mp4 为 H.264 3840×2160、25 FPS。Windows CPU 基准约 15.13 秒输入 375、新结果 282。分别设置 640×360 和 960×540，约 12.1 秒均输入 300，新结果各 225 和 229。对两路各断开一次测试连接，都观测到重连状态和代次 1→2，恢复后新结果继续增长，无输入和运行时错误。 |

风险与未验收项。测试未运行 RK3588，无法判定 GPU 排队、内存带宽、热降频或实际游戏长帧改善。没有实测四人头像或真实物理显存差值。永久 GPU 故障仍可能需要进程重启。RKNN 永久故障由宿主在安全退役后显式按原档位重建，未启用自动重启。保留 Vulkan 完成和采样证明、三槽以及 AccessQueue 刷新。后续候选独立验证。

## 2026-12-12 阶段 3 · 中档和高档的整帧复制、遮罩与送模

按整屏顿挫分析中的执行顺序从 `6588d7b` 开始。分支 `codex/rk3588-sdk-p3` 仅本地验证，公开 API、C ABI、模型档位、分析分辨率、预览和拍照分辨率不变。仓库内的预编译插件未替换。使用这些改动需要配套构建 SDK 和 Input。

- T51 `896b22f`。Android Vulkan 回读在锁内固定槽和映射，锁外复制，归还前再检查租约、代次、序号和停止状态。并发释放立即注销租约，槽位复用和排空等待最后一个读者，保留生产者完成信号和非一致内存失效操作。原先暂停 640×360 复制会挡住几何查询。新增测试覆盖两档、并发释放、失效和错误返回。
- T53 `bf513b7`。公开借用帧在返回前复制，复制期间释放查询所需的锁。内部独占帧随元数据一起交换，写完复核来源和分区。只允许替换待处理帧。Windows CPU 预览和手部共享路径仍保留必要复制。原生采集分配失败也归还租约。
- T55 `239430c`。无区直接跳过遮罩，有区按修订、尺寸、矩形缓存空隙，只清除空隙的颜色通道。模型有效区域精确匹配时按步长打包 RGB，中档 640×360 上下各填 12 行，高档 960×540 各填 18 行，填充值 114。其他缩放沿用原插值。
- T56 `1834d60`、`00a8f20`。按查询生成诊断文本。跨插件的可写输出仍在后端与解码器分别完整校验。先测到 Windows 后处理耗时上升，随后增加 SSE2 批量检查，保持 ARM64 NEON 与标量回退。非有限值、截断、形状错误均须拒收，覆盖非对齐切片与尾部。

以下为本机复测命令，依赖项目 .codex 内保留的阶段 0 依赖、阶段 2 基线库、阶段 3 用例、Unity 2021.3.45f1 和本地 RTSP 服务。脚本逐项运行，复测会更新当前阶段的日志。

```powershell
Set-Location -LiteralPath 'E:/Project/Human Vision SDK/.codex/rk3588-stage3/recipes'
pwsh -NoProfile -File ./fixtures.ps1
pwsh -NoProfile -File ./input.ps1
pwsh -NoProfile -File ./windows.ps1
pwsh -NoProfile -File ./android.ps1
pwsh -NoProfile -File ./rtsp.ps1
pwsh -NoProfile -File ./edit.ps1
pwsh -NoProfile -File ./play.ps1
pwsh -NoProfile -File ./managed.ps1
pwsh -NoProfile -File ./baseline.ps1
pwsh -NoProfile -File ./bench.ps1
pwsh -NoProfile -File ./media.ps1
pwsh -NoProfile -File ./scan.ps1
pwsh -NoProfile -File ./repeat.ps1
pwsh -NoProfile -File ./series.ps1
pwsh -NoProfile -File ./stream.ps1
py -3 -B ./verify.py
```

- SDK Windows Release 清理重编后 CTest 588/588，Input 74/74，均零跳过。Unity EditMode 125/125、PlayMode 10/10。离线 Python 24/24。Android arm64-v8a API 26 的 RKNN SDK 和 Input 在 HV_STAGE0_TRACE 开、关两种配置均成功链接。托管 Android 两种配置、旧 Input 兼容、Demo、公开接口、架构、组件目录与五处镜像检查通过。独立编译 Demo 有 114 条 CS0649 警告。
- 受控 CPU 借用提交在复制第 42 帧时暂停，最多等待读取 80 ms。旧版两档各 3 次都要等恢复后才能读。新版两档各 3 次均在暂停中读到第 41 帧，之后收到 42，读取中位数均 0.019 ms。此为等待依赖验证。
- 同一段 Exercise-11-2.mp4 每档 12 帧送模数据合计 28,753,920 字节，与基线逐字节相同。Windows x64 每档每版 6 轮交替，每轮预热 12 次、计 192 次，整帧复制、四区遮罩、预处理、记录后端及解码合计 P95 的六轮中位数，中档 5.017 → 0.770 ms，高档 10.968 → 1.863 ms。使用录制输出，不计真实 NPU 与渲染等待。
- 最终版 Windows CPU RTSP 15.159 秒接收 373 帧、234 个新结果，输入与运行时错误均为 0。另按旧、新、新、旧各约 15 秒独立复跑，接收 375、377、374、377 帧，得到 276、281、278、270 个新结果，均无输入与运行时错误。隔离 Unity 工程核验 DLL 哈希，3361 次轮询对应 3361 次配对读取，221 次结果变化发出 221 次事件，关闭成功。解码 MP4 有 H.264 SEI 截断提示，两档都取足 12 帧。结果与脚本保存在同级阶段目录。
- 尚未运行 Android Vulkan、ARM64 NEON 或 RK3588 推理，未测目标游戏帧时间。保留 GPU 同步、模型大小和画质，无法据此判断整屏顿挫已消失。下一阶段按原顺序处理恢复、退出与预览。

## 2026-12-12 阶段 2 · 骨骼结果一致性与分区替换

本轮按整屏顿挫分析中的新顺序执行。以 `5352124` 为基线，复核 T11，`8eb0e02` 修复 T12、T13，`6f4f566` 单独修复 T14。仅在 `codex/rk3588-sdk-p2` 做本地验证。保留已发布的模型、分辨率、C ABI 前缀、Unity 公开接口和仓库内预编译插件。使用新路径需要配套构建原生库。

- 先验证帧、来源、时钟和统计发布，再更新跟踪、对外序号和日志。42、43、重复 43、44 对外进度为 1、2、2、3。允许来源帧 0。外部时间戳保留在原始结果中，无法换算本地年龄时明确标为不可用。
- 控制表按可用长度追加可选函数。一次读取同一观测的原始结果、采样、身份和运行统计。旧插件分次读取时核对版本。Unity 使用备用数组完成转换和检查，拒收不覆盖已接受的查询数据。临时繁忙或无数据时不在当前帧自旋。SDK 可在下一帧补收末次结果，同一身体的手部更新不重复触发动作。
- 已有分区胜者无法与旧人关联时，优先替换同区未匹配的非裁剪轨迹，并重置历史。无人时保留原有短时关联规则。未改变无分区、GPU 裁剪 ID 和 800 ms 过期策略。四人边界回放中，旧版满员时在 34–800 ms 仅返回 3 个 Raw，容量为 8 时曾出现 5 个 Sample。新版从 34 ms 起各为 4，其他三区 ID 保持不变。

在本机阶段目录复核。以下脚本依赖该目录中保留的工具、基线 DLL、用例和隔离 Unity 工程。RTSP 使用已启动的本地服务。Unity 用例逐条运行。

```powershell
Set-Location -LiteralPath 'E:/Project/Human Vision SDK/.codex/rk3588-stage2/recipes'
pwsh -NoProfile -File ./fixtures.ps1
pwsh -NoProfile -File ./windows.ps1
pwsh -NoProfile -File ./android.ps1
pwsh -NoProfile -File ./managed.ps1
pwsh -NoProfile -File ./loopback.ps1
pwsh -NoProfile -File ./edit-legacy.ps1
pwsh -NoProfile -File ./edit-paired.ps1
pwsh -NoProfile -File ./play.ps1
pwsh -NoProfile -File ./region.ps1
pwsh -NoProfile -File ./replay.ps1
pwsh -NoProfile -File ./lane.ps1
```

Windows Release 全量清构建后 CTest 583/583。Android arm64 API 26 开启 RKNN，诊断 ON、OFF 均编译通过。Unity 2021.3.45f1 EditMode 对基线和候选原生库各 120/120，按已载入模块的 SHA-256 和配对调用次数区分。PlayMode 10/10。离线读取对照 1/1，Python 24/24。托管编译、旧 Input 兼容、公开接口、架构、目录和五对镜像检查通过。Demo 编译保留 114 条 CS0649 警告。

`Exercise-11-2.mp4` 为 H.264 3840×2160、25 fps。Windows CPU 原生环回约 15 秒，输入 375，发布 241，输入及运行错误均为 0。独立的 Unity 压力测试中，新版 3,166 次 Manager 更新各有一次配对读取，148 次序号变化对应 148 次事件。冻结 Manager 并注入一次繁忙后，下一帧只补发一次。七段 640×360 离线回放共 700 帧，新旧各有 1,769 次分区入选，Raw 与按游戏读取条件离线检查通过数均为 1,769。两版各一次 ID 变化，均发生在连续 55 帧该区没有入选者后。

这些数字区分输入、发布和游戏可读取条件。未运行客户游戏，未人工标注人物身份，未测 RK3588 上的实际消费和整屏帧时间。旧版首轮压力测试触发过重复查询，后续旧版通过仅说明兼容性。下一阶段按 T51、T53、T55、T56 检查 CPU 临界区和复制成本。

## 2026-12-12 阶段 1 · Unity 帧循环中的统计与尺寸查询

以 `8535740` 为起点的独立候选，沿用 T11 切区修复。按更新后的顺序实施 T41 和 T42。没有发布，没有变更模型、图像规格、V1 ABI 或公开 API。

- `StatsCollectorV2` 在有效发布时维护四组 512 项有序窗口。分位数直接取值，十秒速率仍逐次用当前时钟计算。重复值、跨代、拒绝发布和过期速率均与参考测试一致。
- 同一会话同一 Unity 帧内，成功刷新后省去定时重复刷新。已完成的启动请求不再轮询，关闭仍优先。内部输入计数检查流状态、来源、代次、配置及可用结果身份，不满足时走即时查询。公开进度始终即时读取。
- 两个日志读者保持独立游标，共用一个预分配的 4 条原生工作区，各自保留未消费身份头。配套 Input 只读当前已发布 Live 尺寸及序号，真正取图仍执行借用保护。旧 Input 可编译，仍需借用一次取回帧信息。UPM 与 Demo 的 5 个镜像一致。

本地复核脚本位于 `E:/Project/Human Vision SDK/.codex/rk3588-stage1/recipes`。在该目录运行以下命令。脚本使用隔离工程和本机工具链，RTSP 只访问本地已启动的服务。完整记录和首轮失败日志保留在该阶段目录下。

```powershell
pwsh -NoProfile -File ./setup.ps1
pwsh -NoProfile -File ./native.ps1
pwsh -NoProfile -File ./m1.ps1
pwsh -NoProfile -File ./android.ps1
pwsh -NoProfile -File ./rtsp.ps1
pwsh -NoProfile -File ./edit.ps1
pwsh -NoProfile -File ./play.ps1
pwsh -NoProfile -File ./managed.ps1
pwsh -NoProfile -File ./bench.ps1
py -3 -B ./audit.py
```

首轮原生增量构建缺少离线数据，且未重编依赖已改变类布局的运行时对象，578 项中失败 74 项。补齐并按哈希校验 358 个支持文件，执行 `cmake --build build/windows-test --config Release --clean-first` 后全量 CTest 578/578 通过，无跳过。M1 另跑 90/90 通过，属于全量的子集。Unity 2021.3.45f1 D3D11 相关 EditMode 107/107、PlayMode 10/10、离线 Python 24/24 通过。Android arm64 RKNN 开启，诊断宏两组均构建通过。托管两组、Demo 7 个输出、旧 Input 编译、公开接口、架构、组件目录均通过。保留已有 CS0649 字段警告。

同机交错三轮，每组 20,000 次。满窗口读取均值的中位数 71.336 → 0.988 微秒，排序 160,000 → 0。发布加采样 0.056 → 0.430 微秒。四读者压力下统计锁持有时长 P99 由 88.5 降到 1.4 微秒，等待 P99 由 0.1 升到 0.5 微秒。尺寸查询四对宽高新增借用 16 → 0。双读者追 64 条日志调用 128 → 32，总字节数相同。

`Exercise-11-2.mp4` 由本地 RTSP 提供。Windows CPU 按测试工具设置分析 512×288，原生独立运行约 15 秒，输入 375 帧、新结果 271 次。Unity 独立一轮约 12 秒，输入 300 帧、新结果 226 次，226 次事件无重复。两轮错误计数为 0。Windows 未提供 Android 解码进度，实测覆盖回退路径，带解码进度的匹配分支使用受控测试。没有运行客户游戏或真机，不能由此推断 RK3588 上的整屏帧时间。

## 2026-12-12 独立复现 · 切区后漏读首帧的候选修复

阶段 0 的设备基线仍待测，保留 `192ccb6` 原样。这里仅验证 T11 切区后的身份查找。控制器各读者独立保留最近 64 个记录位置的身份头，跨来源、代次、配置、区域或日志断档时清理索引。切区清空可见帧号、时间戳和身份，保留身体序号供去重。读取错误先于空记录处理。未改原生 ABI、模型或渲染。

在 `HV_TEST_RUNTIME_ROOT` 指向本地阶段 0 Windows Release 的 Unity 2021.3.45f1 隔离工程，先单跑 `ResetLookupKeepsFirstNewBody`，原实现首次查询第 43 帧失败。候选的编辑模式 39/39、播放模式 1/1 均通过，无跳过。用原审计的 `audit_identity.cs` 和同一原生库、输入程序集及 BGR 样本交错复核三轮，控制组第 43 帧首次与重试共 0/6，候选 6/6。两个版本的第 45 帧对照均命中。

本机从候选根目录运行以下命令。脚本固定环境、测试筛选、XML 和日志路径，具体依赖见同级复核记录。Unity 编辑模式筛选 `HumanVisionIndependentRuntimeTests;NativeLiveFrameConsumerTests`，播放模式筛选 `NativeLiveDefaultSamplingFenceTests`。

```powershell
$lab = 'E:/Project/Human Vision SDK/.codex/rk3588-identity'
$env:HV_TEST_RUNTIME_ROOT = 'E:/Project/Human Vision SDK/.codex/rk3588-stage0/sdk'
foreach ($name in 'edit','play','paired-repro','native-m1','compile','demo','verify') {
    pwsh -NoProfile -File "$lab/recipes/$name.ps1"
    if ($LASTEXITCODE) { throw $name }
}
```

复用未改动的阶段 0 原生 Release，M1 89/89 通过。Python 24/24，Android 托管诊断开关两组、镜像、架构、公开表面及组件目录均通过。首次离线检查缺少被忽略的 CPU 模型，已从阶段 0 补齐并校验哈希。未完成 T12–T14。原探针仍可在两次读取间插入新发布，出现 Raw=43、Sample=44，不能认定快照整体一致。没有目标板性能结论，未合并或发布。

## 2026-12-12 本地维护 · 复原 Demo 托管编译检查

在 `192ccb6` 运行下列脚本能复现 CS0234，缺失 Input 引用。先补 Input 后暴露 CS0117，Demo 未定义 UNITY_EDITOR，另有 Demo 专属的 GPU 验收构建仍在调用已移除的 CreateGateScene。按 asmdef 的引用顺序为 Editor 和 Android 各自编译依赖，恢复 Demo 内部方法，沿用 `a2229d4^` 的调用方式和既有场景构建逻辑。未修改 UPM 公开 API 或创建场景。

```powershell
$lab = 'E:/Project/Human Vision SDK/.codex/rk3588-identity'
pwsh -NoProfile -File tools/package/compile_managed.ps1 -UiAssembly "$lab/Unity/Library/ScriptAssemblies/UnityEngine.UI.dll"
```

在隔离分支通过，逐项验证 Editor 的 Input、Runtime、Demo、Editor 和 Android 的 Input、Runtime、Demo 共 7 个输出及引用路径和编译宏。保留序列化字段等 CS0649 警告，未执行 Android GPU 场景打包或真机运行。复核见本地 `recipes/demo.ps1`。

## 2026-12-12 阶段 0 补充 · Unity 整帧停顿

四人业务宿主场景按整个画面的帧间隔验收，单列开场和比赛。离线分析新增 `whole_frame`，对超过 50 ms 的 Unity 或实际呈现间隔逐个列出时间、同锁持有区间、主线程等待、渲染调用和后台工作。拒绝用缺失帧或暂停补出假长帧，损坏的采集不用于线程归因。保留独立呈现数据和原始帧数。见 [采集手册](../tools/test/stage0/README.md)。

在分支根目录运行 `py -3 -B -m unittest discover -s tools/test/stage0 -p "test_*.py" -v`，24/24 通过，新增 9 项。仅改离线工具及文档，沿用 `948da26` 的成对采集包。仍需 RK3588 真实宿主的同源 A0/A0d 对照，不以录屏间隔作设备性能验收。

## 2026-12-12 RK3588 中档阶段 0 · 本地验证通过，设备基线待核验

依据 [分阶段方案](superpowers/plans/2026-12-12-rk3588-npu-medium-sdk-optimization-and-repair.md) 的 T01–T03。在 `codex/rk3588-sdk-p0` 从 `567a77c` 隔离验证。保留 0.4.2 / Input 0.1.2 正式包、V1 布局、限频策略、同帧语义及既有锁和 GPU 完成条件。未发布。

- T01 提供 AAR、拆分 APK、模型、配置、托管缓存及资源索引核对。历史候选五项哈希一致。改动前的 SDK 85 个、Input 23 个运行时 C# 文件与游戏缓存按 BOM 和换行归一后逐文件一致。AAR 的 45 个 Runtime 资源中只有 `index.json` 的字节不同。游戏索引 74 行完整包含包内 43 行。配置为 1920×1080，不据此认定原图尺寸或已运行后端。
- T02 区分调度接收、限频、无效时间、队列覆盖、两路选槽和读者覆盖。600 次 60 Hz 输入在 30 Hz 调度下接收 300、限频 300、覆盖 0。再单独覆盖一次，核对被替换和被取出的帧。按来源、代次、配置、区域和实际序号校对。
- T03 诊断开关 `HV_STAGE0_TRACE` 默认关闭。成对采集原生处理、主线程读锁、采样借用和渲染回调。记录失效或不完整时提示重采。使用方法与限制见 [采集手册](../tools/test/stage0/README.md)。正式包不增加诊断入口。

复核从分支根目录执行。此工作站的环境、工具路径、配置、筛选和 XML 参数保存在本地 recipes。先补齐忽略目录中的固定模型、视频、测试 DLL 和依赖，再运行。首轮缺夹具造成的失败及无图形模式忽略的测试均保留原日志。

```powershell
$cache = 'E:/Project/Human Vision SDK/.codex/rk3588-stage0'
$env:TEMP = $env:TMP = "$cache/tmp"
$env:ANDROID_NDK_ROOT = 'D:/Developer/AndroidStudioSDK/ndk/28.2.13676358'
$env:HV_ANDROID_NDK = 'E:/Project/Human Vision SDK/.codex/legacy/out/exercise11-bottleneck-20261126/native-trace/android-ndk-r23b'
py -3 -B -m unittest discover -s tools/test/stage0 -p "test_*.py" -v
foreach ($name in 'runtime-off','runtime-on','input','managed','android','unity-edit','unity-play') {
    pwsh -NoProfile -File "$cache/recipes/$name.ps1"
    if ($LASTEXITCODE) { throw $name }
}
pwsh -NoProfile -File tools/test/run_native_tests.ps1
py -3 -B tools/maintenance/check_architecture_boundaries.py
py -3 -B tools/maintenance/generate_component_catalog.py --check
py -3 -B tools/package/check_input_package.py --root upm/com.blazetc.humanvision.input
py -3 -B tools/test/verify_upm_git_newlines.py
```

基线 Runtime 576/576，Input 74/74。改后 Runtime 开关两种配置各 577/577，项目全量脚本再跑 577/577。Input 74/74，Python 15/15。Unity 2021.3.45f1 D3D11 EditMode 两组 34/34、采样 PlayMode 1/1。最终所列 XML 无跳过。Android 条件托管代码和 ARM64/API 26 私有 RKNN 两种配置编译通过。对照库对比历史 AAR 的 HV/UnityPlugin 入口 60、58 和动态依赖一致，诊断版每库额外导出两个私有采集函数。四项维护与包检查通过。

尚无目标板安装 APK、实际加载的模型与 NPU、同源 RTSP、完整呈现及 A0/A0d 交错实验。仅发现 LE2120。当前未冻结客户基线，未进入阶段 1，不能据本地验收判定客户长帧根因或收益。

## 2026-11-30 SDK 0.4.2 / Input 0.1.2 正式版

基于 SDK 0.4.1 / Input 0.1.1 修复 Android Vulkan 预览闪退。仅调整独立原图槽的采样与退役。原生写入 fence 通过后，未借出的旧槽可归还。借出的旧槽在帧尾通过现有插件事件进入 Vulkan 工作线程，检查实际命令缓冲，以 `AccessQueue(flush: true)` 先提交 Unity 命令，再用同一图形队列的原生 fence 证明此前采样结束。回收按槽、目标代次、帧序号和借用代次校验，还需现有拷贝租约全部结束。Ready 重借作废旧信号。无有效提交时继续持有槽。

- Unity 2021.3.45f1 隔离工程通过 `-runTests -testPlatform EditMode -testFilter NativeLiveFrameConsumerTests`（17/17）和 `-runTests -testPlatform PlayMode -testFilter NativeLiveDefaultSamplingFenceTests`（1/1）。PlayMode 用真实 RawImage 绘制和测试完成信号验证换绑与回收顺序。
- `tools/package/build_input_native.ps1 -Platform Windows -RunTests -AndroidNdk <NDK-r23b>` 通过（74/74）。本机 Windows CMake 缓存的 `HV_INPUT_VULKAN_ANDROID_HEADER` 指向同一 NDK 的安全拷贝来源。Android 用 NDK 23.1.7779620、Ninja、`-DANDROID_ABI=arm64-v8a -DANDROID_PLATFORM=android-26 -DANDROID_STL=c++_static -DCMAKE_BUILD_TYPE=Release -DBUILD_TESTING=OFF` 构建。动态导出及类型 931 项完全匹配旧 Input。API 26 依赖闭包、公开接口、架构边界及 Input 独立性通过。
- 唯一配对候选和日志位于 `out/rk3588-vulkan-sampling-fix-20261130/`。8091 验收工程通过 UPM 依次导入 Input、SDK，在 Samples 导入 Runtime Prefab Acceptance，逐项验证 74 个索引资源、场景和候选 Android Input 的哈希。Windows Play 的独立 RTSP 1920×1080 原图、识别、停止和重连通过。 Windows 兼容 RTSP 从同一 Sample 的拍照按钮生成 1920×1080 精确配对照片，日志记录 `exact=1`。
- 一加 9 Pro（LE2120、Android 14、Adreno 660）通过 Unity 2021.3.45f1 Vulkan、独立 RTSP、GPU Low 与 1920×1080 原图真机复测。使用 `adb install -r` 同签名升级现有测试 Demo，设备 APK 的 SHA-256 与本地 APK 一致，APK 内两份 Human Vision 原生库与候选一致。用户启动的 Exercise-11.mp4 流在 16.0 秒内观察到 380 个原图帧，采样完成后归还 378 个旧帧，观察到 377 次槽位复用，覆盖全部三个槽。Demo 同帧照片的输入帧和结果帧均为 #564。Home 暂停后原进程恢复、SDK 停止释放与重连、Unity 进程退出和冷进程重进均通过。日志与方法记录位于 `out/rk3588-vulkan-sampling-fix-20261130/oneplus/`。
- 使用与发布 Android Input SO 字节一致的 Release AAR 在原 RK3588 宿主复测，客户反馈本轮未崩溃。现场持续预览、Ready 同帧拍照、进游戏和退出重进按实际结果另记。见[发布报告](../upm/com.blazetc.humanvision/Documentation/reports/2026-11-30-v042-release.md)。
- 正式归档复跑 Unity 2021.3.45f1 定向 EditMode 17/17、PlayMode 1/1、Windows 独立原生 Input 74/74。新版 tarball 与 Input-first 离线包分别在干净 Unity 工程导入，均核对 32 项公开运行时资源、Windows CPU 原生初始化、Demo RawImage 与 Android Input SO。发布快照测试 15/15，公开接口、架构边界、组件目录、Input 独立依赖和 Git 包换行校验通过。

## 2026-11-24 SDK 0.4.1 / Input 0.1.1 正式版

本版合入 Android Vulkan 原图桥启动保护和场景直连 RuntimePrefabAcceptance。公共 Android SDK 保留 RKNN-OFF，Input 原生库重新按 ARM64/API 26 构建；现场 NPU 启动对照使用单独交付的匹配本地 SDK。见[本版说明](reports/2026-11-24-v041-release.md)和[业务宿主王升级提示词](integrations/HURDLE_KING_SDK_041_UPGRADE_PROMPT.md)。

- `pwsh -NoProfile -File tools/package/build_input_native.ps1 -Platform Android -ApiLevel 26 -RunTests` 通过，Input 主机 74/74。原 56 个 `HV_Input_*` 导出和 2 个 Unity 插件入口保持一致，其余 16 个公共原生库逐字节沿用 0.4.0。`ctest --test-dir build/windows-test -C Release --output-on-failure -j 4` 578/578。
- 组件目录、架构边界、公开接口、Input 独立性与发布快照单元 15/15 通过。Android Input 实测 APK 中的 SHA-256 与此次发布库一致。RK3588 宿主启动、NPU 实际后端和长时性能待目标机验收。

- Unity 2021.3.45f1 新项目实际导入 0.4.1/0.1.1 tgz 和 unitypackage，校验 17 个原生库、模型初始化和 Sample 场景引用。Unity EditMode 定向 32/32，`py -3 tools/test/run_runtime_prefab_live_skeleton_contract.py --source upm/com.blazetc.humanvision/Samples~/RuntimePrefab/RuntimePrefabLiveSkeleton.cs --output out/v041-public-sample-live-skeleton-contract` 15/15。离线 Sample 实际 Play Mode 输入弹窗、两个标签、取消和 JSONL 导出通过。

## 2026-11-24 RuntimePrefabAcceptance 场景直连和手动 RTSP

保留独立验收工程中的既有 `HumanVisionRuntime`。UGUI 界面、两个弹窗、EventSystem、骨骼相机和 8 组骨骼点线已保存在场景中，控制器以 Inspector 序列化引用按职责分组。编辑器装配工具复用已有 Runtime 实例，并拒绝包含多个 RuntimeView 的场景。普通运行只绑定事件、驱动已引用的控件和更新骨骼形状。

Demo 控制器、输入面板、设置面板、场景骨骼、日志与 Editor 装配分工明确。移除了已退役的 IMGUI 绘制入口和相应布局代码。卸载时释放 SDK 会话，保留场景中供下次连接使用的引用。

Unity Skills 实际按钮复现了本机旧样本 `18573` 无有效服务、原图输入超时。同一按钮使用可达的 `18584` 取得 RTSP 流。手动连接只在 SDK 成功后保存输入，失败保留上次成功设置；本机地址失败时显示对应端口。测试证据位于 `out/demo-scene-wiring-20261124/`。

- Unity Skills 8092 从「输入连接」修改并提交地址。第一次进入 Running 后保存 `18584`，退出并重新进入 Play 后，弹窗自动读到该地址，再按同一个按钮进入 Running。原图为 1920×1080，Game View 确认场景骨骼覆盖在预览上。最后回到编辑模式，选中场景控制器。
- 最终场景有 1 个 SDK RuntimeView 实例、1 个 Demo Canvas 和 504 个预建骨骼点线组件。新场景引用先失败后通过。最后 Unity EditMode 64/64，stage 校验 16/16，Editor、Android、测试程序集和装配菜单均通过本地编译。

## 2026-11-24 验收 Demo UGUI、输入切换与场景骨骼

RuntimePrefabAcceptance 在 Play Mode 创建 UGUI Canvas，左侧保留输入、推理和日志控件，右侧显示一个原分辨率预览。「输入连接」提供 RTSP 和本地相机两个标签，各自保留草稿。连接沿用同一个 SDK 会话，取消草稿时当前输入继续工作。日志面板底部显示有来源的设备温度，读不到时显示「不可读」。

Demo 仍在 `Update` 读取 SDK 关节坐标。独立正交相机只渲染骨骼层，骨骼和关节是 `Live Skeleton Scene/Body N` 下可在 Scene 选中的 GameObject 和 LineRenderer。UGUI 在同一原图上叠加相机输出，等比和裁切使用一致的几何与 UV。

- Unity Skills 8091 的 UGUI 用例先失败后通过。输入弹窗、骨骼相机、UGUI 结构三个新用例和 59 个既有交互用例全部通过。Unity Mono 温度合同 7/7，直接读点回归 15/15，Android 条件编译通过。
- 8091 Play 实跑本机样本 RTSP 18584，原图 1920×1080，输入帧 1551→1624，四人，94 个点和 89 条线。Game View 确认 UGUI、骨骼叠层和固定温度底栏，Unity Skills 选中实时线条 `Live Skeleton Scene/Body 3/Bones/ElbowRight - WristRight`。证据在 `out/demo-ugui-20261124/`。
- Android 验收 APK `ugui-input-scene-bones-20261124` 构建 0 错误、0 警告，SHA-256 `f9051cfbc9f6b7b2b10904434fc1b38dc468ddd81dbd8044696b0c59be0f2ee1`。包内核对 UGUI、输入弹窗、骨骼和温度代码，以及 9 个原生库及 74 项资源。
- Windows Play 从 RTSP 切到实际 HP Wide Vision HD Camera，UGUI 得到 1280×720、输入帧 25，SDK 为 Running 且错误为空。随后停止相机。Windows 当前未取得可归属的 CPU、GPU、NPU 或电池温度。安卓相机、传感器读数与 RK3588 联合运行仍需设备验证。

## 2026-11-24 验收 Demo 一键采集日志

RuntimePrefabAcceptance 左侧日志面板固定显示「一键采集日志」。复用会话诊断，采集时记录脱敏的当前状态和 SDK 错误，输出独立 JSONL 快照，展示路径并复制。Android 优先输出至下载目录，回退至应用目录保存快照。[使用说明](../tools/test/NPU_STARTUP_DIAGNOSTICS.md)

- Unity Skills 8091 的快照回归在旧实现 1 项失败，更新后交互回归 59/59。Play 模式通过同一按钮处理函数导出 Stopped、Error、Running 三种状态，三份 JSONL 均可完整解析，后续采集未改动先前文件。SDK 错误仍显示在原状态区。
- 保存的本机样本地址端口 `18573` 无监听，Unity 实跑进入 Error 并记录连接超时。以 FFprobe 核验 `18584` 为 H.264 1920×1080 后，在 Play 会话重新应用该地址，Unity 到达 Streaming，纹理帧 1180→1252，4 人骨骼持续绘制。证据位于 `out/demo-log-button-20261124/`。
- Android 验收 APK `npu-startup-logs-20261124` 构建 0 错误、0 警告。SHA-256 为 `fa098576bd1423a1001c2185519304376ea69a31e2a2cc1a8d56cb408fc3094e`。包内核对了按钮与导出实现、9 个原生库和 74 项资源。此轮 APK 的按钮真机运行待验。

## 2026-11-24 本地候选：RK3588 宿主启动回归

基于 `v0.4.0` 的 `codex/npu-android-startup` 候选。Android Input 校验 Unity Vulkan device 和 loader 上下文，限制旧设备代次的 live 资源访问，关闭预览时跳过 live 桥挂接。RuntimePrefabAcceptance 增加显式 Neural/Low A/B/C 冷启动和实际配置、SO 映射、首输入／预览／结果观测。[故障定位与验证](reports/2026-11-24-rk3588-npu-startup-regression.md) · [诊断命令](../tools/test/NPU_STARTUP_DIAGNOSTICS.md)

- Input Windows host `ctest --test-dir out/input-native/windows -C Release --output-on-failure` 74/74。Unity Skills 8091 EditMode 151/151，实际 Play 模式 1920×1080 纹理前进、4 人 96 骨骼点与 92 线。A/B/C 参数合同在 Editor 与 Android 条件下各 42 项通过。
- Unity Android ARM64 验收 APK 构建 0 错误、1 警告，9 个 SO、74 个资源与候选一致。已装 APK SHA-256 `f9455d9415664b057d709a39b2ffaa3a8fe0c0d55d0b8d4066d1c137a9dde551`。一加 LE2120 两组 Vulkan 低档冷启动通过，预览开时 Unity 持续收到 1920×1080 纹理，关时无原图发布且分析、推理结果均推进。
- 本轮为独立验收工程的本地修复。RK3588 Neural/Low、客户宿主集成与原始崩溃根因仍待现场对照和 backtrace。

## 2026-11-24 当前版本：SDK 0.4.0 / Input 0.1.0 正式发布范围

用户已明确授权将本轮修改合并main、上传GitHub并发布正式版，使用同一标签v0.4.0。当前代码与包范围见[发布说明](reports/2026-11-24-v040-release.md)，已完成的正式包检查、旧Windows39导出/ordinal修复及真实双包导入见[发布验证](reports/2026-11-24-v040-publication-verification.md)。SDK原生新全量578/578、Input66/66、本轮Unity150/150及专项真实导入验证通过；公开Android为RKNN-OFF，完整CPU/NPU替代SDK仍本地交付。业务宿主王仅提供[升级提示词](integrations/HURDLE_KING_SDK_040_UPGRADE_PROMPT.md)，没有修改或发布业务AAR。

以下按时间保留发布前候选记录；各段“本地未发布”及临时RTSP有效时间描述属于当时状态，不替代v0.4.0的最终标签/源快照与远端Release核验。RK3588/RGA、长期热机、业务联合GPU负载与每人30完整骨骼目标仍单独验收。

## 2026-11-24 发布前候选：原图 Texture、Update 取点与左右布局本地验证

本轮唯一活动仍为用户批准的SDK独立运行及Human-Vision-SDK-Test验收。普通业务在Update直接读取有效骨骼坐标；Demo只保留一个右侧预览，左侧选项与固定日志分别滚动。用户随后再次要求普通RTSP颜色Texture使用解码可见原尺寸；对应SDK／Input修正均已实现，旧C ABI布局与模型保持兼容。

同decoder独立live GPU出口已在LE2120实测；前序1280阶段源解码约30FPS、GPU中／高识别约17／10FPS而Unity新纹理约22／26FPS。新live不走5Hz CPU复制。Unity无async compute时使用CPU查询型真实GPU fence；此前SDK原生572/572、Input64/64、实际Unity106/106及PlayMode真实GPU采样fence1/1通过，后续原图回归见下文。失败APK和失败XML均保留。完整数据、统计口径及未验范围见[后续设备报告](reports/2026-11-23-android-realtime-live-acceptance.md)。

普通点线绘制每Update直接调用 `Sdk.TryGetJointNormalizedPosition`，不要求preview、RuntimeProgress、FrameId或新ResultSequence。真实SDK查询15项、最终GUI组合11项、安全补丁29项及public／private Windows／Android编译通过；最终真实Unity批次146/146，无失败或跳过。SDK原生 `ctest --test-dir build/windows-test -C Release --output-on-failure` 576/576、Input原生66/66，原图策略先RED再GREEN；确切日志见报告。

普通RTSP颜色API统一0/0=实际可见原尺寸，兼容与独立路径保持输入URL，不自动切低码流；明确Analysis接口仍为识别图。Windows实际冷加载配套新DLL，Play两次1920×1080纹理持续变化，4人96点／92线，错误为空。原图候选 `ec788a1e…` 在手机独立GPU低／中／高及默认兼容模式都取得1920×1080；中档模型仍640×384、独立analysis640×360。右预览、左侧独立日志／控制滚动、模态配置、骨骼开关、全屏及1920×1080精确照片实跑。该候选后续发现photo结束后保留配对槽、Texture持续降速，已补internal完整帧身份撤保，仍等待真实fence／复制完成。实际Unity两例先RED，修复后全批150/150，无失败跳过；最终APK `d9f9fa908940db0644075b05a9fdf1f41fc7153eb0db3ad34f4b39a02155f212` 已更新安装并校验。证据在 `out/original-resolution-20261124/` 与 `out/original-resolution-photo-release-20261124/`；前述1280阶段吞吐表不能充当原图性能SLA。

没有RK3588设备。RGA、长期热机、联合业务GPU负载、切档零中断、完整手部及每人30完整骨骼FPS仍不计通过。没有合并、推送或发布。

最终新包同源拍照前20秒／后5–35秒／后35–65秒，Texture平均24.55／22.73／22.37 FPS，源解码29.97／29.97／30.01，原生错误0，未再出现旧包持续5–7FPS；没有重开源绕过问题。1920×1080精确照片frame3896已拉回检查；拍照约170秒后仍同源4人96点／92线。Windows新managed实际Play两次纹理frame235→3094、像素变化、错误为空。保留Editor与手机运行，当前夹具约02:50到期，后续可填真实RTSP地址。

## 2026-11-23 前序记录：SDK 通用独立运行候选与交互 Demo 验收

用户已批准 `docs/superpowers/specs/2026-11-23-sdk-independent-runtime-design.md` 及配套实施计划，要求使用 `Human-Vision-SDK-Test` 的 `RuntimePrefabAcceptance` 在 Unity 和当前连接真机验证。优先共用 CPU／GPU／NPU 的原生调度与结果发布；RGA 为后续可选图像服务，不是 RKNN 自主运行的前提。保留全部旧 ABI 与模型合同。

当前连接设备为 OnePlus 9 Pro LE2120。用户早先暂缓安装，在完成桌面验收后又明确要求“当前demo发布到连接的安卓真机测试”，现已恢复本轮构建／安装／验收授权。没有RK3588设备。原生变更前集中基线48/48，Unity 2021.3.45f1 InputAdapterTests25/25；历史设备数据不能证明本轮候选。

- 完成帧envelope、完成驱动canonical发布、独立控制API及RTSP SourceBinding；CPU／GPU／NPU共用调度，Unity保持主线程结果／显示。默认兼容模式保留。图像服务与prepared扩展不修改旧Plugin ABI，旧35个Windows导出名称和ordinal保留。
- 早期全量554/554（69.16秒），随后修复Windows预览限速并新增两项回归；该桌面阶段全量 `ctest --test-dir build/windows-test -C Release --output-on-failure` 556/556（62.30秒），日志 `out/unity-visible-preview-20261123/final-native-tests.log`。Task9B停止期间等待返回有效帧的竞态先RED（模型被调用1次），修复 `5d13dd1` 后58/58；Task6锁外分配与慢reader修复 `12851a9` 先4/4 RED，再39/39 GREEN。
- Android ARM64/API26 SDK及独立Input编译链接通过。原生Input自主拥有Vulkan上下文，CPU／RKNN使用完成后的staging，NCNN接AHB；这仍使用GPU，RGA服务未实现、未设备验收。
- Unity新接口6/6及真实预览槽像素1/1通过；交互与参数Editor用例57/57（job `2259b9b0`，41秒，无跳过），InputAdapter定向复跑25/25（job `62276d2f`）。历史391项整批得到315通过、14失败、62跳过，保留原失败记录，不能用定向结果倒推整批通过。
- Windows无Unity CPU／DirectML闭环、当前Unity受控六组合及配置／生命周期实跑记录见[本轮验收记录](reports/2026-11-23-sdk-independent-runtime-acceptance.md)。架构、公开接口、组件目录和15项包快照回归通过。没有合并、推送或发布。
- 用户反馈画面卡顿、无骨骼和缺少后端／模型选项后，修复Windows预览5FPS限速并补齐交互Demo。用户手动重新打开Editor后，8090实跑确认4人、96点／92线与真实视频纹理；CPU／DirectML低中高六组合均有新结果、正确profile和点线。置信度与年龄过滤、预览关闭仍推理、人数1／8、区域、存读、15／30／60限帧、停止／重启／卸载／再连接、本地视频兼容模式及RTSP独立偏好往返均已实跑。相机实流、Android／RK3588和长时压力性能不计通过。
- 当前Editor加载DML配套SDK SHA-256 `7c0053421810e329378506de7889d3f20fc6a30eedcfa176bd7d6c17e20d8277`、ORT1.23及 `hv_dml.dll`，CPU与GPU使用同一套库；不能混入CPU专用ORT1.29。此桌面阶段尚未安装Android，后续授权和实测见上文。
- 当前候选真实主线程停顿501.481ms（15FPS）与2002.111ms（30FPS）期间，native输入／新结果分别+6／+3及+60／+60；Unity回调／交付／渲染均不增长、来源稳定、原生错误0。这证明输入与发布可自主推进，不替代GPU压力或持续性能验收。

## 2026-11-23 安卓真机前序：实时Texture与源帧率纠正

用户恢复安装授权后，当前Demo已构建并更新安装到LE2120；APK SHA `6e440ebe5e36dce9a164a89502896f812f1a2bc16821c2b79bed521956d57609`。APK 9个SO/62项索引资源核对通过，SDK为RKNN=ON完整候选 `d3ee82d3…`，Input为 `9c6d0147…`。先前8b9e候选RKNN厂商实现未启用，不能生成Neural audit；已用锁定header重建并真实审计，新增审计工具29项通过。此处不代表RK3588硬件验收。

CPU实际显示4人96点/92线；主线程停2002.790ms时原生input+60/fresh+37，回调/交付/渲染+0、原生错误0。随后发现预览永久suspend、骨骼仍动；GPU中档也被用户观察到。此APK是发现缺陷的实测候选，不记为最终通过。

旧HD复制预算恢复兜底 `dc35114` 已35项定向/566项全量通过；仅处理超预算永久冻结，仍不是用户要求的跟源实时Texture。当前唯一活动实现按[更新合同](superpowers/specs/2026-11-23-sdk-independent-runtime-design.md)拆独立live GPU通道、同decoder双输出和真实源计数。实测中档codec/acquired约29.95FPS，14–17FPS为推理接纳/Unity观察，不能继续称原始输入。

## 2026-11-19 preview.17 发布范围

SDK `0.4.0-preview.17` / Input `0.1.0-preview.10` 包含 HLK-AL00 AVC 首帧修复、Runtime Prefab 实时预览与精确同帧，以及 Android 超低档可选接入。CPU、RKNN 和 384×224 实验模型使用配套本地资源。YOLO26 对照属于离线模型研究。见[公开验证报告](../upm/com.blazetc.humanvision/Documentation/reports/2026-11-19-preview17-hlk-and-live-preview.md)。

## 2026-11-18 Android 384×224 超低档实验

CPU、Vulkan GPU、RK3588 NPU 分别有独立超低 profile。原有 512×288 等档位继续使用原模型与默认规则。APK 实验分支保持 512×288 识别传输，三个后端在内部对超低模型做 384×224 等比预处理。报告记录原始 Exercise-11 离线对照和左腕质量门槛，超低档未通过七人左腕门槛。[模型与对照报告](reports/2026-11-18-hlk-ultra-low-384x224.md)

同一 `RuntimePrefabAcceptance` APK 的 HLK-AL00 四组对照使用原始 1080p Exercise-11。低档切到超低档后，CPU 新结果从 8.73 升至 13.54 FPS，Vulkan 从 8.21 升至 12.36 FPS。四组 Unity 约 30 FPS，实况全为 1920×1080。CPU 超低档另导出 1920×1080 精确同帧照片。原生 49 项测试通过，APK 的 76 个 Runtime 索引资产通过内容校验。RKNN 超低档已装包并完成 PC 模拟器检查，RK3588 实机待测。

2026-11-19 一加 9 Pro 同包同源完成四组对照。低档 CPU／Vulkan 新结果为 18.00／21.52 FPS，超低档为 24.51／24.84 FPS。两组超低约为 HLK 对应档位的 1.81／2.01 倍。八组都记录实际后端和 1080p 实况。一加从 APK 界面切换后端和模型档位，完成一键测试并从系统下载目录取得 JSONL。

## 2026-11-18 Runtime Prefab 实时预览与同帧拍照候选

Runtime Prefab Acceptance 的两路预览直接取当前相机纹理。骨骼按已接受结果采样，透明绘制在视频上，同一输入绑定的短时取数间隙最多保留 180 ms。新结果确认无人或输入来源、代次、方向变化时清除旧骨骼。SDK 的 `HumanVisionRuntimeView.PresentationMode` 默认保留原有同帧合成接口。样例平时关闭配对历史和离屏合成，拍照时临时等待新鲜同帧原色图并异步回读。

样例在 Android 线性色彩项目中以原始 SDR 采样值校正 RTSP 预览，保持相机纹理和识别输入像素。整体背景适配屏幕，全屏可在等比与裁切铺满间切换。独立 `Human-Vision-SDK-Test` 验收工程允许左右横屏旋转。

Unity 2021.3.45f1 相同 SDK 的 Windows RTSP PlayMode 两例通过，覆盖关闭配对后持续识别、按需同帧原色和默认同帧合成。SDK UPM Editor、Android 条件编译、架构边界、组件目录和变更资产哈希核对通过。

HLK-AL00 使用原始 Exercise-11 1080p RTSP 验证解码后预览与识别解耦、1920×1080 精确同帧拍照和输入恢复后换代。首 30 秒对照、颜色复测和限制见[验收报告](reports/2026-11-18-hlk-runtime-prefab-live-preview.md)。

## 2026-11-18 HLK-AL00 Android RTSP 首帧候选

基于 `v0.4.0-preview.16` (`0dead88c`)；原发布标签不动。HLK-AL00 Android 10 原始 `Exercise-11` H.264 Main 1080p30 同机对照显示，普通 SurfaceView 成功；PRIVATE GPU 读者容量为 4 时，OMX 输出重配最低申请 14 个缓冲区，全部被拒。仅改读者容量为 3 后，同一份 SPS/PPS 和访问单元恢复输出与 AImage 取图。候选 Input `0.1.0-preview.10-hlk.1` 将该容量限定于 `HLK-AL00` / API 29 / `OMX.hisi.video.decoder.avc` 的生产会话，仍走既有 Vulkan、帧身份及重连路径。

`pwsh -NoProfile -File tools/package/build_input_native.ps1 -Platform Android -ApiLevel 26 -RunTests` 通过，Input 回归 57/57；新增设备选择测试先失败后通过。Android ARM64 API26 导出与动态依赖集合不变。`py -3.13 tools/maintenance/check_architecture_boundaries.py`、组件目录、UPM 换行及发布快照单元测试 15/15 通过。`py -3.13 tools/package/package_input.py --output out/diagnostics/hlk-rtsp-20261118/delivery` 通过。基线、同机对照、候选哈希与验收范围见[设备报告](reports/2026-11-18-hlk-al00-rtsp-first-frame.md)。

已正式重建业务宿主王 AAR 与宿主并在同一 HLK-AL00 跑完原始 1080p 首局，证实首帧、512×288 实际分析、1920×1080 预览/同帧/拍照源、有无人、骨骼开关和断流换代。真实后端 `backend.ncnn.vulkan`，首 30 秒游戏、输入发布、新结果、高清同帧为 12.13、8.31、3.76、3.31 FPS，SDK 推理耗时 284.90 ms。成绩和排行榜流程完成，但未记录到有效起跳，玩法验收未通过。

## 2026-11-18 preview.16 发布范围与候选验证

SDK `0.4.0-preview.16` 和 Input `0.1.0-preview.9` 使用同一 Git 标签，功能实现经过本地候选 `2b1d39b` 验证。见[公开验证报告](../upm/com.blazetc.humanvision/Documentation/reports/2026-11-18-preview16-rtsp-hd-preview.md)。基线是 SDK preview.15、Input preview.8 和提交 10363f95a60018d7078b834140835e98ba1ff6c0。Android 分路在一次 Vulkan 提交转换同一个解码帧的高清与 512×288 两路。高清槽满时独立推进分析，分析槽满时也可独立发高清。实况、高清同帧底图及拍照继续使用相机分路，旧配对随来源、代次和配置变化失效。

- pwsh -NoProfile -File tools/package/build_input_native.ps1 -Platform Android -ApiLevel 26 -RunTests 构建并审计通过，Input 回归 56/56。新增调度回归先失败后通过。Android C 导出、动态定义、导入及依赖集合与发布库一致。
- 当前 Unity 2021.3.45f1 使用 8091 Test Runner 执行 InputAdapterTests 25/25 与单列像素来源回归 1/1。独立团结引擎验证相关 EditMode 93/93、Windows PlayMode 3/3 和相机纹理/已绘制配对时序 1/1。
- 一加 9 Pro NCNN Vulkan 低档运行 Exercise-11。发布版 → 最终候选的 Unity 高清观察为 18.35 → 26.32 FPS，高清配对为 17.09 → 23.23 FPS，512×288 新结果为 23.89 → 23.34 FPS。最终候选的 670 个稳态配对身份检查无误，1080p 断流后重连为 720p 时保留输出原尺寸。
- 一加另覆盖专用 512×288 identity-model-size-rgb 回读路径。两个起始电池温度相差 0.2°C 的 ORT CPU 对照在无系统热限频的 30 秒窗口中，新结果 18.23 → 17.66 FPS，高清配对 16.76 → 17.66 FPS。最终 60 秒窗口中 1532 个观测到的槽在 snapshot fence 后成功归还。
- py -3.13 tools/maintenance/check_architecture_boundaries.py、py -3.13 tools/maintenance/generate_component_catalog.py --check、py -3.13 tools/package/test_package_release_snapshot.py（15/15）和候选 692 文件/374 GUID 闭包通过。构建命令、A/B 指标、温度边界及日志见[本轮报告](reports/2026-11-18-android-rtsp-hd-preview.md)。RK3588 实机后端和热机性能未测。

## 2026-11-17 preview.15 发布范围

SDK `0.4.0-preview.15` 和 Input `0.1.0-preview.8` 使用同一 Git 标签。发布内容包括 Android RTSP 快照租约和槽位追踪、低档模型图片同帧合成，以及 Runtime Prefab 的验收与 JSONL 导出。4K 和 1080p 同素材对照与验证边界见[验收报告](reports/2026-11-17-rtsp-preview-cadence.md)。

## 2026-11-17 RuntimePrefab 同帧画面与 RTSP 槽位改进

Android 低档分路可以用已提交识别的 `512×288` 图像生成右侧同帧合成。相同输入帧号与 SDK 结果号决定配对，左侧预览继续由独立的高清分支提供。公开 Runtime Prefab Acceptance 启用此选项，并导出帧阶段与同帧间隔的 JSONL。

Android RTSP 分路使用三个识别纹理槽，GPU 快照完成后可归还输入纹理，回读由独立的快照纹理继续。输入原生队列和诊断同步到可单独构建的 Input 包。

构建、接口核对和本地 4K / 1080p 对照见[本轮验收报告](reports/2026-11-17-rtsp-preview-cadence.md)。

## 2026-11-16 preview.14 RTSP 分路与选流

Android Input 通过同一解码帧生成独立识别纹理和预览纹理。GPU/NPU 低档给模型路由 `512×288`，并保留两路源帧身份。宇视同通道 H.264 自动选流由 SDK 启动选项控制，场地预览继续按有效同帧结果显示。公开 Runtime Prefab Acceptance 展示选流与三个独立帧率；SDK Settings 保存两项启动开关。

- `pwsh -NoProfile -File tools/package/build_input_native.ps1 -Platform Android -ApiLevel 26 -RunTests` 通过，Windows Input 55/55、Android ELF/API26 审核通过。原有导出保留，Android 与 Windows Input 分别新增 5 项和 1 项导出。Windows 公共 DLL 实际 RTSP 探测及无响应检查通过。
- Unity 2021.3.45f1 Roslyn 编译 Input、SDK UPM 与 Demo 镜像的 Windows/Editor 和 Android 条件路径；选流及尺寸回归 18/18。
- 独立项目顺序导入 Input 与 SDK 离线包。团结编辑器 EditMode `HumanVisionSettingsDemoTests|RtspStreamSelectionTests|AndroidRtspOutputSizeTests` 47/47，PlayMode `HumanVisionRuntimeViewTests` 2/2（本地 Exercise-8 RTSP）。
- 先前独立验收 APK 的 OnePlus 热机数据、发布范围和设备验证边界见[本轮报告](reports/2026-11-16-preview14-rtsp-streams.md)。

## 2026-11-16 RK3588 4K 输入调度和模型尺寸直出候选

客户日志记录 4K H.264 解码约 25 FPS、720p 和 540p 新结果均约 15 FPS、每秒约 10 帧在送入转换前被更新。原有 44–46 ms 统计是从提交到观察到 fence 完成的时间，包含队列和轮询。

Android Vulkan 在空闲槽可用时开始转换下一帧，保留已领取纹理的复制租约。旧的未领取帧只在新帧真实完成后退役。Unity 在发起本轮转换机会前发布已完成帧并释放可回收槽位。新增槽位压力和待帧替换诊断。

RuntimePrefabAcceptance 新增 `512×288 直出`。4K 解码图一次采样为低档模型尺寸。识别和同帧预览使用此尺寸。符合 RKNN 低档路径时保留一份独立 sRGB 快照和读回，省去恒等缩放和额外的验证读回。切换发布档位时等待旧 RTSP 输入释放后再初始化。

- `ctest --test-dir out/android-input-release/host-v180 -C Release --output-on-failure` 54/54。固定 25 Hz 输入、30 Hz Unity 时钟的 150 帧模拟中，转换完成由 90 帧增加至 119 帧，待处理帧替换由 59 次降至 29 次。
- Android ARM64/API26 Input 候选构建通过。与现有 Android Input 库比较，42 项公开导出、145 项导入及动态依赖一致。
- `py -3.13 tools/maintenance/check_architecture_boundaries.py`、`py -3.13 tools/maintenance/generate_component_catalog.py --check`、`py -3.13 tools/test/verify_upm_git_newlines.py` 通过。
- 本地 OnePlus 9 Pro 通过 RuntimePrefabAcceptance Android Graphics 候选的五段连续切档。用硬件解码接收 4K25 Exercise-8 RTSP，输入发布 24.88–25.11 FPS。512×288 直出段输入 24.93 FPS，107 个含人体的结果完成同帧配对。五次输入关闭均有配平的原生退役记账。RK3588 热机后的骨骼帧率和利用率待该硬件测得。
- RuntimePrefabAcceptance RK3588 测试 APK 已构建并经 `verify_apk.py` 核对签名、场景、原生库和 62 个运行时文件。APK SHA-256 为 `b629c3c867c3b75a889298c09547597714b831a7d5a25bc7c91a770dc44293ad`。状态为本地候选。

## 2026-11-16 preview.13 发布验证

基于 `e88dbdd` 的 RK3588 三档接入发布场地预览同帧修复。SDK `0.4.0-preview.13`，Input `0.1.0-preview.6` 字节保持一致。公开包沿用配套本地资源的分发范围。场地预览和业务动作是两条调用路径，业务宿主王的跳跃和冲刺需独立复测。

- `py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview13-authority.json --verify-only` 校验通过。672 个文件、364 个 GUID、8 个 Android SO、9 个 Windows DLL、32 个公共 Runtime 索引文件。离线包有 360 个文件或目录资产。
- `py -3.13 tools/package/test_package_release_snapshot.py` 15/15。架构边界、公共接口、组件目录核对与 `tools/test/verify_upm_git_newlines.py` 通过。
- Windows `humanvision_native_tests --gtest_filter=YoloTensorPipeline.*:RknnBackend.*:RknnLibrary.*:YoloRgbPreprocess.*:YoloCpuPipeline.*` 56/56。全量执行 375 项，344 通过，31 项因本地历史黄金数据或模型缺失失败。原生代码与 `e88dbdd` 一致，保留失败记录。
- RKNN 转换、模拟器门槛、stage、folded 与 NCNN recovery 五组 Python 测试 22/22。使用 Unity 2021.3.45f1 Roslyn 及 Android Bee 引用编译 SDK 的 UPM 和 Demo 两套源码，均无诊断。
- Windows RTSP 同帧回归沿用 11 月 13 日原始证据。11 月 16 日独立 Unity 2021.3.45f1 批处理遇到 Editor 许可证错误。目标设备上最终发布包的时延、持续帧率和游戏动作验收待完成。[场地修复与之前的对照](reports/2026-11-16-preview13-venue-overlay.md)

## 2026-11-13 常驻 SDK 场地预览同帧修复

场地页借用 Runtime Prefab 时，骨骼开启使用该识别结果对应的原图，
关闭骨骼或暂无可用配对时显示实时预览。共享帧桥复用现有快照，
骨骼层以实际显示纹理及结果帧号、序号验证配对。

- Unity 2021.3.45f1 Windows 批处理 `-runTests -testPlatform PlayMode -testFilter HumanVision.Tests.HumanVisionRuntimeViewTests`，
  输入为本机 DancingTest RTSP。旧版在设置页绑定上复现错帧，修复后 2/2。
  验证 25/25 个 Prefab 配对结果、6 个带几何的同帧设置页结果、关闭骨骼时的
  3 个实时预览样本，以及停启后的来源隔离。
- UnitySkills 8090 EditMode `HumanVision.Tests.HumanVisionSettingsDemoTests` 28/28、
  `HumanVision.Tests.InputAdapterTests` 25/25、
  `HumanVision.Tests.PresentationPoseHistoryTests` 4/4。使用测试工程 Bee Android 响应文件，
  通过 Unity 自带 Roslyn 编译 `HumanVision.Demo.dll`。
- `py -3.13 tools/maintenance/check_architecture_boundaries.py` 与
  `py -3.13 tools/maintenance/generate_component_catalog.py --check` 均通过。
  本次未修改业务项目，RK3588 上的叠画验收和端到端响应时间待测。

## 2026-11-11 RK3588 NPU 三档本地接入

Android RK3588 NPU 接入低档 512×288、中档 640×384、高档 960×576。
中、高档实际完成非量化 RKNN 转换，通过七人、单人和空画面的 ORT/NCNN/RKNN
离线数值检查。原生回归 56/56，Unity EditMode 49/49，RKNN 工具测试 22/22。
Android ARM64 API 26 原生构建、ELF 审计及 Settings APK 构建通过。APK 内的三档模型、
Profile 白名单和签名已核验，RK3588 真机验收待执行。
详见[三档接入与验证](reports/2026-11-11-rk3588-npu-qualities.md)。

## 2026-11-08 preview.12 Windows YOLO 迁移

Windows Editor 和 Player 的 CPU、DirectML 均按低、中、高档位选择 YOLOv8n-pose。
升级安装自动更新桌面资源并保留既有已校验的本地 Android 资源。
验收以实际模型、后端和按区域的同帧读取为准。公开素材仅使用 [DancingTest](reports/2026-11-08-preview12-windows-yolo.md)。

## 2026-11-08 preview.11 发布验证

将解码器输出顺序、释放节奏和纹理读取保护并入 Android Input 共用源码。
提供项目级 ScriptableObject 默认启动参数，更新可选 Runtime Prefab Acceptance。
Unity Editor 完成安装和 API 检查，OnePlus 的公开验收使用 DancingTest 五人 RTSP 输入。
RK3588 双模式构建已使用新 Input，NPU 真机由用户后续验收。详见[本轮验证](reports/2026-11-08-preview11-runtime-input.md)。

## 2026-11-08 RuntimePrefabAcceptance Android 本地验证

测试工程本地 Android Input 包默认按 MediaCodec 出队顺序释放画面，保留 24 ms 最小释放间隔。
Vulkan 转换等 Unity 读取上一张已完成纹理后再开始下一张，等待时保留最新一张待转换图像。
默认 1280×720 输出，YOLOv8n-pose 低档 512×288 和四等分区域。

OnePlus 9 Pro 经 USB RTSP TCP 播放原 `Exercise2.mp4`。720p 基线和改动版的热状态 3
阶段分别测得配对 23.98 和 27.09 FPS，ImageReader 均为约 30 FPS。已完成纹理的未读覆盖从
317 次降为 0 次，两个热段分别为 109.77 和 98.89 秒。起跑电池读数相差 0.4°C，
CPU、GPU 起跑温度不同。改动版最慢 10 秒为 18.6 FPS，最后 30 秒为 25.0 FPS。
540p 高温试跑平均配对 23.61 FPS，最低 10 秒 19.0 FPS。持续 26 FPS 仍未达标。
720p 改动版累计 4,598 次区域配对，帧号及纹理身份 0 次不一致，2 帧有区域人物 ID 而无有效关节可画。
最终 APK 在没有调试属性和启动参数时启动，日志确认默认释放和转换策略，20.03 秒录屏对应
481 个双人配对帧，区域仍为四等分，帧号及纹理身份 0 次不一致。

本地验证使用 `cmake --build out/pts/build --parallel 6` 构建 ARM64 输入插件，
对上一轮 Unity APK 仅替换该插件后重新签名。`check-gate.cmd` 和
`check-input-regressions.cmd` 验证帧槽测试 7/7，40 个 Android Input C 导出相同。
`py -3.13 tools/maintenance/check_architecture_boundaries.py` 通过。
APK、设备日志和 `analyze-image-reader.py` 统计保存在测试工程的
`Builds/RuntimePrefabAcceptance-Android-ImageReader-20261108`。

## 2026-11-06 当前：常驻 Runtime Prefab / preview.10

新增常驻 `HumanVisionRuntime` Prefab：将源画面、绘制关节及离屏纹理按来源代次与实际提交帧 ID 发布。
SDK 原有初始化、重启、人数、生命周期接口及 native ABI 保留。
最终 tgz 重新安装后的 Windows Unity PlayMode 2/2，使用本地 `Exercise2.mp4` RTSP，25/25 个已接受结果匹配；
相关 EditMode 94/94，包内 Editor/Android 托管编译、架构与打包字节核验通过。
Runtime Prefab 与 SDK Settings 并列发布。区域编号绘制在输入侧，并按相同 index 读取骨骼。OnePlus 9 Pro Vulkan 低档完成 Exercise2 RTSP 短测。[命令与验证记录](reports/2026-11-06-runtime-prefab-preview9.md)。

## 2026-10-14 发布准备：v0.4.0-preview.8

用户明确要求核验后合并 main、发布 GitHub Release 并完善文档。SDK 0.4.0-preview.8 / Input 0.1.0-preview.5。
README、安装、API/配置、CPU 档位与 Settings 入口统一，保留完整本地 Android 补充包的分发边界。
本轮原生完整回归465项：432通过、31历史数据缺失失败、2跳过；新CPU合同3/3。
Unity完整EditMode462/3/40；两项场景测试改为自有preview scene后2/2，无插件专用项目1/1。
打包工具45/45，公共API/架构/组件目录/Git包字节检查通过，不宣称全量或硬件验收完成。
精确命令、结果、公开附件与OnePlus短测边界见[preview.8发布核验](reports/2026-10-14-preview8-release.md)。

## 2026-10-14 当前：恢复 main 的 YOLO CPU 与 API 封装完成

在恢复的 main `ba1815a` 上整理本地 SDK 0.4.0-preview.8 / Input 0.1.0-preview.5。
Android CPU 使用固定 512×288 YOLOv8n-pose FP32，1–8人；补足八候选进入公共追踪的条件。
`Initialized` 在本次配置成功提交之后触发，公共 API 签名不变。原 Vulkan 三档、RK3588 NPU
模型/驱动、Windows库与 Input 保留。公共 preview.7 Release 没有替换。

最终相关 native 91/91、真实候选 RED→GREEN 2/2、CPU部署22/22、Unity生命周期20/20，
package工具45/45及实际52项Runtime/单一native归档核验通过。Unity EditMode首跑402/1/40，
唯一持久化模式断言修正后1/1；40跳过与缺失的28项历史GPU夹具不计通过。
最终 APK 0 errors/3 warnings，已在 OnePlus 安装和截图验证四阶段。
新CPU原始新结果14.23FPS（旧CPU7.16），主要四人完整17点11.97–12.60FPS；
Vulkan原模型新结果24.60FPS，逐人完整17点21.16–21.90FPS。只是每阶段30秒短测，
CPU未到20–25；RK3588 NPU和长时目标未验收。CPU仍有少量身份替换，不宣称零切换。
见 [本轮实测与打包报告](reports/2026-10-14-main-cpu-yolo-api.md) 和
[本地 CPU/GPU/NPU 部署](user-guide/LOCAL_ANDROID_CPU_YOLO.md)。

## 2026-10-13 当前：NPU 部署补充与闭源商用边界

为 preview.7 缺失的 Android/NPU 本地资源提供哈希验证导出工具、完整本地补充包与显式启用菜单。
47 项资源/三库核验在 Unity 2021.3.45f1 离线安装和 2022.3.61t4 Git UPM 安装中实际通过。
工具测试 5/5、架构边界通过；未改变模型/推理代码，未把本地资源上传公共 Release。
用户明确闭源商业用途、没有 Enterprise 授权，优先评估替换 YOLO 模型。首轮检查已确定
RTMDet-nano + RTMPose-t / RTMO-t 候选及实际 ONNX 结构风险；尚未确认替代权重商用分发或 NPU 性能。
见 [替代模型评估](reports/2026-10-13-commercial-model-replacement.md)。Rockchip 库分发边界仍需单独确认。
见 [部署说明](user-guide/LOCAL_ANDROID_RESOURCES.md) 和 [验证报告](reports/2026-10-13-local-android-resources.md)。

## 2026-10-12 发布：v0.4.0-preview.7

按用户明确要求合并 main 并以 prerelease 交付 SDK 0.4.0-preview.7 / Input 0.1.0-preview.5。
验证范围、全量测试未通过项和硬件限制见 [发布验证报告](reports/2026-10-12-preview7-release.md)。
以下“本轮不发布”是之前仅上传开发分支时的历史状态，本次指令已更新交付范围。

## 2026-10-12 当前：SDK 配置资产、统一 API 与 Settings 封装

本轮按用户要求整理初始化、图像/骨骼/区域/生命周期 API，增加 ScriptableObject 默认配置，
地址在初始化代码中传入。公共样例只保留 Settings，保留 V1 兼容与既有性能改动。
当前版本 SDK 0.4.0-preview.7 / Input 0.1.0-preview.5，Git 开发分支交付；
完整历史原生夹具缺失，本轮不发布新的 Release、不宣称 RK3588 性能验收完成。
新增测试、独立 2022.3 导入、Android 构建与 OnePlus 回归见
[本轮报告](reports/2026-10-12-sdk-preset-api.md)；接入见
[配置资产与统一 API](user-guide/SDK_CONFIGURATION.md)。

## 2026-10-12 当前：RTSP 输入帧率与分辨率语义

本轮根据 RK3588 20261012 实测日志处理输入供帧。新增独立 MediaCodec 输出领取线程、
Unity 帧末 GPU 调度机会、pending 替换不取消 active 槽位、逐段 cadence 日志；
设置界面区分摄像头请求尺寸、RTSP 解码后输出上限与视频文件尺寸。模型与实例数未变。
输入原生测试 50/50，ARM64 构建通过；Unity 新调度生命周期测试先失败后 1/1 通过，
设置测试 26/26，修改后的完整重开生命周期测试 19/19。最终 APK 构建成功（0 errors，
8 warnings），47 个运行时文件与输入原生绑定哈希核验通过。OnePlus 同包自动对照五阶段
完成，14 项 GPU 像素检查零差异；视频和骨骼显示、RTSP 停止重连/后台恢复验证完成。
RTSP 纯预览 29.65 FPS，初始低档 Vulkan 输入 28.37 / 新结果 27.55 FPS；热机后输入
20.21 / 新结果 18.76 FPS，解码仍约 30 FPS。多人视频短测逐人新骨骼约 24.1、完整
COCO-17 18.74–20.36 FPS；后续热机持续新结果 18.60 FPS。不能据此宣称稳定 20–25
完整骨骼 FPS 或 RK3588 性能达标，也不能用这次非同温顺序测试宣称明确提速。
证据与局限：[输入调度报告](reports/2026-10-12-input-cadence.md)。

## 2026-10-11 最终包 OnePlus 应用对照补充

最终 APK 已安装并完成像素检查、视频/RTSP CPU/Vulkan 短测及 300 秒持续测量。
14 项 GPU 像素检查零差异；无日志解析警告或记录的 Unity/采集器异常。
视频 Vulkan 低档短测新结果 24.45 FPS，持续均值 22.62、末分钟 19.02 FPS；
逐人完整 COCO-17 短测 18.81–20.38 FPS，尚未验收稳定 20–25 FPS。
本轮 PC RTSP 源独立 PTS 测量约 9.985 FPS，预览 9.98 FPS；RK3588 尚未实测。
详见 docs/reports/2026-10-11-recognition-hotpath.md，交付目录含同包与完整日志。

# 2026-10-11 当前：明日 RK3588 单包识别回归准备

用户要求在 2026-10-12 RK3588 测试前完成已知、可验证的识别优化，并使用一个
安装包对照。继续固定单实例，保持原始模型、骨骼精度和帧身份合同。
新增：ARM64 全量有限值检查、RKNN 密集 FP16 输出转换、RGB 输入仅清理填充、
YOLO 背景候选提前筛除、RKNN 资格检查整块比较。原生 447/447；实际 OnePlus
ARM64 全半精度位型/控制模式及真实七人解码逐位一致。输入与解码/转换局部
节省约几十分之一毫秒，不代表 NPU 模型速度或 20–25 FPS 已验收。
最终 APK 构建、47 个文件索引审计、ADB 安装及 OnePlus 完整应用对照通过执行。
实际帧率与未达标项见上方补充及 reports/2026-10-11-recognition-hotpath.md。

# 2026-10-11 当前：单实例画面跟随与 OnePlus 回归

后续用户决策取代早期多实例计划：CPU/Vulkan/RKNN 入口固定单实例；移除多实例
UI/对照阶段。热机 A/B/A/B 证实 Vulkan 双实例更慢；RK3588 不据此冒充实测。
最终原生 443/443，Unity 显示历史 4/4，OnePlus 快照像素 8/8、模型 RGB 6/6。
最终单实例 APK 已构建、索引/原生哈希审计、安装；设备最终烟测已记录本地视频和 RTSP 骨骼显示；热机新结果约 12.8 FPS，性能目标未通过。
报告含 20↔12 FPS、输入发布速率、热限制证据和统计口径：
[单实例/跟随实测](reports/2026-10-11-instance-pool-following.md)。
持续逐人 20–25 FPS 与 RK3588 硬件验收仍开放。下方保留历史执行记录。

## 2026-10-11 crowd selection and instance telemetry

- Full-frame candidates reach common tracking before public capacity selection.
  Foreground/completeness ranking and hysteresis preserve raw timestamps/regions.
  See runtime/services/README.md.
- Device UI and pipeline.snapshot include actual busy / total body instances,
  fallback reason and explicit missing telemetry.
- Native: tools/test/run_native_tests.ps1, 440/440 (native-selection-final.log).
  Unity instance tests 5/5 (8d8eadca). Android build/API-26 closure passed, native SHA
  8e85512152cd6854645f6c36ceeeb8ee550eb202abbeaca2ce93750917285df9.
- Earlier OnePlus comparison: four 60 s phases complete; 300 s phase cancelled.
  Latest combined APK device verification pending; RK3588 performance unverified.

# 2026-10-11 active: four-path visual following follow-up

User authorized all four optimizations plus bounded concurrent model-instance
evaluation and connected OnePlus regression. Active plan:
`docs/plans/2026-10-11-four-path-following.md`. Work in progress; no new performance
acceptance claimed. Prior native-I/O evidence below remains the baseline.

Implemented bounded independent instance pool, monotonic completion, capture-time
admission credit and managed latest-frame retry, RKNN cache/native-FP16-output
candidates, and a pinned graph-layout candidate in the same private APK suite.
Fresh native 436/436, input 49/49, Unity InputAdapter 22/22, graph 3/3, staging
2/2 and analyzer 2/2 passed. Android API26 native dependency and architecture /
public-surface audits passed. See [implementation/evidence](reports/2026-10-11-instance-pool-following.md).
RGA currently adds actual AHB/library capability evidence only: the official NDK
library lacks the documented platform AHB importer. Direct RGA-to-NPU integration
and RK3588 performance are open; no 20–25 FPS or zero-copy claim. APK/OnePlus
regression is in progress.

# 2026-10-11 completed software: RKNN throughput follow-up

Sole active follow-up: `docs/plans/2026-10-11-rknn-throughput.md`, extending the
combined repair toward 20–25 FPS through qualified native tensor I/O. Hardware
throughput remains unverified; model bytes and numerical gates stay unchanged.

Native FP16 normalization/packing and reusable output candidate implemented with
strict same-frame qualification and conservative retry. Native CTest 426/426,
ARM64 API26 audit and architecture/public-surface checks pass. OnePlus packing
oracle checks 3,072 values; simulator FP32 normalization controls pass seven/one/
empty, while native FP16 simulation is unsupported. Evidence and conditional
40–50 ms budget: `docs/reports/2026-10-11-rknn-native-io.md`.

Combined NativeIO APK `1365344855552187785a4e1402b15e608715e4292287b4df3052ec35aa092f69`
built (0 errors/8 warnings), installed and completed OnePlus automatic regression:
6 pixel cases, video/RTSP CPU+Vulkan, 300s video. Whole-result rates video Vulkan
24.82/23.02 sustained; not per-person or RK3588 acceptance. APK/report delivered
to the test project's `真实设备日志/联合优化-20261011` directory. RK3588 gate remains open.

# 2026-10-10 combined RK3588 second-field repair

Previous combined plan: docs/plans/2026-10-10-rk3588-combined-repair.md. User requests one combined delivery; original model/ABI preserved. Source publication 11.826/s, completed 8.425/s, cumulative CPU readback 136.613ms and 673 queue rejections. No post-change RK3588 performance claim.

Final OnePlus delivery and UI verification: `docs/reports/2026-10-10-combined-oneplus-verification.md`.
APK SHA256 `34f7b6f0afb42f8750f0c092ffe496ab9e12d5d6a672052842fdcf70f1d8d859`;
actual Vulkan HUD, video/skeleton, comparison cancellation, restored dropdown and
log-folder copying verified. RK3588 stable per-person FPS acceptance remains open.

Integrated candidate verification: native CTest 420/420 (including failures after
shared-input qualification); Unity actual leaves: input/geometry 22/22, exact
model readback 4/4, streamed archive video/cancel 6/6, diagnostics 51/51, per-person
deduplication 1/1. ARM64 API26 audit passes with 506 resolved strong imports and
50 unchanged HV/UnityPlugin exports. Private binary SHA256
`26d94dba9100275790e7088593bf78e7a853ca0ea14c69b1dfbf63668396277b`.
Same-package comparison, actual-device pixel fixtures, public log-folder access,
and per-person `persons.jsonl` are integrated; physical execution and RK3588
20–25 FPS acceptance remain open. RGA remains disabled; see
`docs/maintenance/RK3588_RGA_ASSESSMENT.md` for evidence and compatibility gates.

# 2026-10-10 completed software follow-up: RK3588 field repair / NPU preparation

Completed verifiable scope: docs/plans/2026-10-10-rknn-offline-optimization.md.
Report: docs/reports/2026-10-10-rk3588-field-repair.md.
User RK3588 logs prove backend.rknn execution (runtime2.3.2/driver0.9.2/core7):
720p publication13.763/s, model completion5.690/s, backend47.372ms/SDK61.626ms.
Actual decoder consumes4K H264. Preview and bounded CPU pixel dimensions differed,
causing HD/4K overlay scaling errors. Fix accepted-pixel mapping and resize fence;
CPU/NPU readbacks overlap within2 slots, preserve exact leases and reject stale
callbacks;30FPS credit policy removes alternating-arrival deadline loss.
Unified GPU acceptance bypasses CPU-only readiness; real final APK reverified.
Exact identity/2:1/720p5:2 ARM64 NEON preprocessing preserves all12 whole-byte
fixtures. OnePlus720pRGBA1.33055->0.330519ms is preprocessing only, not NPU FPS.
Three actual hybrid conversions failed unchanged numerical gates, none deployed.

Verification: native414/414; ARM64 API26 build;48 C exports retained; RKNN Linux
reference25/25; Python conversion6/6 and log analyzer5/5; Unity input16/16,
NPU contracts20/20, diagnostic hardware11/11 and session12/12; architecture,
public surface and package Git newline guards PASS. Editor errors0.
Unity full attempt337 pass/65 fail/32 skip is NOT a passing full release gate:
fixture isolation/environment/defaults were unsuitable and installer mutated
private Runtime index.43 original files SHA revalidated/restored; installer
fixtures now skip staged application projects (8 skipped, not8 passed).

Final private APK build Succeeded/errors0/warnings8;282648322 bytes;
SHA256 d98d31d8b50304ee687299899fca1a59034ff74f1985c4cbfedefb9ed487ea84.
Native eb7e1141c4409a16dba1cef8580caeea8b4ed2f93374f0567f6c07daf030e353;
APK's43 indexed files verified. Final OnePlus CPU RTSP4K-source640/720/1080/4K
matrix: real skeleton accepted/aligned;24.293-24.876 input/s,6.015-6.589 fresh
body/s. Final Vulkan video150s:20.536 completed/19.661 fresh body/s, thermal3;
RTSP60s17.701 completed/16.794 fresh body/s, thermal3. These are functional/hot
regressions, not stable20-25 acceptance or evidence of an equal-temperature gain.
Same APK after natural idle thermal0, video150s:24.177 completed/23.243 fresh
body/s,88.976% body windows>=20, minimum17.741; thermal3 returns at the tail.
Cold/hot evidence is retained; still no sustained20-25 acceptance.
Original app preferences restored byte-exact; original server/VLC preserved.
CPU readback and NPU stage/hardware scopes are documented and analyzer updated.
Private RKNN vendor/models/APK remain outside public Release distribution.
**Open physical gate:** post-change RK3588 throughput/driver performance is not
measured; OnePlus cannot execute or certify RK3588 NPU. No invented FPS promise.

# 2026-10-10 completed follow-up: OnePlus inference execution optimization

Completed plan: docs/plans/2026-10-10-oneplus-inference-throughput.md.
User asks to continue true inference FPS optimization. Winograd23 rejected after
two interleaved real tensor trials per size (5.9%/7.0% slower). Bounded256K
private dispatch candidate passed13 numerical fixtures and actual OnePlus
SettingsDemo300s Low/MaxBodies4: fresh body24.478/s,273/273 warmed windows>=20,
minimum21.621; original before/after23.403/22.716. Mixed thermal0/3 is recorded,
not a constant speedup claim. Backend38.828->33.884ms. Report:
docs/reports/2026-10-10-oneplus-inference-throughput.md.
Device/precision scoped candidate keeps original decisions for other GPUs;
native411/411, policy3/3, sourceguard5/5, CMake9/9, architecture PASS;
16 fixed numerical fixtures PASS, including960. Final scoped APK300s PASS:
fresh body24.507/s,273/273 warmed windows>=20, minimum22.610,
backend33.461ms, no pipeline/data errors. CPU60s functional regression:
fresh body7.506/s, backend125.888ms, thermal3; not a CPU speedup claim.
Current camera RTSP120s: publication/completion14.427/s, backend47.918ms,
thermal0, no pipeline/data errors; lacks sustained people, not body FPS acceptance.
Conversion completion polling mean23.198ms includes render scheduling; source
publication needs further paired sender/decode/conversion measurement before
attributing RTSP stalls. Unity Editor errors0; exact original preferences restored.
Sealed private install configure/build PASS. Bounded OnePlus follow-up completed;
private source/tooling and maintenance/performance docs verified for commit.
Shipping UPM native remains original; explicit private-build
flag/receipt are mandatory. No RK3588/NPU or full-hand/per-person30 claim.

# 2026-10-10 user clarification: improve actual skeleton inference FPS

The user confirms skeleton continuity is adequate; the requested optimization
is the rate of newly completed skeleton recognition. Primary follow-up returns
to measured model/backend execution cost and real same-device result throughput.
Smoothing, repeated drawing, render FPS and interpolation are not improvements
to this target. Capacity1 intermittent-empty findings from the seven-person
comparison remain recorded as a separate case; they do not redefine the user's
current problem. No new performance improvement is claimed by this clarification.

# 2026-10-10 Tasks VIDEO probe complete; UnityPlugin comparison remains open

User-approved disposable comparison executed on connected OnePlus LE2120 /
SM8350 / Adreno660 / Android14. Plan: docs/plans/2026-10-10-mediapipe-comparison.md.
Report: docs/reports/2026-10-10-mediapipe-oneplus-comparison.md. No production SDK,
model, native, ABI or installed SDK APK changes in this follow-up.

Pinned Tasks1.1.0 + official Lite/Full float16/1; eight real CPU/GPU capacity1/4
VIDEO cases, two unpaced single-person cases and a raw GPU smoke completed.
Same user's45-65s clip1024x576/25fps/seven visible people; capacities are not
one/four-visible-person acceptance. All500 PNG/RGBA pixels match byte-for-byte.
Separate input paths: raw RGBA versus SDK MP4; no universal speedup factor.
MediaPipe fresh body1:13.600-17.360/s, body4:4.839-8.839/s, thermal0; GPU native
Tensor write synchronization error remains recorded, not certified resolved.

Fixed SDK APK1efc actual clip capacity1/4 CPU/Vulkan and independent Vulkan1
retest completed. Vulkan4 fresh body22.482/s,95.3125% all warmed windows>=20,
lowest19.661; target still not fully stable. Vulkan1 completed23.519/s but fresh
body10.200/s; retest23.833/11.972. CPU1 completed14.837/body8.413, CPU4 both7.121
and thermal3; no equal-temperature CPU speedup claim. Vulkan4 sparse native
extract/download33.939ms of40.846ms, includes model GPU execution/waits/download,
not pure copy or a layer profile. Returned body/identity continuity is separate
from compute throughput and complete per-person joint/hand acceptance.

Capacity1 empty native/public counts agree. Existing-source geometric probe
verified capacity1 fresh1->0->1 for A->B->A observations; capacity2 accepts B.
Candidate truncation before stable track association is a reproduced mechanism
consistent with intermittent empties, not a proof of every field empty result.
Comparison follow-up gates: candidate/identity continuity in the seven-person
capacity1 fixture and actual homuler UnityPlugin inference throughput comparison. Current multi-person Vulkan remains the baseline;
MediaPipe CPU/GPU route selection is open, not decided by this Bitmap VIDEO probe.
User reports the plugin skeleton is smoother. Pinned source review confirms
current sample defaults LIVE_STREAM/CPUAsync/one pose, independent input preview;
GPU texture input is optional and GLES3-specific. Old v0.14.4 Pose Tracking uses
smoothing and FlowLimiter. No actual UnityPlugin APK performance measured here.
See report for pinned source identities and differing Unity/MediaPipe versions.

Test-first analyzer RED/GREEN6/6, ARM64 probe build/install hash match, existing
BodyServices diagnostic build/run, architecture/public-surface PASS, actual
Unity Editor compile errors0. Four SDK captures report one incomplete hardware
tail each; analyzer explicitly excludes/reports them. No fabricated passing
full regression or hardware acceptance. Exact SDK preferences restored each
capture; RtspServer/VLC/Unity preserved. Full JSONL audit additionally reports
the corresponding four events tail fragments; timings/skeleton JSONL complete.
Local complete evidence:
Human-Vision-SDK-Test/DiagnosticsVerification/MediaPipe-Comparison-20261010/.
RK3588/NPU/full-hand and production integration gates remain open; no Release.

# 2026-10-10 SettingsDemo final device completion

Computer camera preset now resolves empty IP from the baked build computer;
BuildProcessor includes HumanVisionSettingsDemo. Both bugs reproduced RED,
then SettingsDemo26/26 and SharedQualityUi37/37 GREEN; diagnostic40/40 unchanged.
Actual phone preset fills computer192.168.1.40/videodevice, real RTSP opens and
saves Low/Vulkan1280x720/30 with AutoStartfalse. Final APK
1efc3ba975618156d7fa227fc87306c095da005b8e0edb1315646fad38ee7a82,
Succeeded/errors0/warnings8/00:02:45; native/index/43 model assets unchanged.
Same APK120s bundled Vulkan Low video: completed23.293/s, fresh body22.917/s,
94.118% of85 windows>=20, min17.751, no pipeline errors. Stable target unmet.
Report and user evidence in docs/reports/2026-10-09-oneplus-performance.md and
actual test project DiagnosticsVerification/OnePlus-Optimization-20261009/.

# 2026-10-09 active follow-up: OnePlus verified changes; performance target partial

Sole follow-up plan: docs/plans/2026-10-09-oneplus-cpu-gpu-performance.md.
Verified: Android CPU-only bounded ORT intra-op4; nonblocking completed-fence
input metadata publication; PID-scoped CPU initialization log export. Model
asset bytes and V1 C ABI unchanged. Report: docs/reports/2026-10-09-oneplus-performance.md.

CPU policy RED/GREEN; Windows SDK native408/408; Input49/49; ARM64 builds PASS.
Native log test RED (missing method) then independent Unity diagnostic40/40 GREEN.
Actual Editor compile errors0. REST root-suite-only1/1 is excluded. Offline
analyzer/RKNN17/17; phone ORT error guards4/4; architecture/public-surface/Input
isolation PASS. Performance reference APK Succeeded/errors0/warnings8/00:03:15;
SHA a3ffeb5ca648ee01fd3c9f837807587cfee451f5a35ac4db827b931a7dc7c200.
SDK native5fd4366a82e4ef038e4e72c311a3302912d6c0cd331e96904ffa123bcb794f5e;
Input5ad008563b23ef5281c7387800cb47bd79f7542de85cc7b493e70714a8b6c2b3.
43 Runtime assets/hash bindings verified. Actual CPU init4 captured in private
and public native logs. CPU video and camera Vulkan show genuine bones.

Same-video CPU5.421/s -> CPU4 runs8.223/s and final7.463/s. Final thermal status3
means severe throttling; older control0, so no fixed speedup claim. USB camera
Low candidate25.076/s, publication29.100/s, all144 body windows>=20. Final fixed
Wi-Fi Low300s completed23.297/s, publication29.093/s;92.748% of262 body windows
>=20, min16.749. Stable20-25 target remains unmet. Residual GPU extract/download
32.802ms (~81.4% sparse total), not Unity render FPS. Medium Wi-Fi15.538/s
reproduces ~16 FPS. Mixed640/4K run excluded from fixed-config acceptance.
Latest user confirms pauses, not backtracking; no claimed frame-order/all-pause fix.

Verified implementation is ready for continued field tests; model/execution-path
qualification remains the next performance gate. RK3588 physical/NPU timing,
full hand observations and distribution eligibility remain open. No public
Release for this private experimental APK. User evidence folder:
Human-Vision-SDK-Test/DiagnosticsVerification/OnePlus-Optimization-20261009/.

# 2026-10-09 active milestone: private dual Vulkan / RK3588 NPU integration

Latest direct user instruction advances integration before connected RK3588
acceptance: implement the real backend, tensor pipeline, private model/profile,
selectable SettingsDemo and test APK now; verify Vulkan and unsupported-NPU
preservation on connected OnePlus, then the user tests RK3588. This milestone
supersedes the former hardware-before-integration ordering below. Physical
RKNN driver, precision and sustained speed remain open; no production Release
or claimed NPU speed. The non-quantized candidate passed existing offline gates;
failed INT8 remains excluded. V1 ABI and current default Vulkan remain intact.

User additionally requires independent Windows GPU/CPU and Android Vulkan/NPU/CPU
selectors. Private integration and connected OnePlus functional acceptance completed:
native407/407, Python22/22, scoped Edit103/103, shipping Play17/17 and Overlay11/11
GREEN. Source task reviews and final artifact/device review approved private scope.
Actual Unity2021.3.45f1 SettingsDemo final APK built Succeeded/errors0/warnings8,
SHA fa0db69b23aff9463b68eb5777fbee86e06c4f497be1d79a0c2809903d29a00c;
all43 indexed assets and four ARM64 native libraries match staging. Final APK
OnePlus actual CPU->Vulkan, unsupported NPU session retention, and RTSP image/bones
verified. Metadata-only predecessor cc65 has byte-identical IL2CPP/native/index;
its300s video fresh-body23.276/s and120s CPU5.165/s remain attributed to cc65.
Final-fa0 RTSP120s fresh-body15.920/s: 20-25 RTSP target NOT met. Physical RK3588
NPU/precision/FPS/thermal acceptance and full Handtip/Thumb remain open. No public
Release. Historical full Unity failures, root-only actual test discovery, inherited
input-tag and force-stop-tail caveats are recorded, not counted as passing checks.
Exact receipts/commands/limits: docs/reports/2026-10-09-dual-acceleration-integration.md.

# 2026-10-09 RKNN offline model gates verified; physical NPU gate remains open

User reboot resolved the virtualization blocker. Actual WSL2/Docker Linux image
build/import succeeded with fixed RKNN-Toolkit2 2.3.2, source revision42aa1d4,
Python3.10, CPU Torch2.4.0, ONNX1.16.2, ORT1.19.2 and recorded wheel/environment SHA.
No matching original PT/ONNX was found: bounded recovery consumes the pinned
NCNN fused graph/weights exactly; unknown operators/parameters/weight encodings
and non-pinned hashes fail. Original production model bytes remain unchanged.

Actual NCNN CPU references regenerated for seven/one/empty Low512x288 controls;
ORT recovery3/3 PASS (max raw8.3923e-5). Actual non-quantized RKNN build/export/PC
simulator3/3 PASS (maximum17-joint source-coordinate error0.08556px). Actual INT8
with99 real video calibration frames0/3 PASS, joint errors8.405/10.224px; rejected
without loosening raw/person/box/joint/confidence gates. These are three-control
offline numerical results, not full model qualification, NPU FPS or driver proof.

Hash-checked private ARM64/API26 standalone probe and device launcher generated:
strict shapes, reusable outputs, private dlopen runtime, no ASYNC previous-frame
mode, no CPU fallback, mask1/7 and per-stage mean/P95/max, raw-output numerical
comparison. Actual OnePlus is refused before model/runtime upload; executable
startup-only smoke returns usage/exit2. No SDK backend, UI selector, public ABI,
production model/profile/native/APK changes were made in this offline stage.

Test-first RED/GREEN: recovery4, simulator3, native probe4, bundle3. Fresh Windows
17/17, Linux21/21 including actual host-probe failure paths; architecture and
public-surface guards PASS. Command:
`py -3.13 -m unittest tests.reference.test_rknn_candidate_conversion tests.reference.test_rknn_ncnn_recovery tests.reference.test_rknn_simulator_gate tests.reference.test_rknn_device_bundle tests.reference.test_settings_device_log_analysis -v`.
Linux adds test_rknn_device_probe with HV_RKNN_PROBE_HOST_BINARY set to compiled
out/rknn-toolchain/hv_rknn_probe_host. Boundary commands:
`py -3.13 tools/maintenance/check_architecture_boundaries.py` and
`py -3.13 tools/package/check_public_surface.py`. Detailed commands/receipts in report.

Actual OnePlus9Pro 300s HumanVisionSettingsDemo video/Low regression on unchanged
APK8243b3cd: warm30s, publication24.968FPS, completed23.507FPS, fresh body
notifications23.309/s;94.815% one-second windows>=20 (minimum17.718). Video,
box and skeleton visually verified; pipeline/data-quality errors0. Local result
age P95=134.844ms.9 exported common log files are exact private prefixes;8 equal.
Original device prefs restored byte-for-byte; app stopped. Legacy top HUD still
shows0.0 FPS; measured data uses independent diagnostic counters and session logs.
Current live Editor query:Unity2021.3.45f1,SettingsDemo,compile=false,errors0.

User-requested FPS budget, not device prediction: same-frame native model85.038ms
of98.202ms. Holding other old costs fixed,2/3/4x model-stage acceleration implies
17.96/24.09/29.05 processing FPS; adding10ms new input conversion yields15.22/
19.41/22.51. Current RTSP publication15.33FPS remains a conditional input cap.
Official INT8 640x640 single-core55.9 model FPS supports exploration, not current
non-quantized speed. Exact assumptions/source revision and budget saved in report.

Per user, RK3588 is not available for connection now. Sole next gate in this
user-approved acceleration plan: physical RK3588 standalone precision/driver/
model-timing test, then real backend/tensor pipeline/selectable modes and SDK
video/RTSP acceptance. OnePlus SM8350 cannot validate Rockchip NPU. No new Release.
[Offline report](reports/2026-10-09-rknn-offline-validation.md),
[tools](../tools/models/rknn/README.md),
[plan](plans/2026-10-09-rk3588-npu-acceleration.md).

# 2026-10-09 RK3588 field diagnosis — bounded logs verified; NPU gate open

User-authorized field-log analysis and online primary-source research locate the
dominant Low FP32 NCNN Vulkan model/internal-wait stage:85.04ms of98.20ms sparse
six-stage sum, versus measured9.99 completed results/s after30s warm-up. Existing
telemetry cannot separate GPU execution from CPU/internal waits, establish GPU
saturation/SoC throttling, or conclude that RK3588 hardware is insufficient.
4K RTSP decode remains active despite1280x720 output bounds. No RKNN/NPU runs yet.

Implemented startup3/every64 production Input detail sampling (private diagnostic
lane retains all frames), native.batch event indexing with original native.log,
flush costs, independent Mali clock/load discovery, named CPU/GPU thermal zones,
local Input submission/completion timing, profile-aware analysis and explicit
force-stop final-JSON-fragment warnings. No model/SDK/public ABI change.

Fresh Windows Input49/49 CTest; actual Unity Settings diagnostics39/39 EditMode
(job40adaa68); Python analyzer/conversion safeguards7/7; Android ARM64 Input
API26 closure,42 unchanged exports, architecture/public-surface guards PASS.
Android Input build log:out/rk3588-input-android-build.log; Windows test log:
out/rk3588-input-windows-tests.log. Python command:
`py -3.13 -m unittest tests.reference.test_settings_device_log_analysis tests.reference.test_rknn_candidate_conversion`.
Boundary command:`py -3.13 tools/maintenance/check_architecture_boundaries.py`.
Diagnostic receipt:actual project DiagnosticsVerification/RK3588-20261009/.

New actual-project APK HumanVisionSettingsDemo-RK3588-Optimization.apk built
Unity2021.3.45f1,0 errors8 warnings; SHA256
8243b3cd2e569a4b759f9df050e539df1978379b8f204d0efdc8935b7a61ec80.
Input SHA256:e6b712f7b5e2ca4aa2602c7a1e6af3e659e01dd6d34a54409e89239c255fd0ed.
SDK SHA256:eaf4b1297b498605a95e7ff7625ca8debd360f239b35832775549fff287f05f1;
39 Runtime/model entries and bundled video unchanged. New APK remains installed
on OnePlus9Pro; original preferences restored byte-for-byte and app stopped.

Actual serial phone A/B:video120s, warm30s, completed23.642 old/22.845 new FPS;
RTSP90s, warm30s,14.918 old/14.912 new FPS. Routine RTSP detail records fell~98.3%
and event rows~94.6%; no pipeline errors. These prove reduced log volume and
working input, NOT improved skeleton FPS. RTSP person coverage is insufficient
for a sustained skeleton-FPS acceptance claim; RK3588 itself is not connected.

RKNN candidate converter and guarded tests added, explicitly not qualified for
deployment. Actual conversion is blocked:host Docker/WSL2 reports unavailable
virtualization; no usable Linux environment or connected RK3588. NPU backend,
validated ModelPack, selectable mode and20–25FPS RK3588 acceptance remain open.
No new production Release. [Field report](reports/2026-10-09-rk3588-field-analysis.md),
[NPU plan](plans/2026-10-09-rk3588-npu-acceleration.md),
[log guide](user-guide/DEVICE_PERFORMANCE_LOGS.md).

# 2026-10-09 Settings Demo telemetry — connected-phone video verified

User requested a plain log folder, hardware usage and exact stage costs, plus
a connected-device video test near20–25 fresh skeleton updates/s. Actual
Human-Vision-SDK-Test Settings scene/prefab now shows hardware and six-stage
sparse native timings, counts fresh notifications containing bodies, and copies
a public Downloads/HumanVisionLogs session folder including SDK/Unity logs.
Optional tested helper sources and a plain-folder analyzer are preserved in tools.

Test-first hardware/stages RED13/13 -> GREEN13/13; session RED11/12 -> GREEN12/12.
Geometry overlap RED -> final installed layout/screenshot PASS. Genuine Editor
video/log/clipboard/ZIP probe PASS; final Console errors0. Android build0errors
8warnings; API26 closure506 and original48 C/Unity entry points unchanged. All39
SDK StreamingAssets/10 models and187 embedded hash entries verified.

Final OnePlus9Pro 300s Low/video25FPS run, first30s excluded: publication25.00,
completed23.87, fresh notifications with bodies23.70/s;97.4% one-second body
windows >=20, minimum19.693 (not a guarantee of every window). No pipeline errors
or JNI obsolete warnings.102 complete native samples: model/internal waits
33.22ms of40.34ms six-stage sum (82.36%). App CPU12.31% of8 cores, device GPU75.86%,
PSS333.6MB; battery37.3–41.1C, actual thermal status0->3 at~285s. Missing system
CPU/GPU clock/NPU telemetry explicitly unavailable. Public files verified as
exact private-file prefixes and analyzers agree; original phone prefs restored.

Final local APK SHA73636c1ef885c1e5b573b5a74ae9b1bde42271790275bde7af8faea0e82c4cd4.
Qualified FP32 precision, models, processing/synchronization and public API stay
unchanged. Low quality is a configuration tradeoff; no faster-Medium, RK3588,
complete-hand/per-person30FPS or indefinite-sustained-performance claim.
Sole remaining hardware gate: actual RK3588 stage/smoothness retest. No new
production Release. [Report](reports/2026-10-09-device-performance-telemetry.md),
[usage](user-guide/DEVICE_PERFORMANCE_LOGS.md).

# 2026-10-08 RK3588 latency follow-up — dominant stage located; device trace ready

New user field logs confirm Fix1 imports frames and produces real RK3588 skeletons.
Medium completes4.3–5.4 results/s with body-result age381–441ms; Low7.7–7.8/s
at292–301ms. Actual RTSP publication14–16FPS and Unity~30FPS; all phases still
publish4K despite lower requested bounds. Age starts at local publication, not
camera capture. Remaining device smoothness/complete skeleton/FPS gates are open.

Managed Input now bounds Android GPU output before target allocation/binding,
preserving aspect and using existing GPU conversion; decoded/requested/output
geometry is logged. Source/UPM hint/docs and actual Settings scene/prefab updated.
RED14/14 -> Input present54/55 (missing-plugin fixture mismatch) -> absent15/15;
all55 unique Input cases verified in applicable lanes. Settings23/23, actual
genuine-video/log/export probe, Android build0errors8warnings and boundaries PASS.

User-authorized OnePlus/PC RTSP comparison confirms Fix1 1280x720 vs Fix2 640x360
for requested640x480; recognition/no pipeline errors verified. Both complete~16/s,
body-result age median~149ms: no substantial latency improvement claim. Different
person coverage/stream fluctuations limit performance comparison. Original phone
settings restored; Fix2 stays installed. No RK3588 connected to this host.

The user requested a complete skeleton-FPS root-cause investigation. Long RK3588
phases average175.608ms Medium /119.333ms Low for the processing chain: single-worker
ceilings5.69/8.38 results/s vs measured5.366/7.805. Backend timing includes imports,
preprocessing/waits/output. Active full-image NCNN Vulkan packs use FP32, no RKNN/NPU;
MaxBodies/regions do not reduce graph work. Preview advances independently.

Fresh connected OnePlus diagnostic trace validates204 layers per warm sample,
Medium/Low/High10/10/11 complete samples (7/7/8 warm). Convolution83.96/85.44/83.25%
of GPU layer time; preprocessing submit/wait2.87/3.93/2.70ms. This is OnePlus evidence,
not RK GPU-layer proof. Later input~10FPS also caps Low/Medium diagnostic throughput.
Own-process native stage logs are now in actual SettingsDemo ZIP export. New local
log tests RED9/11 -> final GREEN11/11; native API26 closure504/exact48 exports,
diagnostic Android build0errors9warnings and three real UGUI trace exports PASS.
Original normal Fix2 phone preferences restored exactly, project/native marker
restored; final genuine-video/log/ZIP probe sequence310/users2 PASS.

Local Fix2 APK SHA f4839c0c3d2d8e3ddbb4b156b00e34b374a74078a60540dcd44c4632e5a4066c;
47 native/model/profile entries equal Fix1. Native unchanged, prior379/379 belongs
to Fix1. Trace APK SHA657a94de7debe8ea516854d327c5a123455784533756457998021737af363544.
Sole active gate: actual RK3588 trace and normal Fix2 output/smoothness retest;
instrumented FPS is not acceptance. No new Release or hardware optimization claim.
Details: [latency/output](reports/2026-10-08-rk3588-rtsp-output-bounds.md),
[FPS bottleneck and diagnostic evidence](reports/2026-10-08-skeleton-fps-bottleneck.md).

# 2026-10-08 RK3588 field maintenance — local retest APK verified

The supplied RTSP session publishes real 4K frames (~15.406 FPS), but accepts,
submits and processes none. Measured GPU-only AHB stride0 is rejected before actual
Vulkan probes. Three bounded guards now admit opaque stride to the real two-device
import checks; nonzero undersized stride and failed Vulkan imports still reject.
RED3/3 -> affected GREEN118/118 -> full native379/379; Android ARM64 API26 build,
506 strong import closure and exact original48 public exports PASS. V1 preserved.

User follow-ups replace capture width/height entry with four resolution presets,
preserve mode/FPS/saved sizes, and register actual packaged video choices. Final
Settings23 + diagnostics9 =32/32; actual HumanVisionSettingsDemo selects and plays
StreamingAssets/video-1.mp4 with genuine skeleton results, exports complete ZIP and
copies paths. Scene/prefab, source/UPM samples and guide updated through Editor API.
Test project records actual Unity/publication/new-result rates and requests Android60.

Local embedded RK3588-Fix1 APK: Android IL2CPP/Vulkan, single Settings scene/ARM64,
Succeeded0errors8warnings; native/video/build markers and47 preserved model/profile/
Input entries verified. SHA f9c71aeb8c8f042044a03fff87d452731643f4e72213e16aa5bc2a57c575d561.
Active remaining gate is user device retest. No physical import/recognition/smoothness,
real-hand or30freshFPS claim. No new GitHub release in this maintenance turn.
Details: [field report](reports/2026-10-08-rk3588-opaque-ahb-stride.md).

# 2026-10-08 Preview 6 Unity settings follow-up — verified scope

User-requested model availability explanation, detailed diagnostics and four-group
menu are implemented. Fresh packaged affected EditMode 50/50, native PlayMode 9/9,
source settings 18/18, snapshot packaging 15/15 and Windows player build exit 0.
Actual Human-Vision-SDK-Test video/regions/capacity/stop/destruction/log assertions
COMPLETE PASS; visual fixed-model explanation and reduced menu verified.
Independent review found no new-code blocker after four edge-case repairs.
Publication now targets SDK0.4.0-preview.6/Input0.1.0-preview.4; preview5 tag is
preserved and its superseded draft is unpublished. Final remote/import/download
gates run after the verified commit, with receipts in out. Existing broad-regression
limitations below remain; no physical-device, complete-hand or fresh-FPS claim.
See docs/reports/2026-10-08-unity-sdk-api-settings.md and review companion.

# 2026-10-08 Unity SDK API/settings update — verified scope

Unity API/UGUI Tasks 1–4 implementation is complete; new/affected EditMode 41/41,
native PlayMode 8/8, native CTest 376/376, actual Human-Vision-SDK-Test CPU video,
region/capacity/coordinate/lifetime actions, offline imports and final Windows
player build PASS. Actual project Console 0; saved Settings scene is open.
Full broad regression is NOT all green (226 PASS / 2 FAIL / 32 SKIP); missing-
plugin lane separately passes, Native Collection leak source and legacy Unity
Camera.Render environment failures remain unqualified. Exact commands/receipts
and failed runs are in docs/reports/2026-10-08-unity-sdk-api-settings.md.

User authorized GitHub/main and preview.5 Release after actual validation.
Final remote/upload/download gates are executed after the verified commit;
network receipts are retained in out. This managed update preserves previous
native/model/SDK bytes and does not advance skeleton/device/FPS acceptance.

# Current: Unity API and Settings Demo built; project/release verification active (2026-10-08)

Task3 UGUI RED4/4 missing settings -> GREEN7/7, including safe saved-scene/prefab references,
3-mode visibility, busy buttons, invalid fields, clone/store/region geometry.
Untitled scene preservation RED0/1 -> GREEN, original scene preserved before additive generation.
Evidence: 20261008-104515-526-results.xml (initial RED), 20261008-110024-608-results.xml (builder RED),
out/sdk-api-verification/20261008-110130-640-results.xml (GREEN7/7).
Command: pwsh -File tools/test/verify_unity_sdk.ps1 -Filter HumanVision.Tests.HumanVisionSettingsDemoTests.
Fresh Windows x64 Development player build PASS, generated ordinary editable UGUI scene and Prefab.
Evidence: out/sdk-api-verification/build-settings.log; player/HumanVisionSdkSettings.exe.
Unity2022.3.61t4 compatibility3/3 PASS,0skip, evidence out/sdk-api-verification-2022/20261008-105706-847-results.xml.
Task4 sole active: docs, source/package synchronization, actual Human-Vision-SDK-Test validation,
full regression and final review, then user-authorized GitHub/Release publication.
Publish next SDK0.4.0-preview.5/Input0.1.0-preview.3; preserve preview4 native/model payload.
No physical-device or30fresh complete skeleton FPS acceptance claim.

---
# Current: Unity SDK facade verified; UGUI settings active (2026-10-08)

Task 1 semantic queries and Task 2 one-component facade are implemented.
Task 2 RED 0/11 missing controller -> GREEN lifecycle11/11; native PlayMode6/6 PASS.
Creation Undo parent restoration regression fixed; no unexpected Console errors.
Unity 2021 compatibility RED0/3 -> GREEN3/3; stopped requiring Texture.isDataSRGB;
cache optional getter once, preserve Gamma encoding, retain explicit RTSP upload encoding.
Default font selects LegacyRuntime.ttf from Unity2022.2, Arial.ttf for older editors.
Combined query/lifecycle/compatibility32/32 PASS,0skip. Editor + Android managed compile PASS.
Evidence: out/sdk-api-verification/20261008-104234-794-results.xml (compat RED),
20261008-104137-531-results.xml (native PlayMode6/6), 20261008-104755-003-results.xml (GREEN32/32).
Commands: pwsh -File tools/test/verify_unity_sdk.ps1 -TestMode PlayMode -Filter HumanVision.Tests.HumanVisionSdkRuntimeTests;
focused EditMode filter for HumanVisionSdkQueryTests|HumanVisionSdkLifecycleTests|HumanVisionUnityCompatibilityTests.
Sole active task: Task3 UGUI settings; RED4/4 missing contracts observed in 20261008-104515-526-results.xml.
Task4 docs/packages and Unity2022 runtime-font validation remain pending. Unity2021.3.18 is not installed locally.
No native ABI change, device accuracy, real hand availability or30freshFPS acceptance claim.
Plan: docs/superpowers/plans/2026-10-08-unity-sdk-gameplay-api.md.

---
# Current: integration preview 4 published (2026-10-05)

Documentation update (2026-10-07): [Chinese SDK guides](user-guide/README.md)
now lead with Start initialization, image input and skeleton result code fragments.
The minimal starter needs one empty GameObject and no UI bindings; an optional
copied Editor script adds a Hierarchy creation action. Display/build steps are
an optional supplement. Fresh Unity2021.3.45f1 compilation, menu-created starter,
Prepare, CPU initialization/body access/Shutdown and documentation guards are
recorded in the [verification report](reports/2026-10-07-sdk-user-docs-verification.md).
No new physical device, per-person FPS or genuine hand acceptance is claimed.

The user accepted the tested visible demo and explicitly authorized main merge,
Git publication and downloadable Unity packages. This authorization supersedes
the historical publication holds below; it does not certify 30 fresh complete
observation frames/s. Task 11 and that performance gate remain OPEN.

Release composition is the immutable Q4 device-tested package closure plus the
accepted half-thickness defaults, reviewed RTSP deferred reopen, and packaging
metadata/licenses. The separate release worktree preserves the original dirty
development checkout and caches. Android NCNN Vulkan remains fail-fast; no
runtime/model/performance behavior was changed to prepare the release.

Fresh clean-checkout native regression: 376/376 PASS. Architecture Python tests:
33 PASS, 24 conditional SKIP; quality tests: 4/4 PASS. Unity coverage comprises
218 passing cases from the full 219-case run (one native-absent fixture fails
when the real plugin is installed), plus that case passing in a separate
native-absent installation. The original failure log is retained.

Final package closure: 452 files, 249 GUIDs, 20 runtime-index entries, eight
Android SOs and nine Windows DLLs. Corrected .unitypackage actually imports in
Unity 2021.3.45f1; local UPM installation initializes Windows models and generates
three demos. Offline native/model initialization and independent spec/code-quality
review PASS. Actual remote Git initialization PASS, but byte verification found
54 Input text files converted by Git autocrlf. Package-local file attributes
fix this without runtime changes: RED 2 -> GREEN 13/13 packaging cases. Root
authority is now LF-stable. Corrected real Git byte-closure PASS at `506f3bd`.
Large combined/ZIP transfers failed before publication; final downloads use two
smaller unitypackages, Input first then SDK. Their disjoint GUID partitions cover
the complete 248 offline asset groups; RED 2 -> GREEN 15/15, fresh duplicate builds
byte-identical. Sequential real Unity Input/SDK import and native/model
initialization PASS. Final real remote Git installation at `a201e0f` verifies
all 452 cache bytes, 20 installed runtime hashes, three demos and native/model
initialization. All eight final assets uploaded and were downloaded into a
separate directory with matching SHA256 before public publication.

Main was fast-forwarded without force. The immutable `v0.4.0-preview.4` tag
points to `a201e0f44aa68a3f831f248b67400bd5fd7358c9`; the public prerelease was
published at 2026-10-05 13:32:44 UTC. Subsequent main changes record publication
evidence only and do not retag or replace the tested artifacts.
Download [preview 4](https://github.com/blaze-tc/Human-Vision-SDK/releases/tag/v0.4.0-preview.4),
or follow [Git/offline installation and game integration](UPM_INSTALLATION.md).
For offline installation import Input first, wait for compilation, then SDK.
The [publication receipt](reports/2026-10-05-preview4-publication.json) records
all eight public asset URLs, sizes and exact downloaded SHA256 values.
Historical combined and failed-transfer evidence is retained.

See [preview 4 evidence](reports/2026-10-05-preview4-release-verification.md).
Current modelpacks retain local-evaluation/license restrictions and disabled
real-hand inference; this is an integration preview, not a commercial model
license or 30 FPS acceptance certificate.

# Historical: Q3 shared quality selector and Happytime RTSP presets verified (2026-10-05)

Q1 committed4169b6d; Q2 committed18f73ae. Q3 shared UGUI quality draft/save/Apply,
preflight before retirement, explicit default recovery and transient build-PC
host RTSP camera/video presets verified. Final source split Unity142+36 cases PASS,0skip; combined177/178FAIL due
pre-existing NativeCollection diagnostics at GC timing is retained.
Android conditional managed compile and independent Spec/Quality review PASS.
Existing six NativeCollection diagnostic messages match retained Q2 baseline;
no leak-free claim. Actual user Unity/package/APK/device gates belong to Q4.
Task11, Region/motion and30fresh complete observation FPS remain open.
No main merge/push/Release. See [Q3 evidence](reports/2026-10-05-model-input-quality-q3.md).

# Current: Q2 three-quality profile integration verified; shared selector next (2026-10-05)

Q1 committed4169b6d. Q2 indexed actual512x288/640x384/960x576 contracts, same-mode
baked allowlist and exact three GPU routes are verified. Complete Unity142/142,
native380/380 and affected Android API26/ARM64 build/audit PASS. No physical
inference or30FPS claim. Q3 common selector/Apply plus user Happytime RTSP quick
camera/video presets is next; Q4 qualified user-project/package/device gate pending.
Task11 and Region/motion Android acceptance remain open. No main merge/Release.
See [Q2 evidence](reports/2026-10-05-model-input-quality-q2.md).

# Current: quality Q1 fixed960 admission; shipping and selector pending (2026-10-05)

Q1: exact960x576 native YOLO admission and offline local numerical/semantic
eligibility verified. Native RED2/2 -> GREEN; complete Release CTest368/368;
canonical Python127/127; independent Spec PASS/Quality PASS. Snapdragon offline
seven/one/empty captures3/3, seven raised-left arms7/7 CPU/GPU.
No new APK/production AHB gate, continuous motion or30FPS acceptance. Affected
Android build contains unrelated dirty sources and is not qualified shipping.
Q2 catalog/profiles, Q3 saved selector/Apply, Q4 actual deployment remain pending.
Task11 and Region Android acceptance remain open.
See [Q1 evidence](reports/2026-10-05-model-input-quality-q1.md).

# Current: Region candidate admission repaired; Android gate pending (2026-10-04)

Full-frame YOLO now admits bounded pack/plugin candidates before Region assignment;
public people capacity, no-Region subset, TopDown ROI budget and Host guards remain.
Real seven-person tensor regression: RED four failures/six; GREEN6/6;
full configured host Release CTest365/365; independent Spec PASS/Quality PASS.
Host build includes unrelated dirty sources, not a qualified Android shipping
closure. No new APK installed, temporal stability or30FPS acceptance claim.
Task11 remains open. High/Medium/Low quality selection is pending separately.
See [Region repair evidence](reports/2026-10-04-region-candidate-budget-correction.md).

# Current: Camera and true RTSP measured; Task11 remains open (2026-10-04)

Independent Spec PASS / Quality PASS for bounded manager measurements and reports.
Camera fixed run: 673 complete observations / 40s = 16.825 FPS; source 29.525 FPS;
publication-to-receipt age P50/P95 99.374/100.7746ms. Mixed detected bodies,
capacity4; first interactive run remains INVALID, never filtered for acceptance.
True H.264/TCP RTSP through MediaCodec/AHB/Vulkan: 591/40s = 14.775 FPS;
source publications18.075 FPS; local publication age99.899/133.676ms. Capacity8,
mixed zero/single/multi-body frames all counted. Publisher25FPS cannot prove30.
Both manager measurements VALID; native continuous coverage INCONCLUSIVE;
30FPS FAIL. Static visible skeletons do not prove continuous motion accuracy.
No source/model/native/profile/performance code change. Same reviewed v15 APK
36b6b189e70f608d767a7f891bcd1aa0a3209e0aae14d873efb399552997a0b9.
Original active phone settings restored byte exactly (capacity4/four regions);
test-created backup differences retained. Owned app/helpers stopped and only
owned RTSP reverse removed. Current user Unity project left untouched this run.
RTSP post-run screenrecord failed; motion footage/semantics, native counters,
sustained performance and final device acceptance remain open. No main/Release.

[Camera evidence](reports/2026-10-04-formal-demo-camera-observation.md).
[RTSP evidence](reports/2026-10-04-formal-demo-rtsp-observation.md).

# Current: metadata import fixed; reviewed Android v15 installed (2026-10-04)

Format-only correction preserves GUIDs/normalized C# bytes. Actual fresh Unity
import clean for both newmeta/TestCS;11/11tests PASS, fresh Android BuildSucceeded
0errors/0warnings and OSexit0. Independent SpecPASS/QualityPASS. Qualified425
files/14 unchanged native-runtime APK entries. Installedbase hash36b6b189e70f608d
767a7f891bcd1aa0a3209e0aae14d873efb399552997a0b9 matches82971249-byteAPK.
Device appearance attempt NOTQUALIFIED: screenAsleep then showingkeyguard;
appstopped, no unlockbypass. UserUnitySDKv15 actualVideoPlay/scenebytes/fourregions
preserved; one UnitySkills REST Threadabort duringreload retained, notSDKfailure.
Android15.675/15.9FPS remain30FAIL; Camerahuman/RTSP device and Task11 open.
See [metadata/build evidence](reports/2026-10-04-demo-rate-metadata-import-correction.md).

# Current: reviewed manager observation HUD correction; Task11 open (2026-10-04)

Bounded diagnostic correction independently SpecPASS/QualityPASS after actual
source-transition/old-manager callback RED -> final11/11UnityGREEN; paired
Windows/Android managed compilation and6/6 arithmetic tests pass. Manager raw
result delivery FPS counts known whole-frame notifications, including empty
and partial bodies, separately from unqualified native reported inference FPS.
No native/model/performance/scheduling/rendering change or30FPS acceptance.
Qualified local425-filev14 imported into actual current userUnity: realVideo1
HUD23.97 manager/24.64 native/24.83 previewFPS; console0errors, four regions/
capacity4 and scene bytes preserved. This snapshot is not performance acceptance.
Android prior15.675/15.9 completeFPS remain30FAIL; Camera/RTSP still pending.
See [HUD correction](reports/2026-10-04-demo-observation-rate-hud-correction.md).

# Current: formal Android Video measured; Task11 and30FPS remain open (2026-10-04)

Additional same-APK original HD Video2 run:1920x1080/29.970Hz source,
actual publication29.8FPS;636 complete manager frames/40s=15.9FPS, VALIDmanager/
INCONCLUSIVE native/30FAIL; histogram0:1,6:52,7:583. Local age100.6115/134.0155ms,
reportedPose median60.0349ms; no causal comparison/all-seven motion acceptance.
Video1 phone settings restored/app stopped; Camera availability still pending.
See [HD Video2 evidence](reports/2026-10-04-formal-demo-hd-video-observation.md).

Task1-10 remain complete; separate renderer771f0b2/model guard9d75379 are reviewed.
Additive official-Demo recorder/analyzer independently SpecPASS/QualityPASS,
focused26/26 tests and10 numerical probes PASS; managed Windows/Android compile
PASS against frozen public v13. Actual observer APK built exit0/errors0/warnings0,
installed pulled hash6e49568884eec09d659b871b8d234856b53e445bc2aa5a5c76c5c80337b207fe.
API26/ARM64/IL2CPP/Vulkan, approved YOLO640 FP32 and SDK/Input natives unchanged.

Actual Snapdragon888 Video60.026581s: half-open10-50s627 complete manager raw
observations/40s=15.675FPS; source25FPS; local publication-to-result receipt age
P50/P95100.106/133.6298ms. Manager measurement VALID, native full coverage
INCONCLUSIVE (native fresh/GPU/decoder counters unavailable); target30FPS FAIL.
Mixed zero/single/multi-body frames all counted; no all-seven motion/coverage
or sensor-capture-to-display claim. Reported Pose median60.554ms dominates;
native inference_fps0 is not used as result FPS. Public drops/readbacks0 only,
unavailable native counters remain unqualified. Thermals40.1->42.9C are snapshots,
observer-overhead and sustained performance acceptance remain unqualified.

Bare actual screenshot shows seven upright enabled MeshRenderer/LineRenderer
skeletons; public separate phone Video style3/9 reference canvas units.
Current user PC clean Play/four-region settings preserved. Camera human test
awaits availability; real controlled RTSP qualification still pending.
No model/backend/performance change, CPU readback, fallback, main merge or Release.

[Actual formal observation evidence](reports/2026-10-04-formal-demo-observation-recorder.md).
[Formal Android build](reports/2026-10-04-formal-unified-demo-android-build.md).
[Android deployment guard](reports/2026-10-04-android-model-build-guard-correction.md).
[Enabled object renderer](reports/2026-10-04-object-skeleton-renderer-correction.md).
[Approved unified input plan](superpowers/plans/2026-10-01-unity-unified-input-and-standalone-rtsp.md).

# Current YOLO-M3: bounded execution/resolution trial complete (2026-10-01)

Task1 diagnostic713649d measured convolution84.854% of traced GPU layer time;
Task2b34699d/7aa3142 closed without a justified execution change. Task3a393d773
and3b180357c integrate explicit local576x352 FP32 after independent spec/quality
PASS and163 native/115 YOLO/4 staging gates plus API26 ARM64 audit. Original
640/512 defaults, APIs, AHB/sync and existing unfinished R4 bytes remain intact.

Root same-native actual ABBA:640 mean18.5375 vs576 mean21.4875 fresh observation
frames/s, descriptive15.9137% mean difference; all partial/empty frames included.
Age P50/P95 per run is in [the ABBA report](reports/2026-10-01-yolo-resolution-abba.md).
Eight-body records6/1483 vs32/1719 require semantic review; counts are not identity
or joint/temporal acceptance. GPU clocks unreadable, two repeats per shape only;
no general sustained causal gain claimed. GPU copy/import/readback counters0.
>=25 remains FAIL and25FPS video cannot certify target30.576 stays local candidate.
Accepted640 APK9cc3b87f restored, installed SHA verified, force-stopped. Original
open PC test project preserved. Independent Task4 facts/quality SpecPASS/QualityPASS.
M3 remains sole active milestone; this trial complete, overall Android goal unmet.
No main merge/Release, fallback, new backend/model, Hand/QNN/ORT/Renderer work.
## 2026-10-01 current: YOLO-M3 no-local-memory actual-device check

Explicit640x384 FP32 no-local-memory candidate integration and full-stage
serialization fix independently reviewed PASS (da31699 /6d7d8eb). Root actual
current Unity build/settings restore, strict APK/runtime/native closure and
Snapdragon888 continuous video capture pass. Native8a1ab8d2, APKa7d4bffd.
Warmed82.302s:1408 unique observations17.107725FPS, count-seven1397
16.974071FPS, zero partial/empty, eleven count-eight, ageP50/P95
101.149478/131.918611ms, zero worker/copy/import errors/full-frame CPU readbacks.
Independent facts review recomputed raw records and ZIP/runtime identities.
The earlier640repeat15.4175FPS comparison is uncontrolled; no repeatable11%
optimization claim, no default promotion or physical semantic acceptance.
At-least25 fresh complete frames/s remains FAIL;25FPS source cannot prove30.
Accepted640 APK9cc3b87f restored with installed SHA verified, force-stopped.
Current Unity project remains explicit no-local-memory evaluation stage.
Only YOLO-M3 is active; no main merge/Release, Hand/QNN/Windows/ORT/Renderer work.
See docs/reports/2026-10-01-yolo-no-local-memory-integration.md.

# Current YOLO-M3 update: no-local-memory SDK integration (2026-10-01)

Explicit local-only eight-option FP32 contract passes independent spec/quality
review,161 native tests,95 YOLO Python tests and API26 ARM64 audit with1813
resolved imports. Host combined production/FP16 bypass regression RED thenGREEN;
actual shader-local-memory binding, legacy defaults,640 geometry/API/sync stable.
Frozen native8a1ab8d2, rawindex9e7df19e, Unityindex64e3ea59;239 source/artifact
hashes verified. See [integration evidence](reports/2026-10-01-yolo-no-local-memory-integration.md).
Next is current Unity build/install/continuous seven-person measurement.
No speed/default-promotion claim yet; >=25 complete FPS remains unmet, target30.
M3 sole active; existing R4 work preserved, no main merge/Release or fallback.

# Current YOLO-M3 update: FP32 local-memory candidate eligible (2026-10-01)

Separate gpu-fp32-no-local-memory runner passes all11 fresh Snapdragon888
numerical/person/annotation gates unchanged; all22 CPU hashes match historical.
CPU/GPU each7/7 real raised left arms in seven640 frame1500. Independent
spec/quality/source/evidence review PASS, 78 YOLO tests and API26 ARM64 build
PASS. See [eligibility](reports/2026-10-01-yolo-no-local-memory-eligibility.md).
Official local-memory option is disabled while baseline FP32 math/model/640
geometry remain unchanged. This is offline eligibility, not a speed claim.
Next: separately reviewed explicit SDK option binding then actual Unity GPU-AHB
FPS/age/coverage. >=25 complete observations/s still unmet; target30 remains.
M3 sole active, accepted640 preserved, no main merge/Release or fallback.

# Current YOLO-M3 update: FP16 input candidate closed (2026-10-01)

The new explicit GPU-cast FP16 pack1 diagnostic completed all eleven actual
Snapdragon888 fixtures with finite output, but every frozen numerical golden
failed. Independent evidence/code review PASS; 67 focused Python tests and
architecture/public-surface checks PASS. All22 CPU oracle hashes remain exact.
Decoded semantic checks pass9/11 and seven640 raises7/7 left arms in one frame;
these do not override failed raw limits. Candidate CLOSED without repair or
SDK integration. See [closure evidence](reports/2026-10-01-yolo-fp16-input-closure.md).
Accepted640 remains the device baseline. Explicit512 averages21.18 fresh FPS
with partial frames and is not default-promoted. >=25 complete-observation FPS
is unmet; target30 remains. M3 is sole active milestone, no main/Release.

# Current YOLO-M3 result:512 improves speed, acceptance still unmet (2026-10-01)

Actual Unity GPU-AHB512 capture was independently reviewed:21.1799 fresh
observations/s,count7 subset20.5723,age83.155/115.571ms,21 six-body frames,
zero empty frames and GPU errors/readbacks. Normal640 repeat15.4175FPS is
preserved. Diagnostic gain is about37.4%, but coverage prevents promotion to
accuracy-equivalent default and >=25/target30 remain unmet. See
[actual device evidence](reports/2026-10-01-yolo-rectangle512-integration.md).
Accepted640 APK is restored;512 remains an explicit evaluation candidate.
M3 remains active; next investigate bounded official FP16-packed input
representation eligibility without changing frozen accuracy limits or the
accepted runtime. No main merge/Release; existing R4 work remains preserved.

# Current YOLO-M3 update: rectangle512 integration reviewed (2026-10-01)

Explicit512x288 FP32 SDK integration passed independent spec/quality review,
156 native tests,56 YOLO Python tests and ARM64/API26 audit(1,813 imports).
Nativef8a34538 and runtimeindexd37a27c6 are frozen. Exact16:9 source geometry,
original640/320/416 contracts and GPU synchronization remain preserved. See
[commands and identities](reports/2026-10-01-yolo-rectangle512-integration.md).
Current Unity GPU-AHB APK construction and seven-person measurement are next.
No FPS improvement or physical acceptance is claimed yet. >=25/target30 remain
unmet; M3 is still active. No main merge or Release. Existing R4 work preserved.

# Current YOLO-M3 result: SGEMM throughput not accepted (2026-10-01)

The integrated seven-person SGEMM APK was measured and independently reviewed:
13.8766 fresh observations/s, count7 subset13.7905, observed age P50/P95
116.726/147.159ms, zero empty/partial observations and GPU errors/readbacks.
The >=25FPS gate failed; rotation/load differed, so no controlled comparison
claim is made. See [measurement evidence](reports/2026-10-01-yolo-sgemm-integration.md).
The verified previously accepted normal APK was restored. SGEMM remains an
explicit evaluation option, not the default performance improvement. M3 remains
active; next is bounded512x288 numerical and seven-arm eligibility, before any
SDK shape integration. Public API/synchronization remain unchanged; no Release.

# Current YOLO-M3 update: explicit SGEMM integration (2026-10-01)

SDK integration and staging passed independent spec/quality review, 154 native
and 46 Python tests, and ARM64/API26 audit with 1,813 resolved imports. Native
12cf4e1a and runtime index dd397a0e are frozen; see
[exact commands and identities](reports/2026-10-01-yolo-sgemm-integration.md).
The explicit FP32 SGEMM contract preserves legacy defaults, public API and GPU
synchronization. Current Unity GPU-AHB device measurement is next. No FPS gain
or physical acceptance is claimed yet; >=25 complete-observation FPS remains
unmet and target30 remains. M3 is the sole active milestone. No main/Release.

# Current milestone: YOLO-M3 Android integrated performance (2026-10-01)

This current status supersedes the historical milestone entries below. User
reports that the explicit640x384 FP32 route basically follows arms. The normal
seven-person capture is15.32 fresh observations/s, count7 subset15.20, observed
age P50/P95 114.19/134.67ms; no partial/empty results or GPU-worker errors.
The >=25 complete-observation FPS gate is still unmet; target30 remains.
The current25FPS video cannot certify30 fresh source observations/s.

YOLO-M1/M2 passed offline eligibility and adapter reviews. M3 remains the sole
active milestone. Unsafe first-role submission fusion was rejected and reverted;
producer wait, cached AHB imports, ownership transfer and retirement remain.
Reviewed sparse timing identifies extraction/internal ncnn waits as the main
elapsed cost. See [GPU stage report](reports/2026-10-01-yolo-gpu-stage-timing.md).
The official FP32 SGEMM candidate passes11 fresh numerical fixtures and7 raised
left arms in frame1500; SDK integration and device FPS measurement are next.
See [candidate eligibility](reports/2026-10-01-yolo-sgemm-eligibility.md).
Public API, Tracker and Regions remain stable. No CPU input readback, ORT fallback,
threshold relaxation, held/predicted FPS counting, main merge or Release.
Existing unfinished R4 work remains preserved. Physical acceptance is pending.

Historical milestone records follow; they do not override the current status.

# Android Vulkan/ncnn — Revision 4 Task 3 active (2026-09-27)

Task 2 passed independent spec compliance and code quality review. The reviewer
verified all 48 frozen file hashes and 47 referenced evidence hashes; all material
findings are closed. Task 3 is now the sole active task: verify the actual
VideoPlayer route, using the current landscape video 1 from 37 seconds. Camera2
work has not begun. No main merge, Release or real-time FPS acceptance is claimed.

The cached GPU probe compares every element at source, producer, imported RGB,
normalized FP32 and packed FP16 boundaries. It returns bounded scalar/sample
summaries and binds generation, source, layout, golden hash and device identity.
No source image or preprocessed GPU tensor is downloaded.

On device `e7c07019`, all16 analytic transforms pass both measured copy paths
(32/32) on native `20becafd129a84696be85c252e5c1ebef6b10b72fb6dbe8d088c9123a0f51c07`.
Each run passes24 actual image/import controls,16 tensor controls and three
metadata controls. Source/producer/import errors are0; normalized maximum is
0.0175070763 and packed maximum0.017578125, within unchanged limits.
`out/android-r4/matrix-review1-summary.json` binds the evidence. Observed slots
are recorded without claiming every stage/transform on all slots.

Two later1920x1080 runs exposed device loss from the diagnostic fault-control
burst; both failures remain preserved. Scheduling one full-image/import control
per completed submission resolved it on both copy paths. A1024x576 representative
also passes input, all24 controls and the inherited detector comparator. This
scheduling-only binary is `d6f0ec685c1817d63ae7060edcd829e40f840b4497061a5425ad1c189e78349f`.
The32-case matrix is not mislabeled as a run of this later binary.

Scoped review additionally required session-specific completion state. An atomic
epoch now prevents old sessions completing or overwriting a new session's controls.
Focused lifecycle tests fail2/2 before and pass2/2 after the fix. Final native/ELF
is `1237b475866e64496d5424f27b5a286272483d291750db74f83db6b26883d0b3`;
one current-epoch1920 blit check passes all24 controls, five input stages, strict
detector comparison and seven-person association. No production ownership/sync-fd,
model, geometry, confidence or tolerance changes were made for these diagnostics.

The current video1 fixture is landscape frame1500 (60 seconds), video SHA
`e3620101d8218e7e9f2736cf5dab7a497bfcfc23e33a40244b63ae317c1bb0c8`.
Complete primary samples associate all seven people on each real image and pass
unchanged same-crop coordinate/confidence limits. Three visible video1 wrists
remain below confidence threshold in both implementation and reference. Video2's
supplemental exact-mask check remains6/7 because one clipped ankle straddles the
image boundary by1.635px. Some log bursts omit canonical joint lines; incomplete
samples are excluded rather than filled in. Static repeats establish neither live
FPS nor visible VideoPlayer overlay acceptance. Task3 playback starts at37 seconds.

Validation: full native313/313 (25.53s) and architecture33/33 before the narrow
scheduling/epoch corrections; focused aggregation4/4 and lifecycle2/2 afterward.
Fixture11/11, prepared golden2/2, model contract30/30, architecture boundaries,
Unity routing12/12 and GPU build-gate9/9 pass. Unchanged strict VkMat pose runner
passes8/8 with normal output bytes identical to pinned goldens. Detector raw
array errors are retained separately; inherited IoU/score/repeat criteria pass.
An exact uploaded-reference-tensor ncnn detector isolation run is absent.

Commands, hashes, crash RED/GREEN evidence and qualifications are in
`docs/validation/ANDROID_R4_INPUT_PARITY.md` and the Task2 execution report.

# Android Vulkan/ncnn — Revision 4 Task 1 offline fixture contract (2026-09-26)

The user approved the written recovery design and implementation plan after the Revision 3 failure:
`docs/superpowers/specs/2026-09-26-android-gpu-input-camera-provenance-revision-4-design.md`.
It sequences deterministic same-frame GPU parity, Camera2 same-image sensor
provenance, then unchanged integrated TopDown physical acceptance. The ten-task
plan `docs/superpowers/plans/2026-09-26-android-gpu-input-camera-revision-4.md`
is approved and executing in strict task order. Task 1 pins exact sequentially
decoded frame 150 of each supplied video, manual annotations for five and seven
visible people, SHA-bound RGBA/FP32/FP16-RTZ artifacts under ignored `out/android-r4/`,
decoder version, geometry/stride, transforms, model/profile hashes and exact
frame identity. It also generates two analytic patterns with all eight rotation/
mirror combinations (16 reusable RGBA/tensor cases) and explicit landmark maps.
Focused Python REDs covered missing implementation and analytic artifacts;
GREEN passed 11/11, including an independent saved-RGBA pixel oracle that
failed 40 comparisons under a controlled wrong-mirror injection. The existing video ONNX reference reproduced both frame-150
FP32 tensor hashes, the prepared detector golden passed 2/2, and the ncnn model
contract passed 30/30. Architecture boundaries passed. See
`docs/validation/ANDROID_R4_INPUT_PARITY.md` for exact commands and hashes.
Verification commands: `.venv-reference/Scripts/python.exe -m unittest discover -s tests/reference -p test_r4_fixture_manifest.py -v` (11/11), the same discovery command with `test_prepared_gate_golden.py` (2/2) and `test_ncnn_model_contract.py` (30/30), and `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py` (PASS). Both video manifests and the 16-case analytic manifest were regenerated by `tools/test/r4_fixture_manifest.py` and validated from saved files; the legacy `topdown_video_reference.py --seconds 5` reproduced both FP32 hashes.
No runtime changes or new device PASS are claimed. Task 2 device parity remains
unrun, and R4.2 cannot start until R4.1 clears;
Milestone D, main merge and Release remain gated. Historical evidence follows.

# Android Vulkan/ncnn — Revision 3 Task 10 integrated device gate FAIL (2026-09-26)

The integrated Development/IL2CPP/ARM64/API-26/Vulkan Camera Demo was built
with interval 2/capacity 1 and a separately hashed local model profile. The
one-person, front-camera 60-second window produced 1,137 distinct complete
native observations (18.95/s), zero native Bodies and zero facade body slots while
the user confirmed their upper body visible. A corrected GPU letterbox and
rank-2 output decoder passed native regressions but did not restore live
recognition. A hash-bound supplemental video run in the same Demo with a
verified `VideoPlayer` GPU texture also produced zero candidates, while pinned
ONNX recognizes that video. Its sparse normalized GPU input has an unexpected
black content row; GPU copy/import/preprocess versus ncnn parity needs further
isolation. `WebCamTexture` still lacks the same-image sensor timestamp, so
verified sensor age is unavailable. The 30 fresh/s, body correctness and age
gates therefore fail independently. No 2-person or 15-minute thermal window
was run, no interval was selected, and RTMO/Hand/release work remains gated.
See `docs/validation/ANDROID_NCNN_TOPDOWN_GATE.md` and ignored raw evidence.
Post-review RED→GREEN fixtures closed analyzer false-pass paths for rolling
10-second exit boundaries, 1/2-person cardinality, runtime telemetry/fatal
lines, live overlay presentation and thermal sample validity. The analyzer
suite is 10/10 PASS; full native CTest remains 302/302 PASS, architecture checks
PASS, and the isolated Unity project imported the final evaluation-only C#
teardown edit without errors. The measured device APK was not rebuilt after
that teardown edit. Facade slots do not prove rendered skeleton geometry, so
renderer evidence is now unavailable and fail-closed. The controlled video
bypasses live-source recency; its native detector trace is diagnostic only.
Thermal evidence must bind body correctness and source to the same
APK/device/PID/log timeline, and none exists for this failed candidate. The
currently open `E:\UnityProject\Human-Vision-SDK-Test` Editor imported the
reviewed Task 10 Unity sources and four narrowly required older-runtime
dependencies after every overwritten file was backed up and hash checked. Its
CameraDemo and CameraSettings scenes were created, and Unity's Build Settings
API reads both enabled exactly once. Both scenes entered bounded Play with zero
compile/Console errors; the Demo overlayer retained the requested 24/72 visual
defaults. Actual Editor inference is blocked: `HumanVisionCameraManager.Status`
reports `Runtime data index missing: HTTP/1.1 404 Not Found` because
`Assets/StreamingAssets/HumanVision/Runtime/index.json` is absent from both the
repository Unity Demo and open project. `IsReady=false`, `ResultSequence=0`;
this Editor run does not demonstrate a visible skeleton or change device FAIL.
The open project remains on Android build target and its user assets/settings
and eight 24/72 prepared scene overrides were preserved. Exact hashes and
Play snapshots are under ignored `out/android-topdown-eval/open-project-validation/`.

# Android Vulkan/ncnn — Revision 3 Task 9 diagnostics complete (2026-09-26)

Task 9 adds a separate size/version-prefixed `HV_RuntimeStatsV2` query and
managed interop. V1 stats layout, `HV_RuntimeCopy` and the public skeleton API
are unchanged. The GPU worker now assigns Regions, validates current joint
timestamps and native capture clock, and counts each accepted complete
observation at native publication. A Unity poll may sample the same result many
times without increasing the fresh counter. The paired native source-observation
anchor and first publication clock drive fixed-capacity rolling age
quantiles; pose-only and scheduled-detector-frame age are separate, as are per-body
pose timings. Empty observations do not enter the per-body timing quantiles.
Fresh, capture and sampled-output rates use bounded 10-second windows and
decay to zero after a stall. Source arrivals/rate limiting, capture attempts,
bridge and pose drops, detector cadence/outcomes, copy/import errors, selected
copy path and actual backend have separate fields. Successful GPU copy counters
and timestamps reset across bridge generations. The camera scene and Demo
HUD use the same labelled V2 presentation.

**Capture-clock limitation:** the Android camera scene uses Unity
`WebCamTexture.didUpdateThisFrame`. `HumanVisionLiveSource` records the timestamp
in `Update`, after the camera produced the buffer; Unity's 2021.3 public
WebCamTexture API does not expose that image's original sensor timestamp.
Accordingly V2 marks `capture_provenance=UNITY_OBSERVED`, labels Age P50/P95
as a Unity-observed-to-publication **lower bound**, and leaves verified sensor
capture age unavailable (`NaN`). The Task 10 end-to-end age gate must reject
this provenance and cannot pass on the lower bound. An actual same-image
timestamp would require a native camera image/metadata route (for example
Android Camera2 `SENSOR_TIMESTAMP`) or another verified camera integration;
that is a Task 10 architecture blocker, not evidence of physical acceptance.
The current Task 9 contract does not permit callers to claim sensor-verified
provenance through its setter.

RED: `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter StatsV2`
failed compilation when the new `StatsCollectorV2` contract was absent.
Regression coverage now includes 1/4/8-body frame counting, sample/clone
rejection, invalid clocks and stale valid joints before public publication,
sparse Unity polling, deterministic P50/P95, separate pose/keyframe age,
per-person timing, empty-frame exclusion, stalled FPS decay, unknown/observed
unavailable sensor age, exact sensor-verified fixture quantiles, public
verified-provenance spoof rejection, bridge restart telemetry reset and nonfinite
pose timing rejection before publication. The new Unity tests cover the V1/V2 managed
layouts, required provenance/HUD labels and actual camera scene connection.

Verification after the final diagnostics changes:

- `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter StatsV2`: **10/10 PASS**.
- `pwsh -NoProfile -File tools/test/run_native_tests.ps1`: **299/299 PASS**.
- `pwsh -NoProfile -File tools/package/build_live_native.ps1 -Platform Windows`: **PASS** (build only).
- `pwsh -NoProfile -File tools/test/run_unity040_tests.ps1`: **85/87 passed, 2 intentionally skipped, 0 failed**. The existing serialized Android settings test now uses a complete deterministic fixture because Unity's temporary EditMode project omits empty Android mappings; the test runner reports ignored tests without treating them as failures.
- `pwsh -NoProfile -File tools/package/build_live_native.ps1 -Platform Android -AndroidApiLevel 26`: **PASS** (build only).
- `.venv-reference/Scripts/python.exe tools/test/verify_android_native.py`: **PASS**, ELF64 AArch64/API 26, 1813 strong dynamic imports resolved; packaged `libhumanvision.so` SHA-256 `a5d0fbd95977b766bba1a2171a278ecd2c840df4484528979a39fb5f2a73e340`.
- `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`: **PASS**.
- `git diff --check`: **PASS**.

Independent Task 9 SPEC and QUALITY re-reviews passed after the provenance,
bridge-restart and prepublication validation repairs. Task 9 is ready for its
separate verified commit. No physical-device FPS or camera acceptance is
claimed.

# Android Vulkan/ncnn — Revision 3 Task 8 Region assignment complete (2026-09-26)

Task 8 assigns current GPU pose observations to configured Regions in runtime
composition before common tracking and snapshot publication. Pelvis containment
uses an explicit valid pelvis or the midpoint of valid hip joints; box center is
used only without a valid pelvis. Bodies outside all Regions are discarded. One
body occupies each Region. Existing assigned crop identity wins a valid
collision, followed by pose confidence, detector confidence, and source order.
For one body eligible for overlapping Regions, box coverage breaks the tie,
then lowest Region index. The no-Region path preserves pipeline body order.
Independent review found that two prior Region anchors could claim the same
current candidate. Fixed-storage one-to-one matching now maximizes retained
assignments, then overlap. It also found that a changed crop ID could disappear
when `MaxPeople` was full; a complete GPU observation now reclaims an old
unsupported public slot for the current crop. The legacy CPU hold and
association path is unchanged.

The GPU pipeline passes detector score and crop track ID through a guarded V3
observation extent. V1 observation/body layouts and reserved fields remain
unchanged. The common tracker maps that crop identity to its own public
`track_id`, allowing a person to cross Region slots without swapping public
identity merely because the Region index changed. GPU composition does not
call `MaskRegions`; the legacy CPU worker retains its existing mask behavior.
Old-revision results are rejected before common tracking, and the session test
holds a fake GPU result across a Region edit to verify that no stale body or
source frame is published.
The GPU host and TopDown pipeline reject an incompatible observation
`api_version`; V1 copies advertise their exact copied prefix size.

RED: `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter RegionGpu`
failed compilation because `composition/region_assignment.h` was absent.
The initial GREEN run exposed a collision bug: two overlapping candidates
both inherited priority from one anchor. The final one-to-one matching fixes
this and the later two-anchor contention. A V1 copy regression verifies that
its advertised `struct_size` describes only the copied V1 prefix. The final no-Region order regression was
also included in the full verification below.

Review repair RED: two `RegionGpu` cases failed for competing anchors and a
capacity-full changed crop ID. After those fixes, the incompatible output
version case failed before its host/pipeline guard. All three are GREEN now.

Verification after the integration change:

- `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter RegionGpu`: **12/12 PASS**.
- `pwsh -NoProfile -File tools/test/run_native_tests.ps1`: **288/288 PASS**.
- `pwsh -NoProfile -File tools/package/build_live_native.ps1 -Platform Android -AndroidApiLevel 26`: **PASS**; tests were not run by the build script.
- `.venv-reference/Scripts/python.exe tools/test/verify_android_native.py`: **PASS**, ELF64 AArch64/API 26, 1813 strong dynamic imports resolved; packaged `libhumanvision.so` SHA-256 `491dc5115f03dd29e87215a3b7be87872f8b0e0d0ed261b7c0accf146a66f9ad`.
- `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`: **PASS**.
- `git diff --check`: **PASS**.

Independent Task 8 SPEC and QUALITY re-reviews passed after the one-to-one
anchor, full-capacity reacquisition, and ABI-version repairs. Task 8 is ready
for its separate verified commit. No Android device performance or physical
camera result is claimed.

# Android Vulkan/ncnn — Revision 3 Task 7 TopDown GPU pipeline complete (2026-09-26)

Task 7 now selects a production V3 `pipeline.topdown` for the strict Android
ncnn route. Accepted source frames yield one complete current-frame observation:
0 bodies while reacquiring, or only bodies whose current image completed
Body26 pose. The detector takes prepared 320×320 keyframes on a bounded
2–6 accepted-frame/200 ms schedule, runs one detached job at a time, and may
supersede only an unstarted keyframe. A current pose rejection immediately
removes that body; detector output updates future crops only. Source generation,
dimensions and Region revision reset crop association; an old detector result
cannot seed a new revision. The V3 Region frame extension preserves the exact
56-byte V1 frame prefix and is read only after its `struct_size` guard. The
producer also carries a paired native monotonic capture clock in a 56-byte
extension of the frozen 48-byte Android submission. The Unity timestamp is
unchanged for public results; detector age now includes source queue time.
Task 8
still owns post-inference Region assignment.

RED: `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter TopDownGpu`
first failed compilation on the absent pipeline header. Further focused RED
cases caught the capture-clock epoch mismatch, repeated busy-deadline count,
stale profile hash, and Region revision result leak. The latter produced 1
failed focused case before the revision reset and guarded V3 frame extension.
Independent first SPEC/QUALITY reviews then found five blockers: public GPU
snapshots could inherit a previous valid hand joint; detector age omitted
capture-to-prepare queue time; failed `prepare_image` wedged cadence; a queued
detector token might never wake after a pose or role-completion error; and the
V3 host accepted a truncated or mismatched callback table. New regressions
cover each path. GPU snapshots now use current raw observations without
previous-hand carry-forward or render hold while legacy/ORT samples retain
their existing behavior. A prepare failure cancels its cadence reservation
and enters terminal NCNN Vulkan error. A successfully queued detector wakes
after current pose/role completion; an exit guard wakes it exactly once on an
early error. The host validates the V3 callback prefix. A second QUALITY
review caught the earlier wake violating pose priority and the V3 pipeline
`Create` accepting a short host-services prefix. Both new focused tests failed
before repair and passed after. The V3 factory advertises the full V3 host
extent while retaining the historical V1 prefix API version and leaving
ServicesV1/ServicesV2 unchanged. A host-to-pipeline clock/Region propagation
test also covers the frame extension.

GREEN after the final Region change:

- `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter 'TopDownGpu.*'`: **19/19 PASS**, including 180 ms queued capture plus 40 ms detector rejection, pose and role-error token wakeup, terminal prepare failure, V1 ABI prefix, host-services prefix and detector admission after current pose. The queue-delay test initially crashed from test-fixture teardown of an active fake worker; waiting for the second detached fake job corrected only the fixture.
- Public `RuntimeSession::Copy` no-old-joint/no-held-body, host callback validation, and host-to-pipeline clock/Region extension tests passed in the final full native suite.
- `pwsh -NoProfile -File tools/test/run_native_tests.ps1`: **276/276 PASS**. One prior 276-test run had 274 passes and two failures: an existing V3 ABI fixture expected its V1 API version, and the pose-priority fixture polled detector execution before its result was published. Keeping the V1 version with V3 extent and awaiting result publication fixed both; the final full rerun exited 0.
- `.venv-reference/Scripts/python.exe -m unittest discover -s tests/reference -p test_rtmpose_ncnn_golden.py -v`: **5/5 PASS**, including the four captured real Vulkan pose cases and hashed local schema-2 pack. `test_rtmdet_eval.py`: **5/5 PASS**. Local evaluation weights remain ignored and unpublished.
- `pwsh -NoProfile -File tools/package/build_live_native.ps1 -Platform Android -AndroidApiLevel 26`: **PASS**. `.venv-reference/Scripts/python.exe tools/test/verify_android_native.py`: **PASS**, ELF64 AArch64/API 26, 1813 strong dynamic imports resolved; packaged `libhumanvision.so` SHA-256 `3cab864a660f19a4530c41975ab8ac6d890dd350981dad03d5205ea713f7ff87`.
- Focused Unity 2021.3.45f1 `HumanVision.Tests.HumanVisionAndroidGpuRoutingTests`: **12/12 PASS** in `out/unity040-route-task7-final-repair.xml`, including managed V1/V2 submission layout. Earlier full Unity EditMode run was **80 passed, 1 failed, 2 skipped**; the failing generated ProjectSettings fixture is described in Task 5 below.
- `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`: **PASS**; `git diff --check`: **PASS** with line-ending advisories only.

The pose-only fixture's warmed C++ hot path measured zero allocations. That
does not certify the full ncnn detector hot path: Task 4 identified bounded
`record_download` staging allocations on detector keyframes, and Task 7 has
not measured their device timing/allocation pressure. Captured model output
goldens pass, but an integrated Task 7 live source-to-pose device parity/FPS
run is not claimed; the Revision 3 plan assigns that APK measurement to Task
10. Independent Task 7 SPEC and QUALITY re-reviews both passed after the
final pose-priority and host-prefix repairs. Task 7 is ready for its separate
verified commit; Task 8 Region assignment remains next.

# Android Vulkan/ncnn — Revision 3 Task 6 GPU crop state complete (2026-09-26)

Task 6 adds a bounded, eight-slot GPU crop policy and detector identity
association for a later V3 TopDown pipeline. Current valid pose joints update
the next clipped ROI. A delayed detector result can refresh a detector-time
anchor without rewinding a newer pose crop or changing its published frame.
New identities require a detector result within 200 ms of capture; a result up
to 500 ms old may correct an existing identity. Two missed detector matches or
more than 500 ms since a matched detector expire that identity. A failed
current pose clears its publishable frame immediately. The GPU route never
uses the legacy tracker's three-second crop prediction to decide publication.

RED: `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter
GpuTrackCrops` failed compilation because the new crop header was absent. After
the initial implementation, the same focused suite showed two failing pose
cases; corrected one fixture's image-edge joints and made the failure fixture
select its current frame. A later boundary test failed because `ApplyPose`
accepted a track not selected for that frame; a selected-frame guard fixed it.
The separate aged-result test failed until known-track correction and new-track
discovery were given their distinct 500/200 ms limits. One more RED case
showed that a newer detector arriving during a selected pose frame incorrectly
cancelled that pose; the frame-selection timestamp now governs pose acceptance.
The discovery geometry/score gate also failed a RED test until low-score and
out-of-image boxes were rejected. Independent SPEC and QUALITY reviews then
found four blockers. New RED tests showed warmed detector matching still
allocated, delayed crossing could swap IDs, a future second detector miss
could cancel an already selected pose, and expiring one of two tracks could
erase the reacquisition request. The matcher now reuses reserved scratch,
caps the GPU identity path at eight tracks, scores delayed results only from
detector-time anchors, defers selected-frame expiry, and preserves the
reacquisition request. The final delayed-crossing fixture was also run against
the original cost rule and failed as intended before restoration of the fix.
A second SPEC/QUALITY review found the inverse ordering: a detector correction
captured after pose selection was overwritten when that older pose completed.
The RED regression checked both the next crop center and a following detector
association. The older pose now publishes its own frame while leaving the
newer detector crop/identity untouched. A warmed eight-track churn test also
confirmed no allocations at the maximum GPU capacity.

GREEN: focused `GpuTrackCrops` **18/18 PASS**; full
`pwsh -NoProfile -File tools/test/run_native_tests.ps1` **253/253 PASS**;
`.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`
**PASS**; `git diff --check` **PASS** (line-ending advisory only). This is a
policy component and does not claim Task 7 pipeline integration or device FPS.
Independent final SPEC and QUALITY reviews passed after the ordering repair;
the SPEC reviewer independently reran the focused **18/18** suite. Task 6 is
ready for its separate verified commit before Task 7 begins.

# Android Vulkan/ncnn — Revision 3 Task 5 GPU runtime composition complete (2026-09-26)

Task 5 adds a V3 GPU runtime worker that claims the existing AHB bridge's
generation-bound slots only during an owned source lease, invokes one V3 pipeline per current source frame, drains
or quarantines failed leases, and atomically publishes the full observation with
its original frame ID/time. The `android-ncnn-vulkan` profile now selects only
a schema-2 ModelPack and a strict, single V3 ncnn backend/pipeline route. ORT
profiles still use their V1 CPU route. The production V3 TopDown pipeline is
scheduled for Task 7; until it exists, NCNN runtime creation reports
`V3 GPU pipeline unavailable` and does not fall back to ORT. No integrated
skeleton/FPS or device acceptance is claimed here.

RED: `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter
RuntimeGpuComposition` first failed compilation for the missing
`host/gpu_runtime_host.h`. After adding only its declaration, the same command
reached the link step and reported four missing `GpuRuntimeHost` symbols
(`LNK2019`/`LNK1120`) in `out/native-tests.log`. That wrapper continued into
CTest and returned exit 0 despite the failed build, so the logged linker
failure, rather than the wrapper exit code, is the RED evidence.

GREEN after implementation and lifecycle tests:

- `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter RuntimeGpuComposition`: **4/4 PASS**. The fixture exercises real `AhbSlotRing` reservation, ready publication, claim, producer-fence transfer, retirement, stop/restart, and stale-generation drain with a fake V3 pipeline.
- `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter 'RuntimeGpuComposition|AndroidNcnnSelectsOnlyV3'`: **3/3 PASS** when first run; the strict profile test also passed in the final full suite.
- Independent quality review found global source-lease ownership and partial-create exception gaps. The added RED coordinator test linked with four missing methods (`LNK2019`/`LNK1120`); partial-create cleanup is covered by a new regression case. A first full run after the ownership fix was **232/233** because an existing adapter fixture began the producer directly but ended it through a runtime handle. The fixture now begins through that handle. A later SPEC review found a blocking ownership check after successful frame preparation; the RED signature change failed compilation until dimension recording was moved inside the coordinator's nonblocking Prepare path. The focused `RuntimeGpuComposition` suite is now **8/8 PASS**, including a concurrent End/Prepare test that confirms Prepare returns Busy promptly while source teardown holds the lease lock. `ForeignRuntimeCannotEndOrPrepareOwnedSourceLease` and the adapted teardown case also pass. Runtime destruction stops its GPU worker before ending only its own source lease; foreign End/Prepare are rejected. Stale-token tests quarantine instead of retiring through a substituted valid token.
- `pwsh -NoProfile -File tools/test/run_native_tests.ps1`: **235/235 PASS**, including V1/ORT and V2/V3 ABI regressions.
- `pwsh -NoProfile -File tools/package/build_live_native.ps1 -Platform Windows`: **PASS**.
- `pwsh -NoProfile -File tools/package/build_live_native.ps1 -Platform Android -AndroidApiLevel 26`: **PASS** with `HV_ANDROID_GPU_GATE=OFF`.
- `.venv-reference/Scripts/python.exe tools/test/verify_android_native.py`: **PASS**, ELF64 AArch64/API26, 1813 resolved strong imports; `libhumanvision.so` SHA-256 `ce02484d9f81c26bf3d6ab007dacffc8224d3d650247df9984de6637728378b7`. NDK `llvm-nm --defined-only` found zero `HV_AndroidGpuGate*` definitions in the final gate-OFF artifact.
- `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`, `git diff --check`, and source search for `AsyncGPUReadback`, `AHardwareBuffer_lock`, or CPU `HV_RuntimeSubmit` in the Task 5 GPU host/Android entry point: **PASS**.
- Unity 2021.3.45f1 focused `HumanVision.Tests.HumanVisionAndroidGpuRoutingTests`: **12/12 PASS** (exit 0, `out/unity040-route-tests.xml`). Two full `run_unity040_tests.ps1` attempts completed **80 passed, 1 failed, 2 skipped**. The sole failure was existing `SerializedAndroidSettingsSnapshotDetectsPackageIdentityChange`: the test runner's generated `ProjectSettings.asset` had no nested Android `scriptingDefineSymbols` entry (and initially no `applicationId`), while the unchanged fixture requires both. The checked-in Unity project has no `ProjectSettings.asset`; the runner copies only `ProjectVersion.txt` and `EditorBuildSettings.asset`, then Unity generates defaults. All 12 GPU route tests passed inside the full run as well.

Independent full Task 5 SPEC and QUALITY reviews passed after both repair
rounds. The final nonblocking frame-submission fix was re-reviewed separately;
its concurrent End/Prepare case passed. Task 5 is ready for its separate
verified commit before Task 6 begins.

## Prior Task 4 device gate

Task 4's detached detector input gate passed in two independent cold starts on
OnePlus 9 Pro LE2120 (Snapdragon 888, Adreno 660, Android API 34; ADB serial
`e7c07019`). The installed development APK is
`E:/UnityProject/Human-Vision-SDK-Test/Builds/humanvision-prepared-gate.apk`,
SHA-256 `d744b2d6f596be56909123666757f87fc66336e3f4bf3b1d6da51a10361989b3`.
Its native `libhumanvision.so` is
SHA-256 `d9ab94631537e27605c46b9c139930d867490b8b678b1544706db681c28340b1`.
The first and repeat cold-run PID-specific logs are retained locally in ignored
`out/rev3-task4-evidence/device-extractor-reset-{logcat,cold-repeat-logcat}.txt`.
After a reviewed active-RenderTexture teardown cleanup, the current APK was
rebuilt, verified against all seven pinned ARM64 libraries, and installed
with `adb install -r`; its final repeat log is
`out/rev3-task4-evidence/device-active-texture-fix-logcat.txt` (PID 21141).
The final run again reported the same three-generation PASS sequence and
exact tensor hash, with no gate failure, fatal signal or active-RenderTexture
release warning.
Both runs reported generation 1 `PASS`, generation 2
`RESTART_DRAIN_PASS` while a prepared token was outstanding, and generation 3
`PASS` after restart. The exact 320×320×3 FP16 tensor hash was
`9e598ea5d37ebe348bd8235c412d404d62ceb78018dfdfb942a88a26ad118d19`
in each generation. The detector gate also checked source retirement before
prepared inference, direct/prepared output parity, and exactly two bounded
detector-output downloads per prepared job (`cls` 8,400 bytes and `bbox`
33,600 bytes). No source-frame CPU pixel readback was used.

The device reported AHB format 1 (Vulkan format 37), AHB usage `0x100`, Vulkan
format features `0xFFD83`, and selected the supported GPU blit path after
feature probing; producer and consumer AHB imports returned `VK_SUCCESS`.
Unity and ncnn reported the same physical-device and driver UUIDs on separate
logical devices. The observed `noSlot` counters (34/107 for the two complete
generations in the repeat run) are latest/drop behavior during this deliberately
slow diagnostic gate. This gate has a synthetic fixture and does not produce
camera skeletons or establish the required 30 fresh full observation frames/s.
Task 4's device gate is complete. Task 5 host composition and later integrated
performance acceptance remain outstanding.

Verification after the extractor lifecycle fix: `pwsh -NoProfile -File
tools/test/run_native_tests.ps1` passed **225/225**; Python reference tests
passed **56/56**; architecture tests passed **19/19**; focused Unity EditMode
gate tests passed **9/9** and `debug_get_errors` returned **0**. The normal
`pwsh -NoProfile -File tools/package/build_live_native.ps1 -Platform Android
-AndroidApiLevel 26` build passed; `tools/test/verify_android_native.py`
confirmed ELF64 ARM64, API 26, and 1,810 resolved native imports for
`build/android-live/bin/Release/libhumanvision.so` (SHA-256
`b7509141e314c92ad83df8e29c47380433516df5e6f2196cc45064e50bede8ac`).
The gate-only diagnostic string is absent from the normal binary;
`tools/maintenance/check_architecture_boundaries.py` and `git diff --check`
passed. The temporary verification command first pointed at the wrong
`build/android-live/runtime/` path; rerunning against the actual
`build/android-live/bin/Release/` artifact passed.
Independent full-diff SPEC and code-quality reviews passed. The latter
identified the active-RenderTexture teardown warning; the focused cleanup
was reviewed, rebuilt, and passed the final device rerun above.

## Task 4 development chronology (earlier failures below were resolved)

The detector-only V3 `prepare_image` now records an AHB import and GPU
preprocess/packing into one persistent 320×320 RGB FP16 pack1 ncnn `VkMat`.
The GPU command completes before the detector yields its AHB role; the current
observation can retain the AHB for pose and release the final role separately.
The generation-bound one-shot token then allows `run_prepared` to infer from
the detached tensor after AHB retirement. Busy/stale tokens and unproved GPU
completion fail closed; no ORT fallback, source-pixel CPU readback, or
per-frame AHB/import-pipeline creation was added. This is **not yet a Task 4
pass**: device-side source-to-prepared tensor parity and AHB lifecycle
evidence remain outstanding.

The fake-bridge test was run RED as four failing runtime assertions after an
initial compile RED, then GREEN (4/4) after implementation. The observable
test records GPU-copy proof, detector role handoff, final pose role/AHB
retirement, and a detached extractor-input read in order. V3 registration
tests passed 3/3; `pwsh -NoProfile -File tools/test/run_native_tests.ps1`
passed 220/220 before independent review. The review found that a direct
destructor could release Vulkan/AHB resources despite unproved GPU completion.
The new lifetime-policy tests were first 2/5 failing runtime assertions with
a temporary false implementation, then 5/5 passing; logs are preserved in
ignored `out/rev3-task4-evidence/destructor-{assertion-red,green}.log`.
The Android session now deliberately retains all dependent ncnn/Vulkan/AHB
allocations and its GPU-instance lease for process lifetime if completion is
uncertain. The destructor also rechecks after its final-role release, which
can itself fail; a source-level Android regression was RED then GREEN with
logs under the same ignored evidence directory. After combined repairs, full
native passed **224/224**, reference tests **55/55**, architecture tests
**19/19**, architecture guard and `git diff --check` passed. The gate-only
Unity source-lifetime regression was RED against HEAD and GREEN on the
terminal-aware C# script; ignored logs are under `out/rev3-task4-evidence/`.
Physical device validation is still pending.
Android ARM64/API26 `humanvision` with the development GPU
gate enabled built; `.venv-reference/Scripts/python.exe
tools/test/verify_android_native.py` passed ELF/API and 1813 dependency
imports (latest combined gate binary SHA-256
`16b6a489fae28b2c6c05fcd36b3c1060433be704d266d1cbe974293d79bfd098`).
The architecture guard and `git diff --check` passed.
The ordinary (non-gate) Android ARM64/API26 build also passed ELF/API audit
(1810 imports, latest SHA-256
`b7509141e314c92ad83df8e29c47380433516df5e6f2196cc45064e50bede8ac`);
the gate-only tensor download and gate entry point are absent from this
binary. Task 5 has not composed the V3 ncnn session into the runtime host;
the development gate is required to exercise Task 4 on device. The ordinary
binary includes the reviewed bridge terminal-state correction, so its bytes
no longer match the Task 3 baseline.

The isolated Prepared Gate uses a 320×320 four-quadrant RGBA fixture pinned to
SHA-256 `3e1edfd04bd3abd1b260cc67b07b781e365a85559365032185cd8ec72545ce74`.
It performs a **development-build-only** download of the small detached
320×320×3 tensor and requires its FP16 channel-major SHA-256 to match the
independently calculated
`9e598ea5d37ebe348bd8235c412d404d62ceb78018dfdfb942a88a26ad118d19`;
the production binary omits this diagnostic. The gate requires a real V3
prepare, source role yield, same-source second role, final AHB retirement,
then `run_prepared`; it snapshots and compares direct/prepared model outputs.
It logs fixture, manifest and detector-file hashes, actual AHB format/usage/
features, copy path, and generation. These are **unexecuted device checks**.
`tools/test/generate_prepared_gate_golden.py` independently reproduces the
reference from the tracked detector contract, validates local ModelPack
param/bin bytes when present, and writes the checked
`docs/validation/PREPARED_DETECTOR_INPUT_GOLDEN.json`; its focused Python
test passed. This reference is separate from the ncnn output comparison.

Independent review found two further fault/lifetime issues: bridge
quarantine already retains its owned AHB/Vulkan resources, but an Initialize
waiting on an active lease could reopen a new generation after quarantine;
also Unity could destroy its source texture after the native gate terminates
with unknown GPU completion. The bridge now keeps terminal state sticky,
rejects new generation admission, and exposes a gate-only source-retention
query. C# checks it before and after worker join and retains Unity textures
and the command buffer for process lifetime on terminal failure. The focused
bridge/ring/adapter suite passed **78/78** after RED tests. The independent
Task 4 **SPEC and QUALITY code-level reviews passed**; device proof remains
pending, so Task 4 is not complete. ncnn's small detector-output
`record_download` also creates bounded temporary allocations per keyframe.
Source restart while an active prepared job is pending has not yet been
demonstrated on-device.
The development gate now scripts three generations: full V3 parity; a second
generation with an admitted prepared token and retired source AHB, where Unity
requests restart and the worker drains the detector job before rebuilding;
then full V3 parity after rejecting the old generation's token. This validates
restart request overlapping an outstanding prepared job, **not** a Vulkan
graph hot-switch during execution. The gate-only `End` waits for the worker;
the production Unity main/render thread must never acquire this synchronous
behavior. None of this three-generation evidence exists until a fresh APK
runs on the device.
The readback scope is exactly two `record_download` calls per admitted
detector keyframe (`cls` at most 8,400 logical bytes, `bbox` at most 33,600),
never source pixels or a per-pose-frame transfer. ncnn internally allocates
temporary staging for each call; cached vector capacity does not remove those
allocations. A gate-only counter now asserts/logs two calls per prepared job.
This bounded ncnn output work is a Task 7 allocation-pressure/timing risk,
not a Task 4 input-cache hard blocker. The detector hot path is **not**
claimed allocation-free.

`pwsh -NoProfile -File tools/test/build_android_gpu_bridge_gate.ps1 -Prepared
-Unity 'D:/Developer/2021.3.45f1/Editor/Unity-verified.exe'` staged the native
closure but could not build an APK. Unity batch exited 1 before project load:
its Licensing Client reported signature validation error Code 10, an invalid
ULF digital signature and no cached entitlement (`No valid Unity Editor license
found`). The default Unity.exe was also independently found to have a
HashMismatch signature and cannot launch normally. No licensing/security
settings were changed, and no old APK is being treated as Task 4 evidence.
Once a valid Unity editor/license is available, rebuild this gate, inspect
the current device's AHB format/usage/features and sync-fd ownership, and
require all three scripted generations and tensor/model parity before final
device signoff and a separate Task 4 commit. Task 5 is not
started.

The user authorized the already-open Unity test project at
`E:/UnityProject/Human-Vision-SDK-Test` for interactive validation. Its
Unity 2021.3.45f1 Editor was available through UnitySkills, so the SDK
assets, pinned prepared-gate detector/model contract, and Android ARM64
native dependency closure were imported there. The focused EditMode class
`HumanVision.Tests.HumanVisionAndroidGpuGateBuildTests` passed **8/8** via
`test_run_by_name`; `debug_get_errors` returned **0** after the final build.
The interactive menu
`HumanVision/Android/Build PREPARED Detector Gate (Development APK)` built
`E:/UnityProject/Human-Vision-SDK-Test/Builds/humanvision-prepared-gate.apk`
(57,786,149 bytes, SHA-256
`cc5c58cf68ee7edf4ca60c14063f29775871fc1bc19a9f9edb6439cda3bc7031`).
`aapt dump badging` confirms its separate package
`com.blazetc.humanvision.preparedgate`, API 26, and ARM64. `pwsh -NoProfile
-File tools/test/verify_android_gpu_bridge_gate_libs.ps1 -Mode Verify
-ApkPath E:/UnityProject/Human-Vision-SDK-Test/Builds/humanvision-prepared-gate.apk`
verified all seven required ARM64 native libraries. The original
`SampleScene` remained active and clean. Interactive settings before/after
matched in Editor logs; the serialized ProjectSettings file also retained
the user's original product name, Android application ID, and API level
after the build. This required adding `File/Save Project` and a disk-field
assertion to the gate-only restoration path after a live first-build
regression exposed Unity's deferred ProjectSettings serialization.
Independent static review passed the repair, while its failure path has
not been exercised in Unity. The APK has **not** been installed or run on
the Snapdragon 888. This build is a fixed-input detector/AHB gate and
intentionally does not emit a skeleton. The physical parity, AHB feature,
sync-fd, and three-generation restart checks in Task 4 remain open; Task 4
is not complete and Task 5 must not begin.

The user then authorized direct ADB installation on OnePlus 9 Pro LE2120
(Snapdragon 888, Android API 34, serial `e7c07019`). The independent package
`com.blazetc.humanvision.preparedgate` installed and launched. The first
device run reached Vulkan/AHB import: the target reported AHB Vulkan format
37, image usage 151, format features 1047939, and a supported blit path;
Unity and ncnn physical-device UUIDs matched. The gate failed its first
full-tensor hash (`e5475a...` versus the initial `fd1e68...` reference).
The device's six samples isolated texture-edge mixing and one-ULP FP16
conversion differences. The gate fixture was changed to Point/Clamp
sampling; its focused Unity tests passed **9/9** and independent review
passed. The next device run produced exactly the independently calculated
full-tensor RTZ hash `9e598ea5...`, separating the texture problem from the
offline reference's nearest-even conversion. The reference generator now
models the observed Snapdragon/ncnn FP16 conversion without weakening the
exact whole-tensor comparison; reference tests passed **56/56**, native
**224/224**, architecture **19/19**, and independent review passed. This
rounding result is device evidence, not a claim about every Android GPU.

After rebuilding Android ARM64/API26 native (`libhumanvision.so` SHA-256
`fc286d8eb06d7ee7ed474c2f5309694d430b69db03117d9f3979e8ec200837de`,
ELF/dependency audit passed 1813 imports), staging all seven native libraries,
and building the current gate APK (SHA-256
`8facd05f7c5f0fc7d536c8c6629b7ce1d457847df6d4b1025dc00c920e577c87`),
the next Snapdragon run passed the strict tensor-hash stage and reached the
same-AHB detector role. It then failed with `ncnn model rejected explicit
input tensor`. Inspection of pinned ncnn found the cause: `DeliverInput()`
calls `Extractor::clear()` before input; ncnn's `clear()` empties its blob
vectors, and `input(index, VkMat)` rejects the now-empty extractor. A reusable
pristine-extractor reset with a RED regression is being implemented. Raw
per-run logcat and device evidence are ignored under
`out/rev3-task4-evidence/`. No source-to-detector output parity or
three-generation restart PASS has yet been observed. Task 4 remains open.

# Android Vulkan/ncnn — Revision 3 Task 3 V3 prepared-input ABI complete (2026-09-26)

Independent Task 3 SPEC/QUALITY review requested four fixes. A V3 prepared
output with only a 16-byte declared extent or wrong version is now rejected
before any write/callback; `HV_GpuBackendApiV2` declares 48 bytes and
registration checks that extent before reading `prepared`; a failed prepare
advances the token watermark even when discard succeeds; and all V3 callbacks
on one lease are serialized. The four new regression scenarios and the host
table assertion were observed RED as **5/12 failed** with temporary old
behavior. The source was restored byte-identically after this reproducible
RED replay (SHA-256 `396eab8b828c6ce713f50936a1b1fd228dc309f7650a6fc46baf46a63a912ca0`).
The revised focused command passed **12/12**; full native passed **215/215**;
V1/V2 `PluginAbi` passed **10/10**. The ARM64/API26 `humanvision` build,
`.venv-reference/Scripts/python.exe tools/test/verify_android_native.py`
(1810 resolved imports; SHA-256
`f53be3799bb16f522f7493eb7c63bbc29ee6355421587146325e804097dbef24`),
architecture guard and `git diff --check` passed. Ignored evidence is under
`out/rev3-task3-evidence/`: `review-red-native-tests.log`,
`review-green-focused-native-tests.log`, `review-green-full-native-tests.log`,
`replay_review_red.py` and matching before/after source SHA files. Independent
Independent SPEC and QUALITY re-review passed after the fixes. This dedicated
Task 3 commit records the additive ABI; Task 4 has not started.

Task 3 adds a separate V3 query, immutable V1/V2 prefix tables, explicit V3
backend registration/selection, V3-only host services, and a generation-bound,
one-shot prepared-token wrapper with strictly increasing token/generation
ordering. It does not yet create a detached ncnn tensor;
that is Task 4. Existing V1/V2 callbacks and layouts were not edited.

The test-first RED command `pwsh -NoProfile -File
tools/test/run_native_tests.ps1 -Filter GpuAbiV3` failed at C1083 because the
new `humanvision_plugin_v3.h` interface did not exist. This was a compile RED,
not a failing runtime assertion. After implementation, the same focused command
passed **5/5**. Review then found that an A→B→A token sequence could reuse
an old token and a failed discard could lose its recovery handle. Two new
runtime tests failed first (**2 failed of 7**) and passed after the fixes
(**7/7**). A further test caught failed prepare followed by failed discard:
one of two new cases was RED before a poisoned lease retained the token for
destruction and rejected any new prepare. The final focused suite is **9/9**.
The initial full native suite passed **208/208**; after the four additional
boundary tests, `pwsh -NoProfile -File tools/test/run_native_tests.ps1`
passed **212/212**; `pwsh -NoProfile -File tools/test/run_native_tests.ps1
-Filter PluginAbi` independently passed **10/10** existing V1/V2 ABI
regressions. The command
`& 'D:/Microsoft Visual Studio/Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'
--build build/android-live --target humanvision --parallel 8` passed for
ARM64/API26. `.venv-reference/Scripts/python.exe
tools/test/verify_android_native.py` passed ELF64 AArch64/API26, ncnn/AHB/Vulkan
symbols and 1810 strong dynamic imports; `libhumanvision.so` SHA-256 is
`042fc1346103a1419700fe5ddc79ecc671f625502cd029fc3463fd67f9beabd6`.
`.venv-reference/Scripts/python.exe
tools/maintenance/check_architecture_boundaries.py` and `git diff --check`
passed. Device performance and the 30 fresh observation FPS gate remain
unmeasured. The 208/208 and 212/212 runs above preceded the review repair;
the final 215/215 and independent review results are recorded at the top of
this section. Task 4 begins only after this separate Task 3 commit.

# Android Vulkan/ncnn — Revision 3 Task 2 model eligibility complete (2026-09-26)

The first ScaleNorm `ReduceL2` conversion now passes all four strict Body26
Snapdragon 888 golden cases: full body, clipped person, mirrored and rotated.
Each case ran twice with an explicit GPU `VkMat` FP16 pack4 input, FP32
arithmetic and subgroup disabled; this result is byte-identical to the
earlier host `Mat` golden. The formal ModelPack gate rejects Mat-only evidence
and verifies all eight Vulkan audit logs, input hashes and small FP32 output
hashes. Both the Mat-only and rehashed audit/coverage/output tamper tests were
observed RED then GREEN after the gate change. The strict route record SHA-256
is `5bed3e57394d9848e8e4479eeca6c7eb8e7e8967f1bff5247a8e04dd6eed73c7`;
the local-only ModelPack manifest SHA-256 is
`0d0d096f9f6ac98eecf41a034795051a0916688cbf96a1a520f20ce28f6c44aa`.
All valid-joint masks match; normalized distance P95 is at most 0.002781413
(required ≤0.01), distance max at most 0.003933497 (required ≤0.03), and
confidence P95 at most 0.006584597 (required ≤0.02). All eight pose runs use
166/166 Vulkan-supported layers with FP16 pack4 input/storage and FP32
arithmetic; repeated SimCC output is byte-identical. The detector's four-image,
eight-output Vulkan regression remains byte-identical. The official export,
conversion and formal Android runner reproduced the accepted pose golden index
SHA-256 `71738a5d47b7a8a30e371dcd941a7ce8eedd86f1036be377a6a86926230b4312`.

The ignored local schema-2 `precision-t-26-ncnn-fp16` ModelPack resolves with
both roles and rejects altered hashes, paths and backend options. The
`android-ncnn-vulkan` Profile bytes are unchanged. The production Android
backend applies role-specific ncnn options before loading each model. The
audited 0002 subgroup-option patch was prepared twice from the pinned archive;
both ARM64/API26 runs succeeded. An Android `humanvision` build and ELF audit
passed; built `libhumanvision.so` SHA-256 is
`405555238bc27e931900611aed86b11d49f5dcf55adbbcd3d4e81203da1953b0`.

Verification commands/results: `.venv-reference/Scripts/python.exe -m unittest
discover -s tests/reference -v` **54/54 PASS**;
`pwsh -NoProfile -File tools/test/run_native_tests.ps1` **203/203 PASS**;
`.venv-reference/Scripts/python.exe -m unittest discover -s tests/architecture -v`
**17/17 PASS**;
`.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`
**PASS**; `pwsh -NoProfile -File tools/setup/prepare_ncnn_android.ps1 -Abi
arm64-v8a -ApiLevel 26 -Jobs 8` **PASS twice**;
`& 'D:/Microsoft Visual Studio/Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'
--build build/android-live --target humanvision --parallel 8` **PASS**;
`.venv-reference/Scripts/python.exe tools/test/verify_android_native.py`
**PASS** (ELF64 AArch64 API26, ncnn/AHB/Vulkan symbols and 1810 imports resolved);
`git diff --check` **PASS**. Exact model inputs/outputs, RED/GREEN evidence,
hashes and reproduction commands are in
`docs/validation/RTMPOSE_NCNN_CONVERSION_GATE.md` and ignored
`out/c3-local-runtime/first-norm-reducel2/` (conversion and RED/GREEN) plus
`out/c3-local-runtime/strict-vkmat/` (accepted GPU-input replay and pack).

Independent Task 2 SPEC and QUALITY reviews passed after the strict VkMat
four-case replay and pack-evidence repair. This dedicated Task 2 commit records
model eligibility; Task 3 has not started. Model eligibility is not integrated 30 fresh
observation FPS or physical user acceptance. The pack is local-evaluation-only;
trained-weight redistribution is not approved. No Release, main merge or push.

# Android Vulkan/ncnn — Revision 3 Task 2 non-subgroup gate still blocked (2026-09-25)

The single audited option-aware subgroup-macro candidate fixes the isolated
Reduction (26/26 exact) and Gemm (676/676 exact) tests; real Gemm replay also
passes FP16 tolerance. Full Body26 golden passes 3/4 cases. All four valid
masks and coordinate-distance gates pass, but mirrored confidence P95 error
**0.041543197632 exceeds 0.02**. Eight runs audited 169/169 Vulkan layers;
repeat tensors match byte-for-byte. Four-image detector regression passes
all eight pinned output hashes with 316/316 Vulkan layers. These are
correctness diagnostics, not integrated 30-FPS or hardware acceptance.

Task 2 remains **BLOCKED**; no ModelPack promotion or Task 3. The bounded
attempt stopped without changing shaders, weights or thresholds. Per-joint
mirrored confidence/top-peak evidence confirms identical crop bytes and
inverse-affine transforms but does not identify the remaining cause.
Candidate sources, binaries, libraries and raw results are preserved under
ignored `out/c3-local-runtime/non-subgroup/`; experimental tracked changes
were removed. Baseline ncnn source/provenance and audited AHB0001 were restored,
and `pwsh -NoProfile -File tools/setup/prepare_ncnn_android.ps1` passed.

Fresh `.venv-reference/Scripts/python.exe out/c3-local-runtime/non-subgroup/verify_evidence.py`
verified 139 retained artifacts plus 12 external hashes and expected gate
outcomes. `.venv-reference/Scripts/python.exe -m unittest discover -s tests/reference -v`
passed **46/46**; architecture boundaries and `git diff --check` passed.
Exact RED/GREEN, all-four-case results, timing limits, hashes and replay/build
commands are in [`RTMPOSE_NCNN_CONVERSION_GATE.md`](validation/RTMPOSE_NCNN_CONVERSION_GATE.md).
This is documentation-only failure evidence, not Task 2 completion.

---

# Android Vulkan/ncnn - Revision 3 Task 2 Reduction workaround fails full golden (2026-09-25)

One bounded audited shader workaround selected ncnn Reduction's existing
shared-memory tree. Actual Snapdragon 888 width256 SUM was RED on all 26 rows
(`64+r` instead of `960+4r`), then GREEN with exact results; real layer128
replay also passed FP16 tolerance. The unchanged padded Body26 graph audited
169/169 Vulkan-supported layers, but all four strict pose cases failed valid
masks (reference/device 25/19, 20/16, 25/18, 25/11). Full-body normalized joint
distance P95 is 0.413909 against 0.01. Detector regression passed: all eight
four-image outputs match the pinned golden byte-for-byte. A reused 191-blob
sweep localizes the next catastrophic relative discrepancy to layer154
`Gemm /gau/MatMul_output_0` (P95 absolute 0.228347, correlation 0.435991);
its cause remains unproven. No second patch was attempted.

Task 2 remains **BLOCKED**; no ModelPack promotion or Task 3 work. Experimental
patch/provenance/runner sources and raw outputs remain ignored under
`out/c3-local-runtime/reduction-workaround/`, after restoration of the tracked
implementation. Original ncnn source/provenance were restored and baseline
`pwsh -NoProfile -File tools/setup/prepare_ncnn_android.ps1` passed. This is
failure evidence only. Fresh evidence verification passed 484 artifact hashes;
`.venv-reference/Scripts/python.exe -m unittest discover -s tests/reference -v`
passed 46/46; architecture boundaries and `git diff --check` passed.
Exact commands, all four numerical/timing results,
source/build hashes and replay mapping are in
[`RTMPOSE_NCNN_CONVERSION_GATE.md`](validation/RTMPOSE_NCNN_CONVERSION_GATE.md).

---

# Android Vulkan/ncnn — Revision 3 Task 2 layer localization (2026-09-25)

The approved follow-up's pinned padded graph and crop received one diagnostic
CPU/Adreno 660 intermediate sweep, with FP16 pack4 Vulkan input/storage and
FP32 arithmetic. All 191 blobs matched by logical shape after FP32 pack1
extraction. The first catastrophic relative and semantic mismatch is layer 129
`/gau/ln/ReduceSum_output_0`: CPU/Vulkan P95 absolute error `0.796001`,
correlation `-0.240461`; layer 128's P95 was `0.00007758`. On all 26 rows,
the GPU output matches the first 64 of 256 input elements, indicating lost
subgroup contributions in ncnn's Vulkan Reduction shader path. The exact
driver/compiler cause and a fix remain unverified. Task 2 stays **BLOCKED**;
no ModelPack promotion or Task 3 work occurred. Exact SHA-256 and replay
steps are in `docs/validation/RTMPOSE_NCNN_CONVERSION_GATE.md`.

---

# Android Vulkan/ncnn — Revision 3 Task 2 combined precision gate blocked (2026-09-25)

The one approved follow-up used the pinned 4-channel zero-padded Body26 first
Conv with FP16 pack4 input and packed/storage, while setting
`use_fp16_arithmetic=false`. On the OnePlus 9 Pro / Snapdragon 888, the runner
audited **169/169 Vulkan-supported layers** and logged the requested option
tuple `1/1/1/0` plus 16-bit pack4 input. The full-body crop's SimCC X/Y are
finite, but versus PyTorch their P95 absolute errors are `33.3674/44.8435`;
argmax agreement is `1/26` and `0/26`. Exact inverse-affine Body26 comparison
has a valid-mask mismatch (`25` reference joints versus `9` candidate), so
the first of the required four cases fails. The remaining cases were not run.
The formal ONNX-based harness additionally cannot load MMDeploy's custom
`AdaptiveAvgPool2d`; a direct device run and same-crop PyTorch comparison
established the failure. Commands, raw hashes and exact ignored-source restore
mapping are in [`RTMPOSE_NCNN_CONVERSION_GATE.md`](validation/RTMPOSE_NCNN_CONVERSION_GATE.md).
Task 2 remains **BLOCKED**; no ModelPack promotion or Task 2 implementation
was made. Task 3 remains closed.

---

# Android Vulkan/ncnn — Revision 3 Task 2 first-Conv padding gate blocked (2026-09-25)

One hash-pinned official ONNX transform padded the first Body26 convolution
from 12×3×3×3 to 12×4×3×3 with an exactly zero fourth input plane. The pinned
MMDeploy converter and ncnn optimizer accepted it; the shape-only Vulkan
finalizer retained 169/169 Vulkan-supported layers. On the same crop, original
versus padded ncnn CPU final SimCC differs by at most 0.0000051. The real
Snapdragon 888 FP16 pack4 first Conv now matches the original CPU result with
P95 absolute error 0.00605, but final SimCC X and Y are each entirely NaN.
The first full-body case therefore fails and the required four-case golden
cannot pass. Task 2 remains **BLOCKED**; no schema-2 ModelPack was promoted.
Exact commands, hashes and raw log paths are in
[`RTMPOSE_NCNN_CONVERSION_GATE.md`](validation/RTMPOSE_NCNN_CONVERSION_GATE.md).

---

# Android Vulkan/ncnn — Revision 3 Task 2 official-path failure evidence (2026-09-25)

The pinned MMDeploy ncnn FP16 static RTMPose-t Body26 preset and its modified
converter produced a 169-layer graph. After each of its seven `ExpandDims` and
five `Squeeze` boundaries was proven shape- and value-equivalent on this fixed
graph, a hash-pinned finalizer replaced those CPU-only operators with Vulkan
`Reshape`. The Snapdragon 888 runtime audit then passed **169/169 Vulkan
layers**. Pinned ncnn CPU final SimCC matched PyTorch closely (X/Y P95 absolute
error `0.001402/0.001529`), but the real first GPU golden case failed: explicit
GPU FP16 pack4 input yielded X/Y P95 error `17.4789/19.9902` and 0/26 argmax
agreement on each axis. FP32 pack1 input matched CPU at the first Conv (P95
`0.00605`) yet ended in all-NaN SimCC. GPU-uploaded FP16 pack4 reproduced the
manual pack4 route byte-for-byte, diverging at the first Conv (P95 `6.9510`).
The pack4 Conv mismatch's exact cause is unresolved. The next architecture
decision must provide a GPU FP16 pack4 path with first-Conv and final SimCC
parity before repeating the four-case golden. Task 2 remains **BLOCKED**; no
ModelPack is eligible, no Task 2 completion is claimed, and Task 3 is closed.
Commands, hashes and preserved diagnostics are in
[`RTMPOSE_NCNN_CONVERSION_GATE.md`](validation/RTMPOSE_NCNN_CONVERSION_GATE.md).

---

# Android Vulkan/ncnn — Revision 3 Task 2 blocked pose conversion (2026-09-25)

Task 2 remains **BLOCKED**. The official RTMPose-t Body26 static ncnn graph
failed the Snapdragon 888 pose golden in three bounded conversion/precision
attempts. Its ExpandDims/Squeeze layers also violate the no-CPU-fallback gate.
The experimental sources and raw outputs remain ignored under
`out/c3-local-runtime/`; no eligible ModelPack or Task 2 completion commit
exists. This status records failure evidence only. Commands, model/tool hashes,
device results and the narrower next gate are in
[`RTMPOSE_NCNN_CONVERSION_GATE.md`](validation/RTMPOSE_NCNN_CONVERSION_GATE.md).
Task 3 remains closed.

---

# Android Vulkan/ncnn — Revision 3 Task 1 local RTMDet eligibility (2026-09-25)

Revision 3 Task 1 reproduces the RTMDet Nano detector as a strict **local
evaluation** candidate under `out/c2-local-detector/`; no production detector
or integrated performance pass is claimed. The approved Revision 3 cadence
design permits this eligibility gate before RTMPose packaging. The prior
every-frame complete-detector P95 values remain failures. Task 2 and later
work wait for Task 1 review and commit; no main merge or Release is authorized.

Tests started RED: the new reference test failed with
`ModuleNotFoundError: tools.models.ncnn.finalize_rtmdet_eval` before the
finalizer existed. The first native contract-only filter passed because
generic `InputContract` already admitted FP16 pack1. Review then required an
extractor-delivery regression: with a forwarding-only handoff, the focused
test failed because pack4 and FP32 tensors reached the fake extractor; after
the shared handoff checked `c=3`, `elempack=1`, `elembits=16`, it passed. The
Android session calls that same handoff for both first and repeated roles.

Fresh commands/results:

- `.venv-reference/Scripts/python.exe -m unittest discover -s tests/reference -p test_rtmdet_eval.py -v`: **5/5 PASS**.
- `.venv-reference/Scripts/python.exe -m unittest discover -s tests/reference -v`: **46/46 PASS**.
- `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter NcnnDetectorPack1Input.ExtractorReceivesOnlyThreeChannelFp16Pack1`: **RED 1/1 failed** before validation, **GREEN 1/1 passed** after validation.
- `pwsh -NoProfile -File tools/test/run_native_tests.ps1`: **198/198 PASS** after review fix.
- `.venv-reference/Scripts/python.exe -m tools.models.ncnn.diagnose_c2_failure -v`: **4/4 PASS**, including four-image real golden.
- `.venv-reference/Scripts/python.exe -m tools.models.ncnn.audit_ncnn_graph --manifest out/c2-local-detector/model.json --param out/c2-local-detector/model.param --onnx out/c2-detector/rtmdet-nano.onnx --checkpoint out/c1-source-cache/rtmdet_nano_8xb32-100e_coco-obj365-person-05d8511e.pth --bin out/c2-local-detector/model.bin --fixture out/c2-detector/golden/official/image.png --onnx2ncnn out/c2-onnx2ncnn-build/onnx/Release/onnx2ncnn.exe --ncnnoptimize out/c2-ncnn-host/ncnn-20260526-windows-vs2022/x64/bin/ncnnoptimize.exe`: **PASS**, 316-layer static graph.
- `pwsh -NoProfile -File tools/package/build_live_native.ps1 -Platform Android -AndroidApiLevel 26`: **PASS**.
- `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`: **PASS**.
- Snapdragon 888 four-image rerun: **316/316 Vulkan-supported layers**, FP16 pack1 input, all eight `cls`/`bbox` tensors byte-identical to C2 golden; `out/` only.

Exact reproduction commands and asset hashes are in
`docs/validation/RTMDET_NCNN_CONVERSION_GATE.md`. Task 1 implementation is
complete for local eligibility; independent task review controls the next
task transition.

---

# Android Vulkan/ncnn — Milestone C Task C2 bounded detector search exhausted (2026-09-25)

The user approved Revision 3 on 2026-09-25. It proposes bounded detector
keyframes with current-frame pose inference while retaining the 30 fresh
complete observation frames/s hard target. The revised Milestone C plan is
`docs/superpowers/plans/2026-09-25-android-ncnn-topdown-cadence-revision-3.md`.
The revised plan was subsequently approved for ordered Task 1 execution.
The failed every-frame C2 result below remains historical evidence rather
than a passed detector. Task 2 awaits independent Task 1 review.

The user-approved C2 extension has evaluated its maximum of two additional
detector candidates after RTMDet Nano and NanoDet-Plus-m 320 failed. PP-PicoDet-XS
320 COCO's person-score and DFL graph plus necessary output downloads measured
**42.0377/42.8649/43.2690 ms P95** across three warmed 100-frame runs.
Original MobileNet-SSD VOC 300's optimized graph plus necessary output downloads
measured **51.8276/36.1623/46.6351 ms P95** across three warmed 100-frame runs.
These are **lower bounds** on complete detector latency: they exclude host
decode and NMS. Every run exceeds the **33.33 ms** TopDown frame period before
pose, bridge, and tracking. Both candidates stopped at the early performance
exit; neither passed four-image golden parity or the strict runtime no-CPU-
fallback gate. Source, hashes, build recipes, raw logs, and limitations are in
`docs/validation/RTMDET_NCNN_CONVERSION_GATE.md`.

The finite C2 search is exhausted. No production detector ModelPack asset was
selected. **C3 remains unauthorized**; further work requires a new user design
decision. The earlier C2 authorization and prescribed-path results remain below
as historical evidence.

---

# Android Vulkan/ncnn — Milestone C Task C2 prescribed paths failed (2026-09-25)

Task C2 exhausted the two approved detector paths on the authorized OnePlus 9
Pro / Snapdragon 888. RTMDet Nano passed its real four-image ONNX/ncnn Vulkan
golden gate, but complete warmed detector P95 (pre-uploaded FP16 input through
graph, required FP32 output downloads, and host decode/NMS) was
**38.7561/39.6981/39.3521 ms** across three 100-frame runs. The approved
official NanoDet-Plus-m 320 substitution also failed: after fixed person/DFL
GPU output crop, its complete P95 was **48.2666/49.5960/49.0909 ms**.
Both exceed the **33.33 ms** TopDown frame period. The selected production
detector ModelPack is empty; no detector is accepted. See
`docs/validation/RTMDET_NCNN_CONVERSION_GATE.md` for source, hashes, golden,
raw logs, and exit evidence. This result triggered the bounded candidate
search authorized above. **C3 is not authorized.** No merge or release is
authorized.
After the failure diagnostic was moved out of default test discovery,
`python -m unittest discover -s tests/reference -q` passed **41/41**;
`python -m tools.models.ncnn.diagnose_c2_failure -q` passed **4/4** against
the ignored local evidence, including raw-to-JSON binding, both models'
hashed failure logs, and converter executable hashes. Controlled missing
evidence and forged converter runs failed as required.
Architecture boundaries and `git diff --check` passed. These are evidence
checks for the impasse, not a C2 detector acceptance.

---

# Android Vulkan/ncnn — Milestone C Task C1 model-conversion gates complete (2026-09-25)

Task C1 adds pinned checkpoint/source/ONNX/ncnn-tool hashes, fixed RGB and
role-specific FP16 packing contracts, static ONNX/ncnn graph audits, and model-bound detector
and Body26 SimCC golden comparisons. The Android NCNN profile now declares a
person score threshold of `0.35`, matching the existing TopDown runtime and
reference exporter; detector golden comparisons cannot override it. Tests
were added before implementation and failed as expected, including adversarial
fixtures for forged manifests, changed model assets, disconnected outputs,
external ONNX weights, invalid pose crops, and missed detections.

Fresh C1 verification: `.venv-reference/Scripts/python.exe -m unittest discover -s tests/reference -p test_ncnn_model_contract.py -v` **30/30 PASS**; the full
`tests/reference` suite passed **41/41**;
`.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`
**PASS**; `git diff --check` **PASS**. PowerShell converter parsing and Python
compilation checks passed. Independent task review found **SPEC APPROVED** and
**QUALITY APPROVED** after the threshold binding fix. The Revision 2 design
requires that profile binding, so C1 adds one profile field beyond the plan's
initial file list; C3 must use that field in the GPU pipeline and regenerate
golden provenance after its final profile/model-pack update.

No RTMDet Nano or RTMPose ncnn graph has yet passed conversion, golden parity,
or Snapdragon 888 inference. Task C2 (time-boxed RTMDet Nano conversion) is
next; Milestone C and the 30 fresh complete observation frames/s acceptance
remain open. Main merge and Release remain prohibited until final physical
acceptance.

---

# Android Vulkan/ncnn — B7 Snapdragon 888 gate accepted; Milestone B complete (2026-09-25)

Authority: Revision 2 design and the ordered implementation plan. The user
enabled USB debugging and authorized direct device collection. B7 ran the
existing `HumanVisionCameraDemo` GPU gate on a OnePlus 9 Pro `LE2120`
(Android 14, SM8350 Snapdragon 888, Adreno 660 Vulkan 1.1.0
`[512.530.0]`). Tested code commit:
`147ed1d5d0f1c9eab3e18145a0b8077e80e405f6`. The Development/IL2CPP
ARM64 API 26/Vulkan gate APK is
`out/android-gpu-gate-runtime/humanvision-gpu-bridge-gate.apk`, SHA-256
`42de1691606e76e99aec8db75ece8ca7ec20c3ead1c54cea6ac068610fef88ce`.

The accepted collection command was:

```powershell
pwsh -NoProfile -File tools/test/collect_android_gpu_bridge_gate.ps1 -DurationMinutes 10 -OutputPath out/device-gates/milestone-b -Serial e7c07019
```

`out/device-gates/milestone-b/report.json` reports
`PASS_CANDIDATE_REQUIRES_USER_REVIEW`: 23/23 checks passed over 10.003 minutes.
Raw `logcat.txt` inspection confirmed 2,136 gate statuses, zero nonempty
status errors or native/Unity fatals, six complete source-generation probe
blocks, maximum status gap 7.678 s, and final
submitted/imported/converted `11992/11991/11991`. Final `noSlot=6` and
`generationDrops=14` are recorded, not hidden. Portrait, left landscape
(Unity `Landscape` alias), right landscape, pause/resume, focus loss/return,
and camera restart all appeared with recovery and renewed GPU progress.
Actual AHB format `1`, usage `0x100`, features `0xFFD83` supported selected
blit path `1`; ncnn imported a sampled/read-only image (usage `4`). Unity and
ncnn device/driver UUIDs matched exactly. The color-attachment candidate was
not allocated after blit passed, per the approved probe strategy.

The first ten-minute run is retained at `out/device-gates/failed-slot-busy/`.
It failed two analyzer checks after transient ring slot-publication contention
caused a path-zero status with `Unity Vulkan slot transition/publication is
pending recovery`. Commit `147ed1d` repaired the race; the rerun passed.

Fresh Milestone B host verification commands and results:

- `pwsh -NoProfile -File tools/test/run_native_tests.ps1`: **196/196 PASS**.
- `$env:__COMPAT_LAYER='RunAsInvoker'; pwsh -NoProfile -File tools/test/run_unity040_tests.ps1 -Unity 'D:/Developer/2021.3.45f1/Editor/Unity.exe'`: **75/75 EditMode PASS**.
- `pwsh -NoProfile -File tools/test/test_android_gpu_bridge_gate_analysis.ps1`: **37/37 PASS**.
- `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`: **PASS**.
- `$env:__COMPAT_LAYER='RunAsInvoker'; pwsh -NoProfile -File tools/test/build_android_gpu_bridge_gate.ps1 -ProjectPath unity/HumanVisionDemo`: **PASS**; APK and recursive seven-library closure verified, with the SHA-256 above.
- `pwsh -NoProfile -File tools/test/collect_android_gpu_bridge_gate.ps1 -DurationMinutes 10 -OutputPath out/device-gates/milestone-b -DryRun`: **PASS** before physical collection.

The B7/Milestone B GPU Bridge engineering gate is accepted; evidence and
limitations are recorded in
[ANDROID_NCNN_VULKAN_AHB_GATE.md](validation/ANDROID_NCNN_VULKAN_AHB_GATE.md).
This test-only gate has no detector, pose model, skeleton output, or production
ModelPack. Milestone C (RTMDet Nano then RTMPose TopDown) is next and has not
started. RTMO remains Milestone D. The production 30 fresh complete
observation frames/s and final user physical acceptance remain open. Do not
merge main or publish a Release before that final acceptance.

---

# Android Vulkan/ncnn — B7 probe evidence bound to each source generation (2026-09-25)

B7 review found a second false pass: after camera restart, Unity reset its
last-probe cache while the native producer retained the previous generation's
diagnostic. A pending status could therefore log stale probe lines, and the
collector accepted one global candidate block for the entire ten-minute run.
The old analyzer passed a full-duration fixture with no probe after restart
(expected RED).

Gate probe publication is now tied to the current native source lease token.
Begin/End revoke the old token; only successful measurement/configuration
publishes the new token. Unity labels each rebuild, probe line and status with
the same source generation. The collector requires a complete candidate,
producer, consumer and external-memory probe for every configured generation,
with the matching generation label and timestamps between its rebuild marker
and first configured status. It rejects a missing, stale, early or duplicate
selected-candidate probe. Rejected blit evidence may precede a successful
color-attachment candidate in the same generation.

Fresh host verification:

- `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter 'GateProbeBelongsOnlyToCurrentSourceLease'`: **1/1 PASS**; an old callback token remained invisible after End/Begin, and the new token became visible.
- `pwsh -NoProfile -File tools/test/run_native_tests.ps1`: **194/194 PASS**.
- `$env:__COMPAT_LAYER='RunAsInvoker'; pwsh -NoProfile -File tools/test/run_unity040_tests.ps1 -Unity 'D:/Developer/2021.3.45f1/Editor/Unity.exe'`: **75/75 PASS**.
- `pwsh -NoProfile -File tools/test/test_android_gpu_bridge_gate_analysis.ps1`: **35/35 PASS**.
- `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`: **PASS**.
- `$env:__COMPAT_LAYER='RunAsInvoker'; pwsh -NoProfile -File tools/test/build_android_gpu_bridge_gate.ps1 -ProjectPath unity/HumanVisionDemo`: **PASS**; Android ARM64 API 26 native, Unity Development IL2CPP/Vulkan APK, and seven-library dependency closure. APK SHA-256: `3727263c1e5e87e76a015d95607420b282081ce126e8942fa0ec2e5cd377e70f`.
- `pwsh -NoProfile -File tools/test/collect_android_gpu_bridge_gate.ps1 -DurationMinutes 10 -OutputPath out/device-gates/milestone-b -DryRun`: **PASS**; same APK/hash, no ADB executed.

B7 and Milestone B remain open for the complete physical-device gate and user
acceptance. C/D remain unopened.

---

# Android Vulkan/ncnn — B7 device smoke reached GPU path; status contract repaired (2026-09-25)

The first Snapdragon 888 smoke after APK dependency repair reached the bridge:
the sampled-only blit path selected actual AHB format 1 and usage `0x100`,
Unity/ncnn device and driver UUIDs matched, and imported/converted each rose
from 0 to 1261. It was a short smoke, not the ten-minute lifecycle gate.
Its status lines incorrectly placed successful B2 AHB probe measurements in
`error=`, so the strict collector reported `no_status_error=False` even while
conversion progressed. Replaying `out/device-gates/smoke-preload/logcat.txt`
through the analyzer reproduced that expected failure before the fix.

The development gate now queries producer faults separately from AHB probe
evidence. Every measured candidate line is logged once per source generation
as `HV_GPU_GATE probe ...`; routine status uses `error=<none>`. Native
producer/configuration/bridge and ncnn consumer faults still surface as errors.
The collector accepts transient `result=1/path=0` with zero AHB fields and
UUIDs while initial measurement is pending. A later pending status requires
an explicit source-rebuild marker and recovery to path 1/2 within 30 seconds;
an unmarked fallback or non-pending path zero fails. It validates the selected
nonzero path's actual AHB contract and exact UUIDs. A rejected blit candidate remains in the probe log
when the measured color-attachment candidate succeeds.

Fresh host verification:

- `pwsh -NoProfile -File tools/test/run_native_tests.ps1`: **193/193 PASS**.
- `$env:__COMPAT_LAYER='RunAsInvoker'; pwsh -NoProfile -File tools/test/run_unity040_tests.ps1 -Unity 'D:/Developer/2021.3.45f1/Editor/Unity.exe'`: **75/75 PASS**.
- `pwsh -NoProfile -File tools/test/test_android_gpu_bridge_gate_analysis.ps1`: **32/32 PASS**, including a real Snapdragon 888 smoke excerpt, initial and post-rebuild pending path, unmarked path-zero regression, separate probe, rejected-blit color fallback and erroneous status probe.
- `pwsh -NoProfile -File tools/test/build_android_gpu_bridge_gate.ps1 -ProjectPath unity/HumanVisionDemo`: **PASS**; Android ARM64 API 26 native and Unity Development IL2CPP/Vulkan APK, seven-library dependency closure verified. APK SHA-256: `fb888c1f68a709fe31c042344b05d988b13cdfe26b0588417693e2eceda7f7c2`.
- `pwsh -NoProfile -File tools/test/collect_android_gpu_bridge_gate.ps1 -DurationMinutes 10 -OutputPath out/device-gates/milestone-b -DryRun`: **PASS**, same APK/hash; no ADB command executed.
- `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py` and `git diff --check`: **PASS**.

B7 and Milestone B remain open for the full Snapdragon 888 lifecycle run and
user acceptance. C/D remain unopened.

---

# Android Vulkan/ncnn — B7 APK dependency repair; device acceptance open (2026-09-25)

The first Snapdragon 888 launch reached Android's dynamic loader but failed
before the GPU gate started: `libhumanvision.so` needed `libavformat.so`, which
was absent from the gate APK. A recursive `DT_NEEDED` audit of the Android
ARM64 libraries found seven packaged libraries in the complete closure:
`libhumanvision.so`, `libonnxruntime.so`, `libavformat.so`, `libavcodec.so`,
`libavutil.so`, `libswscale.so`, and `libswresample.so`. All other dependencies
resolve in the Android API 26 NDK sysroot. The old APK failed the new audit
with `Gate APK missing required ARM64 library: libavcodec.so` (expected RED).

The gate build now stages only the closure from the native build and pinned
`out/live-deps` inputs, then verifies each APK entry against its source SHA-256.
Fresh verification: `pwsh -NoProfile -File tools/test/build_android_gpu_bridge_gate.ps1
-ProjectPath unity/HumanVisionDemo` **PASS**; the seven-library APK audit **PASS**.
Rebuilt APK SHA-256:
`5efead83bc8a136e912f73e5d68f29f3a2223e198631d709b5a69346f73691f1`.
This repairs packaging only; B7 and Milestone B remain open pending renewed
physical-device collection and user acceptance. C/D remain unopened.

---

# Android Vulkan/ncnn — B7 collector review round 3; device acceptance open (2026-09-25)

Independent rereview found a collector false pass: an otherwise valid log
with `E Unity: InvalidOperationException: Gate source lease failed` still
returned `PASS_CANDIDATE_REQUIRES_USER_REVIEW` under the prior analyzer. The
submit-exception fixture already returned overall `FAIL` because its `failed:`
text tripped the separate path-contract check, but the fatal-error check
incorrectly passed. New fixtures exposed both gaps. The analyzer now rejects
error-severity Unity lines and explicit gate exception lines even if tagged as
informational; ordinary Unity warning lines remain acceptable. It covers gate
source-lease, submit and startup errors.

- `pwsh -NoProfile -File tools/test/test_android_gpu_bridge_gate_analysis.ps1`: **24/24 PASS** after the fix, including the expected Unity exception/error rejections and harmless-warning pass.
- `pwsh -NoProfile -File tools/test/collect_android_gpu_bridge_gate.ps1 -DurationMinutes 10 -OutputPath out/device-gates/milestone-b -DryRun`: **PASS**, verifies APK SHA-256 `965e95d5d7b1b480b25684191b73255c9deea9a57833d9effa428c5b71aba735`; no ADB command executed.
- Analyzer PowerShell parse and `git diff --check`: **PASS**. This round changes only the analysis script, its fixture and documentation. The round-2 Unity/APK/native build evidence below remains the binary baseline.

B7/Milestone B remain open for user device acceptance; C/D remain unopened.

---

# Android Vulkan/ncnn — B7 collector review round 2; device acceptance open (2026-09-25)

Independent rereview found that the filtered logcat omitted native crash
records, and a ten-minute sleep with only three early status lines could still
produce a pass candidate. The previous `error=` check also accepted a
multiline diagnostic whose first line was empty, and lifecycle recovery did
not require later GPU progress. A new sparse-status fixture first **failed**
against the prior analyzer: it incorrectly returned a pass candidate.

The collector now captures unfiltered `main`, `system` and `crash` buffers.
The gate emits `error=<none>` for clean status or a single-line escaped error.
The analyzer requires timestamped statuses spanning at least 570 seconds,
starting and ending within 30 seconds of the capture bounds, with no gap over
60 seconds. Import and conversion must progress in the final 90 seconds and
after both pause and restart recovery. All checks remain a screen for user
device acceptance, not a device pass.

Fresh verification on this worktree:

- `pwsh -NoProfile -File tools/test/test_android_gpu_bridge_gate_analysis.ps1`: **19/19 PASS**; sparse, missing-tail, long-gap, late-stall, crash-dump, multiline-error and post-recovery-stall fixtures reject.
- `$env:__COMPAT_LAYER='RunAsInvoker'; pwsh -NoProfile -File tools/test/run_unity040_tests.ps1 -Unity 'D:/Developer/2021.3.45f1/Editor/Unity.exe'`: **75/75 EditMode PASS**.
- `pwsh -NoProfile -File tools/test/build_android_gpu_bridge_gate.ps1 -ProjectPath unity/HumanVisionDemo`: **PASS**, Development IL2CPP ARM64 APK; SHA-256 `965e95d5d7b1b480b25684191b73255c9deea9a57833d9effa428c5b71aba735`.
- `pwsh -NoProfile -File tools/test/collect_android_gpu_bridge_gate.ps1 -DurationMinutes 10 -OutputPath out/device-gates/milestone-b -DryRun`: **PASS**, same APK/hash, no ADB executed.
- `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py` and `.venv-reference/Scripts/python.exe tools/maintenance/generate_component_catalog.py --check`: **PASS**.
- Collector PowerShell parser: **PASS**. Native code was unchanged in this review round; the previous **193/193** native suite and gate-OFF export audit remain the baseline.

---

# Android Vulkan/ncnn — B7 review fixes verified; device acceptance open (2026-09-25)

B7 independent review found three host blockers after `c2181bf186da11d5ed74b452ff4925fdba4dc5ab`:
the configuration render event reused one mutable payload address across source
leases; the B2 ncnn probe created a GPU instance outside the backend's owner
count; and the device collector could report a pass candidate despite later
errors, stalled imports or incomplete lifecycle evidence. The added
`QueuedOldConfigurationCannotAliasNewLeaseRequest` test first failed when an
old queued event arrived after End/Begin/new Prepare on the same texture.
Configuration events now carry the 64-bit lease token as opaque callback data,
with no payload pointer to reuse or free. B2 probe and backend sessions share
one counted ncnn instance lease; the producer releases its lease after bridge
teardown. The collector requires every status to have an empty error, rising
imported and converted counters, selected-path/actual-usage agreement, no
native fatal, all orientations, ordered pause/focus/restart and recovery logs.
The gate component emits explicit focus and post-recovery markers.

Review-fix verification on this worktree:

- `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter 'QueuedOldConfigurationCannotAliasNewLeaseRequest'`: expected RED, 1/1 failed before the event fix.
- `pwsh -NoProfile -File tools/test/run_native_tests.ps1`: **193/193 PASS**, CTest 14.48 s after the final native change.
- `pwsh -NoProfile -File tools/test/run_native_tests.ps1 -Filter 'QueuedOldConfigurationCannotAliasNewLeaseRequest|StaleConfigurationEventCannotMeasureReusedTexture'`: **2/2 PASS** after the final native change.
- `pwsh -NoProfile -File tools/test/test_android_gpu_bridge_gate_analysis.ps1`: **12/12 PASS** including error, stall, fatal, path and missing lifecycle rejection fixtures.
- `pwsh -NoProfile -File tools/package/build_live_native.ps1 -Platform Android -AndroidApiLevel 26`: **PASS**; the gate build repeats the Android API 26 native compile.
- The same gate-OFF Android build was repeated after the final source change; NDK `llvm-nm --defined-only build/android-live/bin/Release/libhumanvision.so` found **zero** `HV_AndroidGpuGate*` definitions.
- `$env:__COMPAT_LAYER='RunAsInvoker'; pwsh -NoProfile -File tools/test/run_unity040_tests.ps1 -Unity 'D:/Developer/2021.3.45f1/Editor/Unity.exe'`: **75/75 EditMode PASS**.
- `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`: **PASS**.
- `.venv-reference/Scripts/python.exe tools/maintenance/generate_component_catalog.py --check`: **PASS**.
- `pwsh -NoProfile -File tools/test/build_android_gpu_bridge_gate.ps1 -ProjectPath unity/HumanVisionDemo`: **PASS**, Development IL2CPP ARM64 APK; SHA-256 `a269174f9e95d6262772c1ab6891fd560b1a44d10cccf169e4f7828f6a1185eb`.
- `pwsh -NoProfile -File tools/test/collect_android_gpu_bridge_gate.ps1 -DurationMinutes 10 -OutputPath out/device-gates/milestone-b -DryRun`: **PASS**, verified the same APK/hash; no ADB command executed.

This is host verification only. B7 and Milestone B remain open until the user
returns a physical-device report and accepts it; C/D remain unopened.

---

# Android Vulkan/ncnn — B7 host gate built; device acceptance open (2026-09-25)

Authority: Revision 2 design and the B7 plan. B6 at
`cdf5651285f1755ede75596c29c9947e645eb472` is the approved base. B7
adds a render-event measurement of the actual active Unity Vulkan camera
image, exact ncnn device/driver UUID selection, B2 AHB capability probing,
and control-worker configuration of the production three-slot producer.
The render callback only copies source facts; allocation/import work is on
the control worker. First frames pending configuration count as generation
drops. A development-only gate consumer reuses the B5 ncnn cached import,
GPU preprocessing and explicit FP16 pack4 conversion with a generated input
contract, with no model inference or skeleton. Production NCNN model assets
remain absent until Milestone C and the ordinary validator remains strict.

Fresh host verification on this worktree:

- `pwsh -NoProfile -File tools/test/run_native_tests.ps1`: **192/192 PASS**,
  CTest 15.20 s. Includes the render-event and stale lease/configuration
  regressions.
- `$env:__COMPAT_LAYER='RunAsInvoker'; pwsh -NoProfile -File tools/test/run_unity040_tests.ps1 -Unity 'D:/Developer/2021.3.45f1/Editor/Unity.exe'`:
  **75/75 EditMode PASS**.
- `pwsh -NoProfile -File tools/package/build_live_native.ps1 -Platform Android -AndroidApiLevel 26`:
  **PASS**. `llvm-nm --defined-only` confirms the default native build has no
  `HV_AndroidGpuGate*` exports.
- `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`:
  **PASS**. `.venv-reference/Scripts/python.exe tools/maintenance/generate_component_catalog.py --check`:
  **PASS**.
- `pwsh -NoProfile -File tools/test/build_android_gpu_bridge_gate.ps1 -ProjectPath unity/HumanVisionDemo`:
  **PASS**, Unity 2021.3.45f1 Development IL2CPP ARM64 APK, API 26 minimum,
  Vulkan first, `android-ncnn-vulkan` manifest mode/profile, CAMERA permission,
  `libhumanvision.so` and `libonnxruntime.so` packaged. APK SHA-256:
  `95854922748cccdc533bee98266ac4cd99acc079627bc1baf0d445becbfbb986`.
- `pwsh -NoProfile -File tools/test/collect_android_gpu_bridge_gate.ps1 -DurationMinutes 10 -OutputPath out/device-gates/milestone-b -DryRun`:
  **PASS**; checked the exact APK/hash/output path without issuing ADB commands.

The APK is a **host-built gate artifact, not a device pass**. On the user’s
Snapdragon 888, `tools/test/collect_android_gpu_bridge_gate.ps1` must record
the ten-minute camera, AHB format/usage/features, actual copy path, exact
UUID pair, cached import/conversion progress, drops, orientation and lifecycle
evidence. See [B7 device gate](validation/ANDROID_NCNN_VULKAN_AHB_GATE.md).
Until the user returns and accepts that report, B7 and Milestone B remain
open; Milestones C/D must not start.

---

# Android Vulkan/ncnn — Milestone A closed; hardware gates pending (2026-09-14)

Authority: Revision 2 of
`docs/superpowers/specs/2026-09-13-android-vulkan-ncnn-production-runtime-design.md`
and the implementation plan of the same name. Milestone A closes only the
explicit Android mode registry/bake, strict staged profiles and ModelPack
contracts, and additive GPU plugin/Android submission ABI. Milestone B has not
started in this commit.

All Milestone A automated gates are green; Milestone B is the sole authorized
next milestone. Physical-device acceptance remains pending and is not part of
this transition.

The Android player bakes one user-selected mode: `android-ncnn-vulkan`,
`android-ort-xnnpack`, or `android-ort-cpu`. There is no automatic mode or
fallback. Empty/`auto` resolves to the baked profile and a conflicting explicit
profile fails with both IDs. Each profile has one pipeline and one backend with
`allow_fallback: false`; missing NCNN capability/library/model requirements do
not route into ORT. See maintenance decision
[0002](maintenance/DECISIONS/0002-android-runtime-mode-and-gpu-abi.md).

## Fresh Milestone A verification

Base/commit evidence: A5 started at A4 commit
`32066b565da85877f16931ab2532a749d846af1c` (parent
`adb2829add9bb0260b983a44b93d123721c58cb1`) on
`codex/android-ncnn-vulkan-implementation`. The A4 diff leaves
`humanvision_c.h`, `humanvision_types.h`, `humanvision_plugin.h`, and
`humanvision_v2.h` unchanged; the full native suite includes their layout and
runtime contract snapshots. Unity public skeleton APIs remain semantic and do
not own model/provider types. V2 adds opaque GPU-frame/pipeline/backend/host
extension tables: backend owns GPU/tensor work, pipelines own model semantics
and decoding, common services own region/canonical/tracking/temporal/snapshots,
and Unity submits/renders semantic data only.

- `.venv-reference/Scripts/python.exe --version`: Python 3.10.21;
  `pwsh --version`: 7.6.5; CMake: 4.3.1-msvc1; Git: 2.49.0.windows.1;
  Unity: 2021.3.45f1 at `D:/Developer/2021.3.45f1/Editor/Unity.exe`.
- `pwsh -File tools/test/run_native_tests.ps1 -Fresh`: PASS, 95/95, 0 failed,
  CTest real time 12.54 s (MSVC v143/Ninja Multi-Config).
- `$env:__COMPAT_LAYER='RunAsInvoker'; pwsh -File tools/test/run_unity040_tests.ps1 -Unity 'D:/Developer/2021.3.45f1/Editor/Unity.exe'`:
  PASS, 62/62 EditMode tests, 0 failed.
- `.venv-reference/Scripts/python.exe tools/maintenance/check_architecture_boundaries.py`:
  PASS (public-surface contract and architecture/documentation boundaries).
- `.venv-reference/Scripts/python.exe tools/maintenance/generate_component_catalog.py --check`:
  PASS.
- `pwsh -File tools/package/build_live_native.ps1`: PASS, Windows x64 and
  Android ARM64 native libraries built (the package input build; tests were not
  run by this script). `.venv-reference/Scripts/python.exe
  tools/package/package_live_sdk.py`, then `tools/package/package_upm.py`, then
  `tools/package/verify_package_isolation.py`: PASS, 107 Unity assets, 112 UPM
  files, 137 GUIDs. The dry run regenerated `upm/`; those generated files were
  restored to A4 before staging and are not part of this documentation commit.

Expected staged validation: `HumanVisionAndroidRuntimeBuildValidatorTests` ran
inside the 62/62 EditMode suite. Its complete-NCNN fixture, with only each model
field removed in turn, reports `HasNcnnModelPackAssets` and
`HasNcnnModelPackSha256Index` as the required errors, including “Milestone C has
not installed them”; it does not substitute an ORT mode. This expected rejection
exists because the schema-2 `precision-t-26-ncnn-fp16` model pack and SHA-256
index are deliberately absent until Milestone C. It is not a production NCNN
build, device, or performance result.

`git diff --check` and `git diff --cached --check` are required again before the
A5 commit; generated UPM files and ignored SDD artifacts are excluded from its
staging set.
No hardware behavior is accepted: Vulkan/AHB allocation, ncnn linking/import,
camera copy, model conversion/inference, Android APK execution, device FPS,
latency, accuracy, thermal behavior, and 1–8-person skeleton quality remain
future/user acceptance gates.

---

# 0.4.0-preview.3 — Android provider baseline and presentation continuity (2026-09-13)

Authority: `HumanVisionSDK_Android_0403_Codex_Optimization.md` and the frozen
[diagnostic plan](diagnostics/ANDROID_0403_PLAN.md). User recordings from preview.2
showed RTMO 3.9–5.8 raw body FPS, 299–397 ms result age and periodic
`SampledBodies=0` on OnePlus 9 Pro / Snapdragon 888. The fixed 200 ms sample expiry
was a confirmed cause of visible flicker; it was not the cause of slow inference.

Implemented:

- Motion prediction remains bounded to 25 ms. Presentation now holds the last
  filtered body for an observation-period-based 300–800 ms window, while track loss
  remains independently bounded at 800 ms and hand endpoints at 200 ms.
- Added forced `android-cpu-nohands`, `android-xnnpack-nohands` and
  `android-nnapi-nohands` profiles. Each disables hands and requests exactly one
  provider with fallback disabled.
- Added an Android XNNPACK session with four intra-op threads; all Android ORT
  sessions use sequential execution, one inter-op thread and disabled spinning.
- Added 4 Hz diagnostics for profile/pipeline/provider identity, raw/tracked/sampled
  counts, body stage timings, result/sample age, observation EWMA, adaptive hold,
  input/body drops and pipeline-specific detector/pose metrics.
- Camera/settings Demo can select the three benchmark profiles. Apply/Start
  recreates the native Runtime; the HUD shows the active profile.
- Packaged the six-run device matrix and official ORT Mobile model-usability reports.
  The checker did not recommend NNAPI for the current RTMO, RTMDet, Body26 or Hand21
  models. This is graph inspection, not phone performance proof.
- QNN remains deferred. The documented next route is QAIRT plus custom ARM64 ORT
  with `--use_qnn static_lib`; start with FP32/HTP and optional HTP FP16 precision.

## Automatically verified

- `pwsh -File tools/test/run_native_tests.ps1`: 72/72 PASS, 9.91 s.
- `pwsh -File tools/package/build_live_native.ps1`: Windows x64 and Android ARM64
  Release PASS.
- `pwsh -File tools/package/compile_managed.ps1`: Runtime/Demo/Editor and Android
  conditional compilation PASS; existing serialized JsonUtility CS0649 warnings only.
- `$env:__COMPAT_LAYER='RunAsInvoker'; pwsh -File tools/test/run_unity040_tests.ps1`:
  Unity 2021.3 EditMode 44/44 PASS, including the benchmark-profile contract.
- `generate_component_catalog.py --check`, `check_architecture_boundaries.py`,
  public-surface checks and package-only autocrlf regression: PASS.
- `verify_package_isolation.py`: PASS, 102 Unity assets, 107 UPM files, 131 GUIDs.
- Local preview.3 tgz import in Unity 2021.3: PASS; packaged Runtime initialized,
  all RuntimeData hashes/GUID isolation verified, camera/settings scenes generated.
- Remote Git UPM import at immutable commit
  `052b81263e99b6124335ce6da029cd863e74f022`: PASS; packages-lock reports the
  exact Git hash and the packaged Runtime/hash/GUID/scene checks passed again.
- All seven GitHub Release assets were downloaded to an independent directory and
  match the local artifacts byte-for-byte by SHA-256.

## User manual acceptance pending

Run only the six combinations in
[ANDROID_0403_DEVICE_BENCHMARK](diagnostics/ANDROID_0403_DEVICE_BENCHMARK.md) on the
same device/camera/scene for at least 30 seconds each. Record raw body FPS, result
age, stage timing, requested/actual backend, both drop counters, sampled bodies and
flicker. Select the fastest provider separately for TopDown and RTMO. If best RTMO
remains below 15 raw body FPS or above 180 ms result age, enter QNN HTP next.

No automated result certifies Android camera FPS, latency, accuracy, thermal
behavior, 1–8-person acceptance or hand quality.

Published [v0.4.0-preview.3](https://github.com/blaze-tc/Human-Vision-SDK/releases/tag/v0.4.0-preview.3)
as a GitHub prerelease on 2026-09-13T02:28:25Z. Annotated tag and release code point
to `052b81263e99b6124335ce6da029cd863e74f022`; remote main includes this publication
record.

---

# 0.4.0-preview.2 — Git import newline repair (2026-09-12)

User screenshot: `HumanVision runtime hash mismatch: profiles/auto.json`, followed
by missing Runtime/index.json and HTTP404. Actual user PackageCache file is445bytes
with12CRLFs; published payload is433bytes withLF. SHA256 of CRLF-converted source
exactly matches user's file. Root repository .gitattributes did not protect the
UPM package-only checkout. The preview.1 tgz/import and committed-blob tests did
not cover that Git materialization step.

Fix: package-local .gitattributes disables payload newline rewriting. Installer
also recovers JSON/Markdown newline changes only when restored bytes match the
original SHA256; modified content and ONNX weights never bypass byte verification.
Cache files are not edited. Runtime index is still published only after all entries
validate. No inference, skeleton or camera behavior changed in this patch.

Regression first: package-only Git checkout with autocrlf=true failed on auto.json;
UPM import regression failed on missing text repair. Final verification:
- Package-only Git checkout with autocrlf=true: PASS.
- Installer newline recovery, text tamper rejection and binary exclusion: PASS.
- Actual remote Git URL at de518d023bba9a428fea2a2d8ba090fbe5949a0a: PASS in
  isolated Tuanjie2022.3; packages-lock source=git and exact commit verified.
  Installed auto.json is433bytes and matches the published SHA256 exactly.
- Native initialization, full RuntimeData/index installation, GUID isolation and
  generated camera/settings scenes: PASS.
- Archive isolation92Unityassets/97UPMfiles/119GUIDs and architecture/public API: PASS.
Published [v0.4.0-preview.2](https://github.com/blaze-tc/Human-Vision-SDK/releases/tag/v0.4.0-preview.2)
on2026-09-12T13:38:53Z (not draft). All7remote assets downloaded and SHA256 matched.
Release tag337eed82a0dc53bf9cf10be62f329e29a6226070; main includes publication record.
User project/cache files were inspected read-only; update its Git dependency from
preview.1 to preview.2 and restart Play Mode. No cache deletion is required.

Previous native63/63 and Unity43/43 are unchanged-core baseline, not newly executed
patch results. Physical device acceptance remains pending as described below.

---

# 0.4 v2 — published; physical acceptance pending (2026-09-12)

Authority: [master v2](plans/040-v2/2026-09-10-humanvision-040-master-v2.md)
and its plugin architecture addendum. Maintenance starts at
[START_HERE](maintenance/START_HERE.md). Earlier entries below are history.

Tasks 1–6 are committed: frozen V1 contracts; C Plugin ABI/Host; registry,
ModelPacks/Profiles; legacy adapter; backend factories and optional providers;
real RTMO, TopDown Body26 and independent Hand21 pipelines.
Tasks 7–9 implementation is complete: common Hungarian/velocity tracking, region
masking/revision isolation, canonical derivation, asynchronous fair hand scheduling,
bounded adaptive temporal samples, additive V2 C ABI/semantic Unity integration,
batched UGUI skeleton mesh and actual-provider diagnostics.
Task 10 maintenance documentation and generated component metadata are implemented.
Tasks 11–12 complete: architecture/documentation/archive/import gates PASS;
main and annotated tag pushed; GitHub prerelease published2026-09-12 08:43:48 UTC.
Release code commit:45a833a1627d719befaa66cec2216f53fc5d55ed.
[Download v0.4.0-preview.1](https://github.com/blaze-tc/Human-Vision-SDK/releases/tag/v0.4.0-preview.1)

All seven remote release assets were downloaded and their SHA-256 hashes exactly
match local artifacts. All96 committed Git UPM payload hashes also match the tested
archive. The release is not a draft. Current next gate is USER physical acceptance;
there is no unfinished mandatory non-hardware implementation milestone in this plan.

## Fresh verification

- `pwsh -File tools/test/run_native_tests.ps1`: 63/63 PASS, 11.94s (final diagnostic-label regression included).
- `-Filter CommonServices`: 12/12 PASS, including stationary-jitter/reversal,
  region-locked identity/old-frame, sixteen-hand fairness and per-hand cadence.
- `pwsh -File tools/package/build_live_native.ps1`: Windows x64 and Android ARM64 PASS.
  Android uses NDK23, API24; NDK21 filesystem linkage failed and was replaced.
- `pwsh -File tools/package/compile_managed.ps1`: Runtime/Demo/Editor and Android
  conditional compilation PASS. JsonUtility/serialized-field CS0649 warnings remain.
- `pwsh -File tools/test/run_unity040_tests.ps1`: 43/43 EditMode PASS in isolated
  Unity2021.3 project, also rerun PASS with Tuanjie2022.3.61t4: actual packaged native P/Invoke, canonical/legacy projection,
  ABI layouts, RTSP clock age conversion, eight-body mesh/coordinate/thickness checks.
- `pwsh -File tools/test/run_upm040_import.ps1`: isolated tgz import PASS on Unity2021.3 and Tuanjie2022.3;
  native runtime initialization, generated camera/settings scenes, all installed
  data hashes and independent StreamingAssets/UPM GUIDs verified. Final regenerated
  tgz reimport on Tuanjie2022.3 PASS, using a SHA-addressed input path to prevent
  stale same-version UPM cache reuse.
- Hand21 golden uses independent OpenCV/ORT preprocessing and inverse ROI transform;
  actual palm/index-tip/thumb match within1.5px. No fabricated production joints.

Regression-first fixes: crossing identity, fast-hand priority, all16-hand fairness,
per-hand cadence (not a global15-job ceiling), expired hands, C import spelling,
NDK filesystem linking and RTSP/Unity clock-origin mismatch. Source timestamps
remain original; rendered samples do not increment raw result sequence.

- Final `verify_package_isolation.py`: PASS (92 Unity assets,96 UPM files,118 GUIDs).
- Catalog `--check`, architecture/documentation and public-surface guards: PASS.
- Final release hashes: out/releases/0.4.0-preview.1/SHA256SUMS.txt.

## Explicit acceptance limits

Physical Windows/Android camera/RTSP, 1/2/4/6/8 people, fresh complete skeleton FPS,
latency, accuracy, hand visibility and thermal behavior remain USER ACCEPTANCE.
The Demo requests60Hz display/sampling independently of inference.
No automated pass establishes 8-person30FPS or phone latency. Hand updates are
independent, bounded by actual inference capacity, and expire separately.
Optional QNN defaults OFF. Its source/syntax path was checked; enabled linking,
redistribution dependencies and device execution remain UNVERIFIED without QAIRT
and compatible custom ORT. It is not advertised as an enabled backend in this package.
No RKNN backend is shipped. Existing V1 ABI/public methods/GUIDs remain compatible.
Caches, user archives/media and the user's Unity project are preserved. The prior
preview.5 GitHub Release remains an unpublished, superseded draft.

---

# 0.3.0-preview.5 Android pose continuity (2026-09-10)

Active user request: analyze the supplied Android recordings and fix flicker/stalls.
Evidence: detector 535-892 ms, intermittent zero-body output with people visible.
Root cause in preview.4: detector age expiry reset all tracks; pending detector
requests kept CPU inference busy. Pose crop refresh was absent.
Implemented fresh-pose crop feedback, preservation against delayed detector updates,
pose validity rejection, idle-only detector submission with 500/1000 ms search pauses,
and explicit empty-result HUD. No joint interpolation or stale joint republication.

Acceptance for user device retest: sustained current-image skeletons while stationary
and moving; disappear after leaving; reacquire on return; preserve region IDs and hands;
compare valid Pose FPS and result age, including two people and orientation changes.
30 fresh complete skeleton FPS/person for eight people remains NOT accepted.

Builds: tools/package/build_live_native.ps1 (Windows x64 and Android ARM64) PASS;
tools/package/compile_managed.ps1 PASS (existing CS0649 warning only).
Runtime/unit/integration/phone tests omitted per user instruction.
Archive check: out/inspect_release035.py PASS: 59 Unity assets, 141 UPM files,
77 unique GUIDs; manifests, models and archive bytes match.
Publication target: main and v0.3.0-preview.5.

---

# 0.3.0-preview.4 Android detector stall correction (2026-09-09)

Active user request: improve persistent skeleton stutter. User screenshots show
1073–1086ms detection,60–86ms pose,0.9FPS and1811–2311ms source age.
Implemented Android CPU detector on a separate bounded latest-request worker;
pose remains on current frames with AUTO acceleration. Detector requests/results
carry region revision, dimensions and timestamp;1200ms maximum crop source age,
250ms bounded non-mutating crop extrapolation, no lost-track resurrection.
Windows retains sequential inference. HUD reports recent throughput and parallel stages.

Commands: tools/package/build_live_native.ps1 PASSED (Windows/Android, no tests).
tools/package/compile_managed.ps1 PASSED (existing CS0649 warning only).
Runtime/unit/integration/phone tests not run per user instruction. This is not
an eight-person30FPS acceptance result; actual device improvement awaits user testing.
Archive verification: out/inspect_release034.py PASSED:59 Unity assets,141 UPM files,
77 unique GUIDs; model, manifest and archive byte hashes match.
Publication target: main / v0.3.0-preview.4.

---

# 0.3.0-preview.3 mobile latency and drawer (2026-09-09)

Active user request: fix landscape GUI clipping/occlusion with a retractable panel,
reduce actual Android skeleton lag, and carry forward model GUID correction.

User evidence: camera/render30FPS, pose2.2FPS, result age599–731ms.
Changes: one scrollable animated drawer containing all GUI; NNAPI AUTO with CPU
fallback, full CPU graph optimization, Android detector interval2 with500ms crop
reuse bound, latest-frame refresh while inference runs, stage timing display,
rotation tracking reset, independent UPM model GUIDs.

Commands: tools/package/build_live_native.ps1 succeeded (Windows x64 and Android
ARM64; BUILD_TESTING=OFF). tools/package/compile_managed.ps1 succeeded (Runtime,
Demo, Editor, UNITY_ANDROID; existing CS0649 warning). No runtime tests executed.
Phone acceleration coverage, latency and fresh pose FPS remain user acceptance items.
Archive verification: out/inspect_release033.py passed (59 Unity assets,141 UPM files,
77 unique GUIDs; manifest, model, gzip header and archive bytes match). Both UPM
model GUIDs differ from the actual Unity project StreamingAssets GUIDs.
Publication target: main and v0.3.0-preview.3.

---

# 0.3.0-preview.2 mobile follow-up (2026-09-09)

Active user-authorized work: responsive GUI in both scenes, dynamic phone rotation,
inverted camera correction, missing live skeleton diagnosis, and readable raised-hand example.
Implemented clockwise display / inverse UV rotation, old-orientation invalidation,
one-time live GPU row-order calibration, configurable 3000 ms overlay source-age cap,
and a separate 1500 ms gesture age cap. GUI uses safe-area units and keeps region editing
in physical screen coordinates. Existing camera scenes add the gesture component automatically.

Validation: `tools/package/compile_managed.ps1` succeeded for Runtime, Demo, Editor
and UNITY_ANDROID conditional Demo. Existing CS0649 warning only. No native changes;
native binaries reuse the previous build. No runtime/unit/integration/camera tests run,
per user instruction. Device orientation, visibility and performance await user testing.
Archive verification: out/inspect_release032.py passed: 59 Unity assets, 141 UPM files,
77 unique GUIDs, all manifest/model hashes and gzip header verified. UPM payload
is byte-identical to the local tgz. Publication target: main and v0.3.0-preview.2.

---

# DEVELOPMENT_STATUS.md

# HumanVisionSDK Development Status

## 0.3.0-preview.1 delivery checkpoint - 2026-09-09

Implementation and Windows/Android native + managed compilation completed.
- Six hand endpoints are decoded from the 133-landmark model and published with
  the same snapshot/sequence as COCO-17 bodies; the legacy ABI remains unchanged.
  Palm is derived from five actual hand-model landmarks and marked as derived.
- Independent sphere/LineRenderer overlayer with line/joint size controls; two
  generated scenes (camera and settings) with navigation. Original region move/
  resize semantics remain unchanged; camera-space mapping accommodates the new canvas.
- Android latest-camera preview is decoupled from inference, no history texture
  ring, one useful readback at a time, 640x640 analysis cap preserving aspect,
  ORT pools limited to two threads without spinning. Camera-only comparison and
  device details are user-provided; new phone FPS is NOT measured.
- UPM directory and tgz include scripts, platform-selected native plugins, model
  files and an Editor/build installer for StreamingAssets. Git/release target is
  the user-confirmed Human-Vision-SDK repository, which is currently private.

Validation: `tools/package/build_live_native.ps1`, `compile_managed.ps1`,
`package_live_sdk.py`, `package_upm.py`; all compilation succeeded, including
Android conditional C# and the UPM model installer. Static archive inspection:
57 Unity assets; 137 UPM files; 75 unique GUIDs; content/model hashes matched;
Unity-compatible gzip inner filename preserved. A new isolated Unity launch
was canceled at OS startup and its REST endpoint was unavailable, so no new
Unity import/scene/runtime pass is claimed. No unit/integration/camera tests ran.
Evidence: `out/build-native030.log`, `out/build-managed030.log`,
`out/inspect_release030.py`, `out/releases/0.3.0-preview.1/SHA256SUMS.txt`.

## User priority update - 2026-09-07

**Current stage:** Independent SDK skeleton upgrade and validation.
**Current milestone:** 0.3.0-preview.1: genuine hand endpoints, independent skeleton rendering/settings scene, Android live-preview performance, and UPM/GitHub delivery (user update 2026-09-09).
The user confirmed Editor camera operation and corrected the region request: existing
rectangle movement/resizing works and must be preserved. Phone validation is now
OnePlus 9 Pro LE2120, Snapdragon 888, Android 14, 12 GB RAM (user screenshot).
Camera-only APK is smooth; SDK analysis APK is choppy. Preserve previous no-runtime-test
instruction; compile/package verification is agent-owned. User explicitly authorizes
main and Release publication to blaze-tc/Human-Vision-SDK (confirmed destination).
See SDK_030_PLAN.md.
The user confirmed following on `4859224-uhd_3840_2160_25fps` and explicitly
requested code delivery without running tests; hardware/runtime acceptance is
now user-owned. Builds needed to produce native libraries/packages are allowed;
do not run unit, integration, Play Mode or camera tests for this new work.
See `SDK_030_PLAN.md`. Hand integration is implemented for this preview; real-device quality/performance acceptance remains pending.

**Historical delivery checkpoint:** 0.2.0-preview source implementation complete; Windows
x64 and Android ARM64 native builds completed with BUILD_TESTING=OFF. Managed
Runtime/Demo/Editor and Android-conditional Demo compilation completed using
Unity2021.3.45f1 references. No tests, camera connections, Play Mode, APK build,
or new-package import were executed after the user's no-test instruction.
User acceptance is pending. Deliverables live under `out/releases/0.2.0-preview/`;
usage: `SDK_LIVE_CAMERA_GUIDE.md`. The existing imported demo was not overwritten.

2026-09-08 import follow-up: the user reports an "already imported" dialog.
The active Unity project has none of the 54 delivered asset paths. Archive
inspection found zero explicit GUID directory entries in our generated package,
whereas Unity's bundled TMP package has them. The packager now writes explicit
GUID directories using USTAR format, preserving asset GUIDs, and delivers
`out/releases/0.2.0-preview-importfix/`. Archive content/metadata comparison
was the verification scope; the user subsequently confirmed that this first
fix still returned "Nothing to import". The directory-only diagnosis was incomplete.

2026-09-08 second import repair: isolated Unity 2021.3.45f1 native
`PackageUtility.ExtractAndPrepareAssetList` inspection reproduced zero entries
for importfix. Changing only gzip FNAME to `archtemp.tar` (or omitting FNAME)
made the same one-asset payload return one entry; tar format, timestamp and
mode variants alone did not. Python tarfile had written the outer unitypackage
filename into gzip FNAME. The packager now uses an explicit GzipFile wrapper.
The full importfix2 package returns 54 entries, all `exists=False`, while the
old full package returns zero in the same isolated project. Commands used
Unity `-batchmode -nographics -quit -job-worker-count 2 -projectPath
"E:/Project/Human Vision SDK/out/package-inspection" -executeMethod
PackageInspection.Inspect`; evidence: `out/package-gzip.log` and
`out/package-final-inspection.log`. No SDK runtime/Play Mode/camera tests ran.
Deliverable: `out/releases/0.2.0-preview-importfix2/`. Interactive import in the
user project remains user-owned; archive parsing is now verified by Unity itself.

Implemented: WebCamTexture capture and Android permission flow, native FFmpeg
RTSP TCP/UDP decoding/reconnect, common oriented frame bridge, native region
masking/one-body-per-region selection, versioned region assignments, draggable
settings/save-load and KinectManager-inspired image-space getters. Region
overlap is explicitly rejected. Android uses ONNX CPU; RKNN, real hand endpoints
and eight-person30FPS remain unimplemented/unaccepted.

Build commands: `tools/setup/prepare_directml_runtime.py`,
`tools/setup/prepare_live_dependencies.py`, `tools/setup/create_ffmpeg_imports.ps1`,
`tools/package/build_live_native.ps1`, `tools/package/compile_managed.ps1`,
`tools/package/package_live_sdk.py`. Build logs are `out/build-live-windows.log`,
`out/build-android-live.log`, `out/build-managed-live.log`. Android NDK21.3's
missing filesystem status symbol was resolved using stat on Android; both
platforms link successfully. This is build evidence, not runtime acceptance.

The user requested visible, aligned, smooth Unity skeleton following before
continuing SDK expansion. This authorizes focused display fixes and measured
Windows acceleration experiments now. Preserve the D0 CPU regression path;
do not claim zero latency or fresh 30 FPS from interpolation. S1's wholebody
models remain offline candidates until S2 resumes.
**Active plan:** `docs/SDK_SKELETON_EXECUTION_PLAN.md`.

The user has requested independent SDK skeleton completion and acceptance
before AzureKinectExamples integration. The confirmed expanded target is
Windows + Android, 1-8 concurrent people, 30 actual complete skeleton updates
per second per person, and both hands' Kinect-compatible hand/handtip/thumb
outputs based on real inference. See `SDK_SKELETON_REQUIREMENTS.md` for the
requirements, measurement rules and unresolved hardware/test conditions.

Android hardware baseline is now user-confirmed as RK3588, based on the supplied
`RK3588 Brief Datasheet.pdf`: four Cortex-A76 plus four Cortex-A55 cores and an
INT8 NPU rated at 6 TOPS. This records the target hardware, not a performance
pass. Exact board/RAM/firmware and sustained skeleton throughput remain to be
verified on hardware.

The D1.0 schedule below is the previous implementation plan, pending
reconciliation with this priority. S0/S1 evidence is recorded below; SDK hand,
Android and performance acceptance remains pending. Historical D0 verification is
preserved below. AzureKinectExamples integration is deferred until SDK acceptance.

## S0 - Baseline and model feasibility - complete (2026-09-07)

- Exact commands/results: `docs/validation/S0_BASELINE_REPORT.md`.
- Native Debug and Release incremental builds passed; CTest 29/29 each,
  12.04 and 8.07 seconds respectively, including real ONNX golden tests.
- New scene-media contract test initially passed 1/1 (job `9a77360d`): the
  imported startup path was already correct. No RED or production path fix is
  claimed. Full Unity EditMode job `363c338e`: 38/38 passed in 19 seconds.
- Windows x64 build succeeded, 438,964,244 bytes / 9.28 seconds.
- Dynamic-video playback and native results observed, errors/readback errors
  zero. Measured inference about 4-5 FPS. Captured frames without overlays are
  recorded as unresolved following-quality evidence, not a visual pass.
- Real two-person sequential means: MaxBodies 1/2/8 gave 192.348/209.285/202.313
  ms and 1/2/2 observed bodies. No eight-person throughput claim.
- Model assessment: `docs/validation/S0_MODEL_FEASIBILITY.md`; selected next
  experiment is official RTMPose-s/m 133-point wholebody, with real hand/foot
  outputs, retained ONNX baseline, and RKNN conversion still unverified.
- Next: S1 reference/golden experiment; production native model/schema changes
  wait for S2. Azure integration and segmentation remain deferred.

## S1 - Wholebody reference - complete (2026-09-07)

- Exact reproduction and limitations: `docs/validation/S1_MODEL_REFERENCE_REPORT.md`.
- New contract tests started with expected missing-module RED; final reference
  suite 9/9 passed in 0.029 seconds.
- Official small/medium FP32 ONNX graphs checked and hashes pinned in
  `models/wholebody/candidates.json`; real-image golden records saved in
  `tests/golden/s1/`. Assets are evaluation-only.
- PyTorch/ONNX comparisons passed with ORT CPU threads 1 and 4 for both models:
  source-coordinate error zero, raw errors below 0.0000061.
- Actual dynamic batches 2/4/8 executed and matched single-input results.
- Small/four-thread serial eight-ROI mean 89.512 ms, medium 187.943 ms, excluding
  detector and other stages. This is repeated-ROI compute cost, not eight-person
  recognition or 30 FPS acceptance.
- Real model hand endpoints present; palms explicitly derived from hand-model
  root/MCP landmarks. Gloved reference image does not prove finger accuracy.
- Selected small FP32 for S2 native adapter. Production runtime unchanged by S1;
  rich native results, following quality, platform acceleration and field
  acceptance remain pending. Azure integration remains deferred.

## Previously verified development checkpoint

**Status date:** 2026-09-05  
**Historical stage:** D1 - RTSP IPC Integration  
**Historical next milestone:** D1.0 RTSP IPC Input (deferred)  
**Historical implementation state:** D0.4 Unity local-video vertical slice completed and verified in the imported AzureKinectExamples project: asynchronous frame submission, real RTMDet/RTMPose inference, stable tracking, video/box/ID overlay with a Kinect-style display skeleton derived from COCO-17, performance HUD, and a Windows x64 standalone build.

## Immediate user-visible target

The next meaningful checkpoint is **D1.0 RTSP IPC Input**:

```text
RTSP IPC -> decoded RGB frame -> HV_SubmitFrame -> RTMDet -> Tracker -> RTMPose
    -> Unity video + BBox + TrackId + COCO17 skeleton + performance HUD
```

The verified local MP4 path remains the regression baseline while RTSP reconnect/error behavior is added.

## Milestone state

- [x] D0.0 Repository & Build Bootstrap
- [x] D0.1 Python/OpenMMLab Reference + ONNX Contract
- [x] D0.2 Native ONNX Runtime + RTMDet
- [x] D0.3 RTMPose + Tracker + Native Video Benchmark
- [x] D0.4 Unity Local Video Demo
- [ ] D1.0 RTSP IPC Input
- [ ] D1.1 Real 1~4 Person Field Validation
- [ ] D1.2 Demo Stabilization & Decision Report

## Scope lock

Until D1.2 is accepted:

- no Android
- no RKNN
- no segmentation/matting
- no TensorRT/CUDA optimization
- no action recognition

## Latest verification

### D0.4 Unity Local Video Demo - PASS

- Date: 2026-09-03
- Implementation commit: `058d06258cd1db25f2291ea6930542636d39033e`
- Unity host: Windows x64, Unity 2021.3.45f1, project `E:\UnityProject\Human-Vision-SDK-Test`
- Version decision: the user explicitly approved keeping the active Unity version. Unity 2021.3.45f1 is therefore the accepted D0.4 host exception to the original Unity 2022.3 LTS plan; no editor upgrade was performed.
- Integration context: AzureKinectExamples remains imported in the target project. HumanVision uses a privately named ONNX Runtime DLL so its 1.29 runtime can coexist with the example package's public ONNX Runtime binaries.

Expected RED verification:

- Scene contract job `61db16fe`: 0/1 passed before the D0.4 scene existed.
- Plugin isolation job `502281c0`: 0/2 passed while HumanVision and AzureKinectExamples both exposed compatible public `onnxruntime.dll` names.
- Native-result error propagation job `272b2c74`: 0/1 passed before a failed `HV_GetLatestResultMeta` call was surfaced to managed callers.

Focused GREEN verification:

- Scene contract job `26746a14`: 1/1 passed after creating `Assets/Scenes/HumanVisionD04Demo.unity`.
- Plugin isolation job `b7570548`: 2/2 passed after linking HumanVision against `humanvision_onnxruntime.dll`.
- Native-result error propagation job `0d9e2c31`: 1/1 passed after `HumanVisionSession.PollLatestResult()` began throwing actionable native metadata failures while retaining `NoNewResult` as a non-error.

Fresh native regression:

```powershell
cmake --build --preset windows-debug
ctest --preset windows-debug
cmake --build --preset windows-release
ctest --preset windows-release
```

- Debug CTest: PASS, 29/29 tests, 0 failures, 11.20 seconds.
- Release CTest: PASS, 29/29 tests, 0 failures, 7.38 seconds.
- `humanvision_native_dependency_isolation` verifies the private runtime dependency and rejects a public ONNX Runtime dependency from `humanvision.dll`.

Fresh Unity verification after the final DLL copy and editor restart:

- UnitySkills instance: `HumanVisionSDKTest_F988EAA7`, Unity 2021.3.45f1.
- Scene: `Assets/Scenes/HumanVisionD04Demo.unity`, not dirty, exactly three roots (`HumanVision Pipeline`, `HumanVision Canvas`, and `EventSystem`).
- Full EditMode job `01dee637`: PASS, 28/28 tests, 0 failures, 7 seconds.
- Source-to-target comparison: PASS, 65/65 committed HumanVision source/scene/project files matched the imported Unity project by SHA-256.
- Play-mode observation: initialization succeeded; the real two-person clip played at 436x346 and 5 fps; `BodyCount=2`; runtime `MaxBodies=4`; `ResultSequence` advanced from 52 to 113; manager and video-source error strings remained empty.
- GPU readback counters remained 0 drops / 0 errors. Unity Console contained 0 errors and 0 warnings during this run.
- The runtime overlay visibly rendered two tracked boxes, IDs, and COCO-17 skeletons. The HUD reported input/inference FPS, detector/pose/total timing, submitted/processed/dropped frames, and readback counters.
- Captured evidence: `E:\UnityProject\Human-Vision-SDK-Test\Assets\Screenshots\humanvision_d04_runtime.png`.

Post-acceptance visual skeleton correction:

- Date: 2026-09-03
- Fix commit: `ad4011254d604e4d9f0f9ef57d6fe9a2539319f2`
- User-visible symptom: the original bone lines formed large head/shoulder and shoulder/hip triangles, so the overlay did not read as a human skeleton even though the COCO-17 joint indices and coordinates were correct.
- Root cause: COCO-17 has no explicit neck, spine, or pelvis-center joints. The first display topology connected nose directly to both shoulders and each shoulder directly to its corresponding hip.
- Fix: derive a neck anchor from the shoulder midpoint and a pelvis anchor from the hip midpoint, then render a central `head -> neck -> pelvis` spine with anatomically branched shoulders, arms, hips, and legs. Model output, native ABI, tracking, and coordinate mapping remain unchanged.
- Expected RED job `6497ca37`: 3/5 passed; the new topology and derived-anchor midpoint tests were the two expected failures.
- Focused GREEN job `ea7a68a2`: 5/5 passed.
- Final full EditMode job `21968242`: PASS, 30/30 tests, 0 failures, 6 seconds; Unity Console contained 0 errors.
- Visual runtime evidence: `E:\UnityProject\Human-Vision-SDK-Test\Assets\Screenshots\humanvision_d04_skeleton_fix.png`; scene remained clean with the same three root objects.
- Windows x64 Demo rebuild: PASS, 431,123,235 output bytes, 8.51 seconds.

Kinect-style skeleton hierarchy refinement:

- Date: 2026-09-03
- User references: `joint-hierarchy.png` (963x1036, SHA-256 `FF5C02424C7CCFB910F6FF79526F9C5B2D4A0A1441E7606E8E1BE651E0DA7B89`) and `Kinect.png` (1057x893, SHA-256 `632CABC733C1B210B15077E2CE075C5AA45F49324D6BE9B315C97ACCB4ED3059`).
- Remaining symptom: the neck/pelvis-only correction still lacked the Kinect spine-navel, spine-chest, head, and clavicle hierarchy, so its silhouette remained a COCO keypoint overlay rather than a Kinect-style skeleton.
- Root cause: the display topology exposed only two derived anchors and rendered markers for the 17 raw COCO joints. It could not express Kinect's central spine or shoulder-belt parent chain even though the source joint coordinates were correct.
- Fix: retain the native/public COCO-17 result unchanged and derive seven display-only anchors: pelvis, spine navel, spine chest, neck, head, and left/right clavicles. The overlay now renders the supported Kinect hierarchy as 24 anchors and 23 parent-child bones, with circular markers for both measured and derived joints.
- Unsupported Kinect endpoints are intentionally omitted: COCO-17 contains no hand, hand-tip, thumb, or foot-tip observations, so the display does not invent them or claim depth/Z tracking.
- Expected RED job `06d3ef04`: 2/6 passed; four new hierarchy, anchor-placement, dependency-suppression, and valid-range assertions failed against the previous topology.
- Focused GREEN job `ade54dd2`: PASS, 6/6. Post-refactor focused job `ed43236b`: PASS, 6/6.
- Full EditMode job `63bf091a` and final pre-commit job `cfe83129`: PASS, 31/31 tests each, 0 failures, 11 seconds each. Unity compilation completed with 0 errors.
- Play-mode verification: the real two-person clip ran at 436x346 and 5 fps with `BodyCount=2`, runtime `MaxBodies=4`, and `ResultSequence=317`; manager/frame-source errors, GPU readback drops, and GPU readback errors were all zero. Unity Console reported 0 warnings and 0 errors.
- Visual evidence: `E:\UnityProject\Human-Vision-SDK-Test\Assets\Screenshots\humanvision_d04_kinect_style.png`, 1920x1080, SHA-256 `4B52E431F9EF941D4583EA5BE109F135B8A9EF751457A307EED2A4F08EE9B634`.
- Source-to-imported-project comparison: PASS; the modified geometry, overlay, and EditMode test files match by SHA-256.
- Windows x64 Demo rebuild: PASS, 162 files / 431,126,373 bytes. The rebuilt `HumanVision.Demo.dll` is 24,064 bytes with SHA-256 `F411DD05E223F98C5AA7301609F9D5A422DCD9FD53DEF13423FD2EB0B75C1709`.
- Standalone smoke run: the rebuilt player remained responsive for 12 seconds and loaded `humanvision.dll` plus the private `humanvision_onnxruntime.dll`. Its log contained no exception or crash and only the two already documented VideoPlayer timestamp/color-standard warnings.

Unity GPU readback orientation and skeleton readability correction:

- Date: 2026-09-03
- Implementation commit: `b80ac63` (`fix: normalize Unity video readback orientation`).
- User-visible symptoms: the display skeleton's five-point face chain appeared near the person's feet, while leg-related chains appeared near the upper body; the 2 px bones and 4 px-radius joints were also too thin to read clearly.
- Root cause: on the active Windows DX11 path, `AsyncGPUReadback` returned the VideoPlayer RenderTexture rows in the opposite vertical order from the top-left image layout required by the native detector and pose pipeline. The RawImage itself used the normal `(0,0,1,1)` UV rectangle, so changing overlay coordinates or swapping left/right COCO joints would only hide the input error.
- Expected RED jobs: `be8dcd24` failed 0/1 before a reusable bottom-up-to-top-down row normalizer existed; `e5634859` failed 0/1 while the Demo scene still serialized 2 px bones and 4 px-radius joints.
- Fix: each active GPU readback slot now owns a preallocated top-left-order buffer. On platforms whose graphics UV origin starts at the top, the callback copies rows in reverse order with `UnsafeUtility.MemCpy` before `HV_SubmitFrame`. The display texture remains unchanged, and no per-frame managed or native buffer allocation was added. Demo bone thickness is now 4 px and joint radius is 7 px; the 3 px body box is unchanged.
- Focused GREEN jobs: row normalization `0bf77b3e` 1/1; visual scene contract `1b86df41` 1/1; post-refactor row normalization `9f4635d1` 1/1.
- Full EditMode job `9b820641`: PASS, 33/33 tests, 0 failures, 2 seconds; Unity compilation and Console reported 0 errors.
- Final post-dynamic-video EditMode job `5622cd29`: PASS, 33/33 tests, 0 failures; Unity Console reported 0 errors.
- Two-person runtime: 436x346 at 5 fps, `BodyCount=2`, `MaxBodies=4`, `ResultSequence=19`, manager/frame-source errors empty, and GPU readback drops/errors 0/0. Evidence: `E:\UnityProject\Human-Vision-SDK-Test\Assets\Screenshots\humanvision_d04_orientation_fixed_two_people.png`, 1920x1080, SHA-256 `445F937569B36047DA4A0DF70F75ABB82D5DC2EED0FB76F01C0912BC9A15A575`.
- One-person reproduction regression: 218x346 at 5 fps, `BodyCount=1`, `MaxBodies=4`, `ResultSequence=21`, manager/frame-source errors empty, and GPU readback drops/errors 0/0. The face chain is now on the eyes/nose and both leg chains follow the legs. Evidence: `E:\UnityProject\Human-Vision-SDK-Test\Assets\Screenshots\humanvision_d04_orientation_fixed_one_person.png`, 1920x1080, SHA-256 `55CD8751D1F973AEE46E72E617E35036F66F2AAFE52527B9FD189E2DB69F24EE`.
- User-provided dynamic-video regression: `Assets\4859224-uhd_3840_2160_25fps.mp4` (H.264/yuv420p, 3840x2160 at 25 fps, 2.88 seconds, 7,834,825 bytes) ran with `BodyCount=2`, `MaxBodies=4`, `ResultSequence=86`, `SourceFrameId=28`, manager/frame-source errors empty, and GPU readback drops/errors 0/0. Evidence: `E:\UnityProject\Human-Vision-SDK-Test\Assets\Screenshots\humanvision_d04_dynamic_4k_validation.png`, 1920x1080, SHA-256 `352DA3B3F279F3329B80A66375DBAA3DAC8EC3D96031B22351F79ADB95FA190D`.
- Dynamic-motion latency diagnosis: with the 4K/25 fps clip, a completed two-person frame took about 193-251 ms (`RTMDet` about 159-204 ms, two-person `RTMPose` about 34-47 ms). Runtime frame/result snapshots were typically separated by 6-10 source frames (about 240-400 ms). Submitted-frame replacement remained active, so the visible lag is detector-bound processing latency rather than an unbounded stale-frame queue.
- Hand-data boundary confirmed by the dynamic clip: the current result schema ends at the COCO-17 wrists. Palm, hand-tip, thumb, and finger points are not present in the model output, so adding them requires a real hand-keypoint model/schema extension rather than an overlay-only drawing change.
- Pixel-space regression check against the committed native one-person benchmark: correct top-left joint locations scored 2745 cyan pixels within the joint neighborhoods; the vertically flipped alternative scored 129.
- Windows x64 Demo rebuild: PASS, Unity BuildPipeline reported 431,124,771 bytes in 8.54 seconds; output inventory is 163 files / 431,128,710 bytes. Rebuilt `HumanVision.Demo.dll` is 25,088 bytes with SHA-256 `273FEC4127E9570156875E1530A230174536777A977E24DFBF4878555BAF3C9C`.
- Standalone smoke run: the player remained responsive for 12 seconds, loaded `humanvision.dll` and private `humanvision_onnxruntime.dll`, and did not load public `onnxruntime.dll`. Its log contained no exception or crash and only the two known VideoPlayer timestamp/color-standard warnings.
- Requested follow-up: after this correction is accepted, add computer USB-camera recognition through a Unity `WebCamTexture` frame source that reuses the asynchronous `HV_SubmitFrame` pipeline. This follow-up is not implemented by the orientation correction and must be scheduled explicitly against the current D1.0 RTSP milestone.

RenderTexture real-time presentation synchronization follow-up:

- Date: 2026-09-05
- User-visible symptom: the VideoPlayer RenderTexture displayed the newest decoded frame while the asynchronous CPU result described an older source frame. Fast runners could therefore leave their boxes and skeletons behind even though the pose coordinates were correct for the frame that was analyzed.
- Root cause: the 4K source was read back and submitted at its full 3840x2160 size, model results were composited over the live texture without a source-frame presentation policy, and VideoPlayer loop frame indices were reused after wraparound. The native latest-frame queue bounded backlog but could not make an old pose geometrically match a newer displayed image.
- Fix: preserve source-frame-driven submission (`VideoPlayer.frameReady`, not Unity render-frame-driven inference), render 4K input into a 1280x720 analysis RenderTexture, and keep a preallocated GPU presentation ring. Presentation begins with a six-frame delay, advances at source-frame cadence, and re-anchors to the result source frame when video/pose skew exceeds four frames. Results more than ten presented frames old are suppressed immediately. Submission IDs are now monotonic across VideoPlayer loops, and loop-boundary readbacks/results are invalidated before they can be presented.
- Web-camera architecture decision: a future `WebCamTexture` source must submit only when `didUpdateThisFrame` is true and reuse the same timestamped latest-frame-wins path. Unity `Update()` may render/interpolate the overlay every frame, but it must not run duplicate inference for the same camera image.
- Expected RED evidence: Unity compilation first failed with 8 missing geometry/presentation-policy references, then 3 missing delayed-frame selector references, then 5 missing adaptive synchronization selector references.
- Focused GREEN jobs: `e0763876` PASS 9/9; `3f5c23a9` PASS 10/10; `8c0008d1` PASS 11/11. Full EditMode jobs `dac971a2` and final `7450b839`: PASS 37/37 each, 0 failures (final run 10 seconds); Unity compilation and Console reported 0 errors.
- Runtime validation input: `Assets\StreamingAssets\HumanVision\Media\4859224-uhd_3840_2160_25fps.mp4`, temporarily configured with `MaxBodies=8`. The source rendered for analysis at 1280x720 and 25 fps; sampled inference was 4.6-5.0 fps, Editor rendering remained above 43 fps, and GPU readback drops/errors remained 0/0.
- Runtime visual evidence: `humanvision_adaptive_t09.png` and `humanvision_adaptive_t14.png` contain no person and no stale skeleton; `humanvision_adaptive_t19.png` contains two people with both Kinect-style skeletons on their bodies. The latter reported a four-frame video delay and an eight-frame result age. SHA-256 values are `B9C0029B22022A519F2CE8C6A74683905D08F36A832BDA83EA09E5AF94807BA7`, `11DF7FC9C6615B21020B55D0BF6237ECABAA3E78CDE5D2F62523CE0F4E8C85F8`, and `D0D54B452E92D43999621F4098BCAD08D5F23031E7CA8E87D0242C787FB7B4F8` respectively.
- The imported scene was restored after validation; its SHA-256 is again `3091403CCBE2AB06B3472A8B5840B64CBCF13CACD9C89073446B32853B58CFBF`. The four modified source/test files match the imported Unity project by SHA-256.
- Windows x64 Demo rebuild: PASS, BuildPipeline reported 438,964,228 bytes in 8.69 seconds; output inventory is 164 files / 438,968,167 bytes. Rebuilt `HumanVision.Demo.dll` is 29,696 bytes with SHA-256 `F921B36BA5B6564CF61C6C2C943169579D2A658BE5A7C67249368C70B311A542`.
- Acceptance boundary: this synchronization change does not make CPU RTMDet + tracker + RTMPose inference run at 30 fps. The 4K clip still measured only 4.6-5.0 inference fps, and it contains two people, so the separate 30 fps / eight-person acceptance target remains unverified.

Windows standalone verification:

- Build command: Unity menu `HumanVision/Build Windows x64 Demo`; the builder includes only the D0.4 Demo scene.
- Artifact: `E:\UnityProject\Human-Vision-SDK-Test\Builds\HumanVisionD04\HumanVisionD04.exe`, SHA-256 `6755298a7f8b5e2ee9ea2b3b09b7166825c5f1933b20713edf5c192dfe17baac`.
- The launched player remained responsive after 12 seconds and loaded `humanvision.dll` plus `humanvision_onnxruntime.dll` 1.29.0. It did not load the AzureKinectExamples public `onnxruntime.dll` or provider DLL for this scene.
- Final Release `humanvision.dll`: 114,688 bytes, SHA-256 `3c81a5b2774ea5cb2944c4dda65b3cb640423e9372465af1c54abcd3d9f178d1`.
- Private `humanvision_onnxruntime.dll`: SHA-256 `69d8e6d3879a3b4001cdc74c8ed9ccc7e7f799a5b847059738323404519ec471`.
- `dumpbin /dependents` confirms `humanvision.dll` depends on `humanvision_onnxruntime.dll`, not `onnxruntime.dll`.
- Standalone model hashes match the locked detector and pose ONNX files; both committed one/two-person MP4 hashes match their D0.3 fixtures.
- Player log contained no exception or crash. It reported two known Windows VideoPlayer warnings for the small H.264 regression clip: skewed timestamp correction and unknown color standard fallback.

Behavior and architecture checks:

- Unity submits frames asynchronously and polls immutable complete snapshots; it never waits for detector and pose work on the main thread.
- Latest-frame-wins behavior and dropped-frame statistics remain owned by the native pipeline.
- Managed body/result buffers, native frame staging, render texture, and GPU readback slots are reused after warm-up; no per-frame JSON is used.
- Unity objects and overlay graphics are updated only on the Unity main thread.
- `MaxBodies` remains runtime configurable and defaults to 4; only the COCO-17 joint schema has fixed per-body capacity.
- The public managed API contains no RTMDet, RTMPose, ONNX Runtime, FFmpeg, or Azure Kinect model types.

Known issues / environment notes:

- The imported AzureKinectExamples package still carries its own public ONNX Runtime 1.10-era binaries. They are intentionally preserved for its features; HumanVision's private import library and renamed runtime prevent same-name loader collisions.
- The D0.4 scene uses Screen Space Overlay UI and a VideoPlayer render texture, so no MainCamera or scene Light is required.
- Model ONNX files and native runtime binaries remain Git-ignored and are copied into the working Unity project/build as external artifacts.
- The two player warnings are media-container compatibility notices from Unity's Windows VideoPlayer. They do not prevent playback or HumanVision inference, but production/field media should use normalized timestamps and explicit color metadata.
- CPU-only 30 fps inference with eight simultaneous people is not yet demonstrated. The RenderTexture presentation ring bounds visual pose/video skew and preserves a responsive render loop, but it does not remove the RTMDet/RTMPose compute bottleneck.

Next milestone: D1.0 RTSP IPC Input.

### D0.3 RTMPose + Tracker + Native Video Benchmark - PASS

- Date: 2026-09-02
- Implementation commit: `68b01ae24d305755f6f1eada4772af2aca179555`
- Host: Windows x64, ONNX Runtime 1.29.0 CPU execution provider
- Generator/compiler: Ninja Multi-Config, MSVC 19.44.35228.0 (v143)
- Regression media reader: FFmpeg 8.1.1, invoked only by the benchmark executable and not linked into HumanVisionCore

Expected RED verification:

```powershell
cmake --preset windows-debug --fresh
cmake --build --preset windows-debug --clean-first
```

- Configure result: exit 0.
- Build result before implementation: exit 1; the acceptance target first reported missing production headers `models/rtmpose/simcc_decoder.h`, `models/rtmpose/pose_affine.h`, and `models/rtmpose/rtmpose_model.h`. The same test target also declared the absent tracker and stats contracts.
- This confirmed that official ROI affine/SimCC behavior, real pose inference, stable IDs, and stage statistics could not pass through detector-only D0.2 code.

Fresh Debug verification:

```powershell
cmake --preset windows-debug --fresh
cmake --build --preset windows-debug --clean-first
ctest --preset windows-debug
```

- Configure: PASS, exit 0.
- Build: PASS, 35/35 build steps, exit 0.
- CTest: PASS, 28/28 tests, 0 failures, 10.53 seconds.

Fresh Release verification:

```powershell
cmake --preset windows-release --fresh
cmake --build --preset windows-release --clean-first
ctest --preset windows-release
```

- Configure: PASS, exit 0.
- Build: PASS, 35/35 build steps, exit 0.
- CTest: PASS, 28/28 tests, 0 failures, 6.86 seconds.
- Final post-instrumentation regressions: Debug 28/28 in 10.19 seconds; Release 28/28 in 6.65 seconds.

Pose/tracker/integration results:

- MMPose-compatible bbox center/scale, 1.25 padding, 192x256 aspect correction, affine mapping, RGB normalization, and source-coordinate restoration pass committed golden tests.
- Synthetic SimCC peak tensors decode 17 joints with the documented `argmax / 2.0` coordinate rule and minimum-axis confidence rule; malformed output tensor contracts are rejected.
- Native RTMPose-s vs official PyTorch golden: 17/17 joints valid, maximum coordinate error `0.000030517578125 px`, maximum score error `0.0012398958206176758`, and ONNX inference time `10.435199737548828 ms` on the isolated official ROI.
- Native RTMDet regression remains within tolerance: maximum box error `0.075927734375 px`, IoU `0.99961433162530111`, native score `0.91604882478713989`.
- Tracker tests pass continuous motion, two missing detections, two-person crossing with reversed detection order, velocity prediction, and unique monotonic IDs.
- C ABI integration returns real boxes, positive unique track IDs, 17 real joints, and stage timings. `detection_interval=2` reports a zero detector stage on the intermediate frame while preserving the ID and rerunning pose on the predicted ROI.
- Runtime `MaxBodies=1/2/4` returns 1/2/2 bodies for the real two-person input, so pose work remains capped at the detector selection stage.
- Official Python reference unit tests pass 4/4; the PyTorch-to-ONNX detector and pose comparison summary remains PASS.
- Stress: all latest-frame and tracker tests passed 20 consecutive repetitions each; the asynchronous one-person, real two-person, and detector-interval C API tests passed 5 consecutive repetitions each.

Native video benchmark commands:

```powershell
build/windows-release/bin/Release/hv_video_benchmark.exe `
  --input tests/testdata/d0_3_one_person.mp4 --width 218 --height 346 `
  --fps 5 --frames 10 --max-bodies 1 `
  --detector-model models/detector/rtmdet_tiny_640.onnx `
  --pose-model models/pose/rtmpose_s_256x192.onnx `
  --output-prefix out/benchmark/d0_3_one_person_max1

build/windows-release/bin/Release/hv_video_benchmark.exe `
  --input tests/testdata/d0_3_two_people.mp4 --width 436 --height 346 `
  --fps 5 --frames 10 --max-bodies 1 `
  --detector-model models/detector/rtmdet_tiny_640.onnx `
  --pose-model models/pose/rtmpose_s_256x192.onnx `
  --output-prefix out/benchmark/d0_3_two_people_max1
```

- The two-person command was repeated with `--max-bodies 2` and `--max-bodies 4` and matching output prefixes.
- One person / MaxBodies 1: 10/10 frames, body count 1~1, 1 unique ID, 17 minimum valid joints, averages `158.061722 ms` detection, `16.725178 ms` pose, `0.003440 ms` tracking, `174.790833 ms` total.
- Two people / MaxBodies 1: 10/10 frames, body count 1~1, 1 unique ID, 17 minimum valid joints, averages `168.703171 ms` detection, `18.091358 ms` pose, `0.003850 ms` tracking, `186.798843 ms` total.
- Two people / MaxBodies 2: 10/10 frames, body count 2~2, 2 unique IDs, 17 minimum valid joints, averages `167.752930 ms` detection, `34.047710 ms` pose, `0.003460 ms` tracking, `201.804367 ms` total.
- Two people / MaxBodies 4: 10/10 frames, body count 2~2, 2 unique IDs, 17 minimum valid joints, averages `167.797073 ms` detection, `33.211170 ms` pose, `0.004400 ms` tracking, `201.013138 ms` total.
- Each run exported per-frame CSV and a JSON summary with first-frame real boxes, IDs, and all 17 joint coordinates under `out/benchmark/`.

Regression media/contracts:

- `d0_3_one_person.mp4`: 10 frames, 218x346 at 5 fps, SHA-256 `20806434a5620aca9e6198782d6882beb6fc53f1e5a0725e48abf128b46f2f94`.
- `d0_3_two_people.mp4`: 10 frames, 436x346 at 5 fps, SHA-256 `62cff448ff24d793b4e06d6776438eb64f5d24cb25ff3c928dcd8cb78f3f513b`.
- Both clips are H.264 encodes of the real locked official-image raw fixtures. Two forced regenerations produced identical hashes; `d0_3_video_manifest.json` records source hashes, settings, and FFmpeg version.
- D0.3 pose fixture regeneration is deterministic; D0.2 fixture hashes remain unchanged.

Artifact checks:

- Release `humanvision.dll`: 114,688 bytes, SHA-256 `18a05d17e6c55b1d3f7f1608fe652d801b54133c359f862f8ce51166553bdcdf`.
- Debug `humanvision.dll`: 916,992 bytes, SHA-256 `4223122db4e6095377409b33fa0c8caa2555103e816458d85eb852d7fb0553f9`.
- Release `hv_video_benchmark.exe`: 84,480 bytes, SHA-256 `c8196b5eae75f56fe084b2c3c944b594c18ed9098e65c7b7cf6a635f55693411`.
- `dumpbin /headers`: Release DLL is x64 PE32+.
- `dumpbin /exports`: public boundary remains exactly the same 10 C ABI exports recorded for D0.2; no model/backend/tracker types are exported.
- `dumpbin /dependents`: HumanVisionCore depends on `onnxruntime.dll` plus the MSVC/UCRT runtime and has no FFmpeg/OpenCV dependency.
- Copied `onnxruntime.dll` SHA-256 remains `69d8e6d3879a3b4001cdc74c8ed9ccc7e7f799a5b847059738323404519ec471`.
- Model ONNX files and ONNX Runtime binaries remain Git-ignored and were not committed.

Known issues / environment notes:

- The sequential CPU benchmark measures deterministic pipeline latency rather than real-time playback throughput. The two-person baseline is approximately `201.8 ms/frame`; D0.4 subsequently verified latest-frame dropping and Unity responsiveness under real playback.
- The committed MP4s are reproducible real-image-derived regression clips, not field-motion footage. Tracker crossing/occlusion behavior is covered deterministically at the native box level; real participant motion remains part of D0.4/D1.1 visual validation.
- The installed Visual Studio host remains Visual Studio 2026 with its v143 compiler rather than the documented Visual Studio 2022 host baseline.
- D0.4 was accepted on the active Unity 2021.3.45f1 project by explicit user decision; no editor upgrade was required.

Next milestone: D0.4 Unity Local Video Demo.

### D0.2 Native ONNX Runtime + RTMDet - PASS

- Date: 2026-09-02
- Implementation commit: `3d2375c5548bec1a54ee2360efc33cd1a9965427`
- Host: Windows x64, ONNX Runtime CPU execution provider
- Generator/compiler: Ninja Multi-Config, MSVC 19.44.35228.0 (v143)
- Native ONNX Runtime: 1.29.0 Windows x64
- ONNX Runtime release archive SHA-256: `c9b4b7086b529ad814f428c1bad028e20a25d7dc0699836775faace4ab5b78b2`
- ONNX Runtime package commit: `2e2543fbe9fae542f921d47a72d21d5a4ef0b710`
- ONNX Runtime DLL SHA-256: `69d8e6d3879a3b4001cdc74c8ed9ccc7e7f799a5b847059738323404519ec471`

Expected RED verification:

```powershell
cmake --preset windows-debug --fresh
cmake --build --preset windows-debug --clean-first
```

- Configure result: exit 0.
- Build result before implementation: exit 1 because the acceptance tests required the absent production headers `core/latest_frame_slot.h`, `core/result_snapshot_store.h`, `backend/onnx/onnx_runtime_backend.h`, and RTMDet modules.
- This confirmed that asynchronous latest-frame behavior, immutable complete snapshots, generic ONNX execution, and RTMDet preprocessing/postprocessing could not pass through test-only stubs.

Dependency setup and developer environment:

```powershell
powershell -ExecutionPolicy Bypass -File tools\setup\download_onnxruntime.ps1
```

```bat
call "D:\Microsoft Visual Studio\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64 -vcvars_ver=14.44
```

- The setup script verifies the existing package commit and runtime DLL hash, verifies the archive hash on download, and leaves ONNX Runtime binaries Git-ignored.

Fresh Debug verification:

```powershell
cmake --preset windows-debug --fresh
cmake --build --preset windows-debug --clean-first
ctest --preset windows-debug
```

- Configure: PASS, exit 0.
- Build: PASS, 22/22 build steps, exit 0.
- CTest: PASS, 15/15 tests, 0 failures, 6.20 seconds.

Fresh Release verification:

```powershell
cmake --preset windows-release --fresh
cmake --build --preset windows-release --clean-first
ctest --preset windows-release
```

- Configure: PASS, exit 0.
- Build: PASS, 22/22 build steps, exit 0.
- CTest: PASS, 15/15 tests, 0 failures, 3.95 seconds.
- A final incremental Release regression after documentation/setup refinements also passed 15/15 tests in 3.60 seconds.

Acceptance and golden results:

- C ABI configuration tests cover invalid config/model errors, create/destroy cycles, unsupported pixel formats, caller-buffer ownership, and runtime `MaxBodies` values 1/2/4/6/8.
- Latest-frame tests use a deterministic slow worker and confirm that the newest frame wins while overwritten frames increment dropped-frame statistics.
- Snapshot capacity tests confirm that insufficient destination capacity reports the required count without a partial copy.
- The generic ONNX backend executes a mathematical add-one graph; detector acceptance never uses fixed boxes or fake joints.
- RTMDet preprocessing matches the committed official golden tensor samples for RGBA32, BGRA32, RGB24, and BGR24 input.
- Official-image native/Python comparison: one real detection, maximum box error `0.075927734375 px`, IoU `0.99961433162530111`, native score `0.91604882478713989`, and ONNX inference time `112.90849304199219 ms`.
- Real two-person composite reference produces two detections. The native result returns one body at `MaxBodies=1` and two at `MaxBodies=2`, proving that body capacity is selected at runtime rather than hard-coded.
- Concurrency stress: latest-frame tests passed 20 consecutive repetitions; asynchronous real-detector C API test passed 5 consecutive repetitions.
- D0.1 Python reference regression: PASS, 4/4 tests, 0 failures.

Artifact checks:

- Release: `build/windows-release/bin/Release/humanvision.dll`, 81,920 bytes, SHA-256 `5bb16b9c9c71d646ea753bbbe071c5617f0519a543c485116a363e4966ffb81c3`.
- Debug: `build/windows-debug/bin/Debug/humanvision.dll`, 366,592 bytes.
- `dumpbin /headers`: x64 PE32+ DLL.
- `dumpbin /exports`: exactly 10 public C ABI exports: `HV_Create`, `HV_Destroy`, `HV_GetBodies`, `HV_GetBodyCount`, `HV_GetLastError`, `HV_GetLatestResultMeta`, `HV_GetStats`, `HV_GetVersionString`, `HV_Reconfigure`, and `HV_SubmitFrame`.
- The Release output contains the required `onnxruntime.dll`; its copied hash matches the verified source DLL hash above. `onnxruntime_providers_shared.dll` is also copied.
- Model ONNX files and ONNX Runtime binaries are not staged or committed.
- Integration/golden test: the official-image and real two-person RTMDet comparisons above are the D0.2 golden tests.
- Milestone video benchmark: not applicable to D0.2; D0.3 owns the native video throughput/latency benchmark.

Known issues / environment notes:

- D0.2 intentionally publishes detector-only bodies with `track_id=-1` and invalid/zero joints. RTMPose, stable tracking, detector interval behavior, and video benchmarking belong to D0.3.
- The installed Visual Studio host remains Visual Studio 2026 with the v143 compiler, rather than the documented Visual Studio 2022 host baseline. Both Debug and Release native outputs are verified.
- D0.4 was accepted on Unity 2021.3.45f1 by explicit user decision; the historical Unity 2022.3 LTS baseline was not applied to this working project.

Next milestone: D0.3 RTMPose + Tracker + Native Video Benchmark.

### D0.1 Python/OpenMMLab Reference + ONNX Contract - PASS

- Date: 2026-09-01
- Implementation commit: `3990968cf0420b0bc0f6a53684642cdc34738144`
- Host: Windows x64, CPU reference inference
- Python: 3.10.21 (uv-managed CPython)
- PyTorch / TorchVision: 2.1.0+cpu / 0.16.0+cpu
- OpenMMLab: MMCV 2.1.0, MMDetection 3.2.0, MMPose 1.3.2, MMDeploy 1.3.1
- ONNX / ONNX Runtime Python: 1.15.0 / 1.23.2
- Reference media: official MMDeploy `demo/resources/human-pose.jpg`, SHA-256 `dd25fd8186e9ce27625520e24ac13ec6747316e51d20b124d3271c5764686d4e`

Locked official sources:

- MMDetection `v3.2.0`, commit `fe3f809a0a514189baf889aa358c498d51ee36cd`.
- MMPose `v1.3.2`, commit `5408bc76f5b848cf925a0d1857899011d8c5b497`.
- MMDeploy `v1.3.1`, commit `bc75c9d6c8940aa03d0e1e5b5962bd930478ba77`.
- RTMDet-tiny checkpoint SHA-256: `78e30dcce0c6f594eaff0d6977b84b4103688b4aff0ad1aa16008a8cc854a7fb`.
- RTMPose-s checkpoint SHA-256: `29dcacbb5c5f3ab2f03a67fedcb58cf7287f93b9a8a9d893f42416b63fc304ba`.

Expected RED verification:

```powershell
py -3.13 -m unittest discover -s tests\reference -v
```

- Result before implementing `tools.reference.contracts`: exit 1, 4/4 tests failed because the required D0.1 contract module was absent.
- This confirmed that model metadata completeness and model-file SHA validation could not pass without production contract code.

Final reference/export/comparison verification:

```powershell
.venv-reference\Scripts\python.exe -m unittest discover -s tests\reference -v
.venv-reference\Scripts\python.exe -m tools.reference.run_reference --device cpu
.venv-reference\Scripts\python.exe -m tools.reference.export_models --model all --device cpu
.venv-reference\Scripts\python.exe -m tools.reference.compare_onnx
```

- Contract unit tests: PASS, 4/4 tests, 0 failures.
- Official PyTorch reference: PASS, 1 person detection and 17 COCO joints.
- MMDeploy export: PASS for RTMDet-tiny and RTMPose-s; both graphs pass `onnx.checker` and load in ONNX Runtime CPU.
- Detector comparison: PASS; count 1/1, maximum source-coordinate box error `0.000033021 px`, IoU `0.999999682`, score error `1.19209e-7` (limits: `1.5 px`, `0.99`, `0.01`).
- Pose comparison: PASS; 17 joints, maximum restored coordinate error `0 px`, maximum score error `1.31130e-6`, maximum raw SimCC error `5.82635e-6` (limits: `0.5 px`, `0.005`, `0.002`).
- D0.0 native regression: PASS in Debug and Release, 1/1 CTest each, 0 failures.

Artifacts/contracts:

- Detector ONNX: `models/detector/rtmdet_tiny_640.onnx`, 22,289,445 bytes, SHA-256 `6d0d4e5da97772cbc8d25368f7796b1250fdf12c61861b228d31b321fc519e3d`.
- Pose ONNX: `models/pose/rtmpose_s_256x192.onnx`, 21,916,761 bytes, SHA-256 `9060b6cf176a49ba687feb993830b18293cc06b6675c5231c1e388d4e7a1c3ef`.
- ONNX/checkpoint binaries remain Git-ignored. Reproduction commands, exact environment snapshot, official source/checkpoint locations, model contracts, golden outputs, and numerical comparison results are committed.
- Integration/golden test: the official image PyTorch-to-ONNX comparisons above are the D0.1 golden tests.
- Benchmark media/settings/FPS/latency: not applicable to D0.1.

Known issues / environment notes:

- ONNX Runtime 1.29.0 does not publish a Windows `cp310` wheel, so the Python reference environment uses the last available official Windows `cp310` wheel, 1.23.2. The native D0.2 dependency remains the plan-locked ONNX Runtime 1.29.0 CPU x64 package.
- The MMDeploy `tools/deploy.py` CLI produced a valid detector graph, then failed only in its post-export MMDetection visualization because the exported label tensor is float. `export_models.py` uses the official `mmdeploy.apis.torch2onnx` API to omit that unrelated visualization step; the resulting graph passes structure and numerical verification.
- Pinned OpenMMLab emits registry/deprecation/tracer warnings during export on this Windows stack. The locked source/checkpoint checks, ONNX checker, model contract hashes, and numerical comparisons all pass.

Next milestone: D0.2 Native ONNX Runtime + RTMDet.

### D0.0 Repository & Build Bootstrap - PASS

- Date: 2026-09-01
- Implementation commit: `5114449e8d331485fdae4daaacc942cd44ccc093`
- Host: Windows x64
- Generator: Ninja Multi-Config
- Compiler: MSVC 19.44.35228.0 from VCTools 14.44.35207 (v143)
- CMake: 4.3.1-msvc1 (project minimum remains 3.24)
- GoogleTest: pinned commit `b514bdc898e2951020cbdca1304b75f5950d1f59` (`v1.15.2`)

Developer environment command used before configure/build:

```bat
call "D:\Microsoft Visual Studio\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64 -vcvars_ver=14.44
```

Expected RED verification:

```powershell
cmake --preset windows-debug --fresh
cmake --build --preset windows-debug
```

- Configure result: exit 0.
- Build result before implementing `HV_GetVersionString`: exit 1 while linking the smoke test because the DLL had no exported implementation/import library (`LNK1104` for `native\Debug\humanvision.lib`).
- This confirmed that the smoke test could not pass without the production version function.

Fresh Debug verification:

```powershell
cmake --preset windows-debug --fresh
cmake --build --preset windows-debug --clean-first
ctest --preset windows-debug
```

- Configure: PASS, exit 0.
- Build: PASS, 8/8 build steps, exit 0.
- CTest: PASS, 1/1 tests, 0 failures (`SdkVersion.IsNonEmpty`).

Fresh Release verification:

```powershell
cmake --preset windows-release --fresh
cmake --build --preset windows-release --clean-first
ctest --preset windows-release
```

- Configure: PASS, exit 0.
- Build: PASS, 8/8 build steps, exit 0.
- CTest: PASS, 1/1 tests, 0 failures (`SdkVersion.IsNonEmpty`).

Artifact checks:

- Debug: `build/windows-debug/bin/Debug/humanvision.dll` (52,224 bytes).
- Release: `build/windows-release/bin/Release/humanvision.dll` (9,728 bytes).
- `dumpbin /headers`: `8664 machine (x64)`, PE32+ DLL.
- `dumpbin /exports`: one D0.0 export, `HV_GetVersionString`.
- Model/runtime dependency: none.
- Integration/golden test: not applicable to D0.0.
- Benchmark media/settings/FPS/latency: not applicable to D0.0.

Known issues / environment notes:

- The installed Visual Studio host is Visual Studio 2026 18.9.1, while `TOOLCHAIN.md` names Visual Studio 2022 as the baseline. The verified build uses the installed v143 compiler through `VsDevCmd` plus Ninja because the VS 2026 MSBuild host does not include the v143 MSBuild platform targets.
- The UnitySkills project reports Unity 2021.3.45f1 and project `Human-Vision-SDK-Test`. D0.0 was native-only, and D0.4 later accepted this Unity version by explicit user decision.

## Advancement rule

Only mark a milestone complete when its acceptance criteria in `CODEX_DEMO_EXECUTION_PLAN.md` are met with real outputs. Then update `Current milestone` to the next item before implementing it.

Task 6 final focused SimCC check 1/1 PASS; final default native builds PASS. Current work advances to Task 7 common services. Model-pack generation assets are retained; source archives remain cached.
