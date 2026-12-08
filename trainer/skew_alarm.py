"""Per-object image-plane skew and continuous-duration alarm."""
from dataclasses import dataclass
from random import choice
import hashlib
import json
import math
from zipfile import ZipFile

ALARM_CLASSES = frozenset(("scraper", "skew", "拉偏/拉斜"))


def direction(a, b):
    return math.degrees(math.atan2(b[1]-a[1], b[0]-a[0]))


def video_catalog(ids):
    with ZipFile(ids) as archive:
        entities = json.loads(archive.read("document.json"))["entities"]
    return {item["id"]: item["data"] for item in entities if item["kind"] == "Video"}


def baseline_angle(video):
    points = video.get("angle_monitor_v1", {}).get("baseline")
    return direction(*points) if points else None


def unique_baseline(videos):
    angles = {angle for video in videos if (angle := baseline_angle(video)) is not None}
    return next(iter(angles)) if len(angles) == 1 else None


def baseline_sidecar(weights):
    return weights.with_suffix(weights.suffix + ".baseline.json")


def baseline(args):
    inherit = getattr(args, "use_model_baseline", False)
    if inherit and args.weights:
        sidecar = baseline_sidecar(args.weights)
        if sidecar.is_file():
            data = json.loads(sidecar.read_text(encoding="utf-8"))
            with args.weights.open("rb") as file:
                digest = hashlib.file_digest(file, "sha256").hexdigest()
            if data["checkpoint_sha256"] != digest:
                raise ValueError("基线文件与所选模型权重不匹配")
            angle = data["baseline_angle"]
            if not math.isfinite(angle) or abs(angle) > 90:
                raise ValueError("模型基线角无效")
            return angle
    if args.baseline is not None and not inherit:
        if not math.isfinite(args.baseline) or abs(args.baseline)>90:
            raise ValueError("基线角须在 -90° 至 90° 之间")
        return args.baseline
    if not args.ids or not args.video:
        raise ValueError("请提供该机位的正常基线角")
    with args.video.open("rb") as file:
        digest = hashlib.file_digest(file, "sha256").hexdigest()
    videos = list(video_catalog(args.ids).values())
    matched = [v for v in videos if v.get("asset_path", "").split("/")[-1].split(".")[0] == digest]
    angle = unique_baseline(matched)
    if angle is not None:
        return angle
    if inherit:
        candidates = videos
        if matched:
            cameras = {v.get("camera_id") for v in matched}
            candidates = [v for v in videos if v.get("camera_id") in cameras]
        elif len({v.get("camera_id") for v in videos}) != 1:
            candidates = []
        angle = unique_baseline(candidates)
        if angle is not None:
            return angle
        raise ValueError("模型及同机位 IDS 中没有唯一的正常基线角，请取消沿用并手动填写")
    raise ValueError("此视频未匹配 IDS 中的正常基线，请填写该机位的基线角")


def iou(a, b):
    x,y,u,v=a
    X,Y,U,V=b
    common=max(0,min(u,U)-max(x,X))*max(0,min(v,V)-max(y,Y))
    return common/max(1,(u-x)*(v-y)+(U-X)*(V-Y)-common)


@dataclass
class SkewLabel:
    angle: float
    duration: float | None = None
    active: bool = False
    over_limit: bool = False
    new_alarm: bool = False


def display_label(labels):
    over_limit = [label for label in labels.values() if label.over_limit]
    if over_limit:
        return max(over_limit, key=lambda label: (label.active, label.duration or 0, label.angle))
    return choice(list(labels.values())) if labels else None


class SkewAlarm:
    def __init__(self, reference, angle_threshold=5, duration_threshold=.25):
        if not .01 <= angle_threshold <= 90:
            raise ValueError("报警角度偏差须在 0.01° 至 90° 之间")
        if not .01 <= duration_threshold <= 3600:
            raise ValueError("超限持续时间须在 0.01 至 3600 秒之间")
        self.reference=reference
        self.angle_threshold=angle_threshold
        self.duration_threshold=duration_threshold
        self.tracks=[]
        self.total=0
        self.previous=None

    def update(self, detections, names, timestamp, consecutive=True):
        if (not consecutive or self.previous is None or timestamp is None or
                not 0 < timestamp-self.previous <= .12):
            self.tracks=[]
        self.previous=timestamp
        current=[]
        captions={}
        for idx,(box,cls,score,points) in enumerate(detections):
            if len(points)!=2 or min(p[2] for p in points)<.5 or math.dist(points[0][:2],points[1][:2])<2:
                continue
            angle=abs((direction(*points)-self.reference+90)%180-90)
            over_limit = names.get(cls) in ALARM_CLASSES and angle > self.angle_threshold
            captions[idx]=SkewLabel(angle, over_limit=over_limit)
            if timestamp is not None and over_limit:
                current.append(dict(box=box,idx=idx,start=timestamp,active=False))
        pairs=sorted(((iou(a["box"],b["box"]),i,j) for i,a in enumerate(current)
                      for j,b in enumerate(self.tracks)),reverse=True)
        used=set()
        matched=set()
        for similarity,i,j in pairs:
            if similarity<.35 or i in matched or j in used:
                continue
            matched.add(i)
            used.add(j)
            current[i].update(start=self.tracks[j]["start"],active=self.tracks[j]["active"])
        for a in current:
            duration=timestamp-a["start"]
            new_alarm = duration > self.duration_threshold + 1e-7 and not a["active"]
            if new_alarm:
                self.total+=1
                a["active"]=True
            label=captions[a["idx"]]
            label.duration=duration
            label.active=a["active"]
            label.new_alarm=new_alarm
        self.tracks=current
        return captions
