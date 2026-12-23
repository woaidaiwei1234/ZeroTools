using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace Zero
{
    internal sealed class ImagesPage : ToolPage
    {
        readonly DataGrid table;
        List<Picture> items = new List<Picture>();
        SaveAs format=SaveAs.Original;
        CancellationTokenSource job;
        string lastFolder;
        bool writing, disposed;
        public override bool Writing { get { return writing; } }
        public override string Help
        {
            get { return "每批 1 到 80 张静态 JPEG 或 PNG，每张最多 40 MiB、4800 万像素，单边不超过 32000 像素。长边上限 160 到 4096 像素，不放大小图。"
                + "\n\n选中一张后可在内存中试算实际编码体积。JPEG 会有有损压缩，透明部分铺白色。保留透明度请选 PNG。输出会重新编码，文件可能变大。"
                + "\n\n按常见 JPEG 方向标记旋转。重新生成 8 位通道，原图的拍摄、定位、色彩配置等附加信息不随输出复制，色彩或细节可能有差别。"
                + "\n\n选择输出位置并确认后会新建子文件夹，文件名前加序号。取消会保留已经完成的副本。写入中断可能留下 .part 文件，原图不会被修改。"; }
        }
        public ImagesPage() : base("Images","图片轻装","批量缩小照片和截图，先试算体积，再另存副本。",
            "M4,3 L20,3 Q22,3 22,5 L22,19 Q22,21 20,21 L4,21 Q2,21 2,19 L2,5 Q2,3 4,3Z M2,16 L8,10 16,18 M14,16 L18,12 22,16 M16,7 A1.5,1.5 0 1 1 15.99,7")
        {
            table=Get<DataGrid>("Table");
            Ui.Column(table,"文件名","Name",-1.15,"Full");
            Ui.Column(table,"原尺寸","Dimensions",104);
            Ui.Column(table,"原大小","OriginalSize",100);
            Ui.Column(table,"输出 / 状态","State",-1.4,"State","Tone");
            table.SelectionChanged += delegate {
                if (job==null && Get<Image>("Image").Source!=null)
                    Note("Status","已切换图片。点击试算，查看当前选择的输出大小。",false);
                ResetPreview();
            };
            Btn("Pick").Click += delegate {
                var dialog=new OpenFileDialog { Multiselect=true, RestoreDirectory=true, CheckFileExists=true,
                    DereferenceLinks=false, Title="选择 JPEG 或 PNG", Filter="图片|*.jpg;*.jpeg;*.png" };
                if (dialog.ShowDialog(Owner)==true) Import(dialog.FileNames);
            };
            Btn("Clear").Click += delegate { ShowFiles(new List<Picture>()); };
            Btn("Save").Click += delegate { SelectOutput(); };
            Btn("Try").Click += delegate { PreviewSelected(); };
            Btn("Reveal").Click += delegate { if (lastFolder!=null) Ui.OpenExplorer(View,lastFolder); };
            Btn("Cancel").Click += delegate {
                if (job==null) return;
                job.Cancel(); Btn("Cancel").IsEnabled=false;
                Note("Status","正在停止，已经完成的副本会保留。",false);
            };
            foreach(var value in new[]{SaveAs.Original,SaveAs.Png,SaveAs.Jpeg})
                Btn(value.ToString()).Click += delegate { format=value; Refresh(); };
            Field("Limit").TextChanged += delegate { Refresh(); };
            Get<Slider>("Quality").ValueChanged += delegate { Refresh(); };
            View.PreviewDragOver += delegate(object s, DragEventArgs e) {
                e.Effects=job==null && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled=true;
            };
            View.PreviewDrop += delegate(object s, DragEventArgs e) {
                e.Handled=true;
                if(job!=null) return;
                string[] paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(paths!=null) Import(paths);
            };
            ShowFiles(items);
        }
        PictureSettings Options()
        {
            int edge;
            if(!Int32.TryParse(Field("Limit").Text,out edge) || edge<160 || edge>4096) return null;
            return new PictureSettings { Format=format, LongEdge=edge, Quality=(int)Get<Slider>("Quality").Value };
        }
        void ResetPreview()
        {
            var file=table.SelectedItem as Picture;
            Btn("Try").IsEnabled=file!=null && file.Error=="" && Options()!=null && job==null;
            Get<Image>("Image").Source=null;
            Text("Hint").Text=file==null ? "选中一行再试算" : file.Error!="" ? "请换一张图片" : "试算后显示预览";
            Text("Estimate").Text="不会写入磁盘";
        }
        void Refresh()
        {
            var options=Options();
            Ui.SelectTab(Btn(format.ToString()),Btn("Original"),Btn("Png"),Btn("Jpeg"));
            Text("Level").Text=format==SaveAs.Png ? "—" : ((int)Get<Slider>("Quality").Value).ToString();
            Get<Slider>("Quality").IsEnabled=format!=SaveAs.Png;
            int good=items.Count(i=>i.Error=="");
            Btn("Save").IsEnabled=job==null && good>0 && options!=null;
            foreach(var pic in items) pic.State=pic.Error!="" ? pic.Error : (options==null?"—":pic.Target(options));
            table.Items.Refresh();
            ResetPreview();
            if (options==null) Note("Status","请输入 160 到 4096 之间的长边上限。",true);
            else if (good!=items.Count) Note("Status",(items.Count-good)+" 个文件不可用，导出时会跳过。悬停查看原因。",true);
            else Note("Status",format==SaveAs.Jpeg ? "JPEG 会把透明区域转成白底。仅导出副本，保留原文件。" : "重新编码会移除原始拍摄信息，体积可能增大。原图保留。",false);
        }
        internal void ShowFiles(List<Picture> pictures)
        {
            lastFolder=null;
            Btn("Reveal").Visibility=Visibility.Collapsed;
            Btn("Reveal").ToolTip=null;
            items=pictures;
            bool any=items.Count!=0;
            Get<Grid>("Workspace").Visibility=any ? Visibility.Visible : Visibility.Collapsed;
            Get<StackPanel>("Empty").Visibility=any ? Visibility.Collapsed : Visibility.Visible;
            Btn("Clear").IsEnabled=any;
            SetText("Count",any ? items.Count+" 张图片   ·   可处理 "+items.Count(p=>p.Error=="")+" 张   ·   "+
                Ui.Bytes(items.Where(p=>p.Error=="").Sum(p=>p.Stamp.Size)) : "一次最多 80 张。每张不超过 40 MiB、4800 万像素。");
            table.ItemsSource=items;
            table.SelectedItem=items.FirstOrDefault(p=>p.Error=="");
            Refresh();
        }
        CancellationTokenSource Begin(string text,bool export)
        {
            job=new CancellationTokenSource();
            writing=export;
            Btn("Cancel").Visibility=Visibility.Visible;
            Btn("Cancel").IsEnabled=true;
            Get<Grid>("Options").IsEnabled=Get<Grid>("Workspace").IsEnabled=false;
            Btn("Clear").IsEnabled=Btn("Pick").IsEnabled=Btn("Save").IsEnabled=false;
            Note("Status",text,false);
            return job;
        }
        void End()
        {
            if(job!=null) job.Dispose();
            job=null;
            writing=false;
            if(disposed) return;
            Btn("Cancel").Visibility=Visibility.Collapsed;
            Btn("Pick").IsEnabled=Get<Grid>("Workspace").IsEnabled=Get<Grid>("Options").IsEnabled=true;
            Btn("Clear").IsEnabled=items.Count!=0;
            Btn("Save").IsEnabled=Options()!=null && items.Any(p=>p.Error=="");
            var file=table.SelectedItem as Picture;
            Btn("Try").IsEnabled=file!=null && file.Error=="" && Options()!=null;
        }
        async void Import(string[] paths)
        {
            if(job!=null || disposed) return;
            var local=Begin("正在检查图片格式与尺寸…",false);
            try
            {
                var pictures=await Task.Run(()=>PictureEngine.InspectAll(paths,local.Token));
                local.Token.ThrowIfCancellationRequested();
                if(!disposed) ShowFiles(pictures);
            }
            catch(OperationCanceledException) { if(!disposed) Note("Status","已取消选择。",false); }
            catch(Exception ex) { if(!disposed) Note("Status",Ui.Line(ex.Message),true); }
            finally { End(); }
        }
        internal void ShowPreview(Picture file,byte[] data)
        {
            var image=new BitmapImage();
            using(var input=new MemoryStream(data))
            {
                image.BeginInit();
                image.CacheOption=BitmapCacheOption.OnLoad;
                image.StreamSource=input;
                // Encode has baked the JPEG orientation into the output. Limit
                // both decoded dimensions, including the short edge of panoramas.
                bool swap=file.Orientation>=5;
                bool wide=swap ? file.Height>file.Width : file.Width>file.Height;
                int w,h;
                file.Fit(Math.Min(Options().LongEdge,wide?200:240),out w,out h);
                image.DecodePixelWidth=swap ? h:w;
                image.DecodePixelHeight=swap ? w:h;
                image.EndInit(); image.Freeze();
            }
            Get<Image>("Image").Source=image;
            Text("Hint").Text="";
            double rate=100.0*(1.0-(double)data.Length/file.Stamp.Size);
            Text("Estimate").Text=Ui.Bytes(data.Length) + "  ·  " + (rate>=0?"减少 ":"增加 ") + Ui.Pct(Math.Abs(rate));
            Note("Status","已试算 "+file.Name+"。预览仅供构图参考，尚未导出。",false);
        }
        async void PreviewSelected()
        {
            var file=table.SelectedItem as Picture;
            var options=Options();
            if(job!=null || file==null || file.Error!="" || options==null || disposed) return;
            var local=Begin("正在试算所选图片…",false);
            try
            {
                var bytes=await Task.Run(()=>PictureEngine.Encode(file,options,local.Token));
                local.Token.ThrowIfCancellationRequested();
                if(!disposed) ShowPreview(file,bytes);
            }
            catch(OperationCanceledException) { if(!disposed) Note("Status","已取消试算。",false); }
            catch(Exception ex) { if(!disposed) Note("Status","试算失败。"+Ui.Line(ex.Message),true); }
            finally { End(); }
        }
        async void SelectOutput()
        {
            var options=Options();
            if(job!=null || options==null || disposed) return;
            string folder;
            using (var picker=new Forms.FolderBrowserDialog { Description="选择存放新子文件夹的位置",ShowNewFolderButton=false })
            {
                if (picker.ShowDialog()!=Forms.DialogResult.OK) return;
                try { folder=PictureEngine.Destination(picker.SelectedPath); }
                catch(Exception ex) { Ui.ShowInfo(View,"无法使用该目录",ex.Message); return; }
            }
            if(!Ui.Confirm(View,"导出图片副本","将把 "+items.Count(p=>p.Error=="")+" 张图片另存到新文件夹\n\n"+
                folder+"\n\n长边上限 "+options.LongEdge+" 像素。重新编码会移除原始拍摄信息。是否继续？")) return;
            var local=Begin("正在导出…",true);
            var progress=new Progress<string>(s=>{ if(local==job && !local.IsCancellationRequested) Note("Status",s,false); });
            try
            {
                var result=await Task.Run(()=>PictureEngine.Export(items,options,folder,local.Token,progress));
                if(disposed) return;
                table.Items.Refresh();
                if(result.Saved>0)
                {
                    lastFolder=result.Directory;
                    Btn("Reveal").Visibility=Visibility.Visible;
                    Btn("Reveal").ToolTip=lastFolder;
                }
                Note("Status",(result.Cancelled?"已取消。":"")+"完成 "+result.Saved+" 张，跳过或失败 "+result.Skipped+
                    " 张。"+Ui.Bytes(result.Before)+" → "+Ui.Bytes(result.After),result.Skipped>0);
            }
            catch(Exception ex) { if(!disposed) Note("Status","导出停止。"+Ui.Line(ex.Message),true); }
            finally { End(); }
        }
        public override void Dispose() { disposed=true; if(job!=null) job.Cancel(); }
    }
}
