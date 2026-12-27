using System;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Image=System.Windows.Controls.Image;

namespace Zero
{
    internal sealed class QrPane : StudioWorkspace
    {
        readonly TextBox input;
        readonly Image preview;
        string link;
        bool recognized;

        internal QrPane(Desk owner):base(owner,"Qr")
        {
            input=Field("Input");
            preview=Part<Image>("Code");
            input.TextChanged+=delegate { Reset(); };
            Click("Generate",Generate);
            Click("Open",()=>ChooseImage(Import));
            Click("Grab",()=>Capture(Rectangle.Empty,false,(image,area)=>Scan(()=>image)));
            Click("Clear",()=>{input.Clear();Reset();});
            Click("Copy",()=>Copy(input.Text));
            Click("OpenLink",OpenLink);
            Click("Save",()=>SaveImage((BitmapSource)preview.Source,"ZeroTools-QR"));
            Drop(Part<Border>("DropZone"),files=>Import(files[0]));
            Reset();
        }
        void Import(string file){Scan(()=>ScreenImages.Read(file));}
        void Reset()
        {
            link=null;
            recognized=false;
            preview.Source=null;
            Status("输入文字生成二维码，或拖入本机图片识别。识别结果不会自动打开。");
            Update();
        }
        void Update()
        {
            int count=Encoding.UTF8.GetByteCount(input.Text);
            bool has=preview.Source!=null;
            Text("Heading").Text=recognized?"识别结果":"文字或网址";
            Text("Bytes").Text=count+" 字节";
            Text("PreviewTitle").Text=recognized?"识别原图":"二维码预览";
            Btn("Generate").IsEnabled=count>0 && count<=2300;
            Btn("Copy").IsEnabled=count>0;
            Btn("Clear").IsEnabled=has || count>0;
            Btn("Save").IsEnabled=has;
            Btn("OpenLink").IsEnabled=link!=null;
            Btn("OpenLink").ToolTip=link??"仅在识别出明确的 HTTP 或 HTTPS 网址后可用";
            Show("Empty",!has);
            Show("Hint",count==0);
            if(count>2300)Status("内容过长，请缩短到 2300 个 UTF-8 字节以内再生成。",true);
        }
        void Generate()
        {
            string value=input.Text;
            Run("正在本机生成二维码…",token=>QrCodec.Encode(value),image=>{
                preview.Source=image;
                link=null;recognized=false;
                Update();
                Status("已生成二维码。可另存为 PNG，内容没有上传。");
            });
        }
        internal void Scan(Func<BitmapSource> read)
        {
            // Disarm any earlier browser action before attempting another scan.
            link=null;Update();
            Run("正在本机识别二维码…",token=>{
                var image=read();
                return Tuple.Create(image,QrCodec.Decode(image));
            },result=>{
                input.Text=result.Item2;
                preview.Source=result.Item1;
                recognized=true;
                link=QrCodec.Link(result.Item2);
                Update();
                Status(link==null?"已识别。可复制文字，或点击「生成二维码」重新生成。":
                    "网页域名   ·   "+new Uri(link).IdnHost+"   ·   请核对完整地址，确认可信后再打开。");
            });
        }
        void OpenLink()
        {
            if(link==null || link!=QrCodec.Link(input.Text))return;
            try
            {
                Owner.Pages.OfType<EfficiencyPage>().Single().Favorites.Open(link);
                Status("已交给默认浏览器。");
            }
            catch(Exception e){Status("打开失败   ·   "+Ui.Line(e.Message),true);}
        }
        public override void Dispose()
        {
            base.Dispose();
            preview.Source=null;
            input.Clear();
        }
    }
}
