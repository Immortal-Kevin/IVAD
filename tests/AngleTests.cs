// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Ivad.Ids;

partial class Tests {
 static void AngleTests(string root,string oldPackage){
  Store store=null;
  Entity[] frames=null;
  Entity box=null,second=null,adjacent=null,larger=null,unknown=null,changedGeometry=null;
  AngleBaseline v1=null,v2=null,batchBaseline=null;
  AngleBatchUndo undo=null;
  Document exported=null;
  string full=Path.Combine(root,"angles-full.ids.zip");
  string imported=Path.Combine(root,"angles-imported");
  string frameState=null,boxPoints=null,oldHash=null;
  double[] left={8.125,11.875},right={44.625,16.25};
  string actor="angle-test";
  Test("angle/A09 source pixels, signed atan2, wrapping, validation",()=>{
   Assert(Math.Abs(Angles.Calculate(new[]{0.0,0},new[]{3.0,4},64,48).Value-53.13010235415598)<1e-12,"atan2");
   Assert(Angles.Calculate(new[]{0.0,4},new[]{3.0,0},64,48).Value<0,"negative sign");
   Assert(Angles.Delta(-179,179)==2&&Angles.Delta(179,-179)==-2&&Angles.Delta(180,0)==-180,"wrapped delta");
   Assert(Angles.CircularMedian(new[]{179.0,-179,-178})==-179,"wrapped median");
   foreach(var xy in new[]{new[]{0.0,0},new[]{1.0,0},new[]{64.0,2},new[]{2.0,Double.NaN}})
    Assert(!Angles.Calculate(new[]{0.0,0},xy,64,48).HasValue,"reject coincident/short/outside/nonfinite");
   Assert(!Angles.Calculate(new[]{4.0,4},new[]{1.0,2},64,48).HasValue&&!Angles.Calculate(null,right,64,48).HasValue,"order or missing");
  });
  Test("angle/A01 A20 load old package without changes",()=>{
   store=Packages.Import(oldPackage,Path.Combine(root,"angles-source"));
   frames=store.Data.entities.Where(e=>e.kind=="Frame").OrderBy(f=>f.Number("pts_us")).ToArray();
   Assert(frames.Length==6&&store.AngleCatalog().Length==0&&store.Data.entities.Count(e=>e.kind=="Annotation")==2,"old package content");
   oldHash=Codec.HashFile(store.Manifest);
   Assert(!File.Exists(store.Manifest+".pre-angle.backup"),"opening old project is read-only");
  });
  Test("angle/A03 A23 single sample and recoverable legacy backup",()=>{
   var sample=store.SampleAngle(frames[0].id,new[]{5.0,20},new[]{48.0,17});
   v1=store.SaveAngleBaseline(null,"sample","measurement belt",new[]{0.0,5,64,40},new[]{sample},new AngleSource[0],actor);
   string backup=store.Manifest+".pre-angle.backup";
   Assert(v1.samples.Length==1&&Math.Abs(v1.reference_angle_deg-sample.angle_deg)<1e-10&&v1.median_absolute_deviation_deg==0,"temporary baseline");
   Assert(Codec.HashFile(backup)==oldHash,"exact pre-angle bytes");
   var previous=Codec.Parse<Document>(File.ReadAllText(backup));
   Rules.Validate(previous);Rules.VerifyAssets(previous,store.Root);
   Assert(previous.entities.All(e=>!e.data.ContainsKey(Angles.CatalogKey))&&previous.entities.Count(e=>e.kind=="Annotation")==2,"recoverable original data");
  });
  Test("angle/A04 three independent samples and MAD",()=>{
   var samples=new[]{
    store.SampleAngle(frames[0].id,new[]{6.0,20},new[]{48.0,18}),
    store.SampleAngle(frames[1].id,new[]{6.0,19},new[]{48.0,19}),
    store.SampleAngle(frames[2].id,new[]{6.0,18},new[]{48.0,22})
   };
   v2=store.SaveAngleBaseline(Angles.Key(v1),"three references","measurement belt",new[]{0.0,5,64,40},samples,new AngleSource[0],actor);
   Assert(v2.baseline_version==2&&v1.baseline_id==v2.baseline_id&&v2.reference_angle_deg==0&&
    Math.Abs(v2.median_absolute_deviation_deg-Math.Abs(samples[0].angle_deg))<1e-10,"median and dispersion");
   Assert(store.AngleCatalog().Length==2&&Codec.HashFile(store.Manifest+".pre-angle.backup")==oldHash,"retain old config and backup");
   Reject(()=>store.SaveAngleBaseline(null,"duplicate samples","belt",v2.roi,new[]{samples[0],samples[0]},new AngleSource[0],actor));
  });
  Test("angle/selection fixtures and old-box state",()=>{
   var f=frames[0];var fault=store.Data.entities.First(e=>e.kind=="Fault");
   box=store.AddGeometryCurrent(f.id,fault.id,"box",new[]{4.0,5,51,37},false);
   second=store.AddGeometryCurrent(f.id,fault.id,"box",new[]{5.0,6,55,31},false);
   adjacent=store.AddGeometryCurrent(frames[1].id,fault.id,"box",new[]{3.0,5,51,37},false);
   boxPoints=Codec.Json(box.data["points"]);frameState=f.Text("state");
   var video=store.Find(f.Text("video_id"));
   var otherCamera=store.Add("Camera",new Dictionary<string,object>{{"name","different camera"},{"equipment_id",store.Find(video.Text("camera_id")).Text("equipment_id")}});
   var unknownVideo=store.Add("Video",CloneData(video));
   unknownVideo.data["camera_id"]=otherCamera.id;
   unknown=MoreAngleFrame(store,f,unknownVideo.id,1,64,48);
   changedGeometry=MoreAngleFrame(store,f,video.id,200000000,64,48);
   changedGeometry.data["angle_geometry"]="mf-aperture:68:48:4:0";
   larger=MoreAngleFrame(store,f,video.id,210000000,128,96);
   larger.data["angle_geometry"]="mf-aperture:128:96:0:0";
   string largerImage=Path.Combine(root,"angle-large.png");
   using(var bitmap=new System.Drawing.Bitmap(128,96))bitmap.Save(largerImage,System.Drawing.Imaging.ImageFormat.Png);
   larger.data["asset_path"]=store.CopyAsset(largerImage).path;
   store.Save();
  });
  Test("angle/A05 A07 apply all selected with counts and compatibility",()=>{
   var p=store.PreviewAngleBatch(Angles.Key(v2),frames.Select(f=>f.id).Concat(new[]{unknown.id,changedGeometry.id,larger.id,frames[0].id}));
   Assert(p.selected==9&&p.compatible==6&&p.unbound==9&&p.same==0&&p.replaced==0&&p.measured==0&&p.skipped.Count==3,"preview");
   undo=store.ApplyAngleBatch(p,actor);
   Assert(frames.All(f=>Angles.Key(Angles.Binding(f))==Angles.Key(v2))&&Angles.Binding(unknown)==null&&Angles.Binding(changedGeometry)==null&&Angles.Binding(larger)==null,"exact subset applied");
   Assert(Angles.Measurement(box)==null&&Codec.Json(box.data["points"])==boxPoints&&frames[0].Text("state")==frameState,"reference creates no labels");
  });
  Test("angle/A08 atomic undo and rollback",()=>{
   store.UndoAngleBatch(undo,actor);
   Assert(frames.All(f=>Angles.Binding(f)==null),"undo all frame links");
   var unbound=store.SetAngle(box.id,left,right,"measured",null,actor);
   Assert(unbound.measured_angle_deg.HasValue&&unbound.delta_angle_deg==null&&unbound.baseline_id==null,"measured without baseline");
   store.RestoreAngle(box.id,Angles.Measurement(box),null,actor);
   var stale=new Store(store.Root);
   var p=store.PreviewAngleBatch(Angles.Key(v2),frames.Select(f=>f.id));string hash=Codec.HashFile(store.Manifest);
   Work.Configure(null,message=>{if(message=="HOTFIX_COMMIT_PRE_REPLACE")throw new IOException("test injection");});
   try{Reject(()=>store.ApplyAngleBatch(p,actor));}
   finally{Work.Configure(null,null);}
   Assert(frames.All(f=>Angles.Binding(f)==null)&&Codec.HashFile(store.Manifest)==hash,"disk and memory rollback");
   store.ApplyAngleBatch(p,actor);
   Reject(()=>stale.ApplyAngleBatch(stale.PreviewAngleBatch(Angles.Key(v2),frames.Select(f=>f.id)),actor));
   Assert(Angles.Binding(stale.Find(frames[0].id))==null,"conflicting writer rolled back");
  });
  Test("angle/A12 A13 A14 per-box measurements and missing states",()=>{
   var m=store.SetAngle(box.id,left,right,"measured",null,actor);
   Assert(m.measured_angle_deg.HasValue&&m.delta_angle_deg.HasValue&&m.left_visible&&m.right_visible,"valid projection");
   var partial=store.SetAngle(second.id,null,right,"partial_visible","遮挡",actor);
   Assert(!partial.measured_angle_deg.HasValue&&!partial.delta_angle_deg.HasValue&&!partial.left_visible&&partial.right_visible&&Angles.Measurement(box).status=="measured","partial and isolated");
   var no=store.SetAngle(second.id,null,null,"unmeasurable","反光",actor);
   Assert(no.left_point==null&&no.right_point==null&&no.measured_angle_deg==null&&no.delta_angle_deg==null,"unmeasurable");
   store.SetAngle(second.id,null,null,"not_applicable","未进入测量区域",actor);
   Reject(()=>store.SetAngle(second.id,left,null,"unmeasurable","",actor));
   Reject(()=>store.SetAngle(second.id,new[]{1.0,1},right,"measured","",actor));
   store.ReviewAngle(box.id,"confirmed",actor);
   Assert(Angles.Measurement(box).review_status=="confirmed"&&frames[0].Text("state")==frameState,"separate review");
   long sequence=store.Data.sequence;
   Assert(store.SetAngle(box.id,left,right,"measured","",actor).review_status=="confirmed"&&store.Data.sequence==sequence,"identical save preserves review");
  });
  Test("angle/A06 replace baseline, retain audited result, flag pending",()=>{
   var verified=new[]{new AngleSource{video_id=larger.Text("video_id"),width=128,height=96,geometry_key=Angles.GeometryKey(larger)}};
   var v3=store.SaveAngleBaseline(Angles.Key(v2),"verified dimensions","belt",v2.roi,v2.samples.Take(1),verified,actor);
   var p=store.PreviewAngleBatch(Angles.Key(v3),new[]{frames[0].id,larger.id});
   Assert(p.measured==1&&p.replaced==1&&p.unbound==1&&p.compatible==2,"replace and explicit 2x scale");
   undo=store.ApplyAngleBatch(p,actor);
   var m=Angles.Measurement(box);
   Assert(m.baseline_version==3&&m.review_status=="pending"&&m.left_point.SequenceEqual(left)&&
    Math.Abs(m.delta_angle_deg.Value-Angles.Delta(m.measured_angle_deg.Value,v3.reference_angle_deg))<1e-10,"preserve endpoints and re-evaluate");
   Assert(store.Data.entities.Any(e=>e.kind=="Revision"&&e.Text("entity_id")==box.id&&e.Text("snapshot").Contains("\"review_status\":\"confirmed\"")),"older review retained");
   store.UndoAngleBatch(undo,actor);
   Assert(Angles.Measurement(box).review_status=="confirmed"&&Angles.Measurement(box).baseline_version==2&&Angles.Binding(larger)==null,"restore review and binding");
   store.RenameAngleBaseline(Angles.Key(v3),"renamed",actor);
   store.ArchiveAngleBaseline(Angles.Key(v3),actor);
   Assert(store.AngleCatalog().Single(b=>Angles.Key(b)==Angles.Key(v3)).archived,"archived data preserved");
   Reject(()=>store.PreviewAngleBatch(Angles.Key(v3),new[]{frames[0].id}));
  });
  Test("angle/A16 previous extracted frame is read-only suggestion",()=>{
   var hash=Codec.HashFile(store.Manifest);
   var suggestions=store.PreviousAngles(adjacent.id);
   Assert(suggestions.Length==1&&suggestions[0].left_point.SequenceEqual(left)&&Angles.Measurement(adjacent)==null&&Codec.HashFile(store.Manifest)==hash,"provisional only");
  });
  Test("angle/A15 A18 reopen and complete IDS restore",()=>{
   var reopen=new Store(store.Root);
   var m=Angles.Measurement(reopen.Find(box.id));
   Assert(m.left_point.SequenceEqual(left)&&m.right_point.SequenceEqual(right)&&m.review_status=="confirmed"&&reopen.AngleCatalog().Length==3,"reopened full precision");
   Packages.Export(store,full,null);exported=Codec.Clone(store.Data);
   var restored=Packages.Import(full,imported);
   Assert(Codec.Fingerprint(restored.Data)==Codec.Fingerprint(store.Data),"portable round trip");
   using(var archive=ZipFile.OpenRead(full))Assert(archive.Entries.Count==store.Data.assets.Count+2,"trainer ZIP inventory");
  });
  Test("angle/A19 incremental update, clear, box deletion and queue projection",()=>{
   batchBaseline=store.SaveAngleBaseline(null,"active replacement","belt",v2.roi,v2.samples.Take(1),new AngleSource[0],actor);
   store.ApplyAngleBatch(store.PreviewAngleBatch(Angles.Key(batchBaseline),new[]{frames[0].id}),actor);
   var m=store.SetAngle(box.id,new[]{8.25,11},new[]{41.5,13.75},"measured","",actor);
   store.RestoreAngle(second.id,Angles.Measurement(second),null,actor);
   store.SetAngle(adjacent.id,left,right,"measured","",actor);store.EditGeometryCurrent(adjacent.id,null,actor,true);
   string delta=Path.Combine(root,"angles-delta.ids.zip");
   Packages.Export(store,delta,exported);
   var copy=Packages.Import(delta,imported);
   Assert(Codec.Fingerprint(store.Data)==Codec.Fingerprint(copy.Data)&&
    Angles.Measurement(copy.Find(box.id)).left_point.SequenceEqual(m.left_point)&&Angles.Measurement(copy.Find(second.id))==null&&
    Angles.Measurement(copy.Find(adjacent.id))==null&&copy.Find(adjacent.id).Text("deleted")=="True","updated and cleared extension");
   store.SetQueueDeleted(new[]{frames[0].id},true,actor);
   var projection=QueueProjection.Active(store.Data);
   Assert(!projection.entities.Any(e=>e.id==frames[0].id||e.id==box.id)&&Angles.Catalog(projection.entities.Single(e=>e.kind=="Project")).Any(b=>b.samples.Any(s=>s.frame_id==frames[0].id)),"queue archive retains sample provenance only");
  });
  Test("angle/move BBox preserves points and marks out-of-box review",()=>{
   store.SetQueueDeleted(new[]{frames[0].id},false,actor);
   var m=Angles.Measurement(box);
   store.ReviewAngle(box.id,"confirmed",actor);
   store.EditGeometryCurrent(box.id,new[]{20.0,9,51,38},actor,false);
   var moved=Angles.Measurement(box);
   Assert(moved.left_point.SequenceEqual(m.left_point)&&moved.right_point.SequenceEqual(m.right_point)&&moved.review_status=="pending","no rescaling and pending");
   Reject(()=>store.ReviewAngle(box.id,"confirmed",actor));
  });
  Test("angle/A22 apply and undo 2000 frames",()=>{
   var source=frames[2];
   var copies=Enumerable.Range(1,2000).Select(i=>MoreAngleFrame(store,source,source.Text("video_id"),1000000000L+1000*i,64,48)).ToArray();
   store.Save();
   var clock=Stopwatch.StartNew();
   var p=store.PreviewAngleBatch(Angles.Key(batchBaseline),copies.Select(f=>f.id));long previewMs=clock.ElapsedMilliseconds;
   clock.Restart();var batch=store.ApplyAngleBatch(p,actor);long applyMs=clock.ElapsedMilliseconds;
   var reopened=new Store(store.Root);
   Assert(p.compatible==2000&&p.same==0&&copies.All(f=>Angles.Key(Angles.Binding(reopened.Find(f.id)))==Angles.Key(batchBaseline)),"all 2000 committed");
   clock.Restart();store.UndoAngleBatch(batch,actor);long undoMs=clock.ElapsedMilliseconds;
   Assert(copies.All(f=>Angles.Binding(f)==null),"all 2000 reversed");
   File.WriteAllText(Path.Combine(root,"angle-batch-performance.json"),Codec.Json(new{frames=2000,preview_ms=previewMs,apply_ms=applyMs,undo_ms=undoMs}));
  });
 }
 static Dictionary<string,object> CloneData(Entity entity){return Codec.Parse<Dictionary<string,object>>(Codec.Json(entity.data));}
 static Entity MoreAngleFrame(Store store,Entity frame,string video,long timestamp,int width,int height){
   var data=CloneData(frame);data.Remove(Angles.BindingKey);
   data["video_id"]=video;data["source_timestamp_100ns"]=timestamp;data["pts_us"]=timestamp/10;data["width"]=width;data["height"]=height;
  return store.Add("Frame",data);
 }
}
