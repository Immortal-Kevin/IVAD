# IVAD

简体中文 · [English](README.en.md)

IVAD 提供两个独立的 Windows 工具，分别发布和运行。**IVAD Annotator** 用于视频抽帧和数据标注，**IVAD Open Trainer** 用于模型训练和视频验证。两者通过 IDS 数据包衔接。

## 下载

| 工具 | 用途 | 当前公开版本 | Windows x64 便携包 |
| --- | --- | --- | --- |
| **IVAD Annotator** | 抽帧、人工标注、IDS 导入导出 | [v1.1.7.3](https://github.com/Immortal-Kevin/IVAD/releases/tag/annotator-v1.1.7.3) | [ZIP](https://github.com/Immortal-Kevin/IVAD/releases/download/annotator-v1.1.7.3/IVAD-Annotator-v1.1.7.3-windows-x64.zip) |
| **IVAD Open Trainer** | 导入 IDS、拆分数据、训练模型、回放验证 | [v0.2.12](https://github.com/Immortal-Kevin/IVAD/releases/tag/open-trainer-v0.2.12) | [ZIP](https://github.com/Immortal-Kevin/IVAD/releases/download/open-trainer-v0.2.12/IVAD-Open-Trainer-v0.2.12-win11-x64.zip) |

请完整解压 ZIP 再启动。各版本的 SHA-256 校验文件见对应 Release 页。

## IVAD Annotator

用于在 Windows 本地导入视频、抽帧、绘制矩形框或刮板角度线、设置正常基线，以及导入和导出 IDS。解压后运行 **IVAD.Annotator.exe**。需要 Windows x64、.NET Framework 4.8 或更高版本以及 Media Foundation。

公开便携版以 v1.1.7.3 的随包说明为准。刮板端点的逐帧复核和配套训练导出目前见角度标注开发分支。

[公开源码](https://github.com/Immortal-Kevin/IVAD/tree/open-source-annotator) · [角度标注开发分支](https://github.com/Immortal-Kevin/IVAD/tree/feature/annotator-angle-baseline) · [IDS 格式](docs/IDS_V1_SPEC.md)

## IVAD Open Trainer

导入完整 IDS 后，可分配 Train、Val 和 Test，训练目标检测或刮板端点模型，并用独立视频验证。使用刮板端点训练时，同时选择与 IDS 同次导出的逐帧复核 JSON。YOLO11n-Pose 视频验证支持正常基线、角度偏差、持续时间阈值和报警记录。

解压后运行 **IVAD Open Trainer.exe**。便携包适用于 Windows 11 x64，包含 CPU 运行环境。Intel XPU 和 NVIDIA CUDA 环境可按 Trainer 说明另行配置。遇到缺 DLL、程序打不开或功能启动失败时，先双击随包的 **Check-Compatibility.cmd**。

[使用说明和源码](https://github.com/Immortal-Kevin/IVAD/tree/open-source-trainer#readme)

## H1–H5 和历史包

H1–H5 是 2026 年 10 月给 Annotator 做的一组修复，后来并入独立标注端。现版继续使用这些功能，旧热修包只供查阅历史和回滚。

| 编号 | 已并入 Annotator 的功能 |
| --- | --- |
| H1 | 帧审核和框编辑采用局部事务，保留冲突检测、修订和恢复机制 |
| H2 | 视频与审核状态筛选、列表虚拟化和图片缓存 |
| H3 | 多选、批量标记正常、撤销最近批次 |
| H4 | 大列表的有界范围选择与虚拟化 |
| H5 | 抽帧队列的软删除与恢复，以及完整和增量 IDS 导出中的有效帧处理 |

- 旧的 **H1–H3 / H1–H5 热修 EXE**、Intel 集成和批量正常修复候选包均已被独立 Annotator Release 接替。历史记录见 [H1–H5 集成报告](https://github.com/Immortal-Kevin/IVAD/blob/integration/h1-h5-20261103/reports/H1_H5_INTEGRATION_20261103.md)。
- **Full / NVIDIA 合并平台和 P0 Intel 环境**保留作历史参考。P0 曾尝试 YOLO11n 和 YOLO26n 权重、OpenVINO IR（XML/BIN）、XPU 训练环境及 bus.jpg 样例。报告阶段未完成公平双模型基准。旧权重、IR、实验脚本和运行环境已退出这条产品路线。
- 旧平台的 **Ultralytics 8.4.175、ultralytics-platform 0.1.83、ultralytics-thop 2.2.2** 已退役。特定旧 Windows NumPy 2.5.4 wheel 和旧训练环境的部分依赖也已清理。独立的 **Open Trainer** 仍在其开源发行范围内使用 Ultralytics 和 RF-DETR，依赖以当前 Release 为准。[P0 基准报告](reports/P0_BENCHMARK.md) · [旧路线清理报告](governance/LEGACY_CLEANUP_REPORT.md)

## 闭源集成与模型许可

| 组件或模型 | 闭源使用前需要核对 |
| --- | --- |
| **Annotator / IDS 自研代码** | 相应源码采用 Apache-2.0。按许可证保留版权、许可和适用的 NOTICE，并核对随包第三方组件。 |
| **IVAD Open Trainer** | 项目以 AGPL-3.0-only 发布。直接将其源码、修改版或整套便携包纳入闭源交付前，需核对 AGPL 义务或取得覆盖相关代码的单独授权。 |
| **Ultralytics YOLOv8、YOLO11、YOLO11-Pose** | 对按 AGPL-3.0 提供的 Ultralytics 代码及模型，按上游说明，闭源集成须取得涵盖相关用法的 Enterprise 授权。自行训练、微调和导出 ONNX 都不能作为取得闭源授权的依据。 |
| **RF-DETR 检测 Nano、Small、Medium、Large** | 上游列为 Apache-2.0，可作为闭源集成候选。交付前仍应核对所选版本、具体权重及其依赖。关键点预览模型和第三方 checkpoint 须单独核对。 |
| **RF-DETR Plus / NAS 受 PML 约束的权重** | PML 1.0 有单独的部署和商用条件。商用自托管请按 Roboflow 条款取得适用授权。 |
| **来历不明、授权不明的权重** | 闭源交付前应核对原始发布方、权重版本和授权。 |

代码、运行库、预训练权重和训练产物需要分别核对。单独取得 Ultralytics 的 Enterprise 授权仍需遵守 IVAD Open Trainer 自身的 AGPL 许可。

[Open Trainer 许可证](https://github.com/Immortal-Kevin/IVAD/blob/open-source-trainer/LICENSE) · [第三方依赖清单](https://github.com/Immortal-Kevin/IVAD/blob/open-source-trainer/THIRD-PARTY.md) · [Ultralytics 官方许可](https://www.ultralytics.com/license) · [Roboflow RF-DETR 官方许可](https://roboflow.com/model-licenses/rf-detr)

用户素材、人工标注、业务模型和原始日志不属于本仓库的公开发行内容。
