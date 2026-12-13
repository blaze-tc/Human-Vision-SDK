# 模型转换、量化及可复现验证

## 已实际执行的路径

- `tools/benchmark/pose_graph_matrix.py` 接受本地权重、审阅过的发布文件名及 SHA-256 清单、原 SDK ncnn 模型目录、连续 RGB24 文件、新输出目录。先校验每份权重，禁止覆盖已有 ONNX。不要加载来源不明的 .pt。源权重及导出文件仅保留在本地实验目录，见 [60 组数据](ModelBenchmark.md)。
- `tools/benchmark/pose_output_comparison.py` 从实机导出的 out0/out1 做形状和有限性验证、DFL、NMS、COCO-17 解码、IoU 一对一匹配与共同有效点的位置比较。命令 `python tools/benchmark/pose_output_comparison.py <探针输出目录> <新报告.json> --samples 8`。输入按低、中、高与 baseline、fp16-storage、fp16-arithmetic 分组。报告不等于人工标注精度。
- `tools/models/rknn/prepare_pose_calibration.py` 读取授权图片、视频或 960×540 连续 RGB24，等比缩放、填充 114，写无损 PNG、相对路径清单、源与帧哈希、原始宽高和序号。测试覆盖形状、通道、去重、拒绝覆盖和隔离验证集。已实际生成八帧的留出样本，未拿这八帧去做校准。

```text
python tools/models/rknn/prepare_pose_calibration.py --source heldout.rgb --output eval640 --size 640 384 --stride 1
python tools/models/rknn/prepare_pose_calibration.py --source trainA.mp4 trainB.mp4 --output calibration640 --size 640 384 --stride 30 --per-source 100 --exclude eval640/manifest.json
```

上面第一条可用实测的 frames.rgb。第二条需要独立授权素材。当前 RKNN 矩形输入只接收约定的 16:9 有效图像，其他方向须先按实际输入链路转换并核对映射。校准工具保留宽高比并按短边向下取整。不同机位和采集场次应在抽帧前分组，保留高机位、远距、多人和遮挡。精确哈希可发现同源文件和完全相同的帧，发现不了二次编码或近似邻帧。仍需人工确认分组。模型尺寸改变时重新生成，不能混用列表。

## RKNN 转换步骤与尚缺条件

1. 按 [Rockchip 工具链](https://github.com/airockchip/rknn-toolkit2) 在现有 Linux 主机准备本仓库锁定的 `rknn-toolkit2 2.3.2`。本次 Windows 未启动新的虚拟磁盘。仅完成前置工具、图和编译检查，无新增 RKNN 量化模型。
2. 先锁定 ONNX 文件及 SHA-256，校验单输入静态 [1,3,H,W]、正尺寸、32 对齐且不超过 960。输入标准化只执行一次，当前转换配置为均值 0、标准差 255。转换时将图片和 dataset.txt 一起复制到无空格的 Linux 目录。对照原始输入像素、letterbox 和输出坐标。
3. 同一文件分别生成非量化、INT8 和混合量化候选。每次使用新的输出目录。优先使用与原解码器匹配的原始两张量模型。统一布局脚本中的其他输出仅在离线可用，未通过 SDK 解码器准入。可选 `--validation-index` 必须与 `--validation-index-sha256` 一起传。混合配置绑定源哈希和真实张量范围，禁止猜层名。

```text
python tools/models/rknn/convert_candidate.py --onnx body.onnx --source-sha256 <摘要> --output fp --precision non-quantized
python tools/models/rknn/convert_candidate.py --onnx body.onnx --source-sha256 <摘要> --output int8 --precision int8 --calibration calibration640/dataset.txt
python tools/models/rknn/convert_candidate.py --onnx body.onnx --source-sha256 <摘要> --output hybrid --precision hybrid --calibration calibration640/dataset.txt --hybrid-config ranges.json
```

4. 逐项保留原 ONNX、转换日志、版本、张量名、形状、类型、量化参数、校准清单和转换凭据。分别检查原始布局、折叠头、去转置、融合前后的数值与每个子图的落点。若 int8 的关键点抖动或远距漏点上升，按分层误差将敏感头或相邻层恢复高精度再测。非量化 RKNN 无法仅凭文件名确定每个算子的实际精度。
5. 模拟器通过后再跑 [板端步骤](RK3588Optimization.md)。检查原始张量与阈值附近的翻转、人体匹配、真实漏检率、关节准确性和 P95 延迟。只有通过质量、授权和板端验证后才有资格进入正式模型清单。现阶段未变更默认模型。
