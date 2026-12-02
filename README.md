# IVAD Annotator

Windows x64 视频抽帧、目标框标注、角度标注与 IDS 数据交换工具。

从 GitHub Releases 下载 Windows x64 便携 ZIP，解压后运行 IVAD.Annotator.exe。运行环境为带 .NET Framework 4.8+ 和 Media Foundation 的 Windows x64。

从源码构建和运行合成数据测试

    powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release -Tests

角度标注字段见 [角度标注数据契约](docs/ANGLE_ANNOTATION_DATA_CONTRACT.md)。

程序源码采用 Apache-2.0。项目素材与标注数据依其各自的授权管理。
