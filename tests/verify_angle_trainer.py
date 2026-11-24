# SPDX-License-Identifier: Apache-2.0
"""Run the existing Open Trainer detection reader on generated IDS test packages."""

import hashlib
import json
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
from zipfile import ZipFile


ANGLE_KEYS = ("angle_baselines_v1", "angle_baseline_v1", "angle_annotation_v1")


def detection_control(source, target):
    with ZipFile(source) as original, ZipFile(target, "w") as output:
        document = json.loads(original.read("document.json"))
        for entity in document["entities"]:
            for key in ANGLE_KEYS:
                entity["data"].pop(key, None)
        metadata = json.dumps(document, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
        envelope = json.loads(original.read("package.json"))
        envelope["target_sha256"] = hashlib.sha256(metadata).hexdigest()
        output.writestr("document.json", metadata)
        output.writestr("package.json", json.dumps(envelope))
        for path in envelope["included_assets"]:
            output.writestr(path, original.read(path))


def run(trainer, suite):
    sys.path.insert(0, str(trainer.resolve()))
    from ids import inspect_package, prepare

    old_summary, old_frames = inspect_package(suite / "full.ids.zip")
    package = suite / "angles-full.ids.zip"
    summary, frames = inspect_package(package)
    assert old_frames and frames and any(frame.boxes for frame in frames)
    with TemporaryDirectory(prefix="trainer-angle-", dir=suite) as directory:
        root = Path(directory)
        control = root / "ordinary-detection.ids.zip"
        detection_control(package, control)
        control_summary, control_frames = inspect_package(control)
        assert summary["classes"] == control_summary["classes"]
        assert frames == control_frames
        prepare(package, root / "angles", "rf", summary, {"train": frames, "valid": frames})
        prepare(control, root / "control", "rf", control_summary, {"train": control_frames, "valid": control_frames})
        coco = Path("train", "_annotations.coco.json")
        output = (root / "angles" / coco).read_bytes()
        assert output == (root / "control" / coco).read_bytes()
        annotations = json.loads(output)["annotations"]
        assert annotations and all(set(row) == {"id", "image_id", "category_id", "bbox", "area", "iscrowd", "segmentation"} for row in annotations)
    results = {
        "status": "PASS",
        "old_fixture_eligible_frames": len(old_frames),
        "old_fixture_classes": len(old_summary["classes"]),
        "angle_fixture_eligible_frames": len(frames),
        "ordinary_detection_annotations": len(annotations),
        "coco_identical_without_angle_extension": True,
    }
    (suite / "legacy-trainer-angle-results.json").write_text(json.dumps(results, indent=2), encoding="utf-8")
    print(json.dumps(results))


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit("Usage: verify_angle_trainer.py TRAINER_SOURCE_DIR TEST_ARTIFACT_DIR")
    run(Path(sys.argv[1]), Path(sys.argv[2]))
