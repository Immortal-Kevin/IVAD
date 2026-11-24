# IVAD Annotator 角度基线与两点标注实施报告

| 项目 | 记录 |
| --- | --- |
| 开发日期 | 2026-11-24，Asia/Shanghai |
| 开发分支 | `feature/annotator-angle-baseline` |
| 原工作区 | `D:\IVAD\IVAD_Platform_v1.0`。Annotator 快捷方式原指向该仓库的 1.1.5.1 本地构建 |
| 开发起点 | `main` 的 `5e15714`，保留该工作区已有未跟踪文件 |
| 实现提交 | `cc3929662169d18d87a6a23481c053245f48539b` |
| 本地开发版 | `1.1.6.0-AngleBaseline-20261124`，Windows x64 |
| 发行状态 | `PACKAGING_FREEZE = TRUE` |

## 操作入口

在 **标注与审核** 的左栏展开 **角度基线与两点测角**。矩形框、多边形、帧审核和 IDS 页继续使用原有入口。

1. **创建基线。** 打开一张可清楚辨认两侧连接点的正常图，点击 **角度基线设置**，依次选 L、R。拖动任一端点可微调。点击 **添加或更新本帧样本** 后可换图并继续取样。单样本显示为临时基线，推荐三个独立过带样本。添加首个样本后可用 **框选测量区域** 指定 ROI，默认区域为原图。输入名称、区域名后保存。基线选择器提供各版本，支持重命名、建新版本和归档。
2. **批量应用。** 在当前帧列表通过单选、Ctrl、Shift 或 Ctrl+A 选择图片，选择最新有效基线并点击 **应用基线至所选全部图片**。预览列出总数、兼容数、未关联数、相同数、替换数、不兼容原因及含实测角度的数量。确认后执行后台原子提交。另一视频或同宽高比的新分辨率须先核对固定特征、测量带和图像几何，再在基线设置中确认该来源。需要回滚时点击 **撤销最近基线批次**。
3. **框内标注。** 选中普通矩形框，点击 **框内角度标注**，点 L、R 后拖动微调，点击 **保存角度标注**。部分可见时选择 **仅一点可见**，用 **选取 L** 或 **选取 R** 指定可见侧。不可测或不适用时可附原因。**引用上一帧端点** 显示蓝色建议线，按保存后才成为正式标注。每个框独立保存，可清除角度、撤销或重做。
4. **审核与交换。** 使用 **角度审核筛选** 查找基线关联、可见性、已测角及待复核图片，选框后确认或退回。基线、ROI、实测线和文字各有独立开关。经 **IDS** 页的同一入口导出完整包或增量包。

### Windows 实际截图

合成项目中拖动并保存 R 后，画布显示图像角度、偏差与待复核状态。黄色虚线表示基线，绿色实线表示实测连线。

![合成项目中的角度工具栏、ROI 与两点标注](images/annotator-angle-synthetic.jpg)

合成项目 Ctrl+A 后的批量预览。五张分辨率未经验证的图按原因汇总。

![合成项目全选后的基线兼容性预览](images/annotator-angle-batch-synthetic.jpg)

## 实现与数据迁移

| 模块 | 文件与职责 |
| --- | --- |
| 标注与审核 | `AngleUi.cs` 提供工具、草稿、视图、审核筛选和历史编辑。`App.cs`、`Interface.cs`、`FrameBrowser.cs` 接入原流程 |
| 抽帧元数据 | `Media.cs` 在现有抽帧记录补充解码显示区域标识，供基线来源核对 |
| IDS 与事务 | `Angles.cs` 实现角度数学、类型和验证。`AngleTransactions.cs` 管理基线、批次、备份和单框测量。`Ids.cs`、`FrameTransactions.cs`、`GeometryTransactions.cs` 接入既有校验、原子替换和框生命周期 |
| 构建与验收 | `IntegrationVersion.cs`、`scripts/build.ps1`、两个门禁脚本、`AngleUiChecks.cs`、`AngleTests.cs`、`AngleRealChecks.cs`、`Tests.cs`、`verify_angle_trainer.py` |

项目继续以 `project.ids.json` 为权威数据。旧项目直接读取，首次写入角度数据前在项目内留存 `project.ids.json.pre-angle.backup` 的原字节副本。角度事务复用写锁、提交前摘要比对、临时文件落盘和原子替换，普通提交的 `.backup` 机制仍可使用。若需回退，应关闭项目并将副本恢复到独立测试目录，连同原项目资产校验后再打开。软件首次打开旧项目时不做迁移写入。

角度字段分布在 `Project.data.angle_baselines_v1`、`Frame.data.angle_baseline_v1`、`Annotation.data.angle_annotation_v1`。引用使用基线 UUID 和版本，帧 UUID、PTS、框 UUID、类别及相关审核保留。基线替换只更新绑定和既有测量的参考角、偏差、审核状态，修订历史保留原端点、原版本及原审核。软删除框会清除当前角度记录，历史仍可追踪。

旧 Trainer 会校验 ZIP 文件清单，因此角度数据作为现有 `document.json` 中的可选扩展。完整包及增量包保留原有元数据和资产机制。增量目标快照反映新增、修改或移除的角度字段。旧 Trainer 读取带角度的完整包后生成的普通 COCO 标签，与移除角度扩展后的对照包逐字节相同。旧 Annotator 1.1.5.1 的导入器也完成了合成新包的读取，保留了普通框及可选字段。角度任务的字段映射、空值、审核状态及同步规则见 [角度标注数据契约](ANGLE_ANNOTATION_DATA_CONTRACT.md)。

## 本地 Day 与 Night 复测

比对原片摘要后，由 Annotator 使用 Media Foundation 重新解码指定时段，并以解码序号与 PTS 对照原离线人工验证记录。使用原来人工核定的端点复算。原离线验证用圆均值，本版依照需求用环绕中位数，所以参考角和偏差有轻微变化。两个光照来源分别建基线。

| 光照 | 参考样本 | 可测抽查 | 不可测抽查 | 结果 |
| --- | ---: | ---: | ---: | --- |
| Day | 3 | 1 | 1 | 实测角与人工记录一致，拖影样本以空角度保存 |
| Night | 3 | 1 | 2 | 实测角与人工记录一致，端点无法辨认的样本以空角度保存 |

帧号、PTS、精确角度及现场项目留在本地忽略目录。此项验证复用历史人工点位，覆盖新构建的实际解码、计算、写入和重开。现场物理标定与 Day/Night 共用基线的判断仍需独立证据。

## 验收结果

| 编号 | 结果 | 实际验证 |
| --- | --- | --- |
| A01 | PASS | 只读打开现用旧项目，读取历史帧和框，清单摘要一致 |
| A02 | PASS | 实际鼠标绘制普通框并保存，WPF 与旧流程回归通过 |
| A03 | PASS | WPF 设置参考点和 ROI，保存单样本临时基线 |
| A04 | PASS | 三个独立样本的中位数及 MAD 测试，并用两组真实样本复算 |
| A05 | PASS | 实际 Ctrl+A 预览全选范围，服务测试提交全部兼容目标 |
| A06 | PASS | 替换偏差并置待复核，保留先前版本、端点及已确认快照 |
| A07 | PASS | 拒绝不同机位、未确认分辨率和不同几何，Windows 预览显示原因 |
| A08 | PASS | 整批回滚和故障注入通过，同时验证冲突写入回滚 |
| A09 | PASS | 已知坐标、正负号、环绕、错序、短距、边界及缺点 |
| A10 | PASS | 实际鼠标拖动与保存，角度和偏差即时更新。WPF 验证撤销及重做 |
| A11 | PASS | WPF 缩放和平移矩阵逆变换保留小数原图坐标，既有多 DPI 模拟布局回归通过 |
| A12 | PASS | 同图多框独立保存，框调整不缩放端点 |
| A13 | PASS | 只保存可见端点，实测角和偏差为空 |
| A14 | PASS | 合成与原片样本的不可测记录保存为空角度 |
| A15 | PASS | 本地新进程重开及 IDS 导入后恢复测角数据 |
| A16 | PASS | 上一相邻帧建议保持磁盘清单摘要不变，未确认无正式记录 |
| A17 | PASS | Day/Night 原片解码复测与夜间不可测处理 |
| A18 | PASS | 完整包往返验证资产清单、角度数据及摘要 |
| A19 | PASS | 增量覆盖测量修改、版本和绑定变更、清除角度、删除框 |
| A20 | PASS | 独立目录导入历史业务 IDS 与合成旧包，原包摘要一致 |
| A21 | PASS | 未修改的旧 Trainer 读取旧包及新完整包，COCO 对照结果一致 |
| A22 | PASS | 合成 2,000 图。预览 1 ms，原子应用 183 ms，撤销 185 ms。实际重开校验全部绑定 |
| A23 | PASS | 迁移前备份与旧清单字节一致，可恢复并通过旧关系和资产校验 |
| A24 | PASS | Policy B.1 与程序集引用清单复查，依赖仍为既有 Windows/.NET 环境组件 |
| A25 | PASS | 变更仅含源码、测试、文档和合成截图。现场证据保留在 Git 忽略位置 |
| A26 | PASS | 最终集成门禁 12 项通过，服务与媒体 87 项、原 WPF 37 项、测角 WPF 5 项通过 |

## 限制与交付边界

- 角度标定状态目前为 `image_only`。机位可声明经核实的等比来源，应用端沿用解码后的完整图像与矩形 ROI。
- 最近基线批次的整体撤销及单框撤销/重做为当前会话操作。基线批次撤销检查提交起点，后续已写入的修改会阻止旧批次撤销。项目重开后的历史继续保留在 IDS 修订中。
- 既有检测投影对帧状态和框的要求仍适用。后续角度任务可按独立角度状态、可见性及审核字段读取正常与异常样本。旧 Trainer 使用完整 IDS 的方式通过实测。
- 已带角度数据的项目应使用 1.1.6.0 编辑，由该版本维护角度从属记录、基线绑定及审核历史。
- 实际鼠标验证在本机当前显示设置完成。高 DPI 覆盖原有 WPF 模拟布局及角度坐标变换，尚未在其他物理显示缩放设置上复验。
- Annotator 和 IDS 新增自研代码沿用 Apache-2.0。开发测试读取已有本地 Trainer，依赖审计未引入新的产品程序集、第三方运行库、外部图像服务或模型。真实素材、私有标注、IDS 工件和测量结果属于独立私有数据。

## 本地启动与复跑

从仓库根目录启动已构建的开发版

```powershell
& .\build\angle-dev-final\Ivad.Annotator.Dev.exe
```

从源码重新编译可用下列命令。将 `$dayVideo` 替换为本地原片路径，将 `$videoFolder`、`$offlineEvidence` 分别设为原片目录和历史人工测量 JSON，再运行原片复测。

```powershell
& .\scripts\build.ps1 -OutputDirectory build/angle-dev-final
& .\scripts\release_gate.ps1 -Integrated -OutputDirectory build/angle-verify -EvidenceDirectory build/angle-verify-evidence -RealVideo $dayVideo
$suite = (Get-Content .\build\test-data\latest.txt -Raw).Trim()
python -B -X utf8 .\tests\verify_angle_trainer.py ..\IVAD-Open-Trainer\trainer $suite
& .\build\angle-verify\Ivad.Tests.exe --angle-real $videoFolder $offlineEvidence build/angle-local-real
```

本轮门禁证据位于 `build/angle-final-evidence-184346`。原片证据的位置记录在 `build/angle-real-final-latest.txt`。开发版、本地证据和实测业务数据留在本机。
