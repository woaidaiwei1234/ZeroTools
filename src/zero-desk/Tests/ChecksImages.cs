using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Zero
{
    internal static partial class Tests
    {
        // An original synthetic landscape fixture, with no personal photos.
        static BitmapSource Landscape(int width, int height)
        {
            var scene=new DrawingVisual();
            using (var dc=scene.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(width/800.0,height/500.0));
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(99,88,172),Color.FromRgb(254,190,169),90),
                    null,new Rect(0,0,800,500));
                dc.DrawEllipse(Ui.Paint("#FFF0C3"),null,new Point(555,201),75,75);
                string[] fills={"#8981BD","#6665A1","#49457B","#2E2D5C"};
                string[] slopes={"M0,225 L89,143 L260,290 L360,221 L500,319 L683,201 L800,260 L800,500 L0,500Z",
                    "M0,277 L145,214 L402,371 L476,300 L554,355 L740,239 L800,277 L800,500 L0,500Z",
                    "M0,299 Q131,257 274,341 L399,403 L547,378 L739,298 L800,299 L800,500 L0,500Z",
                    "M0,395 Q137,331 259,400 Q433,474 599,398 L800,355 L800,500 L0,500Z"};
                for(int i=0;i<4;i++) dc.DrawGeometry(Ui.Paint(fills[i]),null,Geometry.Parse(slopes[i]));
                dc.DrawGeometry(Ui.Paint("#F4D9CF"),null,Geometry.Parse("M180,103 Q216,95 223,112 Q236,95 269,99 Q232,109 224,124 Q210,109 180,103Z"));
                dc.Pop();
            }
            var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bmp.Render(scene); bmp.Freeze();
            return bmp;
        }

        static void SaveFixture(string file,BitmapSource source,int rotate)
        {
            BitmapEncoder enc;
            BitmapMetadata meta=null;
            if(rotate==0) enc=new PngBitmapEncoder();
            else
            {
                enc=new JpegBitmapEncoder { QualityLevel=94 };
                meta=new BitmapMetadata("jpg");
                meta.SetQuery("/app1/ifd/{ushort=274}",(ushort)rotate);
                meta.SetQuery("/app1/ifd/{ushort=271}","SyntheticCamera");
            }
            enc.Frames.Add(BitmapFrame.Create(source,null,meta,null));
            using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write)) enc.Save(output);
        }
        static void RunImages(Desk desk)
        {
            var page=desk.Pages.OfType<ImagesPage>().Single();
            desk.ShowPage(desk.Pages.IndexOf(page));
            Snap(desk,"images-start");
            Check(!page.Get<Button>("Save").IsEnabled,"empty selection cannot export");
            var none=CancellationToken.None;
            byte[] marks={1,0,0,255,2,0,0,255,3,0,0,255,4,0,0,255,5,0,0,255,6,0,0,255};
            var tiny=BitmapSource.Create(3,2,96,96,PixelFormats.Bgra32,null,marks,12);
            string[] expected={"123456","321654","654321","456123","142536","415263","635241","362514"};
            for(int i=1;i<=8;i++)
            {
                var output=PictureEngine.Orient(tiny,i,true,none);
                byte[] pixels=new byte[24];
                output.CopyPixels(pixels,output.PixelWidth*4,0);
                var word=String.Concat(Enumerable.Range(0,6).Select(n=>pixels[n*4].ToString()));
                Check(word==expected[i-1] && output.PixelWidth==(i>=5 ? 2:3),"EXIF orientation "+i);
            }
            var alpha=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,20,210,0},4);
            var rgb=new byte[3];
            PictureEngine.Orient(alpha,1,false,none).CopyPixels(rgb,3,0);
            Check(rgb.All(v=>v==255),"flatten alpha onto white when saving JPEG");
            byte[] rgba=new byte[4];
            PictureEngine.Orient(alpha,1,true,none).CopyPixels(rgba,4,0);
            Check(rgba[3]==0,"preserve transparency in PNG");
            string temp=Fixture();
            string a=Path.Combine(temp,"晚霞.png"),b=Path.Combine(temp,"远山.jpg"),broken=Path.Combine(temp,"损坏.png");
            SaveFixture(a,Landscape(1600,1000),0);
            SaveFixture(b,Landscape(480,320),6);
            File.WriteAllText(broken,"not an image");
            var originalA=File.ReadAllBytes(a);
            var originalB=File.ReadAllBytes(b);
            var input=Task.Run(()=>PictureEngine.InspectAll(new[]{a,b,broken,a},none)).GetAwaiter().GetResult();
            if (input[0].Error!="" || input[1].Error!="") throw new Exception(input[0].Error+" / "+input[1].Error);
            Check(input.Count==3 && input.Last().Error!="","deduplicate input paths and isolate damaged images");
            Check(input[1].Orientation==6 && input[1].Dimensions=="320 × 480","read JPEG orientation metadata");
            var settings=new PictureSettings { LongEdge=640, Quality=85, Format=SaveAs.Jpeg };
            var data=Task.Run(()=>PictureEngine.Encode(input[0],settings,none)).GetAwaiter().GetResult();
            Check(!Directory.GetDirectories(temp).Any() && Directory.GetFiles(temp).Length==3,"preview creates no output");
            using(var ms=new MemoryStream(data))
            {
                var frame=new JpegBitmapDecoder(ms,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];
                Check(frame.PixelWidth==640 && frame.PixelHeight==400,"preserve aspect ratio and resize longest edge");
            }
            page.ShowFiles(input.Take(2).ToList());
            Click(page.Get<Button>("Jpeg"));
            page.Get<TextBox>("Limit").Text="640";
            page.ShowPreview(input[0],data);
            Snap(desk,"images");
            Check(page.Get<Image>("Image").Source!=null && page.Get<Button>("Save").IsEnabled,"show real image preview and computed size");
            var decoded=PictureEngine.Encode(input[1],settings,none);
            using(var ms=new MemoryStream(decoded))
            {
                var frame=new JpegBitmapDecoder(ms,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];
                var meta=frame.Metadata as BitmapMetadata;
                Check(frame.PixelWidth==320 && frame.PixelHeight==480,"do not enlarge; orientation baked into pixels");
                Check(meta==null || (!meta.ContainsQuery("/app1/ifd/{ushort=271}") && !meta.ContainsQuery("/app1/ifd/{ushort=274}")),
                    "omit input camera tag and old orientation");
            }
            // A rotated panorama is tall after encoding. Limiting the original
            // width alone would upscale the short edge and allocate a huge image.
            string strip=Path.Combine(temp,"长图.jpg");
            SaveFixture(strip,Landscape(2048,4),6);
            var tall=PictureEngine.InspectAll(new[]{strip},none).Single();
            page.ShowFiles(new System.Collections.Generic.List<Picture> { tall });
            page.ShowPreview(tall,PictureEngine.Encode(tall,settings,none));
            var shown=(BitmapSource)page.Get<Image>("Image").Source;
            Check(shown.PixelWidth==1 && shown.PixelHeight<=240,"bound preview after rotating a very thin image");
            page.Get<TextBox>("Limit").Text="160";
            settings.LongEdge=160;
            page.ShowPreview(tall,PictureEngine.Encode(tall,settings,none));
            shown=(BitmapSource)page.Get<Image>("Image").Source;
            Check(shown.PixelWidth==1 && shown.PixelHeight==160,"respect a user limit smaller than the preview");
            page.Get<TextBox>("Limit").Text="640";
            settings.LongEdge=640;
            File.Delete(strip);
            SaveFixture(strip,tiny,1);
            var small=PictureEngine.InspectAll(new[]{strip},none).Single();
            page.ShowPreview(small,PictureEngine.Encode(small,settings,none));
            shown=(BitmapSource)page.Get<Image>("Image").Source;
            Check(shown.PixelWidth==3 && shown.PixelHeight==2,"preview never decodes a tiny image at an enlarged size");
            File.Delete(strip);
            var dir=PictureEngine.Destination(temp);
            var cancelled=PictureEngine.Export(input,settings,dir,new CancellationToken(true),null);
            Check(cancelled.Cancelled && !Directory.Exists(dir),"cancelled export writes nothing");
            var exported=Task.Run(()=>PictureEngine.Export(input,settings,dir,none,null)).GetAwaiter().GetResult();
            string first=Path.Combine(dir,"001_晚霞.jpg"), second=Path.Combine(dir,"002_远山.jpg");
            Check(exported.Saved==2 && exported.Skipped==1 && File.Exists(first) && File.Exists(second) &&
                Directory.GetFiles(dir).Length==2,"batch outputs in a new directory, no partial files");
            Check(File.ReadAllBytes(a).SequenceEqual(originalA) && File.ReadAllBytes(b).SequenceEqual(originalB),
                "source image bytes unchanged");
            RequireFailure(()=>PictureEngine.Export(input,settings,dir,none,null),"refuse to reuse existing output directory");
            RequireFailure(()=>PictureEngine.Encode(input[0],new PictureSettings{LongEdge=0},none),"reject invalid target dimensions");
            File.AppendAllText(a,"changed");
            RequireFailure(()=>PictureEngine.Encode(input[0],settings,none),"revalidate input identity and length");
            page.ShowFiles(input.Take(0).ToList());
            foreach(string file in new[]{first,second,a,b,broken}) File.Delete(file);
            Directory.Delete(dir);
            Directory.Delete(temp);
        }
    }
}
