"""Decode field streams and verify pose using source presentation timestamps."""
from fractions import Fraction
from pathlib import Path
import os
import time
from queue import Queue, Empty, Full
from threading import Event, Thread
from tempfile import TemporaryDirectory
from urllib.parse import urlsplit

from events import emit
from skew_alarm import ALARM_CLASSES, SkewAlarm, baseline
from video import jpeg, stopped


class Recording:
    def __init__(self, folder):
        import av
        from uuid import uuid4
        path=Path(folder)/("现场-"+time.strftime("%Y%m%d-%H%M%S")+"-"+uuid4().hex[:6]+".mp4")
        self.file=av.open(str(path),"w",options={"movflags":"frag_keyframe+empty_moov"})
        self.stream=None
        self.origin=None
        self.last=-1
        self.wall=None
        self.path=path

    def write(self, frame, timestamp):
        import av
        if self.stream is None:
            self.stream=self.file.add_stream("libx264",rate=25)
            self.stream.width=frame.width//2*2
            self.stream.height=frame.height//2*2
            self.stream.pix_fmt="yuv420p"
            self.stream.options={"preset":"ultrafast","crf":"18","g":"25"}
            self.stream.codec_context.time_base=Fraction(1,1000)
            self.origin=timestamp
        frame=frame.reformat(width=self.stream.width,height=self.stream.height,format="yuv420p")
        now=time.monotonic()
        if timestamp is not None and self.origin is None:
            self.origin=timestamp-max(0,self.last)/1000
        proposed=round((timestamp-self.origin)*1000) if timestamp is not None else self.last+max(1,round((now-(self.wall or now))*1000))
        frame.pts=max(self.last+1,proposed)
        self.wall=now
        frame.time_base=Fraction(1,1000)
        self.last=frame.pts
        for pkt in self.stream.encode(frame):
            self.file.mux(pkt)

    def close(self):
        try:
            if self.stream:
                for pkt in self.stream.encode():
                    self.file.mux(pkt)
        finally:
            self.file.close()


def verify_stream(args):
    import av
    from worker import configure, device, validate_size
    from yolo import predictor
    url=os.environ.pop("IVAD_FIELD_STREAM","")
    scheme=urlsplit(url).scheme.lower()
    if scheme not in ("rtsp","rtsps","http","https","rtmp","rtmps"):
        raise ValueError("请输入 RTSP、RTMP 或 HTTP(S) 直接视频流地址")
    validate_size(args)
    alarm=SkewAlarm(baseline(args), args.alarm_angle, args.alarm_duration) if args.baseline is not None else None
    queue=Queue(maxsize=1)
    done=Event()
    cancel=Event()
    errors=[]
    def receive():
        rec=None
        try:
            options={"rtsp_transport":"tcp"} if scheme in ("rtsp","rtsps") else {}
            with av.open(url,options=options,timeout=(8,5)) as source:
                if not source.streams.video:
                    raise ValueError("没有视频轨")
                stream=source.streams.video[0]
                if args.record_dir:
                    rec=Recording(args.record_dir)
                    emit("recording",path=str(rec.path))
                for seq,frame in enumerate(source.decode(stream)):
                    if cancel.is_set() or stopped(args):
                        break
                    ts=float(frame.pts*frame.time_base) if frame.pts is not None and frame.time_base else None
                    # Raw multipart JPEG has no camera PTS; FFmpeg may synthesize a time base.
                    if source.format.name in ("mpjpeg", "mjpeg"):
                        ts=None
                    if rec:
                        rec.write(frame,ts)
                    item=(seq,ts,frame.to_ndarray(format="bgr24"))
                    try:
                        queue.put_nowait(item)
                    except Full:
                        try:queue.get_nowait()
                        except Empty:pass
                        queue.put_nowait(item)
        except Exception as error:
            errors.append(type(error).__name__)
        finally:
            try:
                if rec:rec.close()
            except Exception as error:
                errors.append(type(error).__name__)
            done.set()
    with TemporaryDirectory() as tmp:
        configure(Path(tmp))
        device(args)
        names,predict=predictor(args)
        if alarm and not ALARM_CLASSES.intersection(names.values()):
            raise ValueError("报警需要刮板端点或 normal/skew 逐根复核模型")
        args.preview.mkdir(parents=True,exist_ok=True)
        emit("stage",value="正在连接视频流")
        thread=Thread(target=receive,daemon=True)
        thread.start()
        prev=-2
        processed=0
        try:
            while not stopped(args) and (not done.is_set() or not queue.empty()):
                try:seq,ts,img=queue.get(timeout=.2)
                except Empty:continue
                boxes=predict(img)
                labels=alarm.update(boxes,names,ts,seq==prev+1) if alarm else {}
                prev=seq
                processed+=1
                jpeg(args.preview/"detected.jpg",img,boxes,names,ts or 0,captions=labels)
                emit("field",frames=processed,alarms=alarm.total if alarm else 0,
                     clock=ts is not None,alarm_enabled=bool(alarm),decoded=seq+1)
            if errors:raise ValueError("视频连接、解码或录制失败（"+errors[0]+"），请检查直连地址、鉴权与编码")
            if not processed and not stopped(args):raise ValueError("未收到可解码的视频帧")
        finally:
            cancel.set()
            thread.join(8)
