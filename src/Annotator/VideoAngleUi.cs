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
  readonly ComboBox monitorVideos=new ComboBox(),monitorFaults=new ComboBox();
  readonly ListBox monitorFrames=new ListBox(),monitorLines=new ListBox();
  readonly Grid monitorHost=new Grid{Background=Brushes.Black,ClipToBounds=true};
  readonly Canvas monitorCanvas=new Canvas{Background=Brushes.Transparent,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  readonly Image monitorImage=new Image{Stretch=Stretch.Fill,IsHitTestVisible=false};
  readonly TextBlock monitorHint=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12};
  readonly TextBlock monitorCount=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12};
  readonly RadioButton drawMonitorRegion=new RadioButton{Content="监测范围 · 4 点"},
   drawMonitorBaseline=new RadioButton{Content="正常基线"},
   drawMonitorLine=new RadioButton{Content="刮板角度线",IsChecked=true};
  readonly RadioButton selectMonitorDrawing=new RadioButton{Content="手动选择"};
  Button applyMonitor,undoMonitor,exportMonitor;
  readonly List<double[]> monitorPoints=new List<double[]>();
  readonly Stack<double[][]> monitorRegionHistory=new Stack<double[][]>(),monitorBaselineHistory=new Stack<double[][]>();
  double[][] monitorRegionDraft,monitorBaselineDraft;
  double[] monitorStrokeStart,monitorStrokeEnd;
  Polyline monitorStrokePreview;
  enum MonitorDrawing { None, Region, Baseline, Line }
  MonitorDrawing monitorSelection;
  Entity monitorFrame,monitorAnchor;
  string monitorVideoId;
  bool updatingMonitor,savingMonitorLine,advanceAfterMonitorSave;

  void BuildVideoAngleStage(){
   var controls=Form("角度基线",()=>{
    Field("抽帧视频",monitorVideos);
    Field("基线 / 刮板类别",monitorFaults);
    monitorFaults.ToolTip="正常基线和刮板角度线可选用同一个类别";
    monitorFaults.SelectionChanged+=(s,e)=>{if(!updatingMonitor)DrawMonitor();};
    foreach(var tool in new[]{drawMonitorRegion,drawMonitorBaseline,drawMonitorLine}){
     tool.GroupName="VideoAngleTool";tool.Margin=new Thickness(0,6,0,6);
     Name(tool,tool.Content.ToString());
     tool.Checked+=(s,e)=>ChangeMonitorTool();
     actions.Children.Add(tool);
    }
    var editRow=new DockPanel{LastChildFill=true};
    selectMonitorDrawing.GroupName="VideoAngleTool";
    selectMonitorDrawing.VerticalAlignment=VerticalAlignment.Center;
    selectMonitorDrawing.Margin=new Thickness(0,0,8,0);
    selectMonitorDrawing.Checked+=(s,e)=>ChangeMonitorTool();
    DockPanel.SetDock(selectMonitorDrawing,Dock.Left);editRow.Children.Add(selectMonitorDrawing);
    undoMonitor=ActionButton("撤销选定绘制",UndoMonitorDrawing);
    editRow.Children.Add(undoMonitor);actions.Children.Add(editRow);
    applyMonitor=ActionButton("应用至本视频全部图片",ApplyMonitorSetup,true);
    actions.Children.Add(applyMonitor);
    actions.Children.Add(monitorHint);
    exportMonitor=ActionButton("导出监测范围训练包",ExportMonitorTraining);
    exportMonitor.ToolTip="仅导出当前视频的训练副本，范围外像素统一填黑";
    actions.Children.Add(exportMonitor);
    Label("本帧刮板角度线");
    monitorLines.MaxHeight=160;actions.Children.Add(monitorLines);
   });
   var middle=new DockPanel();
   var listHeading=new StackPanel();
   listHeading.Children.Add(Heading("视频抽帧",16));listHeading.Children.Add(monitorCount);
   DockPanel.SetDock(listHeading,Dock.Top);middle.Children.Add(listHeading);middle.Children.Add(monitorFrames);
   ConfigureFrameList(monitorFrames);Name(monitorFrames,"角度基线视频抽帧");
   ConfigureFrameList(monitorLines);Name(monitorLines,"本帧刮板角度线列表");
   monitorCanvas.Children.Add(monitorImage);monitorHost.Children.Add(monitorCanvas);
   Name(monitorCanvas,"角度基线画布");monitorCanvas.Focusable=true;
   monitorHost.SizeChanged+=(s,e)=>DrawMonitor();
   monitorCanvas.MouseLeftButtonDown+=(s,e)=>{
    monitorCanvas.Focus();Point p=e.GetPosition(monitorCanvas);
    Guard(()=>{
     if(selectMonitorDrawing.IsChecked==true)PickMonitorDrawing(p);
     else if(drawMonitorRegion.IsChecked==true)MonitorClick(p);
     else if(BeginMonitorStroke(p))monitorCanvas.CaptureMouse();
    });
    e.Handled=true;
   };
   monitorCanvas.MouseMove+=(s,e)=>{if(monitorStrokeStart!=null)PreviewMonitorStroke(e.GetPosition(monitorCanvas));};
   monitorCanvas.MouseLeftButtonUp+=(s,e)=>{
    if(monitorStrokeStart==null)return;
    Guard(()=>FinishMonitorStroke(e.GetPosition(monitorCanvas)));
    e.Handled=true;
   };
   monitorCanvas.LostMouseCapture+=(s,e)=>{if(monitorStrokeStart!=null){CancelMonitorStroke();DrawMonitor();}};
   monitorCanvas.KeyDown+=(s,e)=>{if(e.Key==Key.Escape){monitorPoints.Clear();CancelMonitorStroke();DrawMonitor();e.Handled=true;}};
   monitorVideos.SelectionChanged+=(s,e)=>SelectMonitorVideo();
   monitorFrames.SelectionChanged+=(s,e)=>{
    if(updatingMonitor||busy||store==null)return;
    monitorPoints.Clear();CancelMonitorStroke();monitorSelection=MonitorDrawing.None;LoadMonitorFrame();
   };
   monitorLines.SelectionChanged+=(s,e)=>{if(!updatingMonitor){monitorSelection=monitorLines.SelectedItem==null?MonitorDrawing.None:MonitorDrawing.Line;DrawMonitor();}};
   PreviewKeyDown+=(s,e)=>{
    if(tabs.SelectedIndex!=2||tabs.Visibility!=Visibility.Visible||Keyboard.Modifiers!=ModifierKeys.None||
     monitorVideos.IsDropDownOpen||monitorFaults.IsDropDownOpen||(e.Key!=Key.Left&&e.Key!=Key.Right))return;
    e.Handled=true;
    if(e.IsRepeat||monitorStrokeStart!=null)return;
    if(savingMonitorLine){if(e.Key==Key.Right)advanceAfterMonitorSave=true;return;}
    if(!busy)Guard(()=>NavigateMonitor(e.Key==Key.Right?1:-1));
   };
   var tab=new TabItem{Header="角度基线",Content=Stage(controls,middle,monitorHost)};
   Name(tab,"角度基线");tabs.Items.Add(tab);
   DrawMonitor();
  }
  bool MonitorHasDraft(){
   var setup=CurrentMonitorSetup();
   return monitorRegionDraft!=null||monitorBaselineDraft!=null||setup!=null&&setup.baseline!=null&&setup.fault_id!=SelectedMonitorFault();
  }
  string SelectedMonitorFault(){var c=monitorFaults.SelectedItem as Choice;return c==null||c.Id==""?null:c.Id;}
  bool DiscardMonitorSettings(){
   return !MonitorHasDraft()||MessageBox.Show(this,"此视频有尚未应用的监测范围或基线。放弃草稿？","角度基线",MessageBoxButton.OKCancel)==MessageBoxResult.OK;
  }
  void ClearMonitorDraft(){
   monitorAnchor=null;monitorRegionDraft=monitorBaselineDraft=null;monitorPoints.Clear();
   monitorRegionHistory.Clear();monitorBaselineHistory.Clear();monitorSelection=MonitorDrawing.None;CancelMonitorStroke();
  }
  void ChangeMonitorTool(){CancelMonitorStroke();monitorSelection=MonitorDrawing.None;DrawMonitor();}
  void UndoMonitorDrawing(){
   if(monitorSelection==MonitorDrawing.Line){DeleteMonitorLine();return;}
   bool region=monitorSelection==MonitorDrawing.Region;
   if(!region&&monitorSelection!=MonitorDrawing.Baseline)return;
   if(region&&monitorPoints.Count>0)monitorPoints.Clear();
   else if(region&&monitorRegionDraft!=null)monitorRegionDraft=monitorRegionHistory.Pop();
   else if(!region&&monitorBaselineDraft!=null)monitorBaselineDraft=monitorBaselineHistory.Pop();
   else{
    string name=region?"监测范围":"正常基线";
    if(MessageBox.Show(this,"撤销本视频已应用的"+name+"？","撤销选定绘制",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
    string id=monitorVideoId,who=actor.Text;
    Run("撤销"+name,()=>{store.RemoveVideoAngleDrawing(id,region,who);return true;},_=>{monitorSelection=MonitorDrawing.None;DrawMonitor();});
    return;
   }
   if(monitorRegionDraft==null&&monitorBaselineDraft==null)monitorAnchor=null;
   monitorSelection=MonitorDrawing.None;DrawMonitor();
  }
  void ResetMonitorProject(){
   updatingMonitor=true;
   ClearMonitorDraft();monitorFrame=null;monitorVideoId=null;
   monitorVideos.ItemsSource=null;monitorFaults.ItemsSource=null;monitorFrames.ItemsSource=null;monitorImage.Source=null;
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
   string previousVideo=monitorVideoId;
   monitorVideoId=chosen==null?null:chosen.Id;
   RefreshMonitorFaults(previousVideo!=null&&previousVideo==monitorVideoId);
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
   ClearMonitorDraft();monitorVideoId=chosen.Id;
   updatingMonitor=true;RefreshMonitorFaults(false);updatingMonitor=false;
   LoadMonitorFrames();
  }
  void RefreshMonitorFaults(bool preserve){
   var setup=CurrentMonitorSetup();
   string id=preserve?SelectedMonitorFault():setup==null?null:setup.fault_id;
   var list=new List<Choice>{new Choice{Id="",Name="未选择类别"}};
   list.AddRange(store.Data.entities.Where(e=>e.kind=="Fault").Select(e=>new Choice{Id=e.id,Name=e.Text("name")}));
   monitorFaults.ItemsSource=list;monitorFaults.SelectedItem=list.FirstOrDefault(c=>c.Id==id)??list[0];
  }
  void LoadMonitorFrames(){
   updatingMonitor=true;
   string keep=monitorFrame==null?null:monitorFrame.id;
   var list=orderedFrames.Where(f=>f.Text("video_id")==monitorVideoId&&f.Text("queue_deleted")!="True")
    .Select(f=>new Choice{Id=f.id,Name=(f.Number("pts_us")/1000000).ToString("F3",CultureInfo.InvariantCulture)+" s · "+FrameStateText(f.Text("state"))}).ToArray();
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
  void NavigateMonitor(int offset){
   int current=monitorFrames.SelectedIndex,next=current+offset;
   if(current<0||next<0||next>=monitorFrames.Items.Count)return;
   monitorFrames.SelectedIndex=next;
   monitorFrames.ScrollIntoView(monitorFrames.SelectedItem);
  }
  double[] MonitorPixel(Point point){
   double scale=MonitorScale();
   return new[]{point.X/scale,point.Y/scale};
  }
  void MonitorClick(Point point){
   if(monitorFrame==null)return;
   double width=monitorFrame.Number("width"),height=monitorFrame.Number("height");
   var pixel=MonitorPixel(point);
   if(!Angles.ValidPoint(pixel,width,height))return;
   monitorPoints.Add(pixel);
   if(monitorPoints.Count<4){DrawMonitor();return;}
   var points=monitorPoints.ToArray();
   monitorPoints.Clear();
   if(!VideoAngles.ValidRegion(points,width,height)){DrawMonitor();throw new InvalidOperationException("请沿边界依次点击四个角，边线不能交叉。");}
   if(monitorAnchor==null)monitorAnchor=monitorFrame;
   monitorRegionHistory.Push(monitorRegionDraft);
   monitorRegionDraft=VideoAngles.Scale(points,monitorAnchor.Number("width")/width);
   DrawMonitor();
  }
  bool BeginMonitorStroke(Point point){
   if(monitorFrame==null)return false;
   var pixel=MonitorPixel(point);
   double width=monitorFrame.Number("width"),height=monitorFrame.Number("height");
   if(!Angles.ValidPoint(pixel,width,height))return false;
   if(drawMonitorLine.IsChecked==true){
    var setup=CurrentMonitorSetup();
    if(setup==null||setup.region==null||setup.baseline==null||!VideoAngles.Compatible(setup,monitorFrame))
     throw new InvalidOperationException("先绘制并应用监测范围和正常基线。");
    if(setup.fault_id!=SelectedMonitorFault())throw new InvalidOperationException("请先应用新的基线 / 刮板类别。");
    if(!VideoAngles.Contains(VideoAngles.Scale(setup.region,width/setup.width),pixel))
     throw new InvalidOperationException("请从监测范围内开始拖画刮板线。");
   }
   monitorStrokeStart=monitorStrokeEnd=pixel;
   DrawMonitor();
   return true;
  }
  void PreviewMonitorStroke(Point point){
   monitorStrokeEnd=MonitorPixel(point);
   if(monitorStrokePreview!=null)UpdateStrokePreview(MonitorScale());
  }
  void UpdateStrokePreview(double scale){
   monitorStrokePreview.Points=new PointCollection{
    new Point(monitorStrokeStart[0]*scale,monitorStrokeStart[1]*scale),
    new Point(monitorStrokeEnd[0]*scale,monitorStrokeEnd[1]*scale)
   };
  }
  void CancelMonitorStroke(){
   monitorStrokeStart=monitorStrokeEnd=null;monitorStrokePreview=null;
   if(monitorCanvas.IsMouseCaptured)monitorCanvas.ReleaseMouseCapture();
  }
  void FinishMonitorStroke(Point point){
   if(monitorStrokeStart==null)return;
   var pixels=new[]{monitorStrokeStart,MonitorPixel(point)}.OrderBy(p=>p[0]).ToArray();
   CancelMonitorStroke();DrawMonitor();
   double width=monitorFrame.Number("width"),height=monitorFrame.Number("height");
   if(!VideoAngles.Angle(pixels,width,height).HasValue)return;
   if(drawMonitorBaseline.IsChecked==true){
    if(monitorAnchor==null)monitorAnchor=monitorFrame;
    monitorBaselineHistory.Push(monitorBaselineDraft);
    monitorBaselineDraft=VideoAngles.Scale(pixels,monitorAnchor.Number("width")/width);
    DrawMonitor();return;
   }
   string id=monitorFrame.id,who=actor.Text;
   savingMonitorLine=true;
   Run("保存刮板角度线",()=>store.AddVideoAngleLine(id,pixels[0],pixels[1],who),line=>{
    savingMonitorLine=false;monitorSelection=MonitorDrawing.Line;DrawMonitor(line.id);
    if(advanceAfterMonitorSave){advanceAfterMonitorSave=false;NavigateMonitor(1);}
   },error=>{savingMonitorLine=false;advanceAfterMonitorSave=false;});
  }
  void ApplyMonitorSetup(){
   if(!MonitorHasDraft()||monitorFrame==null||monitorPoints.Count>0||monitorStrokeStart!=null)return;
   var old=CurrentMonitorSetup();
   if(old!=null&&MessageBox.Show(this,"将把当前监测设置应用至本视频全部图片。","应用角度设置",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
   var anchor=monitorAnchor??monitorFrame;
   double scale=old==null?1:anchor.Number("width")/old.width;
   var region=monitorRegionDraft??(old==null?null:VideoAngles.Scale(old.region,scale));
   var baseline=monitorBaselineDraft??(old==null?null:VideoAngles.Scale(old.baseline,scale));
   string reference=anchor.id,who=actor.Text,fault=SelectedMonitorFault();
   Run("应用至本视频全部图片",()=>{store.ApplyVideoAngleSetup(reference,region,baseline,who,fault);return true;},_=>{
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
   Run("撤销刮板角度线",()=>{store.RemoveVideoAngleLine(id,choice.Id,who);return true;},_=>{monitorSelection=MonitorDrawing.None;DrawMonitor();});
  }
  void ExportMonitorTraining(){
   var setup=CurrentMonitorSetup();
   if(setup==null||setup.region==null)throw new InvalidOperationException("请先应用监测范围。");
   var dialog=new Microsoft.Win32.SaveFileDialog{Filter="IDS 训练包|*.ids",DefaultExt=".ids",FileName="monitor-training.ids",AddExtension=true,OverwritePrompt=false};
   if(dialog.ShowDialog(this)!=true)return;
   string video=monitorVideoId,root=store.Root,path=Workflow.AvailablePath(dialog.FileName);
   Run("导出监测范围训练包",()=>{Packages.ExportMonitorTraining(new Store(root),video,path);return path;},saved=>{extractionSummary="已保存："+saved;});
  }
  void PickMonitorDrawing(Point position){
   if(monitorFrame==null)return;
   double width=monitorFrame.Number("width"),scale=MonitorScale(),distance=10/scale;
   var point=MonitorPixel(position);
   var setup=CurrentMonitorSetup();
   bool compatible=setup!=null&&VideoAngles.Compatible(setup,monitorFrame);
   double draftScale=monitorAnchor==null?1:width/monitorAnchor.Number("width");
   var region=VideoAngles.Scale(monitorRegionDraft,draftScale)??(compatible?VideoAngles.Scale(setup.region,width/setup.width):null);
   var baseline=VideoAngles.Scale(monitorBaselineDraft,draftScale)??(compatible?VideoAngles.Scale(setup.baseline,width/setup.width):null);
   monitorSelection=MonitorDrawing.None;
   string lineId=null;
   foreach(var line in VideoAngles.Lines(monitorFrame)){
    double candidate=MonitorDistance(point,line.points[0],line.points[1]);
    if(candidate>distance)continue;
    distance=candidate;lineId=line.id;monitorSelection=MonitorDrawing.Line;
   }
   if(baseline!=null&&MonitorDistance(point,baseline[0],baseline[1])<distance)monitorSelection=MonitorDrawing.Baseline;
   if(monitorPoints.Any(p=>MonitorDistance(point,p,p)<=10/scale)||
    monitorSelection==MonitorDrawing.None&&region!=null&&VideoAngles.Contains(region,point))
    monitorSelection=MonitorDrawing.Region;
   DrawMonitor(monitorSelection==MonitorDrawing.Line?lineId:null);
  }
  static double MonitorDistance(double[] p,double[] a,double[] b){
   var offset=new Vector(p[0]-a[0],p[1]-a[1]);
   var direction=new Vector(b[0]-a[0],b[1]-a[1]);
   if(direction.LengthSquared==0)return offset.Length;
   double t=Math.Max(0,Math.Min(1,(offset*direction)/direction.LengthSquared));
   return (offset-t*direction).Length;
  }
  void DrawMonitor(string selectedLine=null){
   if(busy||applyMonitor==null)return;
   while(monitorCanvas.Children.Count>1)monitorCanvas.Children.RemoveAt(1);
   var setup=CurrentMonitorSetup();
   monitorStrokePreview=null;
   undoMonitor.IsEnabled=monitorFrame!=null&&monitorSelection!=MonitorDrawing.None;
   applyMonitor.IsEnabled=monitorFrame!=null&&MonitorHasDraft()&&monitorPoints.Count==0&&monitorStrokeStart==null;
   exportMonitor.IsEnabled=monitorFrame!=null&&setup!=null&&setup.region!=null;
   if(monitorFrame==null){
    monitorLines.ItemsSource=null;monitorHint.Text="选择已抽帧的视频。";return;
   }
   double width=monitorFrame.Number("width"),height=monitorFrame.Number("height"),scale=MonitorScale();
   monitorCanvas.Width=monitorImage.Width=width*scale;monitorCanvas.Height=monitorImage.Height=height*scale;
   bool compatible=setup!=null&&VideoAngles.Compatible(setup,monitorFrame);
   var appliedRegion=compatible?VideoAngles.Scale(setup.region,width/setup.width):null;
   var baseline=compatible?VideoAngles.Scale(setup.baseline,width/setup.width):null;
   double draftScale=monitorAnchor==null?1:width/monitorAnchor.Number("width");
   var region=VideoAngles.Scale(monitorRegionDraft,draftScale)??appliedRegion;
   var visibleBaseline=VideoAngles.Scale(monitorBaselineDraft,draftScale)??baseline;
   if(region!=null)DrawMonitorRegion(region,scale,monitorRegionDraft!=null,monitorSelection==MonitorDrawing.Region);
   if(visibleBaseline!=null)DrawMonitorStroke(visibleBaseline,scale,monitorSelection==MonitorDrawing.Baseline?Brushes.White:Brushes.Gold,true);
   double? reference=VideoAngles.Angle(baseline,width,height);
   var previous=monitorLines.SelectedItem as Choice;
   string active=monitorSelection==MonitorDrawing.Line?(selectedLine??(previous==null?null:previous.Id)):null;
   var choices=new List<Choice>();
   var lines=VideoAngles.Lines(monitorFrame);
   for(int i=0;i<lines.Length;i++){
    var line=lines[i];
    double measured=VideoAngles.Angle(line.points,width,height).Value;
    double? delta=reference.HasValue?(double?)Angles.Delta(measured,reference.Value):null;
    bool inRegion=appliedRegion!=null&&VideoAngles.ContainsSegment(appliedRegion,line.points[0],line.points[1]);
    var brush=line.id==active?Brushes.White:inRegion?Brushes.OrangeRed:Brushes.LightGray;
    DrawMonitorStroke(line.points,scale,brush,false);
    var label=(i+1)+" · "+FormatAngle(delta);
    PlaceMonitorLabel(label,line.points[0],scale,brush);
    string category=line.fault_id==null?"":" · "+store.Find(line.fault_id).Text("name");
    choices.Add(new Choice{Id=line.id,Name=label+" · 实测 "+FormatAngle(measured)+category+(appliedRegion!=null&&!inRegion?" · 范围外":"")});
    if(baseline!=null&&line.id==active){
     // Align the normal line at the anomaly's left X position using a vertical translation.
     double x=line.points[0][0],y=line.points[0][1],right=line.points[1][0];
     double rise=(baseline[1][1]-baseline[0][1])/(baseline[1][0]-baseline[0][0])*(right-x);
     DrawMonitorStroke(new[]{new[]{x,y},new[]{right,y+rise}},scale,Brushes.Gold,true);
    }
   }
   updatingMonitor=true;
   monitorLines.ItemsSource=choices;
   monitorLines.SelectedItem=choices.FirstOrDefault(c=>c.Id==active);
   updatingMonitor=false;
   if(monitorPoints.Count>0){
    var brush=monitorSelection==MonitorDrawing.Region?Brushes.DeepSkyBlue:Brushes.White;
    DrawMonitorStroke(monitorPoints,scale,brush,true);
    foreach(var point in monitorPoints)PlaceMonitorLabel("●",point,scale,brush);
   }
   if(monitorStrokeStart!=null){
    monitorStrokePreview=new Polyline{Stroke=Brushes.White,StrokeThickness=2,IsHitTestVisible=false};
    monitorCanvas.Children.Add(monitorStrokePreview);
    UpdateStrokePreview(scale);
   }
   string instruction=selectMonitorDrawing.IsChecked==true?"在画布上点选范围、基线或刮板线。":
    drawMonitorRegion.IsChecked==true?"沿边界依次点击四个角。":drawMonitorBaseline.IsChecked==true?
    "按住左键拖画正常基线，松开结束。":reference.HasValue&&appliedRegion!=null?
    "按住左键拖画刮板角度线，松开保存。":"先绘制并应用监测范围和正常基线。";
   monitorHint.Text=instruction+(setup!=null&&!compatible?"\n当前图片与视频监测几何不兼容。":"")+(MonitorHasDraft()?"\n有待应用的设置。":"")+
    (reference.HasValue?"\n正常基线 "+FormatAngle(reference):"")+"\n← 上一帧 · → 保存并下一帧";
  }
  void DrawMonitorRegion(double[][] region,double scale,bool draft,bool selectedRegion){
   var outline=new Polygon{Stroke=selectedRegion?Brushes.White:Brushes.DeepSkyBlue,StrokeThickness=selectedRegion?3:2,IsHitTestVisible=false,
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
