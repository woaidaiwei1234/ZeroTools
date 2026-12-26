using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Zero
{
    internal sealed class ScreenPane : EfficiencyPane
    {
        readonly List<PinnedPicture> pins=new List<PinnedPicture>();
        readonly Image preview;
        BitmapSource picture;
        string mode;
        bool disposed;
        CancellationTokenSource job;

        internal ScreenPane(Desk owner) : base(owner,"Screens")
        {
            preview=Part<Image>("Photo");
            Click("Grab",Select);
            var wait=Part<CheckBox>("WaitForEnter");
            wait.Checked+=delegate { SelectionHelp(); };
            wait.Unchecked+=delegate { SelectionHelp(); };
            Click("Example",()=>Present(ScreenImages.Example(),"已载入本机生成的示例图。"));
            Click("Open",()=>{
                var dialog=new OpenFileDialog{ Title="打开本机图片",Filter="图片|*.png;*.jpg;*.jpeg;*.bmp;*.tiff;*.tif;*.gif",
                    CheckFileExists=true,DereferenceLinks=false,RestoreDirectory=true };
                if(dialog.ShowDialog(Owner)==true)Import(dialog.FileName);
            });
            Click("Paste",()=>{
                try { Present(ScreenImages.Freeze(Clipboard.GetImage()),"已从剪贴板载入图片。"); }
                catch(Exception error){Status("无法粘贴   ·   "+Ui.Line(error.Message),true);}
            });
            Click("Clear",()=>Present(null,"已清空预览、识别文字和颜色，独立贴图仍可使用。"));
            Click("Save",Save);
            Click("PinImage",Pin);
            Click("ClosePins",ClosePins);
            Click("CopyImage",()=>{
                try {Clipboard.SetImage(picture);Status("图片已复制到剪贴板。");}
                catch(ExternalException){Status("剪贴板正忙，请稍后再试。",true);}
            });
            Click("CopyHex",()=>Copy(Field("Hex").Text));
            Click("CopyRgb",()=>Copy(Field("Rgb").Text));
            Click("Center",()=>ColorAt(picture.PixelWidth/2,picture.PixelHeight/2));
            Click("Read",Recognize);
            Click("CopyText",()=>Copy(Field("OcrText").Text));
            Field("OcrText").TextChanged+=delegate { UpdateButtons(); };
            preview.MouseLeftButtonDown+=(s,e)=>{
                if(mode!="color" || picture==null || preview.ActualWidth<1 || preview.ActualHeight<1)return;
                var p=e.GetPosition(preview);
                int x=(int)(p.X*picture.PixelWidth/preview.ActualWidth),y=(int)(p.Y*picture.PixelHeight/preview.ActualHeight);
                if(x>=0 && y>=0 && x<picture.PixelWidth && y<picture.PixelHeight)ColorAt(x,y);
            };
            var drop=Part<Border>("DropZone");
            drop.PreviewDragOver+=(s,e)=>{
                e.Handled=true;
                e.Effects=job==null && e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
            };
            drop.PreviewDrop+=(s,e)=>{
                e.Handled=true;
                if(job!=null)return;
                var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(files==null || files.Length!=1){Status("请一次拖入一张图片。",true);return;}
                Import(files[0]);
            };
            UpdatePins();
        }
        internal override void Enter(string id)
        {
            if(mode!=id && job!=null)job.Cancel();
            mode=id;
            bool pin=mode=="pin",color=mode=="color",ocr=mode=="ocr";
            Show("ImageActions",!color&&!ocr);Show("ColorActions",color);Show("TextActions",ocr);
            Btn("Grab").Content=color?"开始取色":ocr?"框选提字":pin?"框选并置顶":"框选截图";
            Text("EmptyTitle").Text=color?"从屏幕或图片中取色":ocr?"框选要识别的英文":pin?"框选一块画面并置顶":"框选要截取的区域";
            Text("ActionTitle").Text=pin?"贴图置顶":"截图操作";
            Text("ActionHint").Text=pin?"框选后直接置顶，也可以把预览图贴到其他窗口上方。最小化工具箱后仍可查看。":
                "截图可直接用来取色或提取英文，切换上方工具即可。";
            preview.Cursor=color?Cursors.Cross:Cursors.Arrow;
            SelectionHelp();
            UpdateButtons();
        }
        void SelectionHelp()
        {
            string hint=mode=="color"?"方向键微调 1 像素，按住 Shift 移动 10 像素。":
                mode=="ocr"?"英文在本机识别，结果可编辑。":"框选时工具箱会暂时隐藏，图片仅保留在内存中。";
            var wait=Part<CheckBox>("WaitForEnter");
            Status(hint+(wait.IsChecked==true?"选好位置后移开指针，按回车确认。":
                "有指针光晕时，请勾选「"+wait.Content+"」。"));
        }
        void UpdateButtons()
        {
            bool idle=job==null,has=picture!=null;
            foreach(var name in new[]{"Grab","Open","Paste","Example"})Btn(name).IsEnabled=idle;
            Part<CheckBox>("WaitForEnter").IsEnabled=idle;
            foreach(var name in new[]{"CopyImage","Save","PinImage","Center"})Btn(name).IsEnabled=idle && has;
            Btn("Read").IsEnabled=has;
            Btn("Read").Content=idle?"识别当前图":"取消识别";
            Field("OcrText").IsReadOnly=!idle;
            bool text=Field("OcrText").Text.Length!=0,color=Field("Hex").Text.Length!=0;
            Btn("CopyText").IsEnabled=idle && text;
            Btn("CopyHex").IsEnabled=Btn("CopyRgb").IsEnabled=color;
            Btn("Clear").IsEnabled=idle && (has || color || text);
            Show("Placeholder",!has);
            Show("ColorTip",!color);Show("TextTip",!text);
        }
        void Import(string path)
        {
            try {Present(ScreenImages.Read(path),"已载入本机图片。");}
            catch(Exception error){Status("载入失败   ·   "+Ui.Line(error.Message),true);}
        }
        void Present(BitmapSource source,string message)
        {
            picture=source;preview.Source=picture;
            Field("OcrText").Clear();
            Field("Hex").Clear();Field("Rgb").Clear();
            Part<Border>("Swatch").Background=null;
            Text("Dimensions").Text=picture==null?"":picture.PixelWidth+" × "+picture.PixelHeight+" px";
            UpdateButtons();
            if(source!=null && mode=="ocr")message+=" 点击「识别当前图」提取英文。";
            if(source!=null && mode=="color")message+=" 点击图片上的任意像素查看颜色值。";
            Status(message);
        }
        void Select()
        {
            bool color=mode=="color";
            BitmapSource selection;
            try
            {
                Owner.Hide();
                selection=ScreenSelector.Choose(color,IsOn("WaitForEnter"));
            }
            catch(Exception error){Status("读取选区失败   ·   "+Ui.Line(error.Message),true);return;}
            finally { if(!disposed){Owner.Show();Owner.Activate();} }
            if(selection==null){Status("已取消，保留上一次的结果。");return;}
            if(color){DisplayColor(ScreenImages.Pixel(selection,0,0),"已读取屏幕像素。");return;}
            Present(selection,"已截取所选区域，尚未保存或复制。");
            if(mode=="pin")Pin();
            if(mode=="ocr")Recognize();
        }
        void ColorAt(int x,int y)
        {
            DisplayColor(ScreenImages.Pixel(picture,x,y),"图片坐标   X "+x+"    Y "+y);
        }
        void DisplayColor(Color value,string message)
        {
            Field("Hex").Text=ScreenImages.Hex(value);Field("Rgb").Text=ScreenImages.Rgb(value);
            Part<Border>("Swatch").Background=new SolidColorBrush(value);
            Status(message);UpdateButtons();
        }
        void Pin()
        {
            var window=new PinnedPicture(picture);
            pins.Add(window);
            window.Closed+=delegate {
                pins.Remove(window);UpdatePins();
                if(!disposed && (mode=="pin" || mode=="capture"))
                    Status(pins.Count==0?"已关闭全部贴图。":"已关闭一张贴图，还有 "+pins.Count+" 张置顶。");
            };
            window.Show();
            UpdatePins();
            Status("已置顶。可拖动、滚轮缩放、双击还原，按 Esc 关闭当前贴图。");
        }
        void UpdatePins()
        {
            Text("PinCount").Text="已置顶 "+pins.Count+" 张";
            Btn("ClosePins").IsEnabled=pins.Count>0;
        }
        void ClosePins()
        {
            foreach(var pin in pins.ToArray())pin.Close();
        }
        void Save()
        {
            var dialog=new SaveFileDialog{Title="将图片另存为新文件",Filter="PNG 图片|*.png",DefaultExt=".png",
                AddExtension=true,RestoreDirectory=true,DereferenceLinks=false,OverwritePrompt=false,
                FileName="ZeroTools-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".png"};
            if(dialog.ShowDialog(Owner)!=true)return;
            try
            {
                ScreenImages.SavePng(picture,dialog.FileName);
                Status("已保存   ·   "+dialog.FileName);
            }
            catch(IOException e){Status("未保存，请选择新的本机文件名。"+Ui.Line(e.Message),true);}
            catch(Exception e){Status("未保存   ·   "+Ui.Line(e.Message),true);}
        }
        async void Recognize()
        {
            if(job!=null){job.Cancel();return;}
            if(picture==null)return;
            var target=picture;
            var mine=job=new CancellationTokenSource();
            UpdateButtons();Status("正在本机识别英文…");
            try
            {
                var result=await Task.Run(()=>ScreenOcr.Read(target,mine.Token),mine.Token);
                mine.Token.ThrowIfCancellationRequested();
                if(disposed)return;
                Field("OcrText").Text=result;
                Status(result.Length==0?"未识别到英文，请缩小选区或提高文字清晰度。":"识别完成，可以校对并复制文字。",result.Length==0);
            }
            catch(OperationCanceledException){if(!disposed)Status("已取消识别，保留原图和已有文字。");}
            catch(Exception error){if(!disposed)Status("未能识别   ·   "+Ui.Line(error.GetBaseException().Message),true);}
            finally
            {
                job=null;mine.Dispose();
                if(!disposed)UpdateButtons();
            }
        }
        internal override void Leave(){if(job!=null)job.Cancel();}
        public override void Dispose(){disposed=true;Leave();ClosePins();}
    }
}
