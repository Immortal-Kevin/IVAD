"""Train YOLO11 pose using a reviewed per-instance IDS export."""
import hashlib
import json
import math
from collections import Counter, defaultdict
from pathlib import Path
from uuid import uuid4
from zipfile import ZipFile

from events import emit


def overlap(a, b):
    width = max(0, min(a[2], b[2]) - max(a[0], b[0]))
    height = max(0, min(a[3], b[3]) - max(a[1], b[1]))
    area = min((r[2]-r[0])*(r[3]-r[1]) for r in (a,b))
    return width * height / area


def endpoint_instances(path, review_path, expected_digest):
    review = json.loads(review_path.read_text(encoding="utf-8-sig"))
    if review.get("format") != "scraper-endpoints-v1":
        return None
    if review["document_sha256"] != expected_digest:
        raise ValueError("角度复核文件与 IDS 内容不匹配")
    with ZipFile(path) as package:
        raw = package.read("document.json")
        if hashlib.sha256(raw).hexdigest() != expected_digest:
            raise ValueError("IDS 在复核验证期间发生变化")
        frames = {e["id"]: e["data"] for e in json.loads(raw)["entities"] if e["kind"] == "Frame"}
    instances = {}
    for record in review["frames"]:
        frame_id = record["id"]
        key = frame_id.replace("-", "").lower()
        frame = frames.get(frame_id)
        if key in instances or not frame or frame.get("queue_deleted"):
            raise ValueError(f"无效或重复的复核帧 {frame_id}")
        source = {line["id"]: line["points"] for line in frame.get("angle_lines_v1", [])}
        lines = record["lines"]
        if not source or sorted(source) != sorted(line["id"] for line in lines):
            raise ValueError(f"逐帧复核的角度线与 IDS 不一致 {frame_id}")
        items = []
        for line in lines:
            points = source[line["id"]]
            x, y, right, bottom = line["rect"]
            if (points != line["points"] or len(points) != 2 or
                    not (0 <= x < right <= frame["width"] and 0 <= y < bottom <= frame["height"]) or
                    not all(x <= px <= right and y <= py <= bottom for px, py in points)):
                raise ValueError(f"无效的复核端点或定位框 {frame_id}")
            items.append((0, (x, y, right, bottom), points))
        instances[key] = items
    if not instances:
        raise ValueError("角度复核文件没有已确认的刮板端点")
    return instances


def reviewed_instances(args, run):
    review = json.loads(args.review.read_text(encoding="utf-8-sig"))
    instances = {}
    held = []

    with ZipFile(args.ids) as package:
        raw = package.read("document.json")
        if hashlib.sha256(raw).hexdigest() != review["document_sha256"]:
            raise ValueError("Review and IDS document hashes differ")
        entities = json.loads(raw)["entities"]
        frames = {e["id"]:e["data"] for e in entities if e["kind"]=="Frame"}
        old = defaultdict(dict)
        for e in entities:
            d = e["data"]
            if e["kind"]=="Annotation" and not d.get("deleted") and d["shape"]=="box":
                old[d["frame_id"]][e["id"]] = d["points"]
        if sorted(frames)!=sorted(f["id"] for f in review["frames"]):
            raise ValueError("Review frame inventory differs from IDS")
        for f in review["frames"]:
            fid = f["id"]
            frame = frames[fid]
            w,h = frame["width"],frame["height"]
            source_lines = {l["id"]:l["points"] for l in frame.get("angle_lines_v1",[])}
            if sorted(source_lines)!=sorted(l["id"] for l in f["lines"]):
                raise ValueError("Review line inventory differs from IDS")
            used, reviewed = set(), []
            items = []
            for l in f["lines"]:
                r = l["review"]
                if r["confirmed"] is not True or r["label"] not in ("正常","拉偏/拉斜"):
                    raise ValueError(f"Unconfirmed class in {fid}")
                if r["box_id"] is not None:
                    if r["box_id"] not in old[fid] or r["box_id"] in used:
                        raise ValueError(f"Invalid legacy association in {fid}")
                    used.add(r["box_id"])
                pts = source_lines[l["id"]]
                if pts != l["points"]:
                    raise ValueError(f"Changed endpoints in {fid}")
                x,y,u,v = r["rect"]
                if not (0 <= x < u <= w and 0 <= y < v <= h):
                    raise ValueError(f"Invalid reviewed box in {fid}")
                reviewed.append(r["rect"])
                items.append((int(r["label"]=="拉偏/拉斜"),r["rect"],pts))
            for bid,rect in old[fid].items():
                if bid in used:
                    continue
                if any(overlap(rect,b)>.5 for b in reviewed):
                    held.append(dict(frame=fid,box=bid,rect=rect))
                else:
                    items.append((1,rect,None))
            instances[fid.replace("-", "")] = items
    (run/"review-audit.json").write_text(json.dumps(dict(review_sha256=hashlib.sha256(args.review.read_bytes()).hexdigest(), held_old_boxes=held)), encoding="utf8")
    return instances


def build_dataset(args, run):
    review = json.loads(args.review.read_text(encoding="utf-8-sig"))
    counts = defaultdict(Counter)
    instances = reviewed_instances(args, run)
    held = json.loads((run/"review-audit.json").read_text())["held_old_boxes"]
    manifest = []
    with ZipFile(args.ids) as package:
        frames = {e["id"]: e["data"] for e in json.loads(package.read("document.json"))["entities"] if e["kind"]=="Frame"}
        for f in review["frames"]:
            fid = f["id"]
            frame = frames[fid]
            w,h = frame["width"],frame["height"]
            items = instances[fid.replace("-", "")]
            labels = []
            if not items:
                continue
            # Hold out continuous intervals from both recordings.
            t = frame["pts_us"]/1e6
            val = t>=900 if f["video"]=="Night.mp4" else 45<=t<80 or 418<=t<462
            split = "val" if val else "train"
            for cls,(x,y,u,v),points in items:
                if not (0<=x<u<=w and 0<=y<v<=h):
                    raise ValueError(f"Invalid box in {fid}")
                values = [(x+u)/(2*w),(y+v)/(2*h),(u-x)/w,(v-y)/h]
                for px,py in points or [(0,0),(0,0)]:
                    if not (0<=px<=w and 0<=py<=h):
                        raise ValueError(f"Invalid endpoint in {fid}")
                    values.extend([px/w,py/h,2 if points else 0])
                labels.append(str(cls)+" "+" ".join(f"{a:.10g}" for a in values))
                counts[split][("pose_" if points else "box_only_")+str(cls)]+=1
            root = run/"dataset"
            for folder in ("images","labels"):
                (root/folder/split).mkdir(parents=True,exist_ok=True)
            asset = frame["asset_path"]
            blob = package.read(asset)
            if hashlib.sha256(blob).hexdigest()!=Path(asset).stem:
                raise ValueError(f"Image hash mismatch in {fid}")
            (root/"images"/split/(fid+Path(asset).suffix)).write_bytes(blob)
            (root/"labels"/split/(fid+".txt")).write_text("\n".join(labels)+"\n",encoding="utf8")
            manifest.append(dict(frame=fid,split=split))
    root = run/"dataset"
    yaml = root/"data.yaml"
    yaml.write_text(f"path: {root.as_posix()}\ntrain: images/train\nval: images/val\nkpt_shape: [2, 3]\nflip_idx: [1, 0]\nnames: [normal, skew]\n",encoding="utf8")
    summary = dict(source_sha256=review["document_sha256"],review_sha256=hashlib.sha256(args.review.read_bytes()).hexdigest(),counts=counts,held_old_boxes=held,frames=manifest)
    (run/"dataset-audit.json").write_text(json.dumps(summary,indent=2),encoding="utf8")
    return yaml


def train_review(args):
    from worker import configure, device
    from unittest.mock import patch
    run=args.output.resolve()/("pose11-"+uuid4().hex[:10])
    run.mkdir(parents=True)
    print("OUTPUT",run,flush=True)
    yaml=build_dataset(args,run)
    configure(run)
    device(args)
    from ultralytics import YOLO
    from ultralytics.data import utils
    model=YOLO(str(args.weights))
    if model.task!="pose":
        raise ValueError("A pose checkpoint is required")
    def check_batch(t):
        if t.epoch==0 and not (run/"first-batch.json").exists():
            losses={k:float(v) for k,v in t.label_loss_items(t.tloss).items()}
            if not all(math.isfinite(v) for v in losses.values()) or not all(losses["train/"+s+"_loss"]>0 for s in ("box","pose","cls")):
                raise ValueError(f"Invalid joint training losses: {losses}")
            (run/"first-batch.json").write_text(json.dumps(dict(device=str(t.device),losses=losses)),encoding="utf8")
    model.add_callback("on_train_batch_end",check_batch)
    with patch.object(utils,"check_font",return_value=None):
        model.train(data=str(yaml),project=str(run),name="fit",device={"xpu":"xpu:0","cuda":"0","cpu":"cpu"}[args.device],epochs=args.epochs,imgsz=args.size,batch=args.batch,workers=0,amp=False,plots=False,mosaic=0,fliplr=0,scale=0,translate=0,deterministic=False,save=True)
    emit("checkpoint",path=str(run/"fit"/"weights"/"best.pt"),model="yolo11n-pose")
