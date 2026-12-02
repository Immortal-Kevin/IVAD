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
  enum AngleTool { None, Reference, Roi, Box }
  AngleTool angleTool;
  readonly ComboBox angleBaselines=new ComboBox(),angleFilter=new ComboBox(),measurementStatus=new ComboBox(),measurementReason=new ComboBox{IsEditable=true};
  readonly TextBox baselineName=Text(""),baselineRegion=Text("");
  readonly TextBlock angleInstructions=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12};
  readonly TextBlock angleReadout=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12};
  readonly TextBlock baselineInfo=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12};
  readonly StackPanel referenceEditor=new StackPanel{Visibility=Visibility.Collapsed};
  readonly StackPanel measurementEditor=new StackPanel{Visibility=Visibility.Collapsed};
  readonly CheckBox showBaseline=new CheckBox{Content="显示基线",IsChecked=true},showAngleRoi=new CheckBox{Content="显示测量区域",IsChecked=true},
   showMeasured=new CheckBox{Content="显示实测线",IsChecked=true},showAngleText=new CheckBox{Content="显示角度文字",IsChecked=true};
  readonly List<AngleSample> referenceSamples=new List<AngleSample>();
  readonly List<AngleSource> verifiedSources=new List<AngleSource>();
  readonly ComboBox sampleList=new ComboBox();
  readonly Dictionary<string,Stack<AngleEdit>> angleUndo=new Dictionary<string,Stack<AngleEdit>>(),angleRedo=new Dictionary<string,Stack<AngleEdit>>();
  static readonly string[] AngleStatuses={"measured","partial_visible","unmeasurable","not_applicable"};
  AngleBaseline[] angleCatalog=new AngleBaseline[0];
  Dictionary<string,AngleBaseline> angleVersions=new Dictionary<string,AngleBaseline>();
  AngleBatchUndo angleBatchUndo;
  string versionDraft,angleBoxId;
  double[] draftRoi,draftLeft,draftRight;
  int angleDrag=-1,pointToReplace=-1,acceptedAngleFilter;
  bool referenceDraft,angleSuggestion,angleUpdating;
  sealed class AngleEdit {public AngleMeasurement Before,After;}

  void BuildAngleTools(){
   Fold("高级角度标注",()=>{
    Field("角度基线版本",angleBaselines);
    angleBaselines.SelectionChanged+=(s,e)=>UpdateBaselineInfo();
    actions.Children.Add(baselineInfo);
    Button("角度基线设置",()=>BeginBaseline(false));
    Button("应用基线至所选全部图片",PreviewAngleSelection);
    Button("框内角度标注",BeginMeasurement);
    actions.Children.Add(angleInstructions);
    Button("使用当前配置创建新版本",()=>BeginBaseline(true));
    var manage=new WrapPanel();
    AddTool(manage,"重命名基线",RenameSelectedBaseline);
    AddTool(manage,"归档基线",ArchiveSelectedBaseline);
    actions.Children.Add(manage);
    BuildReferenceEditor();
    actions.Children.Add(referenceEditor);
    Button("撤销最近基线批次",UndoAngleSelection);
    Button("引用上一帧端点",SuggestPreviousAngle);
    Button("清除当前框角度标注",ClearMeasurement);
    BuildMeasurementEditor();
    actions.Children.Add(measurementEditor);
    var edits=new WrapPanel();
    AddTool(edits,"撤销角度编辑",()=>UndoMeasurement(false));
    AddTool(edits,"重做角度编辑",()=>UndoMeasurement(true));
    AddTool(edits,"确认角度结果",()=>ReviewMeasurement("confirmed"));
    AddTool(edits,"退回角度结果",()=>ReviewMeasurement("rejected"));
    actions.Children.Add(edits);
    foreach(CheckBox check in new[]{showBaseline,showAngleRoi,showMeasured,showAngleText}){
     check.Checked+=(s,e)=>Redraw();check.Unchecked+=(s,e)=>Redraw();actions.Children.Add(check);
    }
    angleFilter.ItemsSource=new[]{"全部角度状态","已关联基线","未关联基线","已测角的框","尚未标注角度的框","不可测","部分可见","角度待复核","不适用"};
    angleFilter.SelectedIndex=0;
    angleFilter.SelectionChanged+=(s,e)=>ChangeFrameFilter();
    Field("角度审核筛选",angleFilter);
    actions.Children.Add(angleReadout);
   });
   canvas.LostMouseCapture+=(s,e)=>angleDrag=-1;
  }
  void BuildReferenceEditor(){
   referenceEditor.Children.Add(new TextBlock{Text="基线名称"});referenceEditor.Children.Add(baselineName);
   referenceEditor.Children.Add(new TextBlock{Text="测量区域名称"});referenceEditor.Children.Add(baselineRegion);
   var buttons=new WrapPanel();
   AddTool(buttons,"在本帧选取参考 L/R",StartReferencePoints);
   AddTool(buttons,"添加或更新本帧样本",AddReferenceSample);
   AddTool(buttons,"框选测量区域",StartAngleRoi);
   AddTool(buttons,"确认此视频及分辨率兼容",ConfirmAngleSource);
   referenceEditor.Children.Add(buttons);
   referenceEditor.Children.Add(sampleList);
   var save=new WrapPanel();
   AddTool(save,"定位样本",LocateReferenceSample);
   AddTool(save,"移除选中样本",RemoveReferenceSample);
   AddTool(save,"保存基线",SaveReference);
   AddTool(save,"退出基线设置",()=>{if(!referenceDraft||MessageBox.Show(this,"放弃当前基线草稿？","退出基线设置",MessageBoxButton.OKCancel)==MessageBoxResult.OK){EndBaselineDraft();Redraw();}});
   referenceEditor.Children.Add(save);
  }
  void BuildMeasurementEditor(){
   measurementStatus.ItemsSource=new[]{"两点可见","仅一点可见","不可测","不适用"};measurementStatus.SelectedIndex=0;
   measurementStatus.SelectionChanged+=(s,e)=>{if(angleTool!=AngleTool.Box||angleUpdating)return;if(measurementStatus.SelectedIndex>=2){draftLeft=draftRight=null;pointToReplace=-1;}Redraw();};
   measurementReason.ItemsSource=new[]{"遮挡","运动拖影","过曝或反光","光照不足","未进入测量区域","其他"};
   measurementEditor.Children.Add(measurementStatus);measurementEditor.Children.Add(measurementReason);
   var buttons=new WrapPanel();
   AddTool(buttons,"选取 L",()=>SelectEndpoint(0));
   AddTool(buttons,"选取 R",()=>SelectEndpoint(1));
   AddTool(buttons,"重选两端点",()=>{draftLeft=draftRight=null;pointToReplace=-1;measurementStatus.SelectedIndex=0;Redraw();});
   AddTool(buttons,"保存角度标注",SaveMeasurement);
   AddTool(buttons,"取消本次编辑",()=>{ResetAngleTool();Redraw();});
   measurementEditor.Children.Add(buttons);
  }
  void RefreshAngleCatalog(string selectedKey=null){
   string key=selectedKey??Angles.Key(angleBaselines.SelectedItem as AngleBaseline);
   angleCatalog=store.AngleCatalog().OrderBy(b=>b.name).ThenByDescending(b=>b.baseline_version).ToArray();
   angleVersions=angleCatalog.ToDictionary(Angles.Key);
   angleBaselines.ItemTemplate=BaselineTemplate();
   angleBaselines.ItemsSource=angleCatalog;
   angleBaselines.SelectedItem=angleCatalog.FirstOrDefault(b=>Angles.Key(b)==key)??angleCatalog.FirstOrDefault(b=>!b.archived);
   UpdateBaselineInfo();
  }
  DataTemplate BaselineTemplate(){
   var template=new DataTemplate(typeof(AngleBaseline));
   var text=new FrameworkElementFactory(typeof(TextBlock));
   var binding=new System.Windows.Data.MultiBinding{StringFormat="{0} · v{1}"};
   binding.Bindings.Add(new System.Windows.Data.Binding("name"));
   binding.Bindings.Add(new System.Windows.Data.Binding("baseline_version"));
   text.SetBinding(TextBlock.TextProperty,binding);
   template.VisualTree=text;
   return template;
  }
  AngleBaseline SelectedAngleBaseline(){
   Require();var b=angleBaselines.SelectedItem as AngleBaseline;
   if(b==null)throw new InvalidOperationException("请选择角度基线");
   return b;
  }
  void UpdateBaselineInfo(){
   var b=angleBaselines.SelectedItem as AngleBaseline;
   if(b==null){baselineInfo.Text="";return;}
   var videoNames=b.sources.Select(source=>store.Find(source.video_id).Text("original_name")+" "+source.width+"×"+source.height);
   baselineInfo.Text=(b.archived?"已归档 · ":angleCatalog.Any(v=>v.baseline_id==b.baseline_id&&v.baseline_version>b.baseline_version)?"历史版本 · ":"")+
    b.region_name+" · "+FormatAngle(b.reference_angle_deg)+" · "+b.samples.Length+" 个样本"+(b.samples.Length==1?"（临时基线）":"")+
    " · MAD "+FormatAngle(b.median_absolute_deviation_deg);
   baselineInfo.ToolTip=store.Find(b.camera_id).Text("name")+" · "+String.Join("、",videoNames)+"\nROI "+String.Join(", ",b.roi)+
    "\n"+String.Join(" · ",b.samples.Select(sample=>FormatAngle(sample.angle_deg)));
  }
  void BeginBaseline(bool update){
   RequireFrame();
   if(referenceDraft)throw new InvalidOperationException("请先保存或退出当前基线设置");
   if(!DiscardDraft(false))return;
   var old=update?SelectedAngleBaseline():null;
   referenceDraft=true;versionDraft=Angles.Key(old);
   baselineName.Text=old==null?"":old.name;
   baselineRegion.Text=old==null?"测量带":old.region_name;
   if(old!=null){referenceSamples.AddRange(old.samples);verifiedSources.AddRange(old.sources);draftRoi=(double[])old.roi.Clone();}
   referenceEditor.Visibility=Visibility.Visible;UpdateReferenceSamples();
   if(old==null)StartReferencePoints();else Redraw();
  }
  void EndBaselineDraft(){
   referenceDraft=false;versionDraft=null;referenceSamples.Clear();verifiedSources.Clear();draftRoi=null;
   referenceEditor.Visibility=Visibility.Collapsed;ResetAngleTool();
  }
  bool CanLeaveAngleProject(){
   return (!referenceDraft||MessageBox.Show(this,"基线草稿尚未保存。放弃草稿并继续？","未保存的角度基线",MessageBoxButton.OKCancel,MessageBoxImage.Question)==MessageBoxResult.OK)&&DiscardMonitorSettings();
  }
  void StartReferencePoints(){
   RequireFrame();if(!referenceDraft)return;
   ResetAngleTool();angleTool=AngleTool.Reference;
   var prior=referenceSamples.FirstOrDefault(sample=>sample.frame_id==frame.id);
   if(prior!=null){draftLeft=prior.left_point;draftRight=prior.right_point;}
   Redraw();
  }
  void AddReferenceSample(){
   RequireFrame();
   if(angleTool!=AngleTool.Reference)throw new InvalidOperationException("请先在本帧选取参考 L/R");
   var sample=store.SampleAngle(frame.id,draftLeft,draftRight);
   var anchor=referenceSamples.FirstOrDefault();
   if(anchor!=null)RequireCompatibleReference(anchor,frame);
   int index=referenceSamples.FindIndex(s=>s.frame_id==sample.frame_id);
   if(index>=0)referenceSamples[index]=sample;else referenceSamples.Add(sample);
   if(draftRoi==null)draftRoi=new[]{0.0,0,sample.width,sample.height};
   ResetAngleTool();UpdateReferenceSamples();Redraw();
  }
  void RequireCompatibleReference(AngleSample anchor,Entity target){
   var source=store.Find(anchor.video_id);
   var video=store.Find(target.Text("video_id"));
   if(source.Text("camera_id")!=video.Text("camera_id")||!Angles.SameAspect(anchor.width,anchor.height,(int)target.Number("width"),(int)target.Number("height"))||
    !Angles.EquivalentAperture(anchor.geometry_key,anchor.width,Angles.GeometryKey(target),(int)target.Number("width")))
    throw new InvalidOperationException("当前图片与参考样本的机位或几何不一致");
   if(!IsVerifiedReference(target))throw new InvalidOperationException("请先对照测量区域，并确认此视频及分辨率兼容");
  }
  bool IsVerifiedReference(Entity target){
   string geometry=Angles.GeometryKey(target);
   return verifiedSources.Any(s=>s.video_id==target.Text("video_id")&&s.width==target.Number("width")&&s.height==target.Number("height")&&s.geometry_key==geometry)||
    referenceSamples.Any(s=>s.video_id==target.Text("video_id")&&s.width==target.Number("width")&&s.height==target.Number("height")&&s.geometry_key==geometry);
  }
  void ConfirmAngleSource(){
   RequireFrame();
   var a=referenceSamples.FirstOrDefault();
   if(a==null)throw new InvalidOperationException("请先添加参考样本");
   if(IsVerifiedReference(frame))return;
   if(store.Find(a.video_id).Text("camera_id")!=store.Find(frame.Text("video_id")).Text("camera_id")||
    !Angles.SameAspect(a.width,a.height,(int)frame.Number("width"),(int)frame.Number("height"))||
    !Angles.EquivalentAperture(a.geometry_key,a.width,Angles.GeometryKey(frame),(int)frame.Number("width")))
    throw new InvalidOperationException("当前来源的机位、画面比例或几何不兼容");
   if(MessageBox.Show(this,"请在原图上核对 ROI、固定设备特征、裁切和旋转。仅当当前视频及分辨率与参考样本同机位、同几何、同测量区域，且画面只可能等比缩放时确认。","确认视频几何",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
   verifiedSources.Add(new AngleSource{video_id=frame.Text("video_id"),width=(int)frame.Number("width"),height=(int)frame.Number("height"),geometry_key=Angles.GeometryKey(frame)});
   Redraw();
  }
  void UpdateReferenceSamples(){
   sampleList.ItemsSource=referenceSamples.Select(sample=>{
    var sourceFrame=orderedFrames.FirstOrDefault(f=>f.id==sample.frame_id);
    return new Choice{Id=sample.frame_id,Name=store.Find(sample.video_id).Text("original_name")+" · "+
     (sourceFrame==null?"仅存历史坐标":(sourceFrame.Number("pts_us")/1000000).ToString("F3")+" s")+" · "+FormatAngle(sample.angle_deg)};
   }).ToArray();
   sampleList.SelectedIndex=sampleList.Items.Count-1;
  }
  void RemoveReferenceSample(){
   if(sampleList.SelectedIndex<0)return;
   var previous=referenceSamples[0];
   referenceSamples.RemoveAt(sampleList.SelectedIndex);
   if(referenceSamples.Count==0){draftRoi=null;verifiedSources.Clear();}
   else if(referenceSamples[0]!=previous)draftRoi=Angles.ScalePoint(draftRoi,(double)referenceSamples[0].width/previous.width);
   UpdateReferenceSamples();Redraw();
  }
  void LocateReferenceSample(){
   var choice=sampleList.SelectedItem as Choice;
   if(choice==null)return;
   var row=visibleFrames.FirstOrDefault(f=>f.Id==choice.Id);
   if(row==null)throw new InvalidOperationException("参考样本不在当前筛选列表中");
   frames.SelectedItem=row;frames.ScrollIntoView(row);
  }
  void StartAngleRoi(){
   RequireFrame();if(referenceSamples.Count==0)throw new InvalidOperationException("请先添加参考样本");
   RequireCompatibleReference(referenceSamples[0],frame);
   ResetAngleTool();angleTool=AngleTool.Roi;Redraw();
  }
  void SaveReference(){
   Require();if(!referenceDraft)return;
   if(angleTool==AngleTool.Roi||angleTool==AngleTool.Reference&&draftLeft!=null)
    throw new InvalidOperationException("请先完成当前测量区域或添加当前参考样本");
   string name=baselineName.Text.Trim(),region=baselineRegion.Text.Trim(),who=actor.Text,key=versionDraft;
   var samples=referenceSamples.ToArray();var sources=verifiedSources.ToArray();var roi=draftRoi;
   Run("保存角度基线",()=>store.SaveAngleBaseline(key,name,region,roi,samples,sources,who),b=>{
    EndBaselineDraft();RefreshAngleCatalog(Angles.Key(b));Redraw();
   });
  }
  void RenameSelectedBaseline(){
   var b=SelectedAngleBaseline();var input=Text(b.name);
   var panel=new StackPanel{Margin=new Thickness(16)};panel.Children.Add(input);
   var ok=new Button{Content="保存",IsDefault=true,Margin=new Thickness(0,8,0,0)};
   panel.Children.Add(ok);
   var dialog=new Window{Title="重命名角度基线",Owner=this,Width=375,SizeToContent=SizeToContent.Height,Content=panel,WindowStartupLocation=WindowStartupLocation.CenterOwner};
   ok.Click+=(s,e)=>dialog.DialogResult=true;
   if(dialog.ShowDialog()!=true)return;
   string key=Angles.Key(b),name=input.Text.Trim(),who=actor.Text;
   Run("重命名角度基线",()=>{store.RenameAngleBaseline(key,name,who);return key;},saved=>{RefreshAngleCatalog(saved);Redraw();});
  }
  void ArchiveSelectedBaseline(){
   var b=SelectedAngleBaseline();
   if(MessageBox.Show(this,"归档后，此基线将停止用于新批次，已有引用和历史结果将保留。","归档角度基线",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
   string key=Angles.Key(b),who=actor.Text;
   Run("归档角度基线",()=>{store.ArchiveAngleBaseline(key,who);return key;},saved=>{RefreshAngleCatalog(saved);Redraw();});
  }
  void PreviewAngleSelection(){
   var b=SelectedAngleBaseline();var ids=frames.Ids.ToArray();
   if(ids.Length==0)throw new InvalidOperationException("请在图片列表中选择要应用基线的图片");
   if(AngleHasFrameDraft||polygon.Count>0||start.HasValue)throw new InvalidOperationException("请先完成或取消当前画布编辑");
   string who=actor.Text,key=Angles.Key(b);
   // Run releases the UI after its completion callback. Schedule confirmation on the next dispatcher turn.
   Run("检查角度基线批次",()=>store.PreviewAngleBatch(key,ids),p=>{
    extractionSummary="已检查 "+p.selected+" 张。";
    Dispatcher.BeginInvoke(new Action(()=>Guard(()=>ConfirmAngleSelection(b,p,who))));
   });
  }
  void ConfirmAngleSelection(AngleBaseline b,AngleBatchPreview p,string who){
   string message=b.name+" · v"+b.baseline_version+
    "\n\n选中："+p.selected+"\n兼容："+p.compatible+"\n尚未配置基线："+p.unbound+
    "\n相同基线："+p.same+"\n将替换基线："+p.replaced+"\n不兼容或未确认："+(p.selected-p.compatible)+
    "\n存在实测角度："+p.measured;
   foreach(var reason in p.skipped)message+="\n  "+reason.Key+"："+reason.Value;
   int changed=p.compatible-p.same;
   if(changed==0){MessageBox.Show(this,message,"角度基线应用预览");return;}
   message+="\n\n将更新 "+changed+" 张图片的关联。受影响的已有角度进入待复核。";
   if(MessageBox.Show(this,message,"角度基线应用预览",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
   Run("批量应用角度基线",()=>store.ApplyAngleBatch(p,who),undo=>{
    angleBatchUndo=undo;AfterAngleChange();extractionSummary="已更新 "+changed+" 张，跳过 "+(p.selected-p.compatible)+" 张。";
   });
  }
  void UndoAngleSelection(){
   Require();
   if(AngleHasFrameDraft||reviewEdited||polygon.Count>0||start.HasValue)throw new InvalidOperationException("请先处理当前草稿");
   var undo=angleBatchUndo;string who=actor.Text;
   Run("撤销最近基线批次",()=>{store.UndoAngleBatch(undo,who);return true;},_=>{angleBatchUndo=null;AfterAngleChange();});
  }
  void AfterAngleChange(){
   if(angleFilter.SelectedIndex>0&&!reviewEdited){
    string current=frame==null?null:frame.id,geometry=selected;
    ApplyFrameFilter();
    if(frame!=null&&frame.id==current&&Shapes().Any(x=>x.id==geometry)){selected=geometry;UpdateGeometryList();}
   }
   Redraw();
  }

  Entity SelectedAngleBox(){
   RequireFrame();
   var box=Shapes().FirstOrDefault(s=>s.id==selected&&s.kind=="Annotation"&&s.Text("shape")=="box");
   if(box==null)throw new InvalidOperationException("请先选中普通矩形框");
   return box;
  }
  void BeginMeasurement(){
   var box=SelectedAngleBox();
   if(!DiscardDraft(false))return;
   OpenMeasurement(box.id,Angles.Measurement(box),false);
  }
  void OpenMeasurement(string box,AngleMeasurement measurement,bool suggestion){
   ResetAngleTool();angleTool=AngleTool.Box;angleBoxId=box;angleSuggestion=suggestion;angleUpdating=true;
   geometries.IsEnabled=false;
   draftLeft=measurement==null?null:measurement.left_point;draftRight=measurement==null?null:measurement.right_point;
   measurementStatus.SelectedIndex=measurement==null?0:Math.Max(0,Array.IndexOf(AngleStatuses,measurement.status));
   measurementReason.Text=measurement==null?"":measurement.reason??"";
   angleUpdating=false;measurementEditor.Visibility=Visibility.Visible;Redraw();measurementEditor.BringIntoView();
  }
  void SelectEndpoint(int index){
   if(angleTool!=AngleTool.Box)return;
   if(measurementStatus.SelectedIndex>=2)measurementStatus.SelectedIndex=0;
   pointToReplace=index;
   if(measurementStatus.SelectedIndex==1){if(index==0)draftRight=null;else draftLeft=null;}
   Redraw();
  }
  void SuggestPreviousAngle(){
   var box=SelectedAngleBox();
   if(!DiscardDraft(false))return;
   var candidates=store.PreviousAngles(box.id);
   if(candidates.Length==0)throw new InvalidOperationException("相邻上一抽帧没有落在当前框内的兼容端点");
   AngleMeasurement chosen=candidates[0];
   if(candidates.Length>1){
    var list=new ComboBox{ItemsSource=candidates.Select((m,i)=>(i+1)+" · "+FormatAngle(m.measured_angle_deg)+" · L "+PointText(m.left_point)+" · R "+PointText(m.right_point)).ToArray(),SelectedIndex=0};
    var panel=new StackPanel{Margin=new Thickness(16)};panel.Children.Add(list);
    var ok=new Button{Content="使用选中建议",IsDefault=true,Margin=new Thickness(0,8,0,0)};panel.Children.Add(ok);
    var dialog=new Window{Title="选择上一帧的检测框",Owner=this,Width=420,SizeToContent=SizeToContent.Height,Content=panel,WindowStartupLocation=WindowStartupLocation.CenterOwner};
    ok.Click+=(s,e)=>dialog.DialogResult=true;
    if(dialog.ShowDialog()!=true)return;
    chosen=candidates[list.SelectedIndex];
   }
   OpenMeasurement(box.id,chosen,true);
  }
  static string PointText(double[] point){return point==null?"—":point[0].ToString("F1")+", "+point[1].ToString("F1");}
  void SaveMeasurement(){
   if(angleTool!=AngleTool.Box)return;
   var box=SelectedAngleBox();
   if(box.id!=angleBoxId)throw new InvalidOperationException("当前选框已变化");
   var before=Angles.Measurement(box);string who=actor.Text,state=AngleStatuses[measurementStatus.SelectedIndex],reason=measurementReason.Text.Trim();
   var left=draftLeft;var right=draftRight;
   Run("保存框内角度标注",()=>store.SetAngle(box.id,left,right,state,reason,who),after=>{
    RecordAngleEdit(box.id,before,after);ResetAngleTool();AfterAngleChange();
   });
  }
  void ClearMeasurement(){
   var box=SelectedAngleBox();var before=Angles.Measurement(box);
   if(before==null){ResetAngleTool();Redraw();return;}
   if(MessageBox.Show(this,"清除当前框的角度记录？","清除角度标注",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
   string who=actor.Text;
   Run("清除框内角度标注",()=>{store.RestoreAngle(box.id,before,null,who);return true;},_=>{
    RecordAngleEdit(box.id,before,null);ResetAngleTool();AfterAngleChange();
   });
  }
  static Stack<AngleEdit> EditStack(Dictionary<string,Stack<AngleEdit>> stacks,string id){
   Stack<AngleEdit> stack;
   if(!stacks.TryGetValue(id,out stack)){stack=new Stack<AngleEdit>();stacks.Add(id,stack);}
   return stack;
  }
  void RecordAngleEdit(string id,AngleMeasurement before,AngleMeasurement after){
   if(Codec.Json(before)==Codec.Json(after))return;
   EditStack(angleUndo,id).Push(new AngleEdit{Before=before,After=after});EditStack(angleRedo,id).Clear();
  }
  void UndoMeasurement(bool redo){
   var box=SelectedAngleBox();
   if(AngleHasFrameDraft)throw new InvalidOperationException("请先完成或取消当前角度编辑");
   var stack=EditStack(redo?angleRedo:angleUndo,box.id);
   if(stack.Count==0)throw new InvalidOperationException(redo?"没有可重做的角度编辑":"没有可撤销的角度编辑");
   var edit=stack.Peek();string who=actor.Text;
   Run(redo?"重做角度编辑":"撤销角度编辑",()=>{
    store.RestoreAngle(box.id,redo?edit.Before:edit.After,redo?edit.After:edit.Before,who);return true;
   },_=>{stack.Pop();EditStack(redo?angleUndo:angleRedo,box.id).Push(edit);AfterAngleChange();});
  }
  void ReviewMeasurement(string review){
   var box=SelectedAngleBox();var before=Angles.Measurement(box);
   if(AngleHasFrameDraft)throw new InvalidOperationException("请先完成或取消当前角度编辑");
   string who=actor.Text;
   Run("保存角度审核",()=>{store.ReviewAngle(box.id,review,who);return Angles.Measurement(box);},
    after=>{RecordAngleEdit(box.id,before,after);AfterAngleChange();});
  }

  bool AngleHasFrameDraft{get{return angleTool==AngleTool.Box||draftLeft!=null||draftRight!=null;}}
  void ResetAngleTool(){
   angleTool=AngleTool.None;angleBoxId=null;angleSuggestion=false;draftLeft=draftRight=null;
   angleDrag=pointToReplace=-1;
   if(canvas.IsMouseCaptured&&!start.HasValue)canvas.ReleaseMouseCapture();
   measurementEditor.Visibility=Visibility.Collapsed;
   geometries.IsEnabled=true;
  }
  bool AngleFrameMatches(Entity target){
   int filter=angleFilter.SelectedIndex;
   if(filter<=0)return true;
   if(filter==1||filter==2)return target.data.ContainsKey(Angles.BindingKey)==(filter==1);
   List<Entity> entities;
   if(!shapeIndex.TryGetValue(target.id,out entities))return false;
   return entities.Where(e=>e.kind=="Annotation"&&e.Text("shape")=="box"&&e.Text("deleted")!="True").Select(Angles.Measurement)
    .Any(m=>filter==4?(m==null||m.status=="not_annotated"):m!=null&&(filter==7?m.review_status=="pending":
     m.status==(filter==3?"measured":filter==5?"unmeasurable":filter==6?"partial_visible":"not_applicable")));
  }
  double[] AnglePointer(Point p){
   return new[]{Math.Max(0,Math.Min(frame.Number("width")-1,p.X/Scale())),Math.Max(0,Math.Min(frame.Number("height")-1,p.Y/Scale()))};
  }
  bool HandleAngleDown(Point display){
   if(angleTool==AngleTool.None)return false;
   var point=AnglePointer(display);
   if(angleTool==AngleTool.Roi){
    if(draftLeft==null){draftLeft=point;Redraw();return true;}
    double scale=referenceSamples[0].width/frame.Number("width");
    if(Math.Abs(draftLeft[0]-point[0])<1||Math.Abs(draftLeft[1]-point[1])<1)return true;
    draftRoi=Angles.ScalePoint(new[]{Math.Min(draftLeft[0],point[0]),Math.Min(draftLeft[1],point[1]),Math.Max(draftLeft[0],point[0]),Math.Max(draftLeft[1],point[1])},scale);
    ResetAngleTool();Redraw();return true;
   }
   if(angleTool==AngleTool.Box&&measurementStatus.SelectedIndex>=2)return true;
   if(pointToReplace<0){
    if(NearAnglePoint(point,draftLeft))angleDrag=0;
    else if(NearAnglePoint(point,draftRight))angleDrag=1;
    if(angleDrag>=0){canvas.CaptureMouse();return true;}
   }
   if(angleTool==AngleTool.Box&&!Angles.InRect(point,Points(store.Find(angleBoxId)))){
    status.Text="请在当前矩形框内选择端点。";return true;
   }
   if(pointToReplace==0||pointToReplace<0&&draftLeft==null)draftLeft=point;
   else if(pointToReplace==1||draftRight==null&&!(angleTool==AngleTool.Box&&measurementStatus.SelectedIndex==1))draftRight=point;
   pointToReplace=-1;Redraw();return true;
  }
  bool NearAnglePoint(double[] a,double[] b){
   return b!=null&&(new Point(a[0]-b[0],a[1]-b[1])-new Point()).Length*Scale()*viewportZoom<=10;
  }
  bool HandleAngleMove(Point p){
   if(angleTool==AngleTool.None)return false;
   if(angleDrag<0)return true;
   var point=AnglePointer(p);
   if(angleTool==AngleTool.Box&&!Angles.InRect(point,Points(store.Find(angleBoxId))))return true;
   if(angleDrag==0)draftLeft=point;else draftRight=point;
   Redraw();return true;
  }
  bool HandleAngleUp(Point p){
   if(angleTool==AngleTool.None)return false;
   if(angleDrag>=0){HandleAngleMove(p);angleDrag=-1;canvas.ReleaseMouseCapture();}
   return true;
  }
  AngleBaseline VisibleAngleBaseline(){
   var binding=Angles.Binding(frame);AngleBaseline b;
   return binding!=null&&angleVersions.TryGetValue(Angles.Key(binding),out b)?b:null;
  }
  static string FormatAngle(double? value){
   return value.HasValue?value.Value.ToString("+0.00;-0.00;0.00",CultureInfo.InvariantCulture)+"°":"—";
  }
  void DrawAngleOverlays(double scale){
   if(store==null||frame==null||busy)return;
   var baseline=VisibleAngleBaseline();
   var anchor=referenceDraft?referenceSamples.FirstOrDefault():null;
   bool previewRoi=anchor!=null&&store.Find(anchor.video_id).Text("camera_id")==store.Find(frame.Text("video_id")).Text("camera_id")&&
    Angles.SameAspect(anchor.width,anchor.height,(int)frame.Number("width"),(int)frame.Number("height"));
   if(previewRoi&&showAngleRoi.IsChecked==true)DrawAngleRoi(draftRoi,scale*frame.Number("width")/anchor.width);
   else if(baseline!=null&&showAngleRoi.IsChecked==true)DrawAngleRoi(baseline.roi,scale*frame.Number("width")/baseline.width);
   if(baseline!=null&&showBaseline.IsChecked==true&&angleTool!=AngleTool.Reference){
    var reference=baseline.samples.OrderBy(s=>Math.Abs(Angles.Delta(s.angle_deg,baseline.reference_angle_deg))).First();
    double size=frame.Number("width")/reference.width;
    // Keep the representative midpoint and span, drawing the actual circular-median inclination.
    double x=(reference.left_point[0]+reference.right_point[0])/2,y=(reference.left_point[1]+reference.right_point[1])/2;
    double dx=(reference.right_point[0]-reference.left_point[0])/2,dy=Math.Tan(baseline.reference_angle_deg*Math.PI/180)*dx;
    DrawAngleLine(new[]{x-dx,y-dy},new[]{x+dx,y+dy},scale*size,Brushes.Yellow,true);
   }
   var boxes=Shapes().Where(e=>e.kind=="Annotation"&&e.Text("shape")=="box").ToArray();
   var selectedBox=boxes.FirstOrDefault(e=>e.id==selected);
   foreach(var box in boxes){
    var m=Angles.Measurement(box);
    if(m==null||angleTool==AngleTool.Box&&box.id==angleBoxId)continue;
    if(showMeasured.IsChecked==true)DrawAngleLine(m.left_point,m.right_point,scale,Brushes.SpringGreen,false);
   }
   if(angleTool==AngleTool.Box||angleTool==AngleTool.Reference)
    DrawAngleLine(draftLeft,draftRight,scale,angleSuggestion?Brushes.DeepSkyBlue:angleTool==AngleTool.Reference?Brushes.Yellow:Brushes.SpringGreen,angleSuggestion||angleTool==AngleTool.Reference);
   if(angleTool==AngleTool.Roi&&draftLeft!=null)DrawAnglePoint(draftLeft,scale,Brushes.Yellow,"ROI");
   UpdateAngleReadout(baseline,selectedBox,scale);
  }
  void DrawAngleRoi(double[] roi,double scale){
   var rect=new Rectangle{Stroke=Brushes.Gold,Fill=new SolidColorBrush(System.Windows.Media.Color.FromArgb(28,255,215,0)),StrokeThickness=1,
    StrokeDashArray=new DoubleCollection{3,3},Width=(roi[2]-roi[0])*scale,Height=(roi[3]-roi[1])*scale,IsHitTestVisible=false};
   PlaceAngleElement(rect,roi[0]*scale,roi[1]*scale);
  }
  void DrawAngleLine(double[] left,double[] right,double scale,Brush color,bool dashed){
   if(left!=null&&right!=null){
    var line=new Line{X1=left[0]*scale,Y1=left[1]*scale,X2=right[0]*scale,Y2=right[1]*scale,Stroke=color,StrokeThickness=2,IsHitTestVisible=false};
    if(dashed)line.StrokeDashArray=new DoubleCollection{4,3};
    canvas.Children.Add(line);
   }
   if(left!=null)DrawAnglePoint(left,scale,color,"L");
   if(right!=null)DrawAnglePoint(right,scale,color,"R");
  }
  void DrawAnglePoint(double[] point,double scale,Brush color,string label){
   double x=point[0]*scale,y=point[1]*scale;
   PlaceAngleElement(new Ellipse{Width=8,Height=8,Stroke=Brushes.Black,Fill=color,IsHitTestVisible=false},x-4,y-4);
   PlaceAngleElement(new TextBlock{Text=label,FontWeight=FontWeights.Bold,Foreground=color,Background=Brushes.Black,IsHitTestVisible=false},x+5,y-17);
  }
  void PlaceAngleElement(UIElement element,double x,double y){Canvas.SetLeft(element,x);Canvas.SetTop(element,y);canvas.Children.Add(element);}
  void UpdateAngleReadout(AngleBaseline baseline,Entity box,double scale){
   var m=Angles.Measurement(box);
   bool editing=angleTool==AngleTool.Box||angleTool==AngleTool.Reference;
   double? reference=baseline==null?(double?)null:baseline.reference_angle_deg;
   double? theta=editing?Angles.Calculate(draftLeft,draftRight,frame.Number("width"),frame.Number("height")):m==null?null:m.measured_angle_deg;
   double? delta=theta.HasValue&&reference.HasValue?Angles.Delta(theta.Value,reference.Value):(double?)null;
   if(angleTool==AngleTool.Reference){
    angleInstructions.Text="按 L、R 顺序点击正常连接点。可拖动端点，添加当前样本后切换图片。";
    angleReadout.Text="参考样本 "+FormatAngle(theta)+" · 已添加 "+referenceSamples.Count+" 个（建议使用三个独立样本）";return;
   }
   if(angleTool==AngleTool.Roi){angleInstructions.Text="点击矩形测量区域的两个对角。";angleReadout.Text="";return;}
   var left=editing?draftLeft:m==null?null:m.left_point;var right=editing?draftRight:m==null?null:m.right_point;
   bool outside=box!=null&&(!Angles.InRect(left,Points(box))||!Angles.InRect(right,Points(box)));
   angleInstructions.Text=angleSuggestion?"上一帧建议 · 保存后成为正式标注。":editing?"按 L、R 顺序点击或拖动端点，完成后保存。":
    referenceDraft?"可切换图片后添加参考样本。":"";
   if(box==null){angleReadout.Text=baseline==null?"":baseline.name+" · "+FormatAngle(reference);return;}
   string state=editing?AngleStatuses[measurementStatus.SelectedIndex]:m==null?"not_annotated":m.status+" · "+m.review_status;
   string readout="基准 "+FormatAngle(reference)+"   实测 "+FormatAngle(theta)+"   偏差 "+FormatAngle(delta)+"\n"+
    (left==null?"L 不可见":"L 可见")+" · "+(right==null?"R 不可见":"R 可见")+" · "+state+(outside?"\n端点超出矩形框，请检查。":"");
   angleReadout.Text=showAngleText.IsChecked==true||outside?readout:"";
   if(showAngleText.IsChecked==true&&(editing||m!=null||baseline!=null)||outside){
    var p=Points(box);
    PlaceAngleElement(new TextBlock{Text=readout,Foreground=Brushes.White,Background=new SolidColorBrush(System.Windows.Media.Color.FromArgb(210,25,43,62)),
     Padding=new Thickness(4),IsHitTestVisible=false,FontSize=12},p[0]*scale,Math.Max(0,p[1]*scale-34));
   }
  }
 }
}
