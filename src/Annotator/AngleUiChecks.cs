// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ivad.Ids;

namespace Ivad.Annotator {
 public sealed partial class MainWindow {
  internal void OpenAngleUiFixture(string root){
   OpenProjectPath(root);
   annotationParameters.ApplyTemplate();UpdateLayout();
   var section=Elements(annotationParameters).OfType<Expander>().FirstOrDefault(e=>Equals(e.Header,"高级角度标注"));
   if(section!=null)section.IsExpanded=true;
   geometryDetails.IsExpanded=true;
   var box=Shapes().Where(e=>e.kind=="Annotation"&&e.Text("shape")=="box").OrderByDescending(e=>Angles.Measurement(e)!=null).FirstOrDefault();
   if(box!=null){selected=box.id;UpdateGeometryList();shape.SelectedIndex=3;Redraw();}
  }
  internal int CheckAngleUi(string output,string package){
   System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher));
   Directory.CreateDirectory(output);
   var checks=new List<object>();
   int failures=0;
   Action<string,Action> test=(name,action)=>{
    try{action();checks.Add(new{name=name,status="PASS"});}
    catch(Exception ex){failures++;checks.Add(new{name=name,status="FAIL",error=ex.ToString()});start=null;reviewEdited=false;EndBaselineDraft();}
   };
   string root=Path.Combine(output,"project"),boxId=null;
   double expected=0;
   test("A02 / existing BBox creation route",()=>{
    var fixture=Packages.Import(package,root);
    fixture.Find(fixture.Data.project_id).data["name"]="角度标注验收（合成数据）";
    PaintAngleFixture(fixture,output);
    Show();OpenProjectPath(root);UpdateLayout();
    shape.SelectedIndex=0;
    // The same commit path invoked by mouse-up receives source pixels.
    string frameId=frame.id,faultId=Selected(faults);
    CommitGeometry(()=>store.AddGeometryCurrent(frameId,faultId,"box",new[]{180.0,180,800,390},false));
    AwaitOperation();
    boxId=Shapes().Last(e=>e.kind=="Annotation"&&e.Text("shape")=="box").id;
    Check(Points(store.Find(boxId)).SequenceEqual(new[]{180.0,180,800,390}),"legacy BBox persisted");
   });
   test("A03 / baseline points, ROI, background save",()=>{
    BeginBaseline(false);
    double scale=Scale();
    HandleAngleDown(new Point(272*scale,282*scale));HandleAngleUp(new Point(272*scale,282*scale));
    HandleAngleDown(new Point(699*scale,258*scale));HandleAngleUp(new Point(699*scale,258*scale));
    AddReferenceSample();StartAngleRoi();
    HandleAngleDown(new Point(180*scale,195*scale));HandleAngleDown(new Point(801*scale,370*scale));
    baselineName.Text="合成机位参考";baselineRegion.Text="链条连接点测量带";
    SaveReference();AwaitOperation();
    var baseline=SelectedAngleBaseline();
    Check(!referenceDraft&&baseline.samples.Length==1&&baseline.roi.Length==4,"baseline settings saved");
    store.ApplyAngleBatch(store.PreviewAngleBatch(Angles.Key(baseline),new[]{frame.id}),actor.Text);Redraw();
   });
   test("A10 A11 / drag and WPF inverse transform",()=>{
    selected=boxId;UpdateGeometryList();BeginMeasurement();
    double scale=Scale();
    ZoomViewport(1.25);viewportOffset=new Vector(36,-22);ApplyViewport();UpdateLayout();
    var transform=canvas.TransformToVisual(imageHost);
    var inverse=transform.Inverse;
    Func<double,double,Point> local=(x,y)=>inverse.Transform(transform.Transform(new Point(x*scale,y*scale)));
    var l=local(280.375,300.625);
    HandleAngleDown(l);HandleAngleUp(l);
    var r=local(650.125,260.375);
    HandleAngleDown(r);HandleAngleUp(r);
    var original=angleReadout.Text;
    HandleAngleDown(r);
    var adjusted=local(650.125,321.375);
    HandleAngleMove(adjusted);
    Check(angleReadout.Text!=original&&angleReadout.Text.Contains("偏差"),"live drag updated measurement and delta");
    HandleAngleUp(adjusted);
    expected=Angles.Calculate(new[]{280.375,300.625},new[]{650.125,321.375},960,540).Value;
    SaveMeasurement();AwaitOperation();
    var saved=Angles.Measurement(new Store(root).Find(boxId));
    Check(Math.Abs(saved.left_point[0]-280.375)<1e-8&&Math.Abs(saved.right_point[1]-321.375)<1e-8&&
     Math.Abs(saved.measured_angle_deg.Value-expected)<1e-10,"source pixels preserved through WPF layout and viewport");
    ResetViewport();
   });
   test("A10 A15 / undo, redo and angle review filtering",()=>{
    UndoMeasurement(false);AwaitOperation();Check(Angles.Measurement(store.Find(boxId))==null,"undo persisted");
    UndoMeasurement(true);AwaitOperation();Check(Math.Abs(Angles.Measurement(store.Find(boxId)).measured_angle_deg.Value-expected)<1e-10,"redo persisted");
    angleFilter.SelectedIndex=7;Check(frames.Items.Count==1,"pending angle filter");
    selected=boxId;ReviewMeasurement("confirmed");AwaitOperation();Check(frames.Items.Count==0,"confirmed angle removed from pending filter");
    angleFilter.SelectedIndex=0;selected=boxId;UpdateGeometryList();Redraw();
   });
   test("visual / WPF developer window screenshot",()=>{
    OpenAngleUiFixture(root);
    selected=boxId;UpdateGeometryList();Redraw();UpdateLayout();
    var bitmap=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
    bitmap.Render(this);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
    using(var file=File.Create(Path.Combine(output,"annotator-angle-wpf.png")))encoder.Save(file);
   });
   test("monitor / click two endpoints, select to undo, common category and frame navigation",()=>{
    Use(Packages.Import(package,Path.Combine(output,"monitor-project")));
    Navigate("角度基线");UpdateLayout();
    Check(tabs.SelectedIndex==2&&monitorFrames.Items.Count>1&&monitorImage.Source!=null,"separate video frame workspace");
    Check(((Choice)monitorFrames.Items[0]).Name.EndsWith("异常"),"frame retains existing abnormal state");
    monitorFaults.SelectedIndex=1;
    string category=SelectedMonitorFault();
    drawMonitorRegion.IsChecked=true;
    double scale=MonitorScale();
    foreach(var p in new[]{new Point(3,2),new Point(55,3),new Point(49,42),new Point(5,35)})
     MonitorClick(new Point(p.X*scale,p.Y*scale));
    var originalRegion=monitorRegionDraft;
    foreach(var p in new[]{new Point(2,5),new Point(54,6),new Point(50,41),new Point(5,37)})
     MonitorClick(new Point(p.X*scale,p.Y*scale));
    Action undo=()=>undoMonitor.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    selectMonitorDrawing.IsChecked=true;
    PickMonitorDrawing(new Point(6*scale,32*scale));
    Check(undoMonitor.IsEnabled&&monitorRegionDraft!=originalRegion,"replacement region ready for undo");
    undo();
    Check(monitorRegionDraft==originalRegion,"undo restores the preceding four-point region");
    drawMonitorBaseline.IsChecked=true;
    Action<double,double,double,double> clickLine=(x1,y1,x2,y2)=>{
     SelectMonitorEndpoint(new Point(x1*scale,y1*scale));
     Check(!busy&&monitorLeftEndpoint!=null&&monitorHint.Text.Contains("左端已选"),"first click displays a pending left endpoint");
     SelectMonitorEndpoint(new Point(x2*scale,y2*scale));
     Check(monitorLeftEndpoint==null,"second click completes the line");
    };
    SelectMonitorEndpoint(new Point(7*scale,12*scale));
    Check(monitorBaselineDraft==null,"first click does not create a baseline");
    bool rejected=false;
    try{SelectMonitorEndpoint(new Point(6*scale,12*scale));}catch(InvalidOperationException){rejected=true;}
    Check(rejected&&monitorLeftEndpoint!=null&&monitorBaselineDraft==null,"invalid right endpoint leaves left endpoint pending");
    SelectMonitorEndpoint(new Point(41*scale,15*scale));
    selectMonitorDrawing.IsChecked=true;
    PickMonitorDrawing(new Point(7*scale,12*scale));
    undo();
    Check(monitorBaselineDraft==null&&monitorRegionDraft==originalRegion,"undo removes only completed baseline");
    drawMonitorBaseline.IsChecked=true;
    clickLine(7,12,41,15);
    Check(applyMonitor.IsEnabled,"completed drafts can be applied");
    ApplyMonitorSetup();AwaitOperation();
    Check(!undoMonitor.IsEnabled&&CurrentMonitorSetup().fault_id==category,"apply saves baseline and category");
    Action<Key> arrow=key=>RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this),0,key){RoutedEvent=Keyboard.PreviewKeyDownEvent});
    arrow(Key.Right);UpdateLayout();
    Check(monitorFrames.SelectedIndex==1,"right arrow advances");
    scale=MonitorScale();
    clickLine(12,20,39,25);AwaitOperation();
    clickLine(14,30,40,24);AwaitOperation();
    Check(monitorLines.Items.Count==2&&monitorCanvas.Children.OfType<System.Windows.Shapes.Polygon>().Any(),"both lines and the shared region visible");
    Check(VideoAngles.Lines(new Store(store.Root).Find(monitorFrame.id)).All(l=>l.fault_id==category),"baseline and scraper lines share persisted category");
    selectMonitorDrawing.IsChecked=true;PickMonitorDrawing(new Point(14*scale,30*scale));undo();AwaitOperation();
    Check(monitorLines.Items.Count==1,"undo removes selected scraper line only");
    arrow(Key.Left);
    Check(monitorFrames.SelectedIndex==0&&monitorFrame.Text("state")=="abnormal","previous frame preserves inherited state");
    drawMonitorLine.IsChecked=true;
    string firstFrameId=monitorFrame.id;
    clickLine(12,20,39,25);
    arrow(Key.Right);AwaitOperation();
    Check(monitorFrames.SelectedIndex==1&&VideoAngles.Lines(new Store(store.Root).Find(firstFrameId)).Length==1,
     "right arrow during save waits for persistence then advances");
    UpdateLayout();
    var shot=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
    shot.Render(this);
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(shot));
    using(var file=File.Create(Path.Combine(output,"video-angle-wpf.png")))png.Save(file);
   });
   File.WriteAllText(Path.Combine(output,"angle-wpf-results.json"),Codec.Json(new{failed=failures,mode="WPF window, controls and shared pointer handlers",tests=checks}));
   Close();
   return failures==0?0:1;
  }
  static void PaintAngleFixture(Store fixture,string output){
   var frame=fixture.Data.entities.First(e=>e.kind=="Frame");
   string path=Path.Combine(output,"synthetic-scraper.png");
   using(var bitmap=new System.Drawing.Bitmap(960,540))
   using(var g=System.Drawing.Graphics.FromImage(bitmap))
   using(var chain=new System.Drawing.Pen(System.Drawing.Color.FromArgb(149,157,159),10))
   using(var slat=new System.Drawing.Pen(System.Drawing.Color.FromArgb(211,218,220),19)){
    g.Clear(System.Drawing.Color.FromArgb(64,74,79));
    g.FillRectangle(System.Drawing.Brushes.DimGray,210,0,540,540);
    g.DrawLine(chain,270,0,270,540);g.DrawLine(chain,700,0,700,540);
    for(int y=20;y<540;y+=35){
     g.DrawEllipse(System.Drawing.Pens.DarkGray,257,y,26,19);g.DrawEllipse(System.Drawing.Pens.DarkGray,687,y,26,19);
    }
    g.DrawLine(slat,275,300,695,321);
    g.FillEllipse(System.Drawing.Brushes.LightSlateGray,265,290,20,20);
    g.FillEllipse(System.Drawing.Brushes.LightSlateGray,685,311,20,20);
    bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Png);
   }
   frame.data["asset_path"]=fixture.CopyAsset(path).path;
   frame.data["width"]=960;frame.data["height"]=540;
   frame.data["angle_geometry"]="legacy-decoded-frame";
   fixture.Save();
  }
 }
}
