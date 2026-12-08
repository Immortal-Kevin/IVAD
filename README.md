# IVAD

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

## 许可证

代码许可按相应工具及目录随附的 LICENSE 文件执行。用户素材、标注、模型和原始日志不属于开源发行内容。
