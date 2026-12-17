# Unity 6.7 起的 UPM 发布签名

## v0.4.5 正式版

使用 tools/package/release-045-authority.json。SDK 0.4.5 精确依赖 Input 0.1.5。Windows 新增可选 humanvision_winvideo.dll，原有九个 Windows DLL 和八个 Android 库保持不变。公开发布 RKNN-OFF，本地 RKNN-ON 单独签名，禁止公开上传。详见[升级和回滚说明](../reports/2026-12-17-v045-release.md)。

## v0.4.4 正式版

使用 `tools/package/release-044-authority.json`。SDK 0.4.4 精确依赖 Input 0.1.4。两包由同一 Unity 组织签名，沿用 0.4.3 和 0.1.3 的原生构建。公开附件仅包含 RKNN-OFF 版。RKNN-ON 同版本替代包仅在本地交付。新项目先导入 Input，再导入 SDK。旧工程同步替换两条引用并复核锁文件及缓存，移除临时热修复。详见[升级说明](../reports/2026-12-15-v044-release.md)。

## v0.4.3 正式版

本版使用 `tools/package/release-043-authority.json` 核对 SDK 0.4.3 与 Input 0.1.3。正式 tgz 必须经组织签名。公开 Android 库使用 RKNN-OFF。RKNN-ON 替代包仅在本地提供，禁止上传到公开 Release。旧版命令和清单只作历史记录。

SDK 和 Input 都需要来自同一个已确认的发布组织。正式入口是 `tools/package/package_release_snapshot.py`。下方历版命令仅记录历史流程，今后打包须增加此处的签名参数，已发布的版本、校验值与标签保持原样。

## RTSP 预览升级检查

2026-12-15 的[原画采样修复](../reports/2026-12-15-rtsp-preview-sampling.md)和[空闲纹理利用优化](../reports/2026-12-15-rtsp-preview-cadence.md)在 Input 的 `Runtime/NativeLiveFrameConsumer.cs`。主包在 `HumanVisionNativeFrameSource` 和 `HumanVisionSdk.RuntimeDiagnostics` 接入同步状态。历史 SDK 0.4.3 和 Input 0.1.3 签名包不含此修复。升级检查同时核对两端的实际代码。

1. 下次正式发包时一起递增两包版本和对应版本常量，主包的 `dependencies.com.blazetc.humanvision.input` 精确锁定新 Input。复核本地 RKNN 配套资源所绑定的两包版本及原生哈希。保留旧标签、签名文件及 `release-043-authority.json`。
2. 在有图形设备的隔离 Unity 工程串行跑 `NativeLiveFrameConsumerTests`、`NativeLiveDefaultSamplingFenceTests` 和主包的 `NativeLiveAttachmentTests`、`NativePreviewOwnershipTests`。用真实插件跑 `NativeLayoutsMatchVersionOne`，另建无插件工程跑 `MissingInputPluginIsActionable`。完整 Input PlayMode 包含 `PreviewWithoutInferencePackage`，须在有 Input 插件、尚未安装主 SDK 的环境运行。核对 XML 的实际用例、失败数、跳过数和吞吐记录。用 `HV_INPUT_TEST_VIDEO` 指定本地生命周期测试视频。
3. 更新各包 `asset-sha256.json`，审查新版本的完整 authority。按下文用新清单运行 `--verify-only`，经授权后走组织签名流程。`package_input.py --unsigned-local` 仅供开发使用，也会拒绝过期索引。
4. 在干净工程先安装 Input tgz，验证后安装主 SDK tgz。检查组织签名与信任状态。使用与待验包对应的源码检出运行以下命令，`$project` 指向 Unity 已完成导入的工程。它只读核对两个直接本地归档、manifest、lock、精确依赖、关键源码及测试的索引与 PackageCache 字节。若有多个缓存副本，在独立干净工程复核，不删除客户缓存。

```powershell
py -3 -B tools/package/check_preview_upgrade.py --project "$project"
if ($LASTEXITCODE) { throw '预览代码或安装依赖不一致' }
```

5. 升级使用过业务补丁的工程时，确认清单和锁文件都已指向经验证的新配套包，排除旧 `livefix1`、嵌入包和离线源码重复加载。重新执行实际项目编译、预览、同帧原图拍照、重连和退出重入。对 Git UPM 核实两包的不可变提交及解析后的源码，对离线包核实 `Assets/HumanVisionInput/Runtime/NativeLiveFrameConsumer.cs`。上面的 tarball 检查不覆盖这两种安装形式。
6. 在目标机提供与故障版本相同的 4K 输入。记录独立的 Unity 呈现间隔、原画序号增量、分析发布和推理新结果。中途开启日志导出，确认 `statistics` 带有 `[HVLive]` 和 `sparePumps`。帧龄、较长帧间隔和头像成功率都要复核，不能只看平均帧率。
7. 对照[Android Vulkan 预览尺寸与故障定位](../reports/2026-12-15-rtsp-vulkan-preview-size.md)，用上一版保存的配置验证默认原画，再用同一条 4K 流分别验收 1080p、720p。每次重新打开输入，核对 `limit`、`decoded`、`preview`、Unity 纹理和同帧照片尺寸。分析尺寸、识别档位及输入流应保持一致。关闭预览时确认推理仍能推进。分开报告 GPU 转换耗时、预览新帧、骨骼新结果及帧间隔。手机和 RK3588 各自保留原画对照。
8. 运行 `py -3 -B tests/reference/test_rtsp_preview_log.py -v`。对每个现场会话单独运行 `py -3 -B tools/test/analyze_rtsp_preview_log.py "<diagnostics-0.log>"`。如有持续超时、画面停留而骨骼前进或解码前进但预览未发布，查同一来源和代次的 `[HVLive]`、错误及回收计数。未解释的停顿应在升级前复现并纳入回归。旧日志缺少等待字段时应明确证据止于哪一步。

## 发布前准备

1. 在 [Unity Cloud](https://cloud.unity.com) 为本次发布确认组织，复制 Organization ID。不要填公司简称、作者、项目 ID 或 Android 包名。SDK 与 Input 一起递增版本，同步改 SDK 对 Input 的精确依赖，完成新版本的源码清单审查。禁止直接重签并覆盖已发布的同名文件。
2. 使用 PowerShell 7、Python 3.13 和项目 Android NDK，在隔离目录执行。下例的 `$src` 是待发行源目录，`$authority` 是该版本审核后的清单路径，`$work` 是本次全新输出目录。先执行源码核对。它不等于签名验收。
3. CI 使用 [Unity 官方 UPM CLI](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-command-line/upm-cli-install)，由服务账号提供 Package Manager Package Signer 权限。仅由 CI 密钥库设置 `UPM_SERVICE_ACCOUNT_KEY_ID` 和 `UPM_SERVICE_ACCOUNT_KEY_SECRET`，勿写进仓库、日志或聊天。下例从环境获取数字组织 ID，`$cli` 指向官方命令行程序。

```powershell
$pack = 'tools/package/package_release_snapshot.py'
$org = $env:HV_UNITY_ORGANIZATION_ID
py -3 -B $pack --source-root $src --authority $authority --verify-only
if ($LASTEXITCODE) { throw '源码审查失败' }
py -3 -B $pack --source-root $src --authority $authority --output "$work/release" --organization-id $org --upm-cli $cli
if ($LASTEXITCODE) { throw '签名或发行检查失败' }
```

## 由已登录的 Unity Editor 签名

没有 CI 服务账号时可按 [Client.Pack 官方文档](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-sign-api) 使用已加入目标组织的账号。仅执行上文的源码检查，再执行下方两步，中间由 Editor 签名。

```powershell
py -3 -B $pack --source-root $src --authority $authority --prepare-signing --output "$work/input"
if ($LASTEXITCODE) { throw '签名输入准备失败' }
```

保留输入目录外层由脚本创建的空 Git 仓库边界，它阻止打包器把外层检出的远端与提交号误写进包。只向 Unity 传入两个子目录，边界不会进入归档。脚本先核对每个源文件的哈希，按 Unity 的双空格缩进与 LF 规则生成 `package.json`，同步更新 `asset-sha256.json` 中的这一项。此后禁止再次修改内容。

新建空目录 `$work/signed`。在 Unity 6.7 Editor 依次使用 `UnityEditor.PackageManager.Client.Pack(packageFolder, targetFolder, ownerOrgId)`，将 `packageFolder` 分别设为 `$work/input/com.blazetc.humanvision.input` 和 `$work/input/com.blazetc.humanvision`，目标设为 `$work/signed`，第三个参数使用同一个组织 ID 字符串。每次等待 `PackRequest.IsCompleted` 且 `Status == StatusCode.Success`。发现错误立即停止。禁止手工修改压缩包或删减 `Samples~`、`RuntimeData~` 等内容。

```powershell
py -3 -B $pack --source-root $src --authority $authority --organization-id $org --signed-upm-dir "$work/signed" --output "$work/release"
if ($LASTEXITCODE) { throw '签名或发行检查失败' }
```

## 发行检查

- 两包全部核验通过才生成最终目录。校验 Unity 签名、证书链、所含 RFC 3161 时间戳、归档摘要、包名与版本、签名组织和所有文件字节。无法确认组织、格式未知、签名不可信或文件集合不同都会停止。按实签样本核对 `ownerOrgId`、`ownerOrgName` 和 `publishingChannel`。使用真实两包做正向和错组织反向验证。Unity 官方注册表包只能验证通用签名路径。
- 对照 `source-snapshot.json` 中的 `upm_signing.mode == "signed"`、两份签名记录及最终 `SHA256SUMS.txt`。离线 `.unitypackage`、Git 标签和 APK 签名是独立交付项。开发用 `--unsigned-local` 会明确标记为本地用途。旧的 `package_input.py`、`package_upm.py` 只接受显式本地导出。禁止把这类归档送入对外发布。
- 在默认安全策略的实际工程，先导入签好的 Input，再导入签好的 SDK。检查 Package Manager 的签名、签名组织、实际版本、两包缺签警告、依赖锁和 Console。验证模型、插件、导入 Sample、Play Mode 和构建。签名不能追溯改变已安装的旧包，需要切换到新签名归档。
- 根据 [Unity 包安全设置](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-pkg-sec-settings)，外部组织签名仍可能触发信任提示或被项目拒绝。不要降低安全阈值。单独记录签名是否有效和目标工程是否信任该组织。其他插件的警告单独处理。

# v0.4.2 正式版

SDK 0.4.2 和 Input 0.1.2 使用同一标签 `v0.4.2`。发布复用现场验收 AAR 中的 Android Input SO，保留现有 Windows 和公开 Android SDK 核心库。公共 Android SDK 使用 RKNN-OFF，完整 RKNN-ON 资源按版本作本地交付。[变更与验证范围](../../upm/com.blazetc.humanvision/Documentation/reports/2026-11-30-v042-release.md)

```powershell
py -3 tools/package/package_release_snapshot.py --authority tools/package/release-042-authority.json --verify-only
py -3 tools/package/check_input_package.py --root upm/com.blazetc.humanvision.input
py -3 tools/maintenance/check_architecture_boundaries.py
py -3 tools/maintenance/generate_component_catalog.py --check
py -3 tools/test/verify_upm_git_newlines.py
py -3 -m unittest discover -s tools/package -p test_package_release_snapshot.py
py -3 tools/package/package_release_snapshot.py --authority tools/package/release-042-authority.json --output out/releases/v0.4.2-final
```

确认定向 Unity EditMode、PlayMode、独立原生 Input、真实 UPM 和离线导入。按最终提交和注释标签生成八个公开附件。上传草稿并重新下载校验全部附件后发布正式版。单独记录一加实测、RK3588 客户反馈及各业务流程的验收情况。

# v0.4.1 正式版

SDK 0.4.1 和 Input 0.1.1 同用 `v0.4.1`。Android 原图桥修复随 Input 新库交付，Runtime Prefab Acceptance 的 UGUI 与场景点线随 SDK Samples 交付。公共 Android SDK 为 RKNN-OFF，匹配的完整 RKNN-ON SDK 与私有模型和厂商库走本地交付。[变更与验证范围](../reports/2026-11-24-v041-release.md)

先验证原生 SDK、Input、Unity 编辑器和 Sample。覆盖 Android Vulkan loader 入口保护、设备代次、停用预览时的资源所有权，保持发布过的 C ABI 和 Windows 导出序号。用 Input-first 的干净项目验证 UPM 和离线包，加载实际公共库与模型，检查 Sample 能导入并通过场景引用启动。

```powershell
py -3 tools/package/package_release_snapshot.py --authority tools/package/release-041-authority.json --verify-only
py -3 tools/package/check_input_package.py --root upm/com.blazetc.humanvision.input
py -3 tools/maintenance/check_architecture_boundaries.py
py -3 tools/maintenance/generate_component_catalog.py --check
py -3 tools/test/verify_upm_git_newlines.py
py -3 -m unittest discover -s tools/package -p test_package_release_snapshot.py
py -3 tools/package/package_release_snapshot.py --authority tools/package/release-041-authority.json --output out/releases/v0.4.1-final
```

若审计机使用其他 NDK 安装位置，将 `HV_ANDROID_NDK` 设为含 Windows LLVM 工具和 ARM64/API 26 sysroot 的 NDK 根目录。

以最终 main 及注释标签生成公开附件。上传 GitHub 草稿后重新下载，按 `SHA256SUMS.txt` 核对全部附件和仓库上的提交，再发布为正式版。区分公共 APK/包检查、一加 Vulkan 实测、RK3588 现场验收。以下为以前版本的流程。

# v0.4.0 正式版

SDK0.4.0 / Input0.1.0统一使用v0.4.0，用户已授权合并main、上传并发布正式版。原生/managed/API保持兼容。公开Android SDK为RKNN-OFF，完整RKNN-ON SDK和私有模型/vendor仍本地交付，不能上传GitHub。

发布入口是tools/package/release-040-authority.json，固定两包全部文件、GUID和native字节。安装Input后再SDK，验收两unitypackage与tgz/UPM真实导入和Windows模型初始化。维护报告见[0.4.0发布说明](../reports/2026-11-24-v040-release.md)。

```powershell
py -3 tools/package/package_release_snapshot.py --authority tools/package/release-040-authority.json --verify-only
py -3 tools/package/check_input_package.py --root upm/com.blazetc.humanvision.input
py -3 tools/maintenance/check_architecture_boundaries.py
py -3 tools/maintenance/generate_component_catalog.py --check
py -3 tools/test/verify_upm_git_newlines.py
py -3 -m unittest discover -s tools/package -p test_package_release_snapshot.py
py -3 tools/package/package_release_snapshot.py --authority tools/package/release-040-authority.json --output out/releases/v0.4.0-final
```

最后验证冻结后从最终main提交构建八个公共附件；推送main及带注释v0.4.0标签。先创建draft Release、上传并下载逐一核对SHA，再设置draft=false、prerelease=false、latest=true。不得force-push或覆盖已有标签，保留所有缓存、工作树和用户修改。设备性能与模型分发资格仍单独报告。以下版本保留历史流程。

# v0.4.0-preview.17 Android RTSP 首帧与独立预览

SDK `0.4.0-preview.17` 和 Input `0.1.0-preview.10` 使用同一 Git 标签。先安装 Input，再安装 SDK。发布包含 HLK-AL00 AVC 首帧修复、Runtime Prefab 实时骨骼预览与精确同帧拍照，以及可用匹配本地资源启用的 Android 超低档。

```powershell
pwsh -NoProfile -File tools/package/build_input_native.ps1 -Platform Android -ApiLevel 26 -RunTests
py -3.13 tools/package/check_input_package.py --root upm/com.blazetc.humanvision.input
py -3.13 tools/package/test_package_release_snapshot.py
py -3.13 tools/maintenance/check_architecture_boundaries.py
py -3.13 tools/maintenance/generate_component_catalog.py --check
py -3.13 tools/test/verify_upm_git_newlines.py
py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview17-authority.json --verify-only
py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview17-authority.json --output out/releases/v0.4.0-preview.17-final
```

从最终提交生成八个附件，核对远端带注释标签与附件 SHA-256。从草稿下载校验后发布 prerelease。Android CPU、RKNN 及超低档使用匹配发布版本的本地模型资源。RK3588 驱动、持续吞吐和业务动作以目标设备验收为准。见[验证报告](../../upm/com.blazetc.humanvision/Documentation/reports/2026-11-19-preview17-hlk-and-live-preview.md)。

# v0.4.0-preview.16 Android RTSP 高清预览

SDK `0.4.0-preview.16` 和 Input `0.1.0-preview.9` 使用同一 Git 标签。先安装 Input，再安装 SDK。Android CPU 与 RK3588 NPU 使用匹配的本地资源。Android RTSP 高清与低档分析分路可同批提交，也可按各自槽位独立推进。Runtime Prefab 默认使用相机像素作为同帧底图。

```powershell
pwsh -NoProfile -File tools/package/build_input_native.ps1 -Platform Android -ApiLevel 26 -RunTests
py -3.13 tools/package/check_input_package.py --root upm/com.blazetc.humanvision.input
py -3.13 tools/package/test_package_release_snapshot.py
py -3.13 tools/maintenance/check_architecture_boundaries.py
py -3.13 tools/maintenance/generate_component_catalog.py --check
py -3.13 tools/test/verify_upm_git_newlines.py
py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview16-authority.json --verify-only
py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview16-authority.json --output out/releases/v0.4.0-preview.16-final
```

从最终提交生成八个公共附件。核对远端带注释标签指向最终提交，从草稿下载八个附件并逐个核验 SHA-256，再发布 prerelease。RKNN 资源和设备验收 APK 使用本地交付路径。OnePlus 的结果覆盖共享 Android 输入分路和 NCNN Vulkan 后端，RK3588 NPU 与业务实机验收仍待执行。见[公开验证报告](../../upm/com.blazetc.humanvision/Documentation/reports/2026-11-18-preview16-rtsp-hd-preview.md)。

# v0.4.0-preview.15 RTSP 同帧画面与槽位跟踪

SDK `0.4.0-preview.15` 和 Input `0.1.0-preview.8` 使用同一 Git 标签。先安装 Input，再安装 SDK。Android RK3588 使用匹配的本地资源包。

```powershell
pwsh -NoProfile -File tools/package/build_input_native.ps1 -Platform Android -ApiLevel 26 -RunTests
py -3.13 tools/package/check_input_package.py --root upm/com.blazetc.humanvision.input
py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview15-authority.json --verify-only
py -3.13 tools/package/test_package_release_snapshot.py
py -3.13 tools/maintenance/check_architecture_boundaries.py
py -3.13 tools/maintenance/generate_component_catalog.py --check
py -3.13 tools/test/verify_upm_git_newlines.py
py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview15-authority.json --output out/releases/v0.4.0-preview.15-final
```

从最终提交生成八个公共附件。校验远端带注释的标签，下载草稿中的八个附件逐个核对 SHA-256，再发布 prerelease。本地 RKNN 资源和测试 APK 沿本地交付路径管理。见[同帧画面验收报告](../reports/2026-11-17-rtsp-preview-cadence.md)。

# v0.4.0-preview.14 RTSP 选流与独立识别输入

SDK `0.4.0-preview.14` 与 Input `0.1.0-preview.7` 使用同一 Git 标签。Android 与 Windows 的 Input 原生库为新版。Git UPM 或离线导入均先装 Input，再装 SDK。需运行 RK3588 NPU 的项目另装匹配新版 Input 哈希的本地资源。

```powershell
pwsh -NoProfile -File tools/package/build_input_native.ps1 -Platform Android -ApiLevel 26 -RunTests
py -3.13 tools/package/check_input_package.py --root upm/com.blazetc.humanvision.input
py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview14-authority.json --verify-only
py -3.13 tools/package/test_package_release_snapshot.py
py -3.13 tools/maintenance/check_architecture_boundaries.py
py -3.13 tools/maintenance/generate_component_catalog.py --check
py -3.13 tools/test/verify_upm_git_newlines.py
py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview14-authority.json --output out/releases/v0.4.0-preview.14-final
```

从最终提交构建八个附件，下载草稿附件并核对 SHA-256 后发布。公共附件包含两个包、两个 Samples 和安装资料。私有 Android RKNN 模型、厂商库、本地补充包、测试 APK 与业务视频由原有本地路径管理。

# v0.4.0-preview.13 场地预览同帧修复

从包含 RK3588 三档接入的 SDK 主线发布 0.4.0-preview.13，Input 使用 0.1.0-preview.6。
`tools/package/release-preview13-authority.json` 固定两个 UPM 包的文件、GUID 和原生库校验范围。
由最终提交生成两个 `.tgz`、两个 `.unitypackage`、README、资产索引、源提交记录及 SHA-256 清单。
验证先装 Input 再装 SDK，以及两个 Git UPM 子目录按同一个发布标签安装。

公共 Release 发布 SDK 和 Input。Android CPU 独立 ONNX、RKNN 模型、`librknnrt.so`、
完整本地补充包、业务录像和本地测试 APK 留在原有本地交付范围内。
详细验证和设备边界见[本轮报告](../reports/2026-11-16-preview13-venue-overlay.md)。

```powershell
py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview13-authority.json --verify-only
py -3.13 tools/package/test_package_release_snapshot.py
py -3.13 tools/maintenance/check_architecture_boundaries.py
py -3.13 tools/maintenance/generate_component_catalog.py --check
py -3.13 tools/test/verify_upm_git_newlines.py
py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview13-authority.json --output out/releases/v0.4.0-preview.13-final
```

核对远端主线后快进，使用 annotated tag 指向最终提交。在 draft prerelease 上传并下载核验八个附件的 SHA-256，再发布。

# v0.4.0-preview.12 Windows YOLO

使用 `tools/package/release-preview12-authority.json` 生成八个标准附件。公开验收媒体只使用 DancingTest。
Editor 与 Player 的 Windows CPU、DirectML 各验证三个档位，核对实际后端、模型和区域配对。
升级验证同时检查离线包、Git UPM 与原有本地 Android 资源索引。详见[本轮报告](../reports/2026-11-08-preview12-windows-yolo.md)。

# v0.4.0-preview.11 发布

SDK 0.4.0-preview.11 / Input 0.1.0-preview.6。包含项目级启动配置、可选 Runtime Prefab Acceptance 和 Android 共用输入调度。以 `tools/package/release-preview11-authority.json` 从最终 Git 提交生成八个标准附件，核对 Git UPM 及 Input-first 离线安装。公开验收媒体只使用 DancingTest。Release 共九件附件，包含一段 DancingTest GIF。原生导出、Editor 安装和 Android 真机五人验证见[本轮报告](../reports/2026-11-08-preview11-runtime-input.md)。

本地双模式资源使用与新版 Input 哈希相符的私有补充包。公共附件按原有评估和分发边界生成。

# v0.4.0-preview.10 发布

SDK 0.4.0-preview.10 / Input 0.1.0-preview.5。Runtime Prefab 在左侧输入预览绘制识别区域，
并按对应 index 在右侧重绘骨骼。使用 `tools/package/release-preview10-authority.json` 校验并从最终提交生成八个附件。
确认 Package Manager 两个 Samples 和离线包的 Input-first 导入，播放 Exercise2 RTSP 验证自定义区域和空区域。
校验远端 Git 标签提交及 GitHub 草稿的八个附件大小、SHA-256 后发布 prerelease。
# v0.4.0-preview.9 发布

SDK 0.4.0-preview.9 / Input 0.1.0-preview.5。Unity Package Manager 提供 SDK Settings 和 Runtime Prefab，
离线样例归入 Assets/HumanVision/Samples。以 `tools/package/release-preview9-authority.json` 验证并生成
最终提交对应的八个附件。原生库、输入包和模型按 preview.8 哈希校验。

运行架构、公共 API、打包工具、Git 包换行、Windows SDK 测试和样例实际导入检查。
核验 Runtime Prefab 的 RTSP 配对以及保存区域按 index 读取。OnePlus 短测是本地验收 APK 的设备记录，
见[发布验证](../reports/2026-11-06-runtime-prefab-preview9.md)。

核对远端 main 后快进并推送 annotated tag。在 draft prerelease 上传标准附件并复下载核对 SHA-256，
验证 tag 的 Git UPM 安装和两份 unitypackage 的 Input-first 导入，再发布为 prerelease。

# v0.4.0-preview.8 发布

用户于 2026-10-14 明确要求核验后合并 main、发布 GitHub Release 并完善文档。
SDK 0.4.0-preview.8 / Input 0.1.0-preview.5；发布为预发布评估版。
`release-preview8-authority.json` 只批准八个标准公共附件，不批准完整本地资源补充包、
CPU YOLO ONNX、RKNN 模型、librknnrt.so、用户视频或测试 APK 的公共上传。
保留原评估/分发/硬件资格标记、旧 authority、旧 Release 和本地测试证据。

重新运行原生回归、Unity 编译/相关测试、打包工具、架构/公共 API/目录索引/换行检查。
缺少原始 golden 的结果单独记录；不得生成替代数据或将缺失/跳过计为通过。
同步仓库和随包安装/API/模型/测试说明，重新生成完整文件哈希 authority 后提交。

```powershell
py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview8-authority.json --verify-only
py -3.13 tools/package/test_package_release_snapshot.py
py -3.13 tools/maintenance/check_architecture_boundaries.py
py -3.13 tools/maintenance/generate_component_catalog.py --check
py -3.13 tools/test/verify_upm_git_newlines.py
py -3.13 tools/package/package_release_snapshot.py --authority tools/package/release-preview8-authority.json --output out/releases/v0.4.0-preview.8-final
```

输出必须是新的不可覆盖目录，八个附件必须绑定最终干净提交。
origin/main 祖先检查后快进，不强推；annotated tag 固定该提交，创建 draft prerelease。
上传八附件后下载至独立目录，逐项验证 SHA256、文件/GUID/native/resource 闭包，再发布。
Windows 实际导入/初始化与 OnePlus 原 APK 的证据和 SDK 字节一致性分别记录；
仅修改文档/测试不代表重新获得设备性能数据。见[本次发布核验](../reports/2026-10-14-preview8-release.md)。


# v0.4.0-preview.7 发布

用户在知晓回归数据缺失和设备限制后明确要求合并 main 并发布。本次按预发布评估版交付；
不把既有硬件验收标记提升为 true，也不打包私有厂商库、RKNN 模型、用户视频或 APK。
当前两包版本为 SDK 0.4.0-preview.7 / Input 0.1.0-preview.5。
使用 release-preview7-authority.json，干净 Git 文件快照和新的不可覆盖输出目录运行
package_release_snapshot.py --authority；保留旧版本 authority，不重新标记旧证据。

必须检查两包文件/meta/GUID、原生依赖闭包、RuntimeData 哈希、真实 Input-first 离线导入、
Settings/preset/示例编译与 Windows CPU 初始化；对最终 Git 提交验证 UPM 安装。
main 只做祖先检查后的快进合并，禁止强推。创建 annotated tag 和 draft prerelease，
上传八个标准附件，下载到独立目录逐文件核对 SHA256 后再发布。
全量原生测试与 Unity 测试的实际通过/失败/缺失情况写入发布说明，不隐藏或改成通过。

# Unity managed API/settings preview.5 update

This additive update uses `tools/package/release-preview5-authority.json` and
`--authority` for snapshot validation/build. SDK 0.4.0-preview.6 depends on Input
0.1.0-preview.4; existing preview.4 native/model/SDK managed bytes remain pinned.
See `docs/reports/2026-10-08-unity-sdk-api-settings.md` for exact passing evidence
and the broad-regression limitations. Build a fresh immutable directory, verify
real Input-first/SDK offline imports and remote Git packages, push main without
force after ancestry checks, annotate tag v0.4.0-preview.6, upload/download and
hash-check all eight draft assets, then publish as a prerelease.

# Release gates

## 0.4.0-preview.4 admitted snapshot

The preview.4 release consumes the byte-qualified two-package snapshot in `upm/`.
Do not reconstruct it from the unrelated development worktree or an older live
build directory. `tools/package/release-preview4-authority.json` binds the complete
SDK/Input file/meta closure, reviewed RTSP reopen fix and accepted half-size defaults.
The native/model bytes remain those of the qualified Q4 payload.

```powershell
py -3.13 tools/package/package_release_snapshot.py --verify-only
py -3.13 tools/package/test_package_release_snapshot.py
py -3.13 tools/maintenance/check_architecture_boundaries.py
py -3.13 tools/maintenance/generate_component_catalog.py --check
py -3.13 tools/test/verify_upm_git_newlines.py
py -3.13 tools/package/package_release_snapshot.py --output out/releases/v0.4.0-preview.4-final
```

The output directory must be new. The eight public files are two `.tgz` archives,
`HumanVisionInput-0.1.0-preview.2.unitypackage`,
`HumanVisionSDK-0.4.0-preview.4.unitypackage`, README, asset index, source snapshot
and SHA256SUMS. Import Input first, then SDK. The two unitypackage GUID partitions
must be disjoint and their union must contain every reviewed asset byte exactly.
The historical combined unitypackage/ZIP remain local evidence, not public assets.
Both installation forms contain the same reviewed source/native/models.
Offline directory groups must match
Unity ExportPackage: folder `asset.meta` plus `pathname`, without a file `asset`.
Test real Unity imports; a serializer checking its own archives is insufficient.
`tools/test/ReleaseSnapshotImportCheck.cs` verifies installed runtime hashes, generates
the three demos and initializes the actual Windows CPU native/model route in a
separate project. Validate local/Git UPM and actual sequential imports of the two
downloaded unitypackages. Input-only compilation must succeed before adding SDK.

The existing package_live_sdk/package_upm/verify_package_isolation scripts below
describe the older preview.3 reconstruction. They are not authoritative for this
two-package preview.4 snapshot. Package versions, provenance and SHA256SUMS must
match the final commit; rebuild artifacts after that commit.

Merge/push only after checking origin/main ancestry. Create an annotated
`v0.4.0-preview.4` tag on the verified commit, a draft Release, upload all artifacts,
download into a separate directory and compare every SHA256 before publishing.
Record the actual user acceptance separately from the unmet 30 fresh complete
observation FPS goal and retained model evaluation/distribution markers.

## Historical preview.3 tooling

Use PowerShell7 (`pwsh`) on this machine. Native scripts set up MSVC v143 and UTF-8
Ninja include dependencies. Android uses NDK23 (API24, ARM64); NDK21 lacks
the filesystem implementation required by ModelPack/Profile paths. On this
machine use `.venv-reference/Scripts/python.exe` for Python commands below.
Preserve dependency caches and user archives.

This workstation marks Unity 2021.3 `Unity.exe` as `RUNASADMIN` in the current-user
compatibility registry. For hidden batch validation set
`$env:__COMPAT_LAYER='RunAsInvoker'` in that command's process before invoking the
Unity test/import scripts. This avoids a hidden UAC prompt without changing the
registry or the user's open Editor process.

```powershell
pwsh -File tools/test/run_native_tests.ps1
pwsh -File tools/package/build_live_native.ps1
pwsh -File tools/package/compile_managed.ps1
pwsh -File tools/test/run_unity040_tests.ps1
python tools/maintenance/generate_component_catalog.py
python tools/package/package_live_sdk.py
python tools/package/package_upm.py
python tools/maintenance/generate_component_catalog.py --check
python tools/maintenance/check_architecture_boundaries.py
python tools/package/verify_package_isolation.py
python tools/test/verify_upm_git_newlines.py
pwsh -File tools/test/run_upm040_import.ps1
```

Version locations: CMakeLists.txt numeric version, package_live_sdk.py VERSION,
package_upm.py imported VERSION, component metadata, installation/release docs.
Default artifacts in out/releases/0.4.0-preview.3:
HumanVisionSDK-0.4.0-preview.3.unitypackage, HumanVisionSDK-0.4.0-preview.3.zip,
com.blazetc.humanvision-0.4.0-preview.3.tgz, asset-sha256.json, README.md.
Unity tar GUID directories and gzip inner name archtemp.tar are compatibility
requirements. UPM data GUIDs must differ from StreamingAssets copies.

Record exact results in DEVELOPMENT_STATUS. Stage tracked changes plus explicitly
declared new SDK files (never user media/archives). Commit verified artifacts,
push main after checking remote ancestry, create annotated tag v0.4.0-preview.3,
create a draft GitHub Release in blaze-tc/Human-Vision-SDK, upload artifacts, download
to a separate verification directory and compare SHA-256. Verify remote main/tag
commits before publishing the draft. Do not publish the superseded preview.5 draft.

QNN optional code is not an enabled/link/device pass without authorized dependencies.
Windows/Android physical camera/RTSP, 1/2/4/6/8-person fresh complete FPS, accuracy,
latency and thermal acceptance belong to the user and must be listed as pending.
