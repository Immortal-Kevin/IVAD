"""Ultralytics YOLOv8n adapter."""

from events import emit, metrics, progress


def detector(path):
    from ultralytics import YOLO
    from ultralytics.nn.tasks import yaml_model_load

    try:
        model = YOLO(str(path))
    except Exception as error:
        raise ValueError(f"无法读取 YOLOv8 检测权重：{error}") from error
    config = model.model.yaml
    reference = yaml_model_load("yolov8n.yaml")
    if model.task != "detect" or any(config.get(key) != reference[key] for key in ("backbone", "head")):
        raise ValueError("权重不是 YOLOv8 检测模型")
    return model


def pose_model(args):
    from ultralytics import YOLO

    architecture = "yolo11n-pose" if args.model == "pose11" else "yolov8n-pose"
    reference = YOLO(architecture + ".yaml")
    model = YOLO(str(args.weights)) if args.weights else reference
    if model.task != "pose" or any(model.model.yaml.get(k) != reference.model.yaml.get(k) for k in ("scale", "backbone", "head")):
        raise ValueError(f"请选择 {architecture} 的关键点权重")
    return model


def predictor(args):
    pose = args.model == "pose11"
    model = pose_model(args) if pose else detector(args.weights)
    if pose and list(model.model.kpt_shape) != [2,3]:
        raise ValueError("请选择具有两个角度端点的 YOLO11n-Pose 权重")
    device = {"cpu": "cpu", "cuda": "0", "xpu": "xpu:0"}[args.device]

    def predict(frame):
        result = model.predict(frame, imgsz=args.size, conf=args.confidence, device=device, verbose=False)[0]
        actual = model.predictor.device
        if actual.type != args.device:
            raise RuntimeError(f"YOLOv8 选择了 {actual}，请求设备为 {args.device}")
        data = result.boxes
        boxes = list(zip(data.xyxy.cpu().tolist(), data.cls.int().cpu().tolist(), data.conf.cpu().tolist()))
        if pose:
            return [(bounds, ident, score, points) for (bounds, ident, score), points
                    in zip(boxes, result.keypoints.data.cpu().tolist())]
        return boxes

    return model.names, predict


def train(args, dataset, output, classes, evidence, split):
    import math
    from types import SimpleNamespace
    from unittest.mock import patch

    import torch
    from ultralytics import YOLO
    from ultralytics.data import utils as data_utils
    from ultralytics.models.yolo.detect import DetectionTrainer
    from ultralytics.utils.torch_utils import strip_optimizer

    validate = split["validation"]

    pose = args.model in ("pose8", "pose11")
    from ultralytics.models.yolo.pose import PoseTrainer
    class ObservedTrainer(PoseTrainer if pose else DetectionTrainer):
        def get_dataloader(self, dataset_path, batch_size=16, rank=0, mode="train"):
            if mode == "val" and not validate:
                # Ultralytics builds this slot even with val=False. No images enter it.
                return SimpleNamespace(dataset=())
            return super().get_dataloader(dataset_path, batch_size, rank, mode)

        def validate(self):
            # Ultralytics also calls validate unconditionally at the final epoch.
            return super().validate() if validate else ({}, None)

        def final_eval(self):
            if validate:
                super().final_eval()
            else:
                strip_optimizer(self.last)

        def optimizer_step(self):
            evidence.before(self.optimizer)
            super().optimizer_step()
            evidence.after()

    device = {"cpu": "cpu", "cuda": "0", "xpu": "xpu:0"}[args.device]
    measured = {}
    batches = [0]

    def begin(trainer):
        actual = trainer.device
        if actual.type != args.device:
            raise RuntimeError(f"YOLOv8 选择了 {actual}，请求设备为 {args.device}")
        if not validate:
            trainer.metrics = {}
            trainer.best_fitness = -math.inf
        emit("stage", value="正在训练")

    def epoch(trainer):
        batches[0] = 0
        progress(trainer.epoch + 1, args.epochs, batches=len(trainer.train_loader))

    def batch(trainer):
        batches[0] += 1
        if batches[0] % 5 == 0 or batches[0] == len(trainer.train_loader):
            progress(trainer.epoch + 1, args.epochs, batches[0], len(trainer.train_loader))

    def validation(trainer):
        if trainer.tloss is not None:
            loss = math.fsum(trainer.label_loss_items(trainer.tloss).values())
            if math.isfinite(loss):
                measured["loss"] = loss
        if not validate:
            emit("metrics", values=measured)
            return
        measured.update(metrics(trainer.metrics or {}, {
            "keypoint_map": ("metrics/mAP50-95(P)",),
            "map50": ("metrics/mAP50(B)",), "map": ("metrics/mAP50-95(B)",),
            "precision": ("metrics/precision(B)",), "recall": ("metrics/recall(B)",),
        }))
        emit("metrics", values=measured)

    if pose:
        model = pose_model(args)
    else:
        model = detector(args.weights) if args.weights else YOLO("yolov8n.yaml")
    model.add_callback("on_train_start", begin)
    model.add_callback("on_train_epoch_start", epoch)
    model.add_callback("on_train_batch_end", batch)
    model.add_callback("on_fit_epoch_end", validation)
    # The dataset check requests a plotting font even with plots disabled.
    with patch.object(data_utils, "check_font", return_value=None):
        model.train(trainer=ObservedTrainer, data=str(dataset), project=str(output), name="weights-yolo",
                    exist_ok=True, device=device, epochs=args.epochs, imgsz=args.size, batch=args.batch,
                    workers=0, amp=False, plots=False, mosaic=0.0, pretrained=bool(args.weights), val=validate,
                    warmup_epochs=0, nbs=args.batch, deterministic=False, verbose=True)
    weights = output / "weights-yolo" / "weights" / "last.pt"
    checkpoint = torch.load(weights, map_location="cpu", weights_only=False)
    if checkpoint.get("model") is None:
        raise RuntimeError("YOLO checkpoint has no trained model")
    return weights, measured, {}
