"""Per-object image-plane skew and continuous-duration alarm."""
from dataclasses import dataclass
import hashlib
import json
import math
from zipfile import ZipFile


def direction(a, b):
    return math.degrees(math.atan2(b[1]-a[1], b[0]-a[0]))


def baseline(args):
    if args.baseline is not None:
        if not math.isfinite(args.baseline) or abs(args.baseline)>90:
            raise ValueError("基线角须在 -90° 至 90° 之间")
        return args.baseline
    if not args.ids or not args.video:
        raise ValueError("请提供该机位的正常基线角")
    with args.video.open("rb") as file:
        digest = hashlib.file_digest(file, "sha256").hexdigest()
    with ZipFile(args.ids) as archive:
        videos = json.loads(archive.read("document.json"))["entities"]
    for v in videos:
        d = v["data"]
        if v["kind"]=="Video" and d.get("asset_path","").split("/")[-1].split(".")[0]==digest:
            points = d.get("angle_monitor_v1",{}).get("baseline")
            if points:
                return direction(*points)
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


class SkewAlarm:
    def __init__(self, reference):
        self.reference=reference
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
            captions[idx]=SkewLabel(angle)
            if timestamp is not None and names.get(cls) in ("skew","拉偏/拉斜") and angle>=5:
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
            if duration+1e-7>=.25 and not a["active"]:
                self.total+=1
                a["active"]=True
            label=captions[a["idx"]]
            label.duration=duration
            label.active=a["active"]
        self.tracks=current
        return captions
