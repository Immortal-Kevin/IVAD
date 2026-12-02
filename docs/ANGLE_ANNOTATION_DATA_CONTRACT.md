# IVAD 角度标注数据契约

## 1.1.7.3 的按视频监测

在 **标注与审核 → 角度基线** 中选择已抽帧的视频。沿边界依次点选四角。选择 **正常基线**，用鼠标左键先点左端，再点右端，随后点击 **应用至本视频全部图片**。每张兼容图片会显示同一个蓝色范围和黄色基线，新抽取的兼容图片也继承该设置。

点 **手动选择**，在画布上选择范围、基线或刮板线，再点 **撤销选定绘制**。移除已应用的范围或基线时会确认视频级变更。

选择 **刮板角度线** 后，用鼠标左键先点左端，再点右端保存。只选了左端时，可按 Esc 取消。帧列表显示已有的正常、异常、未知或未标注状态。按右箭头可在当前绘制写入后进入下一帧，按左箭头返回上一帧。列表保留每条线的实测角和带符号偏差。选中一条刮板线后，画布显示平移到其左端的参考线。

选择 **基线 / 刮板类别** 并应用后，正常基线和新绘制的刮板线都会记录该类别的 IDS UUID。正常和异常帧都可以标注刮板线。帧状态沿用原有审核数据，独立于类别和线段。

普通 IDS 完整包和增量包均携带以下可选字段，原有框内测角字段可继续并存。

| IDS 实体 | 字段 | 内容 |
| --- | --- | --- |
| `Video.data` | `angle_monitor_v1` | `width`、`height`、`geometry` 定义参考图像。可选 `region` 为依序的四个顶点，`baseline` 为从左到右的两个端点，`fault_id` 为参考线类别 |
| `Frame.data` | `angle_lines_v1` | 可选数组，每条线含 UUID `id`、两点数组 `points`，以及可选的 `fault_id` |

设置及异常线均使用对应的原图像素坐标。参考画面以等比变换映射到目标帧，偏差按实测角减当前正常基线角计算。视频设置和单帧异常线分别保存在 IDS 修订记录中。

**导出监测范围训练包** 生成选定视频的独立 IDS 完整包。每张抽帧图片在四边形范围外填黑，保留原图尺寸、帧 ID 和 PTS。完全落入范围的检测几何可进入检测训练，含越界框的帧和只有角度异常线的异常帧不作为检测训练样本。包中保留 IDS 要求的原片资产，现有 Trainer 从填黑后的抽帧资产生成检测训练图片。常规 IDS 用于项目交换。

## 1.1.6.0 的框内角度标注

适用于 Annotator 开发版 1.1.6.0。角度扩展随 IDS 1.0 的 `document.json` 传递。文档、实体、资产和 ZIP 清单维持原有结构。读取方可忽略这些可选字段，继续按 IDS 1.0 读取检测标注。

## 字段位置与关联

| IDS 实体 | 可选字段 | 内容 |
| --- | --- | --- |
| `Project.data` | `angle_baselines_v1` | 基线版本对象数组，唯一键为 `(baseline_id, baseline_version)) |
| `Frame.data` | `angle_baseline_v1` | 当前基线版本引用 |
| `Annotation.data` | `angle_annotation_v1` | 单个矩形框的当前角度记录 |
| `Frame.data` | `angle_geometry` | 新抽帧时记录解码画面几何的可选标识 |

取帧 UUID 使用 `Frame.id`，取框 UUID 使用 `Annotation.id`，按 `Annotation.data.frame_id` 关联。原图宽高分别取 `Frame.data.width` 和 `height`。只处理 `Annotation.data.shape == "box"` 且未软删除的框。

## 基线版本

| 字段 | 类型与含义 |
| --- | --- |
| `baseline_id`、`baseline_version` | UUID 和从 1 起递增的版本号，版本间共享 UUID |
| `name`、`camera_id`、`region_name` | 显示名、IDS Camera UUID、测量区域名 |
| `width`、`height` | 基准坐标所用原图尺寸，由首个参考样本确定 |
| `geometry`、`crop`、`rotation_deg` | 当前为 `source_pixels_full_frame`、`[0, 0, width, height]`、`0`，相对于解码后已保存的原图 |
| `roi` | 基准原图坐标的矩形 `[x1, y1, x2, y2]` |
| `sources` | 逐项包含 `video_id`、`width`、`height`、`geometry_key`，共同标识适用配置 |
| `samples` | 逐项包含 `frame_id`、`video_id`、`width`、`height`、`geometry_key`、`left_point`、`right_point`、`angle_deg` |
| `reference_angle_deg` | 样本角环绕后取中位数，允许一个样本建立临时版本 |
| `median_absolute_deviation_deg` | 样本角对参考角的绝对环绕差的中位数 |
| `created_utc`、`modified_utc` | 基线首次创建时间、此版本最后修改时间，ISO 8601 UTC |
| `calibration_status` | 当前为 `image_only` |
| `archived` | 手工归档标志。已有帧可继续解析历史版本，归档或已有更新版本的基线停止用于新批次 |

`geometry_key` 在新版抽帧时采用 `mf-aperture:<coded_width>:<coded_height>:<aperture_x>:<aperture_y>`，旧抽帧缺字段时视为 `legacy-decoded-frame`。新增来源依赖人工核对同机位、裁切、方向、固定特征和测量区域。已知的解码显示区域参数须能按同一个比例映射，画面宽高比须一致。等比缩放参考线与 ROI 时使用目标图宽除以参考图宽。视频名相似或分辨率相同本身不足以跨视频关联。

参考样本的端点始终保留在各自原图坐标。IDS 完整包按原有规则排除移出队列的帧和从属记录。若此帧曾作为参考样本，基线版本仍可保留该样本的 UUID 和端点统计，接收方应允许该历史 UUID 在包中没有图像资产。

## 单框角度

`angle_annotation_v1` 的合成示例

```json
{
  "baseline_id": "64ec2717-8b98-4037-8c97-cbdc0abd02fd",
  "baseline_version": 1,
  "left_point": [10, 8],
  "right_point": [30, 8],
  "left_visible": true,
  "right_visible": true,
  "status": "measured",
  "reason": null,
  "baseline_angle_deg": 0,
  "measured_angle_deg": 0,
  "delta_angle_deg": 0,
  "calibration_status": "image_only",
  "review_status": "pending",
  "reviewed_by": null,
  "reviewed_utc": null
}
```

点的类型为两个有限数值的数组 `[x, y]`，有效域为 `0 <= x < width`、`0 <= y < height`。X 向右，Y 向下，L 在 R 左侧。有效双点至少相距两个原图像素。实测角为 `degrees(atan2(R.y - L.y, R.x - L.x))`，顺时针为正。偏差为 `((measured - reference + 180) % 360 + 360) % 360 - 180`，这里的 `% 360` 可用语言的余数运算。写入浮点原值，界面显示两位小数。

| 状态 | 端点 | 实测角与偏差 |
| --- | --- | --- |
| `not_annotated` | 缺省扩展或显式状态。双端点均为空 | 均为空 |
| `measured` | 双端点有效 | 实测角有效。已关联基线时偏差有效 |
| `partial_visible` | 恰有一个有效端点 | 均为空 |
| `unmeasurable`、`not_applicable` | 双端点均为空，可填写 `reason` | 均为空 |

`left_visible` 和 `right_visible` 与对应端点是否存在一致。基线引用存在时与当前帧绑定一致。无基线时 `baseline_id`、`baseline_angle_deg`、`delta_angle_deg` 为 `null`，`baseline_version` 为 0。原始画框编辑与角度编辑使用独立审核状态。调整后的框若不再包含原端点，角度记录保留原图坐标并转为待复核。

`review_status` 为 `pending`、`confirmed` 或 `rejected`。已确认或退回的记录含审核人与 UTC 时间。更换绑定版本或编辑测量后，重新计算适用偏差，状态回到 `pending`，审核字段置空。上一相邻抽帧的端点建议存在于界面草稿中，用户保存后才写入正式标注。

## IDS 同步与 Trainer 读取

- 完整包携带当前有效实体和历史修订。增量包沿用目标清单快照加变化资产的机制。收到包后先用标准 IDS 校验项目、摘要、资产与增量起点，再替换当前快照。
- 用完整 `(baseline_id, baseline_version)` 解析角度引用。新的版本创建后，已有帧继续引用原版本，批量应用新版本时产生新修订。
- 按 `Annotation.id` 更新测量。目标快照的该键缺省表示清除，框软删除也会移除当前角度数据。历史通过同实体的 `Revision.data.snapshot` 追踪，不能作为当前训练标注使用。
- 检测任务继续读取原 `shape`、`points`、`fault_id` 和帧审核。角度或端点任务应单独应用角度审核策略，可按可见性决定损失掩码。只有有效 `measured` 具备角度，偏差还要求基线可解析。
- `image_only` 为图像平面投影。设备物理角度及报警阈值需要独立的摄像头和运行平面标定。
