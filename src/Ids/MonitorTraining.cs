// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace Ivad.Ids {
 public static partial class Packages {
  public static void ExportMonitorTraining(Store store,string videoId,string output){
   var video=store.Find(videoId);
   var setup=VideoAngles.Setup(video);
   Angles.Need(video.kind=="Video"&&setup!=null&&setup.region!=null,"请选择已应用监测范围的视频");
   var doc=QueueProjection.Active(store.Data);
   var selectedFrames=doc.entities.Where(e=>e.kind=="Frame"&&e.Text("video_id")==videoId).ToDictionary(e=>e.id);
   Angles.Need(selectedFrames.Count>0&&selectedFrames.Values.All(f=>VideoAngles.Compatible(setup,f)),"该视频的图片几何与监测范围不一致");
   var project=doc.entities.Single(e=>e.id==doc.project_id);
   doc.project_id=project.id=Guid.NewGuid().ToString("D");
   project.data.Remove(Angles.CatalogKey);
   project.data["name"]=project.Text("name")+" · 监测范围训练副本";
   doc.entities.RemoveAll(e=>e.kind=="Revision"||
    e.kind=="Video"&&e.id!=videoId||
    e.kind=="Frame"&&!selectedFrames.ContainsKey(e.id)||
    (e.kind=="Annotation"||e.kind=="Review"||e.kind=="ROI")&&!selectedFrames.ContainsKey(e.Text("frame_id")));
   foreach(var equipment in doc.entities.Where(e=>e.kind=="Equipment"))equipment.data["project_id"]=doc.project_id;

   var regions=selectedFrames.Values.ToDictionary(f=>f.id,f=>VideoAngles.Scale(setup.region,f.Number("width")/setup.width));
   var excludedFrames=new HashSet<string>();
   foreach(var frame in selectedFrames.Values){
    frame.data.Remove(Angles.BindingKey);
    var lines=VideoAngles.Lines(frame);
    var retained=lines.Where(l=>VideoAngles.ContainsSegment(regions[frame.id],l.points[0],l.points[1])).ToArray();
    if(retained.Length==0)frame.data.Remove(VideoAngles.LineKey);
    else frame.data[VideoAngles.LineKey]=Angles.Value(retained);
    if(lines.Length>0&&frame.Text("state")=="normal")excludedFrames.Add(frame.id);
   }
   var rejected=new HashSet<string>();
   foreach(var box in doc.entities.Where(e=>e.kind=="Annotation"&&e.Text("deleted")!="True")){
    string frameId=box.Text("frame_id");
    var points=Codec.Parse<double[]>(Codec.Json(box.data["points"]));
    if(!GeometryInRegion(points,box.Text("shape"),regions[frameId])){
     rejected.Add(box.id);excludedFrames.Add(frameId);
    }
   }
   var withDetection=new HashSet<string>(doc.entities.Where(e=>e.kind=="Annotation"&&e.Text("deleted")!="True"&&!rejected.Contains(e.id)).Select(e=>e.Text("frame_id")));
   foreach(var f in selectedFrames.Values)
    if(f.Text("state")=="abnormal"&&!withDetection.Contains(f.id))excludedFrames.Add(f.id);
   doc.entities.RemoveAll(e=>e.kind=="ROI"||e.kind=="Annotation"&&(e.Text("deleted")=="True"||rejected.Contains(e.id))||
    e.kind=="Review"&&excludedFrames.Contains(e.Text("frame_id")));
   foreach(var e in doc.entities.Where(e=>e.kind=="Annotation"))e.data.Remove(Angles.MeasurementKey);

   string scratch=Path.Combine(store.Root,".monitor-export-"+Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(scratch);
   try{
    var originals=doc.assets.ToDictionary(a=>a.path,StringComparer.OrdinalIgnoreCase);
    var assets=new Dictionary<string,Asset>(StringComparer.OrdinalIgnoreCase);
    var staged=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    var maskedBySource=new Dictionary<string,Asset>(StringComparer.OrdinalIgnoreCase);
    var videoAsset=originals[video.Text("asset_path")];assets.Add(videoAsset.path,videoAsset);
    foreach(var frame in selectedFrames.Values){
     Work.Check();
     string original=frame.Text("asset_path");
     Asset asset;
     if(!maskedBySource.TryGetValue(original,out asset)){
      string source=Rules.SafePath(store.Root,original);
      string temp=Path.Combine(scratch,Guid.NewGuid().ToString("N")+".png");
      Angles.Need(Codec.HashFile(source)==originals[original].sha256,"训练导出时原图摘要不符");
      MaskOutside(source,temp,regions[frame.id],(int)frame.Number("width"),(int)frame.Number("height"));
      string hash=Codec.HashFile(temp),relative="assets/"+hash+".png";
      asset=new Asset{path=relative,sha256=hash,bytes=new FileInfo(temp).Length};
      maskedBySource.Add(original,asset);
      assets[relative]=asset;
      staged[relative]=temp;
     }
     frame.data["asset_path"]=asset.path;
    }
    doc.assets=assets.Values.ToList();
    Rules.Validate(doc);
    ExportSnapshot(doc,output,null,path=>staged.ContainsKey(path)?staged[path]:Rules.SafePath(store.Root,path));
   }finally{
    foreach(string file in Directory.EnumerateFiles(scratch))File.Delete(file);
    Directory.Delete(scratch);
   }
  }
  static bool GeometryInRegion(double[] points,string shape,double[][] region){
   var polygon=shape=="box"?new[]{new[]{points[0],points[1]},new[]{points[2],points[1]},new[]{points[2],points[3]},new[]{points[0],points[3]}}:
    Enumerable.Range(0,points.Length/2).Select(i=>new[]{points[2*i],points[2*i+1]}).ToArray();
   return Enumerable.Range(0,polygon.Length).All(i=>VideoAngles.ContainsSegment(region,polygon[i],polygon[(i+1)%polygon.Length]));
  }
  static void MaskOutside(string source,string target,double[][] region,int width,int height){
   using(var original=new Bitmap(source))
   using(var masked=new Bitmap(width,height,PixelFormat.Format24bppRgb))
   using(var clip=new GraphicsPath())
   using(var drawing=Graphics.FromImage(masked)){
    Angles.Need(original.Width==width&&original.Height==height,"训练导出时原图像素尺寸不符");
    clip.AddPolygon(region.Select(p=>new PointF((float)p[0],(float)p[1])).ToArray());
    drawing.Clear(Color.Black);
    drawing.SetClip(clip);
    drawing.DrawImageUnscaled(original,0,0);
    masked.Save(target,ImageFormat.Png);
   }
  }
 }
}
