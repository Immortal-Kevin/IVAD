// SPDX-License-Identifier: Apache-2.0
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using Ivad.Ids;

partial class Tests {
 static void VideoAngleTests(string root,string oldPackage){
  Test("monitor/video settings, multi-line persistence, IDS and training mask",()=>{
   var store=Packages.Import(oldPackage,Path.Combine(root,"monitor-source"));
   var frames=store.Data.entities.Where(e=>e.kind=="Frame").OrderBy(e=>e.Number("pts_us")).ToArray();
   string videoId=frames[0].Text("video_id");
   const string actor="monitor-test";
   var otherVideo=store.Add("Video",CloneData(store.Find(videoId)));
   MoreAngleFrame(store,frames[4],otherVideo.id,100,64,48);
   store.Save();
   string fault=store.Data.entities.First(e=>e.kind=="Fault").id;
   store.AddGeometryCurrent(frames[1].id,fault,"box",new[]{12.0,12,26,25},false);
   store.ReviewCurrent(frames[1].id,"abnormal","confirmed",actor);
   var region=new[]{new[]{1.0,1},new[]{51.0,2},new[]{49.0,32},new[]{3.0,37}};
   var baseline=new[]{new[]{6.0,13},new[]{38.0,17}};
   var crossed=new[]{region[0],region[2],region[1],region[3]};
   var concave=new[]{new[]{0.0,0},new[]{50.0,0},new[]{15.0,15},new[]{0.0,45}};
   Assert(VideoAngles.ValidRegion(concave,64,48)&&!VideoAngles.ValidRegion(crossed,64,48),"concave supported and crossing rejected");
   Assert(!VideoAngles.ContainsSegment(concave,new[]{3.0,32},new[]{32.0,3}),"segment cannot cross concave opening");
   string before=Codec.HashFile(store.Manifest);
   Reject(()=>store.ApplyVideoAngleSetup(frames[0].id,crossed,baseline,actor));
   Assert(Codec.HashFile(store.Manifest)==before,"invalid setup rolls back");
   store.ApplyVideoAngleSetup(frames[0].id,region,baseline,actor,fault);
   var settings=VideoAngles.Setup(store.Find(videoId));
   Assert(frames.All(f=>VideoAngles.Compatible(settings,f)),"all video frames share setup");
   Assert(VideoAngles.Setup(otherVideo)==null,"other source unaffected");
   var first=store.AddVideoAngleLine(frames[0].id,new[]{8.0,19},new[]{39.0,24},actor);
   var second=store.AddVideoAngleLine(frames[0].id,new[]{8.0,27},new[]{40.0,22},actor);
   Assert(first.id!=second.id&&VideoAngles.Lines(frames[1]).Length==0,"frame isolation and independent IDs");
   Assert(settings.fault_id==fault&&first.fault_id==fault&&second.fault_id==fault,"same class on reference line and scraper lines");
   var angle=VideoAngles.Angle(first.points,64,48).Value;
   var translated=VideoAngles.Angle(first.points.Select(p=>new[]{p[0],p[1]-10}).ToArray(),64,48).Value;
   Assert(Math.Abs(angle-translated)<1e-10&&Angles.Delta(angle,VideoAngles.Angle(baseline,64,48).Value)>0,"signed delta is invariant to vertical translation");
   Reject(()=>store.AddVideoAngleLine(frames[0].id,new[]{3.0,17},new[]{63.0,17},actor));
   var db=new Store(store.Root);
   Assert(VideoAngles.Lines(db.Find(frames[0].id)).Length==2,"reopen both lines");
   string full=Path.Combine(root,"monitor-roundtrip.ids.zip");
   Packages.Export(db,full,null);
   var restored=Packages.Import(full,Path.Combine(root,"monitor-restored"));
   Assert(VideoAngles.Lines(restored.Find(frames[0].id)).Select(l=>l.id).SequenceEqual(new[]{first.id,second.id}),"IDS keeps frame line IDs");
   restored.RemoveVideoAngleLine(frames[0].id,second.id,actor);
   Assert(VideoAngles.Lines(restored.Find(frames[0].id)).Single().id==first.id,"delete only specified line");
   restored.RemoveVideoAngleDrawing(videoId,false,actor);
   var afterRemoval=new Store(restored.Root);
   var remaining=VideoAngles.Setup(afterRemoval.Find(videoId));
   Assert(remaining.region!=null&&remaining.baseline==null&&remaining.fault_id==null&&VideoAngles.Lines(afterRemoval.Find(frames[0].id)).Single().fault_id==fault,
    "removing the selected reference retains the region and classified scraper line");

   string training=Path.Combine(root,"monitor-training.ids.zip");
   string oldImage=frames[0].Text("asset_path");
   before=Codec.HashFile(db.Manifest);
   Packages.ExportMonitorTraining(db,videoId,training);
   var derived=Packages.Import(training,Path.Combine(root,"monitor-masked"));
   var derivedFrame=derived.Find(frames[0].id);
   using(var original=new Bitmap(Rules.SafePath(db.Root,oldImage)))
   using(var masked=new Bitmap(Rules.SafePath(derived.Root,derivedFrame.Text("asset_path")))){
    Assert(original.GetPixel(13,13).ToArgb()==masked.GetPixel(13,13).ToArgb(),"retain region pixels");
    Assert(original.GetPixel(62,42).ToArgb()!=Color.Black.ToArgb()&&masked.GetPixel(62,42).ToArgb()==Color.Black.ToArgb(),"outside pixels masked in training asset");
   }
   Assert(db.Data.project_id!=derived.Data.project_id&&Codec.HashFile(db.Manifest)==before&&
    VideoAngles.Lines(derivedFrame).Length==2,"separate training snapshot retains angles");
   Assert(derived.Data.entities.Count(e=>e.kind=="Video")==1&&derived.Data.entities.Any(e=>e.kind=="Review"&&e.Text("frame_id")==frames[1].id),"scoped export has an eligible detection");
  });
 }
}
