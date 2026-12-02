// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Ivad.Ids {
 public sealed class AngleSample {
  public string frame_id {get;set;}
  public string video_id {get;set;}
  public int width {get;set;}
  public int height {get;set;}
  public string geometry_key {get;set;}
  public double[] left_point {get;set;}
  public double[] right_point {get;set;}
  public double angle_deg {get;set;}
 }

 public sealed class AngleSource {
  public string video_id {get;set;}
  public int width {get;set;}
  public int height {get;set;}
  public string geometry_key {get;set;}
 }

 public class AngleBinding {
  public string baseline_id {get;set;}
  public int baseline_version {get;set;}
 }

 public sealed class AngleBaseline : AngleBinding {
  public string name {get;set;}
  public string camera_id {get;set;}
  public string region_name {get;set;}
  public int width {get;set;}
  public int height {get;set;}
  public string geometry {get;set;}
  public double[] crop {get;set;}
  public int rotation_deg {get;set;}
  public double[] roi {get;set;}
  public AngleSource[] sources {get;set;}
  public AngleSample[] samples {get;set;}
  public double reference_angle_deg {get;set;}
  public double median_absolute_deviation_deg {get;set;}
  public string calibration_status {get;set;}
  public string created_utc {get;set;}
  public string modified_utc {get;set;}
  public bool archived {get;set;}
 }

 public sealed class AngleMeasurement : AngleBinding {
  public double[] left_point {get;set;}
  public double[] right_point {get;set;}
  public bool left_visible {get;set;}
  public bool right_visible {get;set;}
  public string status {get;set;}
  public string reason {get;set;}
  public double? baseline_angle_deg {get;set;}
  public double? measured_angle_deg {get;set;}
  public double? delta_angle_deg {get;set;}
  public string calibration_status {get;set;}
  public string review_status {get;set;}
  public string reviewed_by {get;set;}
  public string reviewed_utc {get;set;}
 }

 public static class Angles {
  public const string CatalogKey="angle_baselines_v1", BindingKey="angle_baseline_v1", MeasurementKey="angle_annotation_v1";
  public const string Geometry="source_pixels_full_frame";
  public static T Read<T>(Entity entity,string key) where T:class {
   object value;
   return entity!=null&&entity.data.TryGetValue(key,out value)&&value!=null?Codec.Parse<T>(Codec.Json(value)):null;
  }
  internal static object Value(object value){return Codec.Parse<object>(Codec.Json(value));}
  public static AngleMeasurement Measurement(Entity box){return Read<AngleMeasurement>(box,MeasurementKey);}
  public static AngleBinding Binding(Entity frame){return Read<AngleBinding>(frame,BindingKey);}
  public static AngleBaseline[] Catalog(Entity project){return Read<AngleBaseline[]>(project,CatalogKey)??new AngleBaseline[0];}
  public static string Key(AngleBinding binding){return binding==null||binding.baseline_id==null?"":binding.baseline_id+"/"+binding.baseline_version.ToString(CultureInfo.InvariantCulture);}
  public static double Delta(double measured,double baseline){return ((measured-baseline+180)%360+360)%360-180;}
  public static bool ValidPoint(double[] point,double width,double height){
   return point!=null&&point.Length==2&&point[0]>=0&&point[0]<width&&point[1]>=0&&point[1]<height;
  }
  public static bool InRect(double[] point,double[] rect){
   return point==null||point[0]>=rect[0]&&point[1]>=rect[1]&&point[0]<=rect[2]&&point[1]<=rect[3];
  }
  public static double? Calculate(double[] left,double[] right,double width,double height){
   if(!ValidPoint(left,width,height)||!ValidPoint(right,width,height))return null;
   double dx=right[0]-left[0],dy=right[1]-left[1];
   if(dx<=0||dx*dx+dy*dy<4)return null;
   return Math.Atan2(dy,dx)*180/Math.PI;
  }
  public static double Median(IEnumerable<double> input){
   var a=input.OrderBy(x=>x).ToArray();
   return (a[(a.Length-1)/2]+a[a.Length/2])/2;
  }
  public static double CircularMedian(IEnumerable<double> input){
   var a=input.ToArray();
   double anchor=a.OrderBy(x=>x).OrderBy(x=>a.Sum(y=>Math.Abs(Delta(y,x)))).First();
   return Delta(anchor+Median(a.Select(x=>Delta(x,anchor))),0);
  }
  public static double[] ScalePoint(double[] p,double scale){return p==null?null:p.Select(x=>x*scale).ToArray();}
  public static bool SameAspect(int width,int height,int otherWidth,int otherHeight){return (long)width*otherHeight==(long)otherWidth*height;}
  public static string GeometryKey(Entity frame){
   string key=frame.Text("angle_geometry");
   return key==""?"legacy-decoded-frame":key;
  }
  internal static string SourceKey(string video,int width,int height,string geometry){
   return video+"/"+width+"/"+height+"/"+geometry;
  }
  static int[] Aperture(string key){
   var parts=key.Split(':');
   if(parts.Length!=5||parts[0]!="mf-aperture")return null;
   var values=new int[4];
   for(int i=0;i<values.Length;i++)
    if(!Int32.TryParse(parts[i+1],NumberStyles.None,CultureInfo.InvariantCulture,out values[i]))return null;
   return values;
  }
  public static bool EquivalentAperture(string first,int firstWidth,string second,int secondWidth){
   if(first=="legacy-decoded-frame"||second=="legacy-decoded-frame")return true;
   var a=Aperture(first);var b=Aperture(second);
   return a==null||b==null?first==second:a.Select((v,i)=>(long)v*secondWidth==(long)b[i]*firstWidth).All(equal=>equal);
  }

  public static string Incompatibility(AngleBaseline baseline,Entity frame,Entity video,bool allowArchived=false){
   if(frame.kind!="Frame"||(!allowArchived&&frame.Text("queue_deleted")=="True"))return "图片已移出标注队列";
   if(video.Text("camera_id")!=baseline.camera_id)return "机位不同";
   var sources=baseline.sources.Where(s=>s.video_id==video.id).ToArray();
   if(sources.Length==0)return "该视频的画面几何和测量区域未经确认";
   var atSize=sources.Where(s=>frame.Number("width")==s.width&&frame.Number("height")==s.height).ToArray();
   if(atSize.Length==0)return "该分辨率未验证";
   if(!atSize.Any(s=>s.geometry_key==GeometryKey(frame)))return "图片裁切或旋转配置不同或未经确认";
   return null;
  }

  internal static AngleMeasurement CreateMeasurement(Entity frame,AngleBaseline baseline,double[] left,double[] right,string status,string reason){
   double w=frame.Number("width"),h=frame.Number("height");
   var measured=Calculate(left,right,w,h);
   Need((left==null||ValidPoint(left,w,h))&&(right==null||ValidPoint(right,w,h)),"端点超出原图");
   Need(status=="measured"?measured.HasValue:status=="partial_visible"?(left==null)!=(right==null):
    (status=="unmeasurable"||status=="not_applicable"||status=="not_annotated")&&left==null&&right==null,"请检查测量状态、端点顺序和间距（至少 2 像素）");
   return new AngleMeasurement{baseline_id=baseline==null?null:baseline.baseline_id,baseline_version=baseline==null?0:baseline.baseline_version,
    left_point=left,right_point=right,left_visible=left!=null,right_visible=right!=null,status=status,reason=reason,
    measured_angle_deg=measured,baseline_angle_deg=baseline==null?(double?)null:baseline.reference_angle_deg,
    delta_angle_deg=baseline==null||!measured.HasValue?(double?)null:Delta(measured.Value,baseline.reference_angle_deg),
    calibration_status="image_only",review_status="pending"};
  }
  internal static void Need(bool condition,string message){if(!condition)throw new InvalidDataException(message);}
  static bool Close(double? a,double? b){return a.HasValue==b.HasValue&&(!a.HasValue||Math.Abs(a.Value-b.Value)<1e-9);}
  static bool ValidRect(double[] p,double w,double h){
   return p!=null&&p.Length==4&&p[0]>=0&&p[1]>=0&&p[2]>p[0]&&p[3]>p[1]&&p[2]<=w&&p[3]<=h;
  }
  static bool Utc(string value){DateTimeOffset parsed;return DateTimeOffset.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed)&&parsed.Offset==TimeSpan.Zero;}
  static Entity Link(Dictionary<string,Entity> ids,string id,string kind){
   Entity entity=null;Need(id!=null&&ids.TryGetValue(id,out entity)&&entity.kind==kind,"角度扩展关联无效："+kind);return entity;
  }
  internal static void Validate(Document doc,Dictionary<string,Entity> ids){
   var catalog=Catalog(ids[doc.project_id]);
   var versions=new Dictionary<string,AngleBaseline>();
   foreach(var b in catalog){
    Guid id;
    Need(b!=null&&Guid.TryParseExact(b.baseline_id,"D",out id)&&id!=Guid.Empty&&b.baseline_version>0&&!versions.ContainsKey(Key(b)),"基线主键无效");
    versions.Add(Key(b),b);
    Link(ids,b.camera_id,"Camera");
    Need(!String.IsNullOrWhiteSpace(b.name)&&!String.IsNullOrWhiteSpace(b.region_name)&&Utc(b.created_utc)&&Utc(b.modified_utc),"基线元数据无效");
    Need(b.geometry==Geometry&&b.rotation_deg==0&&b.calibration_status=="image_only"&&b.width>0&&b.height>0&&
     b.crop!=null&&b.crop.SequenceEqual(new[]{0.0,0,b.width,b.height})&&ValidRect(b.roi,b.width,b.height),"基线图像几何或 ROI 无效");
    Need(b.sources!=null&&b.sources.Length>0&&b.samples!=null&&b.samples.Length>0,"基线缺少来源或参考样本");
    Need(b.samples[0]!=null&&!String.IsNullOrWhiteSpace(b.samples[0].geometry_key)&&b.samples[0].width==b.width&&b.samples[0].height==b.height,"基准图像几何无效");
    var sourceKeys=new HashSet<string>();
    foreach(var s in b.sources){
     Need(s!=null&&s.width>0&&s.height>0&&!String.IsNullOrWhiteSpace(s.geometry_key)&&SameAspect(b.width,b.height,s.width,s.height)&&
      EquivalentAperture(b.samples[0].geometry_key,b.width,s.geometry_key,s.width)&&Link(ids,s.video_id,"Video").Text("camera_id")==b.camera_id&&
      sourceKeys.Add(SourceKey(s.video_id,s.width,s.height,s.geometry_key)),"基线来源配置不兼容或重复");
    }
    var sampleIds=new HashSet<string>();
    foreach(var s in b.samples){
     Guid sampleId;
     Need(s!=null&&Guid.TryParseExact(s.frame_id,"D",out sampleId)&&sampleId!=Guid.Empty&&sampleIds.Add(s.frame_id)&&
      sourceKeys.Contains(SourceKey(s.video_id,s.width,s.height,s.geometry_key)),"参考样本无效或重复");
     Entity frame;
     if(ids.TryGetValue(s.frame_id,out frame))Need(frame.kind=="Frame"&&frame.Text("video_id")==s.video_id&&frame.Number("width")==s.width&&frame.Number("height")==s.height&&GeometryKey(frame)==s.geometry_key&&
      Incompatibility(b,frame,ids[s.video_id],true)==null,"参考样本与来源几何不一致");
     double scale=(double)b.width/s.width;
     Need(Calculate(s.left_point,s.right_point,s.width,s.height).HasValue&&Close(s.angle_deg,Calculate(s.left_point,s.right_point,s.width,s.height))&&
      InRect(ScalePoint(s.left_point,scale),b.roi)&&InRect(ScalePoint(s.right_point,scale),b.roi),"参考样本端点或角度无效，或超出 ROI");
    }
    double center=CircularMedian(b.samples.Select(s=>s.angle_deg));
    Need(Close(b.reference_angle_deg,center)&&Close(b.median_absolute_deviation_deg,Median(b.samples.Select(s=>Math.Abs(Delta(s.angle_deg,center))))),"基线统计无效");
   }
   foreach(var group in catalog.GroupBy(b=>b.baseline_id))
    Need(group.OrderBy(b=>b.baseline_version).Select(b=>b.baseline_version).SequenceEqual(Enumerable.Range(1,group.Count())),"基线版本不连续");
   foreach(var e in doc.entities){
    if(e.data.ContainsKey(CatalogKey))Need(e.kind=="Project","基线目录位置无效");
    if(e.data.ContainsKey(BindingKey)){
     var binding=Binding(e);AngleBaseline baseline=null;
     Need(e.kind=="Frame"&&binding!=null&&versions.TryGetValue(Key(binding),out baseline)&&Incompatibility(baseline,e,ids[e.Text("video_id")],true)==null,"图片基线版本或几何无效");
    }
    if(!e.data.ContainsKey(MeasurementKey))continue;
    var m=Measurement(e);
    Need(m!=null&&e.kind=="Annotation"&&e.Text("shape")=="box"&&e.Text("deleted")!="True","角度必须关联有效矩形框");
    var f=ids[e.Text("frame_id")];var bound=Binding(f);
    Need(Key(m)==Key(bound)&&(m.baseline_id!=null||m.baseline_version==0),"角度引用与图片绑定不一致");
    var expected=CreateMeasurement(f,bound==null?null:versions[Key(bound)],m.left_point,m.right_point,m.status,m.reason);
    Need(m.calibration_status=="image_only"&&m.left_visible==expected.left_visible&&m.right_visible==expected.right_visible&&
     Close(m.measured_angle_deg,expected.measured_angle_deg)&&Close(m.delta_angle_deg,expected.delta_angle_deg)&&Close(m.baseline_angle_deg,expected.baseline_angle_deg),"实测角度、可见性或偏差无效");
    Need(m.review_status=="pending"&&m.reviewed_by==null&&m.reviewed_utc==null||
     (m.review_status=="confirmed"||m.review_status=="rejected")&&!String.IsNullOrWhiteSpace(m.reviewed_by)&&Utc(m.reviewed_utc),"角度审核无效");
   }
  }
 }
}
