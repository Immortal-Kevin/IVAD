// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ivad.Annotator;
using Ivad.Ids;

partial class Tests {
 sealed class ReferenceReport {
  public Dictionary<string,string> source_sha256 {get;set;}
  public OfflineSample[] rows {get;set;}
 }
 sealed class OfflineSample {
  public string source {get;set;}
  public int frame {get;set;}
  public double time {get;set;}
  public bool reference {get;set;}
  public double[][] points {get;set;}
  public double? angle {get;set;}
 }
 static int CheckRealAngles(string sourceFolder,string referenceFile,string output){
  Directory.CreateDirectory(output);
  var evidence=new List<object>();
  try{
   var report=Codec.Parse<ReferenceReport>(File.ReadAllText(referenceFile));
   var store=Store.Create(Path.Combine(output,"project"),"本地角度复测", "本地");
   var equipment=store.Add("Equipment",new Dictionary<string,object>{{"name","独立复测"},{"project_id",store.Data.project_id}});
   var fault=store.Add("Fault",new Dictionary<string,object>{{"name","复测框"},{"taxonomy_version",1}});
   var camera=store.Add("Camera",new Dictionary<string,object>{{"name","203 机头"},{"equipment_id",equipment.id}});
   store.Save();
   foreach(string source in new[]{"Day","Night"}){
    string path=Path.Combine(sourceFolder,source+".mp4");
    string sourceHash=Codec.HashFile(path);
    Assert(sourceHash==report.source_sha256[source],"原片摘要与离线复核记录不符");
    var video=store.ImportVideo(path,camera.id);
    var rows=report.rows.Where(r=>r.source==source&&r.time>= (source=="Day"?50:900)&&
     (r.reference||source=="Day"&&r.time>=427||source=="Night"&&r.time>=904)).ToArray();
    var windows=source=="Day"?new[]{new[]{52.4,55.2},new[]{427.0,429.0}}:new[]{new[]{901.7,905.5}};
    foreach(var window in windows)Media.Extract(store.Root,video.id,.001,150,window[0],window[1],null);
    store.Reload();
    var candidates=store.Data.entities.Where(e=>e.kind=="Frame"&&e.Text("video_id")==video.id).ToDictionary(e=>(int)e.Number("decode_index"));
    foreach(var row in rows){
     Assert(candidates.ContainsKey(row.frame),"缺少指定原片帧 "+source+"/"+row.frame);
     Assert(Math.Abs(candidates[row.frame].Number("pts_us")/1000000-row.time)<.026,"原片时间匹配 "+source+"/"+row.frame);
    }
    var samples=rows.Where(r=>r.reference).Select(r=>store.SampleAngle(candidates[r.frame].id,r.points[0],r.points[1])).ToArray();
    var baseline=store.SaveAngleBaseline(null,source,"测量带",new[]{0.0,240,samples[0].width,305},samples,new AngleSource[0],"local-recheck");
    var plan=store.PreviewAngleBatch(Angles.Key(baseline),rows.Select(r=>candidates[r.frame].id));
    Assert(plan.compatible==rows.Length,"独立来源匹配");
    store.ApplyAngleBatch(plan,"local-recheck");
    var entries=new List<object>();
    foreach(var row in rows.Where(r=>!r.reference)){
     var frame=candidates[row.frame];
     var box=store.AddGeometryCurrent(frame.id,fault.id,"box",new[]{230.0,185,745,344},false);
     var angle=row.points==null
      ?store.SetAngle(box.id,null,null,"unmeasurable","离线人工复核记录端点不可辨", "local-recheck")
      :store.SetAngle(box.id,row.points[0],row.points[1],"measured",null,"local-recheck");
     Assert(row.angle.HasValue?Math.Abs(row.angle.Value-angle.measured_angle_deg.Value)<1e-9:angle.measured_angle_deg==null&&angle.delta_angle_deg==null,"复测角度或空状态");
     entries.Add(new{source_frame=row.frame,pts_us=frame.Number("pts_us"),status=angle.status,angle=angle.measured_angle_deg,delta=angle.delta_angle_deg});
    }
    Assert(Codec.HashFile(path)==sourceHash,"原片未发生变化");
    evidence.Add(new{source=source,reference=baseline.reference_angle_deg,mad=baseline.median_absolute_deviation_deg,samples=samples.Length,checked_frames=entries});
   }
   var reopened=new Store(store.Root);
   Assert(reopened.AngleCatalog().Length==2&&reopened.Data.entities.Where(e=>e.kind=="Annotation").All(e=>Angles.Measurement(e)!=null),"真实项目重开");
   File.WriteAllText(Path.Combine(output,"angle-real-results.json"),Codec.Json(new{status="PASS",sources=evidence}));
   return 0;
  }catch(Exception e){
   File.WriteAllText(Path.Combine(output,"angle-real-results.json"),Codec.Json(new{status="FAIL",error=e.ToString(),sources=evidence}));
   Console.Error.WriteLine(e);return 1;
  }
 }
}
