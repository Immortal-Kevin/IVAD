# IVAD

[简体中文](README.md) · English

IVAD provides two independently distributed Windows tools. **IVAD Annotator** extracts and labels video frames. **IVAD Open Trainer** trains models and validates them on video. The tools exchange data through IDS packages.

## Downloads

| Tool | Current public release | Windows x64 portable ZIP |
| --- | --- | --- |
| **IVAD Annotator** | [v1.1.7.3](https://github.com/Immortal-Kevin/IVAD/releases/tag/annotator-v1.1.7.3) | [Download](https://github.com/Immortal-Kevin/IVAD/releases/download/annotator-v1.1.7.3/IVAD-Annotator-v1.1.7.3-windows-x64.zip) |
| **IVAD Open Trainer** | [v0.2.12](https://github.com/Immortal-Kevin/IVAD/releases/tag/open-trainer-v0.2.12) | [Download](https://github.com/Immortal-Kevin/IVAD/releases/download/open-trainer-v0.2.12/IVAD-Open-Trainer-v0.2.12-win11-x64.zip) |

Extract the whole ZIP before launching. SHA-256 checksums are available on each release page.

## IVAD Annotator

Import local video, extract frames, draw bounding boxes or scraper angle lines, set a normal angle baseline, and import or export IDS packages. Run **IVAD.Annotator.exe** on Windows x64 with .NET Framework 4.8 or newer and Media Foundation.

The v1.1.7.3 package includes its own instructions. Frame-by-frame scraper endpoint review and the corresponding training export are available on the angle annotation development branch.

[Public source](https://github.com/Immortal-Kevin/IVAD/tree/open-source-annotator) · [Angle annotation development](https://github.com/Immortal-Kevin/IVAD/tree/feature/annotator-angle-baseline) · [IDS specification](docs/IDS_V1_SPEC.md)

## IVAD Open Trainer

Import a full IDS package, split data into training, validation, and test sets, and train object detection or scraper endpoint models. For scraper endpoint training, choose the review JSON exported alongside the IDS. YOLO11n-Pose video validation supports normal baselines, angle and duration thresholds, and alarm logs.

Run **IVAD Open Trainer.exe** on Windows 11 x64. The ZIP includes the CPU runtime. Intel XPU and NVIDIA CUDA runtimes can be configured separately. If a DLL is missing or a feature fails to start, run **Check-Compatibility.cmd**.

[User guide and source](https://github.com/Immortal-Kevin/IVAD/tree/open-source-trainer#readme)

## H1–H5 and historical packages

H1–H5 was a set of Annotator fixes from October 2026. The standalone Annotator incorporates the features below. The original hotfix builds serve as history and rollback references.

| ID | Feature incorporated into Annotator |
| --- | --- |
| H1 | Local transactions for frame review and box edits, with conflict detection, revisions, and recovery |
| H2 | Video and review-status filters, list virtualization, and image caching |
| H3 | Multi-select, bulk marking as normal, and undo for the last batch |
| H4 | Bounded range selection and virtualization for large frame lists |
| H5 | Soft deletion and restoration of queued frames, and active-frame handling in full and incremental IDS export |

- The standalone Annotator release supersedes the **H1–H3 and H1–H5 hotfix executables**, Intel integration builds, and bulk-normal fix candidates. [H1–H5 integration report](https://github.com/Immortal-Kevin/IVAD/blob/integration/h1-h5-20261103/reports/H1_H5_INTEGRATION_20261103.md)
- The **Full/NVIDIA combined platform and P0 Intel environment** are kept for historical reference. P0 explored YOLO11n and YOLO26n weights, OpenVINO IR files (XML/BIN), XPU training runtimes, and the bus.jpg sample. The P0 report did not establish a fair two-model benchmark. The old weights, IR files, experiment scripts, and runtimes were retired from that product line.
- **Ultralytics 8.4.175, ultralytics-platform 0.1.83, and ultralytics-thop 2.2.2** were retired from the old platform. A specific legacy NumPy 2.5.4 Windows wheel and other experiment dependencies were also retired. The separate **Open Trainer** still uses Ultralytics and RF-DETR under its open-source release terms. Check the current release for its dependencies. [P0 benchmark report](reports/P0_BENCHMARK.md) · [Legacy cleanup report](governance/LEGACY_CLEANUP_REPORT.md)

## Proprietary integration and model licenses

| Component or model | What to verify before proprietary use |
| --- | --- |
| **IVAD Annotator and IDS code** | The relevant first-party code is Apache-2.0. Retain required copyright, license, and NOTICE information and check bundled third-party terms. |
| **IVAD Open Trainer** | The project is AGPL-3.0-only. Verify the applicable obligations or obtain separate permission covering the relevant code before incorporating it, a modified version, or the portable bundle into a proprietary distribution. |
| **Ultralytics YOLOv8, YOLO11, and YOLO11-Pose** | Under Ultralytics' published terms, proprietary integration of its AGPL-licensed code or models requires an Enterprise license covering the intended use. Custom training, fine-tuning, and ONNX export do not grant proprietary rights. |
| **RF-DETR Nano, Small, Medium, and Large detection models** | Upstream lists these under Apache-2.0. Verify the specific version, checkpoint, and dependencies. Check keypoint preview models and third-party checkpoints separately. |
| **RF-DETR Plus and NAS weights covered by PML** | PML 1.0 has separate deployment and commercial terms. Obtain the applicable authorization from Roboflow for commercial self-hosting. |
| **Weights with unclear provenance or terms** | Verify the original publisher, checkpoint version, and license before proprietary distribution. |

Check source code, runtime dependencies, pretrained weights, and trained artifacts separately. An Ultralytics Enterprise license does not replace the AGPL terms for IVAD Open Trainer itself.

[Open Trainer license](https://github.com/Immortal-Kevin/IVAD/blob/open-source-trainer/LICENSE) · [Third-party notices](https://github.com/Immortal-Kevin/IVAD/blob/open-source-trainer/THIRD-PARTY.md) · [Ultralytics licensing](https://www.ultralytics.com/license) · [Roboflow RF-DETR licensing](https://roboflow.com/model-licenses/rf-detr)

User media, annotations, business models, and raw logs are outside the scope of this repository's public distributions.
