// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Ivad.Ids;

namespace Ivad.Annotator {
 public sealed partial class MainWindow {
  readonly ComboBox monitorVideos=new ComboBox();
  readonly ListBox monitorFrames=new ListBox(),monitorLines=new ListBox();
  readonly Grid monitorHost=new Grid{Background=Brushes.Black,ClipToBounds=true};
  readonly Canvas monitorCanvas=new Canvas{Background=Brushes.Transparent,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  readonly Image monitorImage=new Image{Stretch=Stretch.Fill,IsHitTestVisible=false};
  readonly TextBlock monitorHint=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12};
  readonly TextBlock monitorCount=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12};
  readonly RadioButton drawMonitorRegion=new RadioButton{Content="监测范围 · 4 点"},
   drawMonitorBaseline=new RadioButton{Content="正常基线 · 2 点"},
   drawMonitorLine=new RadioButton{Content="异常角度线 · 2 点",IsChecked=true};
  Button applyMonitor,undoMonitor,exportMonitor,removeMonitorLine;
  readonly List<double[]> monitorPoints=new List<double[]>();
  readonly Stack<Tuple<double[][],double[][]>> monitorDraftHistory=new Stack<Tuple<double[][],double[][]>>();
  double[][] monitorRegionDraft,monitorBaselineDraft;
  Entity monitorFrame,monitorAnchor;
  string monitorVideoId;
  bool updatingMonitor;

  void BuildVideoAngleStage(){
   var controls=Form("角度基线",()=>{
    Field("抽帧视频",monitorVideos);
    foreach(var tool in new[]{drawMonitorRegion,drawMonitorBaseline,drawMonitorLine}){
     tool.GroupName="VideoAngleTool";tool.Margin=new Thickness(0,6,0,6);
     Name(tool,tool.Content.ToString());
     tool.Checked+=(s,e)=>{monitorPoints.Clear();DrawMonitor();};
     actions.Children.Add(tool);
    }
    undoMonitor=ActionButton("撤销上一步绘制",UndoMonitorDrawing);
    undoMonitor.ToolTip="移除最后点选的点，或恢复上一次的区域和基线草稿";
    actions.Children.Add(undoMonitor);
    applyMonitor=ActionButton("应用至本视频全部图片",ApplyMonitorSetup,true);
    actions.Children.Add(applyMonitor);
    actions.Children.Add(monitorHint);
    exportMonitor=ActionButton("导出监测范围训练包",ExportMonitorTraining);
    exportMonitor.ToolTip="仅导出当前视频的训练副本，范围外像素统一填黑";
    actions.Children.Add(exportMonitor);
    Label("本帧异常线");
    monitorLines.MaxHeight=160;actions.Children.Add(monitorLines);
    removeMonitorLine=ActionButton("删除选中异常线",DeleteMonitorLine);actions.Children.Add(removeMonitorLine);
   });
   var middle=new DockPanel();
   var listHeading=new StackPanel();
   listHeading.Children.Add(Heading("视频抽帧",16));listHeading.Children.Add(monitorCount);
   DockPanel.SetDock(listHeading,Dock.Top);middle.Children.Add(listHeading);middle.Children.Add(monitorFrames);
   ConfigureFrameList(monitorFrames);Name(monitorFrames,"角度基线视频抽帧");
   ConfigureFrameList(monitorLines);Name(monitorLines,"本帧异常角度线列表");
   monitorCanvas.Children.Add(monitorImage);monitorHost.Children.Add(monitorCanvas);
   Name(monitorCanvas,"角度基线画布");monitorCanvas.Focusable=true;
   monitorHost.SizeChanged+=(s,e)=>DrawMonitor();
   monitorCanvas.MouseLeftButtonDown+=(s,e)=>{monitorCanvas.Focus();Guard(()=>MonitorClick(e.GetPosition(monitorCanvas)));e.Handled=true;};
   monitorCanvas.KeyDown+=(s,e)=>{if(e.Key==Key.Escape){monitorPoints.Clear();DrawMonitor();e.Handled=true;}};
   monitorVideos.SelectionChanged+=(s,e)=>SelectMonitorVideo();
   monitorFrames.SelectionChanged+=(s,e)=>{
    if(updatingMonitor||busy||store==null)return;
    monitorPoints.Clear();LoadMonitorFrame();
   };
   monitorLines.SelectionChanged+=(s,e)=>{if(!updatingMonitor)DrawMonitor();};
   var tab=new TabItem{Header="角度基线",Content=Stage(controls,middle,monitorHost)};
   Name(tab,"角度基线");tabs.Items.Add(tab);
   DrawMonitor();
  }
  bool MonitorHasDraft(){return monitorRegionDraft!=null||monitorBaselineDraft!=null;}
  bool DiscardMonitorSettings(){
   return !MonitorHasDraft()||MessageBox.Show(this,"此视频有尚未应用的监测范围或基线。放弃草稿？","角度基线",MessageBoxButton.OKCancel)==MessageBoxResult.OK;
  }
  void ClearMonitorDraft(){
   monitorAnchor=null;monitorRegionDraft=monitorBaselineDraft=null;monitorPoints.Clear();
   monitorDraftHistory.Clear();
  }
  void UndoMonitorDrawing(){
   if(monitorPoints.Count>0)monitorPoints.RemoveAt(monitorPoints.Count-1);
   else if(monitorDraftHistory.Count>0){
    var previous=monitorDraftHistory.Pop();
    monitorRegionDraft=previous.Item1;
    monitorBaselineDraft=previous.Item2;
    if(!MonitorHasDraft())monitorAnchor=null;
   }
   DrawMonitor();
  }
  void ResetMonitorProject(){
   updatingMonitor=true;
   ClearMonitorDraft();monitorFrame=null;monitorVideoId=null;
   monitorVideos.ItemsSource=null;monitorFrames.ItemsSource=null;monitorImage.Source=null;
   updatingMonitor=false;
  }
  void RefreshMonitor(){
   updatingMonitor=true;
   Choices(monitorVideos,"Video",v=>v.Text("original_name"));
   if(monitorVideoId==null&&videos.SelectedItem is Choice){
    string source=((Choice)videos.SelectedItem).Id;
    monitorVideos.SelectedItem=monitorVideos.Items.Cast<Choice>().FirstOrDefault(c=>c.Id==source)??monitorVideos.SelectedItem;
   }
   var chosen=monitorVideos.SelectedItem as Choice;
   monitorVideoId=chosen==null?null:chosen.Id;
   updatingMonitor=false;LoadMonitorFrames();
  }
  void SelectMonitorVideo(){
   if(updatingMonitor||store==null)return;
   var chosen=monitorVideos.SelectedItem as Choice;
   if(chosen==null||chosen.Id==monitorVideoId)return;
   if(!DiscardMonitorSettings()){
    updatingMonitor=true;monitorVideos.SelectedItem=monitorVideos.Items.Cast<Choice>().FirstOrDefault(c=>c.Id==monitorVideoId);updatingMonitor=false;
    return;
   }
   ClearMonitorDraft();monitorVideoId=chosen.Id;LoadMonitorFrames();
  }
  void LoadMonitorFrames(){
   updatingMonitor=true;
   string keep=monitorFrame==null?null:monitorFrame.id;
   var list=orderedFrames.Where(f=>f.Text("video_id")==monitorVideoId&&f.Text("queue_deleted")!="True")
    .Select(f=>new Choice{Id=f.id,Name=(f.Number("pts_us")/1000000).ToString("F3",CultureInfo.InvariantCulture)+" s"}).ToArray();
   monitorFrames.ItemsSource=list;
   monitorFrames.SelectedItem=list.FirstOrDefault(c=>c.Id==keep)??list.FirstOrDefault();
   monitorCount.Text=list.Length+" 张已抽帧图片";
   updatingMonitor=false;LoadMonitorFrame();
  }
  void LoadMonitorFrame(){
   var choice=monitorFrames.SelectedItem as Choice;
   monitorFrame=choice==null?null:store.Find(choice.Id);
   monitorImage.Source=monitorFrame!=null&&tabs.SelectedIndex==2?GetBitmap(monitorFrame):null;
   if(tabs.SelectedIndex==2)DrawMonitor();
  }
  VideoAngleSetup CurrentMonitorSetup(){return monitorVideoId==null||store==null?null:VideoAngles.Setup(store.Find(monitorVideoId));}
  double MonitorScale(){
   return Math.Max(.001,Math.Min(monitorHost.ActualWidth/monitorFrame.Number("width"),monitorHost.ActualHeight/monitorFrame.Number("height")));
  }
  void MonitorClick(Point point){
   if(monitorFrame==null)return;
   double scale=MonitorScale(),width=monitorFrame.Number("width"),height=monitorFrame.Number("height");
   var pixel=new[]{point.X/scale,point.Y/scale};
   if(!Angles.ValidPoint(pixel,width,height))return;
   var setup=CurrentMonitorSetup();
   bool measuring=drawMonitorLine.IsChecked==true;
   if(measuring&&(setup==null||setup.region==null||setup.baseline==null||!VideoAngles.Compatible(setup,monitorFrame)))
    throw new InvalidOperationException("先绘制并应用监测范围和正常基线。");
   if(measuring&&!VideoAngles.Contains(VideoAngles.Scale(setup.region,width/setup.width),pixel))
    throw new InvalidOperationException("请在监测范围内点击异常线端点。");
   monitorPoints.Add(pixel);
   int required=drawMonitorRegion.IsChecked==true?4:2;
   if(monitorPoints.Count<required){DrawMonitor();return;}
   var points=monitorPoints.ToArray();
   monitorPoints.Clear();DrawMonitor();
   if(required==4&&!VideoAngles.ValidRegion(points,width,height))throw new InvalidOperationException("请沿边界依次点击四个角，边线不能交叉。");
   if(required==2&&!VideoAngles.Angle(points,width,height).HasValue)throw new InvalidOperationException("请按从左到右顺序选择两个端点。");
   if(!measuring){
    if(monitorAnchor==null)monitorAnchor=monitorFrame;
    double factor=monitorAnchor.Number("width")/width;
    monitorDraftHistory.Push(Tuple.Create(monitorRegionDraft,monitorBaselineDraft));
    if(required==4)monitorRegionDraft=VideoAngles.Scale(points,factor);
    else monitorBaselineDraft=VideoAngles.Scale(points,factor);
    DrawMonitor();return;
   }
   string id=monitorFrame.id,who=actor.Text;
   Run("保存异常角度线",()=>store.AddVideoAngleLine(id,points[0],points[1],who),line=>DrawMonitor(line.id));
  }
  void ApplyMonitorSetup(){
   if(!MonitorHasDraft()||monitorAnchor==null)return;
   var old=CurrentMonitorSetup();
   if(old!=null&&MessageBox.Show(this,"应用新设置后，本视频全部图片上的基线和监测范围将更新，异常线继续保留。","应用角度设置",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
   double scale=old==null?1:monitorAnchor.Number("width")/old.width;
   var region=monitorRegionDraft??(old==null?null:VideoAngles.Scale(old.region,scale));
   var baseline=monitorBaselineDraft??(old==null?null:VideoAngles.Scale(old.baseline,scale));
   string reference=monitorAnchor.id,who=actor.Text;
   Run("应用至本视频全部图片",()=>{store.ApplyVideoAngleSetup(reference,region,baseline,who);return true;},_=>{
    ClearMonitorDraft();
    if(region!=null&&baseline!=null)drawMonitorLine.IsChecked=true;
    else if(region==null)drawMonitorRegion.IsChecked=true;
    else drawMonitorBaseline.IsChecked=true;
    DrawMonitor();
   });
  }
  void DeleteMonitorLine(){
   var choice=monitorLines.SelectedItem as Choice;
   if(choice==null||monitorFrame==null)return;
   string id=monitorFrame.id,who=actor.Text;
   Run("删除异常角度线",()=>{store.RemoveVideoAngleLine(id,choice.Id,who);return true;},_=>DrawMonitor());
  }
  void ExportMonitorTraining(){
   var setup=CurrentMonitorSetup();
   if(setup==null||setup.region==null)throw new InvalidOperationException("请先应用监测范围。");
   var dialog=new Microsoft.Win32.SaveFileDialog{Filter="IDS 训练包|*.ids",DefaultExt=".ids",FileName="monitor-training.ids",AddExtension=true,OverwritePrompt=false};
   if(dialog.ShowDialog(this)!=true)return;
   string video=monitorVideoId,root=store.Root,path=Workflow.AvailablePath(dialog.FileName);
   Run("导出监测范围训练包",()=>{Packages.ExportMonitorTraining(new Store(root),video,path);return path;},saved=>{extractionSummary="已保存："+saved;});
  }
  void DrawMonitor(string selectedLine=null){
   if(busy||applyMonitor==null)return;
   while(monitorCanvas.Children.Count>1)monitorCanvas.Children.RemoveAt(1);
   var setup=CurrentMonitorSetup();
   undoMonitor.IsEnabled=monitorFrame!=null&&(monitorPoints.Count>0||monitorDraftHistory.Count>0);
   applyMonitor.IsEnabled=monitorFrame!=null&&MonitorHasDraft()&&monitorPoints.Count==0;
   exportMonitor.IsEnabled=monitorFrame!=null&&setup!=null&&setup.region!=null;
   if(monitorFrame==null){
    monitorLines.ItemsSource=null;removeMonitorLine.IsEnabled=false;monitorHint.Text="选择已抽帧的视频。";return;
   }
   double width=monitorFrame.Number("width"),height=monitorFrame.Number("height"),scale=MonitorScale();
   monitorCanvas.Width=monitorImage.Width=width*scale;monitorCanvas.Height=monitorImage.Height=height*scale;
   bool compatible=setup!=null&&VideoAngles.Compatible(setup,monitorFrame);
   var appliedRegion=compatible?VideoAngles.Scale(setup.region,width/setup.width):null;
   var baseline=compatible?VideoAngles.Scale(setup.baseline,width/setup.width):null;
   double draftScale=monitorAnchor==null?1:width/monitorAnchor.Number("width");
   var region=VideoAngles.Scale(monitorRegionDraft,draftScale)??appliedRegion;
   var visibleBaseline=VideoAngles.Scale(monitorBaselineDraft,draftScale)??baseline;
   if(region!=null)DrawMonitorRegion(region,scale,monitorRegionDraft!=null);
   if(visibleBaseline!=null)DrawMonitorStroke(visibleBaseline,scale,Brushes.Gold,true);
   double? reference=VideoAngles.Angle(baseline,width,height);
   var previous=monitorLines.SelectedItem as Choice;
   var choices=new List<Choice>();
   var lines=VideoAngles.Lines(monitorFrame);
   for(int i=0;i<lines.Length;i++){
    var line=lines[i];
    double measured=VideoAngles.Angle(line.points,width,height).Value;
    double? delta=reference.HasValue?(double?)Angles.Delta(measured,reference.Value):null;
    bool inRegion=appliedRegion!=null&&VideoAngles.ContainsSegment(appliedRegion,line.points[0],line.points[1]);
    var brush=inRegion?Brushes.OrangeRed:Brushes.LightGray;
    DrawMonitorStroke(line.points,scale,brush,false);
    var label=(i+1)+" · "+FormatAngle(delta);
    PlaceMonitorLabel(label,line.points[0],scale,brush);
    choices.Add(new Choice{Id=line.id,Name=label+" · 实测 "+FormatAngle(measured)+(inRegion?"":" · 范围外")});
    string active=selectedLine??(previous==null?null:previous.Id);
    if(baseline!=null&&line.id==active){
     // Align the normal line at the anomaly's left X position using a vertical translation.
     double x=line.points[0][0],y=line.points[0][1],right=line.points[1][0];
     double rise=(baseline[1][1]-baseline[0][1])/(baseline[1][0]-baseline[0][0])*(right-x);
     DrawMonitorStroke(new[]{new[]{x,y},new[]{right,y+rise}},scale,Brushes.Gold,true);
    }
   }
   updatingMonitor=true;
   monitorLines.ItemsSource=choices;
   monitorLines.SelectedItem=choices.FirstOrDefault(c=>c.Id==(selectedLine??(previous==null?null:previous.Id)));
   updatingMonitor=false;
   removeMonitorLine.IsEnabled=monitorLines.SelectedItem!=null;
   if(monitorPoints.Count>0){
    DrawMonitorStroke(monitorPoints,scale,Brushes.White,true);
    foreach(var point in monitorPoints)PlaceMonitorLabel("●",point,scale,Brushes.White);
   }
   string instruction=drawMonitorRegion.IsChecked==true?"沿边界依次点击四个角。":drawMonitorBaseline.IsChecked==true?
    "依次点击正常线的左端、右端。":reference.HasValue&&appliedRegion!=null?"依次点击异常线左端、右端。可连续添加多条。":"先绘制并应用监测范围和正常基线。";
   monitorHint.Text=instruction+(setup!=null&&!compatible?"\n当前图片与视频监测几何不兼容。":"")+(MonitorHasDraft()?"\n有待应用的设置。":"")+
    (reference.HasValue?"\n正常基线 "+FormatAngle(reference):"");
  }
  void DrawMonitorRegion(double[][] region,double scale,bool draft){
   var outline=new Polygon{Stroke=Brushes.DeepSkyBlue,StrokeThickness=2,IsHitTestVisible=false,
    Fill=new SolidColorBrush(System.Windows.Media.Color.FromArgb(46,30,170,255))};
   if(draft)outline.StrokeDashArray=new DoubleCollection{4,3};
   foreach(var p in region)outline.Points.Add(new Point(p[0]*scale,p[1]*scale));
   monitorCanvas.Children.Add(outline);
  }
  void DrawMonitorStroke(IEnumerable<double[]> points,double scale,Brush brush,bool dashed){
   var trace=new Polyline{Stroke=brush,StrokeThickness=2,IsHitTestVisible=false};
   if(dashed)trace.StrokeDashArray=new DoubleCollection{5,3};
   foreach(var p in points)trace.Points.Add(new Point(p[0]*scale,p[1]*scale));
   monitorCanvas.Children.Add(trace);
  }
  void PlaceMonitorLabel(string text,double[] p,double scale,Brush brush){
   var label=new TextBlock{Text=text,Foreground=brush,Background=Brushes.Black,Padding=new Thickness(3,0,3,0),IsHitTestVisible=false};
   Canvas.SetLeft(label,p[0]*scale);Canvas.SetTop(label,Math.Max(0,p[1]*scale-20));monitorCanvas.Children.Add(label);
  }
 }
}
