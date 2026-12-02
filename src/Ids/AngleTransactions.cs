// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Ivad.Ids {
 public sealed class AngleBatchPreview {
  public int selected, compatible, unbound, same, replaced, measured;
  public readonly Dictionary<string,int> skipped=new Dictionary<string,int>();
  internal readonly List<string> changes=new List<string>();
  internal string fingerprint,key;
 }

 public sealed class AngleBatchUndo {
  internal string fingerprint;
  internal Dictionary<string,Entity> before;
 }

 public sealed partial class Store {
  Entity AngleProject {get{return Find(Data.project_id);}}
  public AngleBaseline[] AngleCatalog(){return Angles.Catalog(AngleProject);}
  public AngleBaseline BaselineFor(Entity frame){
   var binding=Angles.Binding(frame);
   return binding==null?null:AngleCatalog().Single(b=>Angles.Key(b)==Angles.Key(binding));
  }
  internal static bool HasAngles(Document doc){
   return doc!=null&&doc.entities.Any(e=>e.data.ContainsKey(Angles.CatalogKey)||e.data.ContainsKey(Angles.BindingKey)||e.data.ContainsKey(Angles.MeasurementKey)||
    e.data.ContainsKey(VideoAngles.SetupKey)||e.data.ContainsKey(VideoAngles.LineKey));
  }
  internal static void BackupBeforeAngles(string manifest){
   string backup=manifest+".pre-angle.backup";
   if(File.Exists(backup))return;
   string temp=backup+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    using(var input=File.OpenRead(manifest))
    using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
     input.CopyTo(output);
     output.Flush(true);
    }
    File.Move(temp,backup);
   }finally{if(File.Exists(temp))File.Delete(temp);}
  }
  void AngleCommit(Dictionary<string,Entity> before,string actor,Action<Action<Entity>> edit){
   Angles.Need(!String.IsNullOrWhiteSpace(actor),"审核人不能为空");
   Angles.Need(Data.sequence<Int64.MaxValue,"项目序列溢出");
   int count=Data.entities.Count;
   try{
    edit(entity=>{
     if(before.ContainsKey(entity.id))return;
     Angles.Need(entity.revision<Int32.MaxValue,"修订号达到上限");
     before.Add(entity.id,CloneEntity(entity));
    });
    if(before.Count==0)return;
    foreach(string id in before.Keys){var entity=Find(id);entity.revision++;Revise(entity,actor);}
    Rules.Validate(Data);
    var next=new Document{project_id=Data.project_id,sequence=Data.sequence+1,assets=Data.assets,entities=Data.entities};
    ReplaceManifest(Codec.Json(next),true);
   }catch{
    foreach(var old in before.Values){var entity=Find(old.id);entity.data=old.data;entity.revision=old.revision;}
    RemoveTail(count);
    throw;
   }
  }
  public AngleSample SampleAngle(string frameId,double[] left,double[] right){
   var f=Find(frameId);RequireAngleFrame(f);VerifyCurrent(f);
   int w=(int)f.Number("width"),h=(int)f.Number("height");
   var theta=Angles.Calculate(left,right,w,h);
   Angles.Need(theta.HasValue,"请按 L、R 顺序选择相距至少 2 像素的端点");
   return new AngleSample{frame_id=f.id,video_id=f.Text("video_id"),width=w,height=h,geometry_key=Angles.GeometryKey(f),left_point=left,right_point=right,angle_deg=theta.Value};
  }
  static void RequireAngleFrame(Entity frame){
   Angles.Need(frame.kind=="Frame"&&frame.Text("queue_deleted")!="True","请选择标注队列中的图片");
  }
  static string NowUtc(){return DateTime.UtcNow.ToString("o");}
  public AngleBaseline SaveAngleBaseline(string priorKey,string name,string region,double[] roi,
   IEnumerable<AngleSample> samples,IEnumerable<AngleSource> sources,string actor){
   var catalog=AngleCatalog().ToList();
   var prior=String.IsNullOrEmpty(priorKey)?null:LatestBaseline(catalog,priorKey);
   var sampleSet=samples.ToArray();
   Angles.Need(sampleSet.Length>0,"至少添加一个正常参考样本");
   var anchor=sampleSet[0];var frame=Find(anchor.frame_id);RequireAngleFrame(frame);
   var video=Find(frame.Text("video_id"));
   double reference=Angles.CircularMedian(sampleSet.Select(s=>s.angle_deg));
   string time=NowUtc();
   var baseline=new AngleBaseline{
    baseline_id=prior==null?Guid.NewGuid().ToString("D"):prior.baseline_id,baseline_version=prior==null?1:checked(prior.baseline_version+1),
    name=name,region_name=region,camera_id=video.Text("camera_id"),width=anchor.width,height=anchor.height,geometry=Angles.Geometry,
    crop=new[]{0.0,0,anchor.width,anchor.height},roi=roi,rotation_deg=0,calibration_status="image_only",
    samples=sampleSet,sources=sources.Concat(new[]{new AngleSource{video_id=anchor.video_id,width=anchor.width,height=anchor.height,geometry_key=anchor.geometry_key}})
      .GroupBy(s=>Angles.SourceKey(s.video_id,s.width,s.height,s.geometry_key)).Select(g=>g.First()).ToArray(),
    reference_angle_deg=reference,median_absolute_deviation_deg=Angles.Median(sampleSet.Select(s=>Math.Abs(Angles.Delta(s.angle_deg,reference)))),
    created_utc=prior==null?time:prior.created_utc,modified_utc=time
   };
   Angles.Need(prior==null||baseline.camera_id==prior.camera_id,"新版本必须属于同一机位");
   foreach(var sample in sampleSet)RequireAngleFrame(Find(sample.frame_id));
   catalog.Add(baseline);
   SaveAngleCatalog(catalog,actor);
   return baseline;
  }
  static AngleBaseline LatestBaseline(IEnumerable<AngleBaseline> catalog,string key){
   var selected=catalog.Single(b=>Angles.Key(b)==key);
   Angles.Need(!selected.archived&&!catalog.Any(b=>b.baseline_id==selected.baseline_id&&b.baseline_version>selected.baseline_version),"请选择未归档的最新版本");
   return selected;
  }
  public void RenameAngleBaseline(string key,string name,string actor){
   var catalog=AngleCatalog();
   var baseline=LatestBaseline(catalog,key);baseline.name=name;baseline.modified_utc=NowUtc();
   SaveAngleCatalog(catalog,actor);
  }
  public void ArchiveAngleBaseline(string key,string actor){
   var catalog=AngleCatalog();
   var baseline=LatestBaseline(catalog,key);baseline.archived=true;baseline.modified_utc=NowUtc();
   SaveAngleCatalog(catalog,actor);
  }
  void SaveAngleCatalog(IEnumerable<AngleBaseline> baselines,string actor){
   AngleCommit(new Dictionary<string,Entity>(),actor,touch=>{
    var project=AngleProject;touch(project);project.data[Angles.CatalogKey]=Angles.Value(baselines.ToArray());
   });
  }
  public AngleBatchPreview PreviewAngleBatch(string key,IEnumerable<string> frames){
   var baseline=LatestBaseline(AngleCatalog(),key);
   var measured=new HashSet<string>(Data.entities.Where(e=>e.kind=="Annotation"&&e.data.ContainsKey(Angles.MeasurementKey)&&
    Angles.Measurement(e).status=="measured").Select(e=>e.Text("frame_id")));
   var preview=new AngleBatchPreview{fingerprint=expected,key=key};
   foreach(string id in frames.Distinct()){
    Work.Check();
    var f=Find(id);var video=Find(f.Text("video_id"));preview.selected++;
    if(measured.Contains(id))preview.measured++;
    string old=Angles.Key(Angles.Binding(f));
    if(old=="")preview.unbound++;
    string reason=Angles.Incompatibility(baseline,f,video);
    if(reason!=null){int count;preview.skipped.TryGetValue(reason,out count);preview.skipped[reason]=count+1;continue;}
    preview.compatible++;
    if(old==key){preview.same++;continue;}
    if(old!="")preview.replaced++;
    preview.changes.Add(id);
   }
   return preview;
  }
  public AngleBatchUndo ApplyAngleBatch(AngleBatchPreview preview,string actor){
   Angles.Need(preview!=null&&preview.fingerprint==expected,"项目已变化，请重新预览角度基线批次");
   if(preview.changes.Count==0)return null;
   var baseline=LatestBaseline(AngleCatalog(),preview.key);
   var bindings=new AngleBinding{baseline_id=baseline.baseline_id,baseline_version=baseline.baseline_version};
   var measurements=Data.entities.Where(e=>e.kind=="Annotation"&&e.data.ContainsKey(Angles.MeasurementKey)).ToLookup(e=>e.Text("frame_id"));
   var before=new Dictionary<string,Entity>();
   AngleCommit(before,actor,touch=>{
    int count=0;
    foreach(string id in preview.changes){
     Work.Check();
     var f=Find(id);touch(f);f.data[Angles.BindingKey]=Angles.Value(bindings);
     foreach(var box in measurements[id]){
      touch(box);var old=Angles.Measurement(box);
      box.data[Angles.MeasurementKey]=Angles.Value(Angles.CreateMeasurement(f,baseline,old.left_point,old.right_point,old.status,old.reason));
     }
     if(++count%100==0)Work.Report("已准备 "+count+" / "+preview.changes.Count+" 张，尚未提交");
    }
   });
   return new AngleBatchUndo{fingerprint=expected,before=before};
  }
  public void UndoAngleBatch(AngleBatchUndo undo,string actor){
   Angles.Need(undo!=null&&undo.fingerprint==expected,"批次后已有编辑，请保留后续数据");
   AngleCommit(new Dictionary<string,Entity>(),actor,touch=>{
    foreach(var old in undo.before.Values){
     var entity=Find(old.id);touch(entity);entity.data=CloneEntity(old).data;
    }
   });
  }
  Entity RequireAngleBox(string id){
   var box=Find(id);
   Angles.Need(box.kind=="Annotation"&&box.Text("shape")=="box"&&box.Text("deleted")!="True","请选择普通矩形框");
   RequireAngleFrame(Find(box.Text("frame_id")));
   return box;
  }
  public AngleMeasurement SetAngle(string id,double[] left,double[] right,string status,string reason,string actor){
   var box=RequireAngleBox(id);var frame=Find(box.Text("frame_id"));
   VerifyCurrent(frame);
   var next=Angles.CreateMeasurement(frame,BaselineFor(frame),left,right,status,reason);
   var rect=Codec.Parse<double[]>(Codec.Json(box.data["points"]));
   Angles.Need(Angles.InRect(left,rect)&&Angles.InRect(right,rect),"端点必须位于选中矩形框内");
   var prior=Angles.Measurement(box);
   if(prior!=null&&prior.status==next.status&&(prior.reason??"")== (next.reason??"")&&
    EqualPoints(prior.left_point,left)&&EqualPoints(prior.right_point,right))return prior;
   WriteAngle(box,next,actor);
   return next;
  }
  static bool EqualPoints(double[] a,double[] b){return a==null?b==null:b!=null&&a.SequenceEqual(b);}
  public void ReviewAngle(string id,string review,string actor){
   var box=RequireAngleBox(id);var current=Angles.Measurement(box);
   Angles.Need(current!=null&&(review=="confirmed"||review=="rejected"),"请选择已记录的角度结果");
   var rect=Codec.Parse<double[]>(Codec.Json(box.data["points"]));
   Angles.Need(review!="confirmed"||Angles.InRect(current.left_point,rect)&&Angles.InRect(current.right_point,rect),"端点已超出矩形框，请先检查");
   current.review_status=review;current.reviewed_by=actor;current.reviewed_utc=NowUtc();
   WriteAngle(box,current,actor);
  }
  public void RestoreAngle(string id,AngleMeasurement current,AngleMeasurement restored,string actor){
   var box=RequireAngleBox(id);
   Angles.Need(Codec.Json(current)==Codec.Json(Angles.Measurement(box)),"角度结果已有其他编辑，请重新打开");
   WriteAngle(box,restored,actor);
  }
  void WriteAngle(Entity box,AngleMeasurement value,string actor){
   AngleCommit(new Dictionary<string,Entity>(),actor,touch=>{
    touch(box);
    if(value==null)box.data.Remove(Angles.MeasurementKey);
    else box.data[Angles.MeasurementKey]=Angles.Value(value);
   });
  }
  static void FlagMovedAngle(Entity box,double[] points){
   var m=Angles.Measurement(box);
   if(m==null||Angles.InRect(m.left_point,points)&&Angles.InRect(m.right_point,points))return;
   m.review_status="pending";m.reviewed_by=null;m.reviewed_utc=null;box.data[Angles.MeasurementKey]=Angles.Value(m);
  }
  public AngleMeasurement[] PreviousAngles(string boxId){
   var box=RequireAngleBox(boxId);var f=Find(box.Text("frame_id"));
   var previous=Data.entities.Where(e=>e.kind=="Frame"&&e.Text("video_id")==f.Text("video_id")&&e.Text("queue_deleted")!="True"&&
    e.Number("source_timestamp_100ns")<f.Number("source_timestamp_100ns")).OrderByDescending(e=>e.Number("source_timestamp_100ns")).FirstOrDefault();
   if(previous==null||previous.Number("width")!=f.Number("width")||previous.Number("height")!=f.Number("height")||
    Angles.GeometryKey(previous)!=Angles.GeometryKey(f))return new AngleMeasurement[0];
   var rect=Codec.Parse<double[]>(Codec.Json(box.data["points"]));
   return Data.entities.Where(e=>e.kind=="Annotation"&&e.Text("frame_id")==previous.id&&e.Text("deleted")!="True")
    .Select(Angles.Measurement).Where(m=>m!=null&&(m.status=="measured"||m.status=="partial_visible")&&
     Angles.InRect(m.left_point,rect)&&Angles.InRect(m.right_point,rect)).ToArray();
  }
 }
}
