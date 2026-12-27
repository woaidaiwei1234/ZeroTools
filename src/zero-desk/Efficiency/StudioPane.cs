using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Area=System.Drawing.Rectangle;

namespace Zero
{
    internal sealed class StudioPane : StudioWorkspace
    {
        sealed class Shot
        {
            internal BitmapSource Image;
            internal Area Region;
            internal long Pixels {get{return (long)Image.PixelWidth*Image.PixelHeight;}}
        }
        enum Layout { Long,Vertical,Horizontal }

        readonly List<Shot> undo=new List<Shot>();
        readonly Image photo,strip;
        readonly ScrollViewer viewport;
        readonly Canvas stage;
        readonly Slider slider;
        readonly TextBox overlap;
        readonly Line seam;
        readonly Polyline guide;
        readonly Rectangle box;
        Shot current,pending;
        bool mosaic,original,adjusting;
        Layout layout;
        int suggestion,cut;
        Size dimensions;
        Point? start;

        internal StudioPane(Desk owner):base(owner,"Studio")
        {
            photo=Part<Image>("Photo");strip=Part<Image>("Strip");
            viewport=Part<ScrollViewer>("Viewport");
            stage=Part<Canvas>("Stage");
            slider=Part<Slider>("Trim");
            overlap=Field("Overlap");
            seam=Part<Line>("Seam");
            guide=Part<Polyline>("Guide");box=Part<Rectangle>("Box");
            Click("Grab",()=>Select(Area.Empty));
            Click("Continue",()=>Select(current.Region));
            Click("Open",()=>ChooseImage(Import));
            Click("Save",()=>SaveImage(current.Image,"ZeroTools"));
            Click("Clear",Clear);
            Click("Undo",Undo);
            Click("Arrow",()=>ChooseMark(false));Click("Mosaic",()=>ChooseMark(true));
            Click("Long",()=>ChooseLayout(Layout.Long));
            Click("Vertical",()=>ChooseLayout(Layout.Vertical));
            Click("Horizontal",()=>ChooseLayout(Layout.Horizontal));
            Click("Zoom",()=>{original=!original;Fit();});
            Click("CancelJoin",()=>{pending=null;Refresh();Status("已放弃新片段，保留原图。");});
            Click("Apply",Apply);
            slider.ValueChanged+=delegate {
                if(!adjusting)overlap.Text=((int)Math.Round(slider.Value)).ToString(CultureInfo.InvariantCulture);
            };
            overlap.TextChanged+=delegate { if(!adjusting)PreviewJoin(); };
            Drop(Part<Border>("DropZone"),files=>Import(files[0]));
            viewport.SizeChanged+=delegate { Fit(); };
            viewport.Loaded+=delegate { Fit(); };
            stage.MouseLeftButtonDown+=Begin;
            stage.MouseMove+=Drag;
            stage.MouseLeftButtonUp+=End;
            stage.LostMouseCapture+=delegate { ResetDrag(); };
            View.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Z && Keyboard.Modifiers==ModifierKeys.Control && !Busy && pending==null && undo.Count>0)
                { Undo();e.Handled=true; }
            };
            Clear();
        }
        void Select(Area repeat)
        {
            Capture(repeat,IsOn("WaitForEnter"),(image,region)=>AddImage(()=>image,region));
        }
        void Import(string file){AddImage(()=>ScreenImages.Read(file),Area.Empty);}
        internal void AddImage(Func<BitmapSource> read,Area region)
        {
            if(pending!=null){Status("请先确认拼接或放弃当前片段。",true);return;}
            var previous=current;
            Run(previous==null?"正在载入图片…":"正在比较两张图片的重叠区域…",token=>{
                var image=ScreenImages.Freeze(read());
                int found=previous==null?0:StudioImages.Match(previous.Image,image);
                return Tuple.Create(new Shot{Image=image,Region=region},found);
            },result=>{
                if(previous==null)
                {
                    current=result.Item1;Refresh();
                    Status(region.IsEmpty?"已载入图片。再次导入即可拼接。":"已截取选区。手动向下滚动后，点击「继续截取」读取同一区域。");
                    return;
                }
                pending=result.Item1;
                suggestion=result.Item2;
                bool aligned=current.Image.PixelWidth==pending.Image.PixelWidth;
                Btn("Long").IsEnabled=aligned;
                adjusting=true;
                slider.Maximum=Math.Min(current.Image.PixelHeight,pending.Image.PixelHeight-1);
                slider.Value=suggestion;
                overlap.Text=suggestion.ToString(CultureInfo.InvariantCulture);
                adjusting=false;
                Refresh();
                ChooseLayout(aligned?Layout.Long:Layout.Vertical);
            });
        }
        void ChooseLayout(Layout next)
        {
            layout=next;
            var modes=new[]{Btn("Long"),Btn("Vertical"),Btn("Horizontal")};
            Ui.SelectTab(modes[(int)layout],modes);
            Show("Manual",layout==Layout.Long);
            Text("JoinNote").Text=layout==Layout.Horizontal?"新片段接在右侧，顶部对齐，空白处透明。":
                layout==Layout.Vertical?"新片段接在下方，左侧对齐，空白处透明。":
                suggestion>0?"自动匹配到 "+suggestion+" 像素。检查接缝后确认，也可手动微调。":
                "未找到唯一重叠。请调整新片段顶部要去掉的高度。";
            PreviewJoin();
        }
        void PreviewJoin()
        {
            if(pending==null)return;
            int trim=0;
            if(layout==Layout.Long && (!Int32.TryParse(overlap.Text,NumberStyles.None,CultureInfo.InvariantCulture,out trim) ||
                trim>slider.Maximum))
            {
                Btn("Apply").IsEnabled=false;
                Status("请输入 0 至 "+slider.Maximum+" 之间的重叠像素数。",true);
                return;
            }
            adjusting=true;slider.Value=trim;adjusting=false;
            bool horizontal=layout==Layout.Horizontal;
            try {dimensions=StudioImages.Dimensions(current.Image,pending.Image,horizontal,trim);}
            catch(ArgumentException e){Status(e.Message,true);Btn("Apply").IsEnabled=false;return;}
            cut=trim;
            var source=pending.Image;
            strip.Source=trim==0?source:new CroppedBitmap(source,new Int32Rect(0,trim,source.PixelWidth,source.PixelHeight-trim));
            Fit();
            Btn("Apply").IsEnabled=true;
            Status("虚线表示接缝，导出时不会保留。确认后可撤销。");
        }
        void Apply()
        {
            if(pending==null || !Btn("Apply").IsEnabled)return;
            var a=current;var b=pending;
            bool across=layout==Layout.Horizontal;
            int offset=cut;
            Run("正在拼接图片…",token=>StudioImages.Join(a.Image,b.Image,across,offset),image=>{
                Push(new Shot{Image=image,Region=b.Region});
                Status("已拼接。可继续截取、导入下一段或进行标注。");
            });
        }
        void Push(Shot result)
        {
            undo.Add(current);
            while(undo.Count>8 || undo.Sum(item=>item.Pixels)>40000000L)undo.RemoveAt(0);
            current=result;pending=null;
            Refresh();
        }
        void Undo()
        {
            current=undo[undo.Count-1];
            undo.RemoveAt(undo.Count-1);
            Refresh();Status("已撤销上一次操作。");
        }
        void Clear()
        {
            pending=current=null;
            undo.Clear();original=false;
            ChooseMark(false);Refresh();
            Status("框选或导入本机图片。每次新增一张，先预览再拼接。");
        }
        void ChooseMark(bool pixels)
        {
            mosaic=pixels;
            Ui.SelectTab(Btn(mosaic?"Mosaic":"Arrow"),Btn("Arrow"),Btn("Mosaic"));
            Text("MarkTip").Text=mosaic?"拖出矩形即可打马赛克。敏感信息请另用不透明色块完全遮挡。":
                "在图片上拖动鼠标，从起点指向需要标注的位置。";
        }
        void Refresh()
        {
            bool has=current!=null,joining=pending!=null;
            foreach(string name in new[]{"Grab","Open"})Btn(name).IsEnabled=!joining;
            Btn("Continue").IsEnabled=has && !joining && !current.Region.IsEmpty;
            Btn("Save").IsEnabled=Btn("Clear").IsEnabled=has && !joining;
            Btn("Undo").IsEnabled=undo.Count>0 && !joining;
            Btn("Arrow").IsEnabled=Btn("Mosaic").IsEnabled=has;
            Btn("Zoom").IsEnabled=has;
            Show("Empty",!has);Show("Tools",!joining);Show("Join",joining);
            Show("Seam",joining);Show("Strip",joining);
            stage.IsHitTestVisible=has && !joining;
            photo.Source=has?current.Image:null;
            strip.Source=null;
            if(!joining)
            {
                dimensions=has?new Size(current.Image.PixelWidth,current.Image.PixelHeight):new Size();
                Fit();
            }
        }
        static void Place(Image image,double x,double y,double scale)
        {
            var picture=image.Source as BitmapSource;
            if(picture==null)return;
            Canvas.SetLeft(image,x);Canvas.SetTop(image,y);
            image.Width=picture.PixelWidth*scale;image.Height=picture.PixelHeight*scale;
        }
        void Fit()
        {
            Btn("Zoom").Content=original?"适应窗口":"原始尺寸";
            if(current==null)
            {
                Text("Dimensions").Text="";
                stage.Width=stage.Height=0;
                return;
            }
            if(dimensions.Width<1 || dimensions.Height<1)return;
            Text("Dimensions").Text=dimensions.Width+" × "+dimensions.Height+" px";
            double width=Math.Max(1,viewport.ActualWidth-4),height=Math.Max(1,viewport.ActualHeight-4);
            double scale=Math.Min(width/dimensions.Width,height/dimensions.Height);
            if(original && Owner.IsAncestorOf(viewport))
            {
                var map=viewport.TransformToAncestor(Owner);
                double ratio=(map.Transform(new Point(1,0))-map.Transform(new Point())).Length;
                if(ratio>0)scale=1/(ratio*VisualTreeHelper.GetDpi(viewport).DpiScaleX);
            }
            stage.Width=dimensions.Width*scale;stage.Height=dimensions.Height*scale;
            Place(photo,0,0,scale);
            if(pending==null)return;
            bool across=layout==Layout.Horizontal;
            Place(strip,across?photo.Width:0,across?0:photo.Height,scale);
            seam.X1=across?photo.Width:0;seam.Y1=across?0:photo.Height;
            seam.X2=across?photo.Width:stage.Width;seam.Y2=across?stage.Height:photo.Height;
            if(original)
            {
                viewport.ScrollToHorizontalOffset(Math.Max(0,seam.X1-width/2));
                viewport.ScrollToVerticalOffset(Math.Max(0,seam.Y1-height/2));
            }
        }

        void Begin(object sender,MouseButtonEventArgs e)
        {
            if(Busy || current==null || pending!=null)return;
            if(!stage.CaptureMouse())return;
            start=e.GetPosition(stage);
            e.Handled=true;
        }
        Point Clamp(Point p)
        {
            return new Point(Math.Max(0,Math.Min(p.X,stage.ActualWidth)),Math.Max(0,Math.Min(p.Y,stage.ActualHeight)));
        }
        void Drag(object sender,MouseEventArgs e)
        {
            if(!start.HasValue)return;
            var from=start.Value;var to=Clamp(e.GetPosition(stage));
            if(mosaic)
            {
                Canvas.SetLeft(box,Math.Min(from.X,to.X));Canvas.SetTop(box,Math.Min(from.Y,to.Y));
                box.Width=Math.Abs(from.X-to.X);box.Height=Math.Abs(from.Y-to.Y);
                Show("Box",true);
            }
            else
            {
                Vector v=to-from;
                if(v.Length<1)return;
                v/=v.Length;
                Vector span=new Vector(-v.Y,v.X)*5;
                guide.Points=new PointCollection{from,to,to-v*11+span,to,to-v*11-span};
                Show("Guide",true);
            }
        }
        Point ToPixel(Point p)
        {
            return new Point(p.X*dimensions.Width/stage.ActualWidth,p.Y*dimensions.Height/stage.ActualHeight);
        }
        void End(object sender,MouseButtonEventArgs e)
        {
            if(!start.HasValue)return;
            var first=ToPixel(start.Value);var last=ToPixel(Clamp(e.GetPosition(stage)));
            ResetDrag();Mark(first,last);
            e.Handled=true;
        }
        internal void Mark(Point from,Point to)
        {
            var shot=current;bool pixels=mosaic;
            Run("正在应用标注…",token=>StudioImages.Mark(shot.Image,pixels,from,to),image=>{
                Push(new Shot{Image=image,Region=shot.Region});
                Status(pixels?"已应用马赛克。另存 PNG 前请检查遮挡范围。":"已画出箭头。按 Ctrl + Z 可撤销。");
            });
        }
        void ResetDrag()
        {
            start=null;
            Show("Guide",false);Show("Box",false);
            if(stage.IsMouseCaptured)stage.ReleaseMouseCapture();
        }
        internal override void Leave(){ResetDrag();}
        public override void Dispose(){base.Dispose();Clear();}
    }
}
