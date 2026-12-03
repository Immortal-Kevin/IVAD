using System;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

internal sealed partial class TrainerForm
{
    private WorkerJob fieldJob;
    private readonly Label fieldStatus = Views.Single("等待连接");
    private static bool ReadBaseline(string text, out double value)
    {
        return Double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && value >= -90 && value <= 90;
    }

    private Control FieldPage()
    {
        fieldJob = new WorkerJob(this);
        var left = Views.ScrollBody();
        var right = Views.ScrollBody();
        var url = new TextBox { Dock=DockStyle.Fill, UseSystemPasswordChar=true, AccessibleName="现场直连流地址" };
        var angle = new TextBox { Dock=DockStyle.Fill, AccessibleName="现场正常基线角" };
        var device = Views.Choice("现场设备", DeviceLabels);
        var conf = Views.Number("现场置信度", .01m, 1, .25m, .05m, 2);
        var size = Views.Number("现场输入尺寸", 64, 2048, 640, 32);
        var choose = Views.Button("选择");
        var weightPath = new PathView("YOLO11n-Pose 权重",tooltips,choose);
        var record = new CheckBox { Text="保存现场原画 MP4，供后续标注", AutoSize=true };
        var start = Views.Button("连接并验证",true);
        var stop = Views.Button("停止");
        var image = Picture("现场检测画面");
        var stats = Views.Single("");
        PointF? firstEndpoint=null;
        image.MouseClick += delegate(object sender, MouseEventArgs click) {
            if (image.Image==null || fieldJob.Active || click.Button!=MouseButtons.Left) return;
            float scale=Math.Min((float)image.ClientSize.Width/image.Image.Width,(float)image.ClientSize.Height/image.Image.Height);
            if(scale<=0)return;
            float x=(click.X-(image.ClientSize.Width-image.Image.Width*scale)/2)/scale;
            float y=(click.Y-(image.ClientSize.Height-image.Image.Height*scale)/2)/scale;
            if(x<0 || y<0 || x>=image.Image.Width || y>=image.Image.Height)return;
            if(!firstEndpoint.HasValue){
                firstEndpoint=new PointF(x,y);
                SetStatus(fieldStatus,"已选左端，请点同一根正常刮板的右端",Views.Blue);
                return;
            }
            PointF a=firstEndpoint.Value;
            firstEndpoint=null;
            if(x<=a.X+2){SetStatus(fieldStatus,"请从左向右重选两端",Views.Error);return;}
            angle.Text=(Math.Atan2(y-a.Y,x-a.X)*180/Math.PI).ToString("0.000",CultureInfo.InvariantCulture);
            SetStatus(fieldStatus,"已设置正常基线角，重新连接后生效",Views.Good);
        };
        url.TextChanged += delegate {
            firstEndpoint=null; angle.Clear();
            if(image.Image!=null){var old=image.Image;image.Image=null;old.Dispose();}
        };
        string explicitWeight = null;
        device.SelectedIndex=0;
        stop.Enabled=false;
        Views.Field(left,"直接播放地址",url);
        Views.Row(left,Views.Text("RTSP / RTMP / HTTP(S)，含 HLS 和 MJPEG",9),36);
        Views.Field(left,"YOLO11n-Pose 权重",weightPath);
        weightPath.ShowPath(null,"沿用项目的视频验证权重");
        Views.Field(left,"推理设备",device);
        Views.Field(left,"输入尺寸",size);
        Views.Field(left,"置信度",conf);
        Views.Field(left,"现场正常基线角（°）",angle);
        Views.Row(left,Views.Text("留空可先预览。停止后，在画面依次点正常刮板左右两端，再连接即可报警。",9),48);
        Views.Row(left,record,36);
        Views.Row(left,Views.Actions(start,stop),46);
        Views.Row(right,fieldStatus,42);
        Views.Row(right,stats,44);
        Views.Row(right,image,-1);
        choose.Click += delegate {
            string p=Pick("选择现场 YOLO11n-Pose 权重","模型 (*.pt)|*.pt");
            if(p!=null){explicitWeight=p;weightPath.ShowPath(p);}
        };
        stop.Click += delegate { Stop(fieldJob,fieldStatus); };
        start.Click += delegate {
            if(fieldJob.Active)return;
            string weight=explicitWeight ?? (Key(Models,videoModel)=="pose11" ? SelectedVideoWeights() : Artifact(Project,"pose11"));
            Uri uri;
            string endpoint=url.Text.Trim();
            if(!Uri.TryCreate(endpoint,UriKind.Absolute,out uri) || String.IsNullOrEmpty(uri.Host) ||
                Array.IndexOf(new[]{"rtsp","rtsps","rtmp","rtmps","http","https"},uri.Scheme)<0)
            { SetStatus(fieldStatus,"请输入现场摄像头或网关的直接播放地址",Views.Error);return; }
            if(!File.Exists(weight)){SetStatus(fieldStatus,"请选择可用的 YOLO11n-Pose 权重",Views.Error);return;}
            double baseline=0;
            if(angle.Text.Trim()!="" && !ReadBaseline(angle.Text,out baseline))
            {SetStatus(fieldStatus,"基线角须为 -90 至 90 度，留空仅预览",Views.Error);return;}
            string folder=Path.Combine(Path.GetTempPath(),"ivad-field-"+Guid.NewGuid().ToString("N"));
            string signal=Path.Combine(folder,"stop");
            var args=new List<string>{"field-video","--model","pose11","--weights",weight,"--size",DecimalArg(size.Value),
                "--device",Key(Devices,device),"--confidence",DecimalArg(conf.Value),"--preview",folder,"--stop-file",signal};
            if(angle.Text.Trim()!="")args.AddRange(new[]{"--baseline",baseline.ToString(CultureInfo.InvariantCulture)});
            if(record.Checked)using(var pick=new FolderBrowserDialog {Description="选择现场原画 MP4 保存目录"})
            {if(pick.ShowDialog(this)!=DialogResult.OK)return;args.AddRange(new[]{"--record-dir",pick.SelectedPath});}
            DateTime stamp=DateTime.MinValue;
            string error=null,recording=null;
            try {
                Directory.CreateDirectory(folder);
                firstEndpoint=null; stats.Text=""; SetStatus(fieldStatus,"正在加载模型",Views.Blue);
                fieldJob.Start(args.ToArray(),delegate {},msg=>{
                    string kind=Workspace.Value(msg,"kind");
                    if(kind=="stage") SetStatus(fieldStatus,Workspace.Value(msg,"value"),Views.Blue);
                    if(kind=="recording") recording=Workspace.Value(msg,"path");
                    if(kind=="error") error=Workspace.Value(msg,"value");
                    if(kind=="field"){
                        ReadPreview(image,Path.Combine(folder,"detected.jpg"),ref stamp);
                        SetStatus(fieldStatus,"现场视频验证中",Views.Good);
                        stats.Text="推理 "+Workspace.Value(msg,"frames")+" / 解码 "+Workspace.Value(msg,"decoded")+
                            (angle.Text.Trim()=="" ? " · 仅预览" : " · 累计报警 "+Workspace.Value(msg,"alarms"))+
                            (String.Equals(Workspace.Value(msg,"clock"),"False",StringComparison.OrdinalIgnoreCase) ? " · 缺少源时间戳" : "");
                    }
                },(code,cancelled)=>{
                    start.Enabled=true;stop.Enabled=false;angle.Enabled=url.Enabled=true;
                    SetStatus(fieldStatus,(cancelled?"已停止":code==0?"视频流已结束":error??"连接失败")+
                         (recording==null?"":" · 录像 "+recording),code!=0 && !cancelled?Views.Error:Views.Blue);
                    foreach(var name in new[]{"detected.jpg","detected.tmp","stop"})
                        try{File.Delete(Path.Combine(folder,name));}catch(IOException){}
                    try{Directory.Delete(folder);}catch(IOException){}
                },signal,endpoint);
                start.Enabled=false;stop.Enabled=true;angle.Enabled=url.Enabled=false;
            }catch(Exception e){SetStatus(fieldStatus,e.Message,Views.Error);}
        };
        return Views.PageColumns(Views.Card(left,true),Views.Card(right));
    }
}
