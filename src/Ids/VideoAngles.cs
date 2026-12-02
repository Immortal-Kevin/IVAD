// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.Linq;

namespace Ivad.Ids {
 public sealed class VideoAngleSetup {
  public int width {get;set;}
  public int height {get;set;}
  public string geometry {get;set;}
  public double[][] region {get;set;}
  public double[][] baseline {get;set;}
  public string fault_id {get;set;}
 }

 public sealed class FrameAngleLine {
  public string id {get;set;}
  public double[][] points {get;set;}
  public string fault_id {get;set;}
 }

 public static class VideoAngles {
  public const string SetupKey="angle_monitor_v1", LineKey="angle_lines_v1";
  public static VideoAngleSetup Setup(Entity video){return Angles.Read<VideoAngleSetup>(video,SetupKey);}
  public static FrameAngleLine[] Lines(Entity frame){return Angles.Read<FrameAngleLine[]>(frame,LineKey)??new FrameAngleLine[0];}
  public static double[][] Scale(double[][] points,double factor){
   return points==null?null:points.Select(p=>Angles.ScalePoint(p,factor)).ToArray();
  }
  public static bool Compatible(VideoAngleSetup setup,Entity frame){
   return Angles.SameAspect(setup.width,setup.height,(int)frame.Number("width"),(int)frame.Number("height"))&&
    Angles.EquivalentAperture(setup.geometry,setup.width,Angles.GeometryKey(frame),(int)frame.Number("width"));
  }
  public static double? Angle(double[][] points,double width,double height){
   return points!=null&&points.Length==2?Angles.Calculate(points[0],points[1],width,height):null;
  }
  static double Cross(double[] a,double[] b,double[] c){return (b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0]);}
  static bool OnEdge(double[] p,double[] a,double[] b){
   return Math.Abs(Cross(a,b,p))<1e-8&&p[0]>=Math.Min(a[0],b[0])-1e-8&&p[0]<=Math.Max(a[0],b[0])+1e-8&&
    p[1]>=Math.Min(a[1],b[1])-1e-8&&p[1]<=Math.Max(a[1],b[1])+1e-8;
  }
  static bool Intersects(double[] a,double[] b,double[] c,double[] d){
   return Cross(a,b,c)*Cross(a,b,d)<0&&Cross(c,d,a)*Cross(c,d,b)<0||
    OnEdge(a,c,d)||OnEdge(b,c,d)||OnEdge(c,a,b)||OnEdge(d,a,b);
  }
  public static bool ValidRegion(double[][] region,double width,double height){
   if(region==null||region.Length!=4||!region.All(p=>Angles.ValidPoint(p,width,height)))return false;
   for(int i=0;i<4;i++){
    var a=region[i];var b=region[(i+1)%4];var c=region[(i+2)%4];
    if(Math.Abs(Cross(a,b,c))<1e-8)return false;
   }
   return !Intersects(region[0],region[1],region[2],region[3])&&!Intersects(region[1],region[2],region[3],region[0]);
  }
  public static bool Contains(double[][] region,double[] point){
   bool inside=false;
   for(int i=0;i<4;i++){
    var a=region[i];var b=region[(i+1)%4];
    if(OnEdge(point,a,b))return true;
    if((a[1]>point[1])!=(b[1]>point[1])&&point[0]<a[0]+(point[1]-a[1])*(b[0]-a[0])/(b[1]-a[1]))inside=!inside;
   }
   return inside;
  }
  public static bool ContainsSegment(double[][] region,double[] a,double[] b){
   if(!Contains(region,a)||!Contains(region,b))return false;
   var cuts=new List<double>{0,1};
   double dx=b[0]-a[0],dy=b[1]-a[1];
   if(dx==0&&dy==0)return true;
   for(int i=0;i<4;i++){
    var c=region[i];var d=region[(i+1)%4];
    double ex=d[0]-c[0],ey=d[1]-c[1],det=dx*ey-dy*ex;
    double qx=c[0]-a[0],qy=c[1]-a[1];
    if(Math.Abs(det)<1e-12){
     if(OnEdge(c,a,b))cuts.Add((qx*dx+qy*dy)/(dx*dx+dy*dy));
     continue;
    }
    double t=(qx*ey-qy*ex)/det,u=(qx*dy-qy*dx)/det;
    if(t>0&&t<1&&u>=0&&u<=1)cuts.Add(t);
   }
   cuts.Sort();
   for(int i=1;i<cuts.Count;i++){
    double t=(cuts[i-1]+cuts[i])/2;
    if(!Contains(region,new[]{a[0]+t*dx,a[1]+t*dy}))return false;
   }
   return true;
  }
  internal static void Validate(Dictionary<string,Entity> ids){
   foreach(var entity in ids.Values){
    if(entity.data.ContainsKey(SetupKey)){
     var setup=Setup(entity);
     Angles.Need(entity.kind=="Video"&&setup!=null&&setup.width>0&&setup.height>0&&!String.IsNullOrWhiteSpace(setup.geometry)&&
      (setup.region!=null||setup.baseline!=null)&&(setup.region==null||ValidRegion(setup.region,setup.width,setup.height))&&
      (setup.baseline==null||Angle(setup.baseline,setup.width,setup.height).HasValue),"视频监测范围或基线无效");
     Angles.Need(setup.fault_id==null||setup.baseline!=null&&IsFault(ids,setup.fault_id),"正常基线类别无效");
    }
    if(!entity.data.ContainsKey(LineKey))continue;
    Angles.Need(entity.kind=="Frame","异常角度线必须属于图片");
    var lines=Lines(entity);
    var idsOnFrame=new HashSet<string>();
    foreach(var line in lines){
     Guid id;
     Angles.Need(line!=null&&Guid.TryParseExact(line.id,"D",out id)&&id!=Guid.Empty&&idsOnFrame.Add(line.id)&&
      Angle(line.points,entity.Number("width"),entity.Number("height")).HasValue&&
      (line.fault_id==null||IsFault(ids,line.fault_id)),"图片刮板角度线或类别无效");
    }
   }
  }
  static bool IsFault(Dictionary<string,Entity> ids,string id){
   Entity fault;
   return ids.TryGetValue(id,out fault)&&fault.kind=="Fault";
  }
 }

 public sealed partial class Store {
  public void ApplyVideoAngleSetup(string referenceFrameId,double[][] region,double[][] baseline,string actor,string faultId=null){
   var frame=Find(referenceFrameId);
   RequireAngleFrame(frame);
   var video=Find(frame.Text("video_id"));
   var setup=new VideoAngleSetup{width=(int)frame.Number("width"),height=(int)frame.Number("height"),
    geometry=Angles.GeometryKey(frame),region=region,baseline=baseline,fault_id=baseline==null?null:faultId};
   Angles.Need(!Data.entities.Any(e=>e.kind=="Frame"&&e.Text("video_id")==video.id&&e.Text("queue_deleted")!="True"&&
    !VideoAngles.Compatible(setup,e)),"此视频含画面几何不一致的抽帧，无法安全应用至全部图片");
   AngleCommit(new Dictionary<string,Entity>(),actor,touch=>{
    touch(video);
    video.data[VideoAngles.SetupKey]=Angles.Value(setup);
   });
  }
  public void RemoveVideoAngleDrawing(string videoId,bool region,string actor){
   var video=Find(videoId);
   var setup=VideoAngles.Setup(video);
   Angles.Need(video.kind=="Video"&&setup!=null&&(region?setup.region:setup.baseline)!=null,"请选择要撤销的视频绘制");
   if(region)setup.region=null;
   else{setup.baseline=null;setup.fault_id=null;}
   AngleCommit(new Dictionary<string,Entity>(),actor,touch=>{
    touch(video);
    if(setup.region==null&&setup.baseline==null)video.data.Remove(VideoAngles.SetupKey);
    else video.data[VideoAngles.SetupKey]=Angles.Value(setup);
   });
  }
  public FrameAngleLine AddVideoAngleLine(string frameId,double[] left,double[] right,string actor){
   var frame=Find(frameId);
   RequireAngleFrame(frame);
   var setup=VideoAngles.Setup(Find(frame.Text("video_id")));
   Angles.Need(setup!=null&&setup.region!=null&&setup.baseline!=null&&VideoAngles.Compatible(setup,frame),"请先应用监测范围和正常基线");
   var line=new FrameAngleLine{id=Guid.NewGuid().ToString("D"),points=new[]{left,right},fault_id=setup.fault_id};
   var region=VideoAngles.Scale(setup.region,frame.Number("width")/setup.width);
   Angles.Need(VideoAngles.Angle(line.points,frame.Number("width"),frame.Number("height")).HasValue&&
    VideoAngles.ContainsSegment(region,left,right),"请在监测范围内按左、右顺序标注相距至少 2 像素的端点");
   WriteVideoLines(frame,VideoAngles.Lines(frame).Concat(new[]{line}).ToArray(),actor);
   return line;
  }
  public void RemoveVideoAngleLine(string frameId,string lineId,string actor){
   var frame=Find(frameId);
   RequireAngleFrame(frame);
   var lines=VideoAngles.Lines(frame);
   Angles.Need(lines.Any(line=>line.id==lineId),"请选择要删除的异常线");
   WriteVideoLines(frame,lines.Where(line=>line.id!=lineId).ToArray(),actor);
  }
  void WriteVideoLines(Entity frame,FrameAngleLine[] lines,string actor){
   AngleCommit(new Dictionary<string,Entity>(),actor,touch=>{
    touch(frame);
    if(lines.Length==0)frame.data.Remove(VideoAngles.LineKey);
    else frame.data[VideoAngles.LineKey]=Angles.Value(lines);
   });
  }
 }
}
