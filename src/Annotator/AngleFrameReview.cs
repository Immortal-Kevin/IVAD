// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Ivad.Ids;

namespace Ivad.Annotator {
 public sealed partial class MainWindow {
  void ReviewAngleFrames(){
   Require();
   if(!CanLeaveAngleProject())return;
   var snapshot=QueueProjection.Active(store.Data);
   var frames=snapshot.entities.Where(f=>f.kind=="Frame"&&VideoAngles.Lines(f).Length>0)
    .OrderBy(f=>f.Text("video_id")).ThenBy(f=>f.Number("pts_us")).ToArray();
   if(frames.Length==0){MessageBox.Show(this,"请先标注刮板角度线。");return;}
   string digest=Codec.Fingerprint(snapshot);
   var reviewed=new Dictionary<string,object>();
   var dialog=new Window{Owner=this,Title="刮板端点 · 逐帧复核",Width=980,Height=720,
    WindowStartupLocation=WindowStartupLocation.CenterOwner};
   var panel=new DockPanel{Margin=new Thickness(12)};
   var controls=new StackPanel();
   DockPanel.SetDock(controls,Dock.Bottom);panel.Children.Add(controls);
   var status=new TextBlock{Margin=new Thickness(0,6,0,6)};controls.Children.Add(status);
   var lineChoices=new ComboBox{Margin=new Thickness(0,4,0,4)};controls.Children.Add(lineChoices);
   var row=new WrapPanel();controls.Children.Add(row);
   var canvas=new Canvas{Background=Brushes.Black};
   panel.Children.Add(new Viewbox{Child=canvas});dialog.Content=panel;
   int index=0;
   double[][] boxes=null;
   FrameAngleLine[] lines=null;
   Point? dragStart=null;
   Action draw=()=>{
    var f=frames[index];
    canvas.Children.Clear();
    canvas.Children.Add(new Image{Source=GetBitmap(f),Width=canvas.Width,Height=canvas.Height});
    for(int i=0;i<lines.Length;i++){
     var b=boxes[i];var p=lines[i].points;
     var color=i==lineChoices.SelectedIndex?Brushes.Gold:Brushes.DeepSkyBlue;
     var rect=new Rectangle{Width=b[2]-b[0],Height=b[3]-b[1],Stroke=color,StrokeThickness=2};
     Canvas.SetLeft(rect,b[0]);Canvas.SetTop(rect,b[1]);canvas.Children.Add(rect);
     canvas.Children.Add(new Line{X1=p[0][0],Y1=p[0][1],X2=p[1][0],Y2=p[1][1],Stroke=color,StrokeThickness=3});
    }
    status.Text=String.Format("{0}/{1} · {2} · {3:F2} 秒 · 已确认 {4} 帧 {5}",
     index+1,frames.Length,store.Find(f.Text("video_id")).Text("original_name"),f.Number("pts_us")/1e6,
     reviewed.Count,reviewed.ContainsKey(f.id)?"· 本帧已确认":"");
   };
   var edited=new Dictionary<string,double[][]>();
   Action load=()=>{
    var f=frames[index];lines=VideoAngles.Lines(f);
    canvas.Width=f.Number("width");canvas.Height=f.Number("height");
    if(!edited.TryGetValue(f.id,out boxes)){
     boxes=lines.Select(l=>{
      var a=l.points[0];var b=l.points[1];
      var padding=Math.Max(4,(b[0]-a[0])*0.06);
      return new[]{Math.Max(0,a[0]-padding),Math.Max(0,Math.Min(a[1],b[1])-padding),
       Math.Min(canvas.Width,b[0]+padding),Math.Min(canvas.Height,Math.Max(a[1],b[1])+padding)};
     }).ToArray();
     edited.Add(f.id,boxes);
    }
    lineChoices.ItemsSource=Enumerable.Range(1,lines.Length).Select(i=>"第 "+i+" 根刮板 · 拖动画布可修正框").ToArray();
    lineChoices.SelectedIndex=0;draw();
   };
   lineChoices.SelectionChanged+=(s,e)=>draw();
   canvas.MouseLeftButtonDown+=(s,e)=>{dragStart=e.GetPosition(canvas);canvas.CaptureMouse();};
   canvas.LostMouseCapture+=(s,e)=>dragStart=null;
   canvas.MouseLeftButtonUp+=(s,e)=>{
    if(!dragStart.HasValue)return;
    var a=dragStart.Value;var b=e.GetPosition(canvas);canvas.ReleaseMouseCapture();
    int i=lineChoices.SelectedIndex;if(i<0)return;
    var rect=new[]{Math.Max(0,Math.Min(a.X,b.X)),Math.Max(0,Math.Min(a.Y,b.Y)),
     Math.Min(canvas.Width,Math.Max(a.X,b.X)),Math.Min(canvas.Height,Math.Max(a.Y,b.Y))};
    if(rect[2]-rect[0]<2||rect[3]-rect[1]<2)return;
    if(lines[i].points.Any(p=>p[0]<rect[0]||p[0]>rect[2]||p[1]<rect[1]||p[1]>rect[3])){
     MessageBox.Show(dialog,"框需要包含该刮板的两个端点。");return;
    }
    boxes[i]=rect;reviewed.Remove(frames[index].id);draw();
   };
   row.Children.Add(ActionButton("上一帧",()=>{if(index>0){index--;load();}}));
   row.Children.Add(ActionButton("下一帧",()=>{if(index+1<frames.Length){index++;load();}}));
   row.Children.Add(ActionButton("确认本帧并继续",()=>{
    var entries=lines.Select((line,i)=>new{id=line.id,points=line.points,rect=boxes[i]}).ToArray();
    reviewed[frames[index].id]=new{id=frames[index].id,lines=entries};
    if(index+1<frames.Length){index++;load();}else draw();
   },true));
   row.Children.Add(ActionButton("导出已确认帧的训练数据",()=>{
    if(reviewed.Count==0){MessageBox.Show(dialog,"请至少确认一帧。");return;}
    var save=new Microsoft.Win32.SaveFileDialog{Filter="IDS 包|*.ids",DefaultExt=".ids",
     AddExtension=true,OverwritePrompt=false,FileName="angle-training.ids"};
    if(save.ShowDialog(dialog)!=true)return;
    string path=Workflow.AvailablePath(save.FileName);
    string reviewPath=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path),
     System.IO.Path.GetFileNameWithoutExtension(path)+"-逐根复核.json");
    string root=store.Root;
    string json=Codec.Json(new{format="scraper-endpoints-v1",document_sha256=digest,frames=reviewed.Values.ToArray()});
    dialog.Close();
    Run("导出角度训练数据",()=>{
     var source=new Store(root);
     if(Codec.Fingerprint(QueueProjection.Active(source.Data))!=digest)
      throw new InvalidOperationException("项目已经变化，请重新复核。");
     string temporary=reviewPath+"."+Guid.NewGuid().ToString("N")+".tmp";
     try{
      File.WriteAllText(temporary,json,new System.Text.UTF8Encoding(false));
      File.Move(temporary,reviewPath);
      try{Packages.Export(source,path,null);}
      catch{File.Delete(reviewPath);throw;}
     }finally{if(File.Exists(temporary))File.Delete(temporary);}
     return path;
    },saved=>{extractionSummary="已保存："+saved+" 及对应逐根复核 JSON";});
   }));
   load();dialog.ShowDialog();
  }
 }
}
