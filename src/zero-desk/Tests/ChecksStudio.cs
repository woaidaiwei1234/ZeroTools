extern alias Pdf;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Pdf::PdfSharp.Drawing;
using Pdf::PdfSharp.Pdf;
using Pdf::PdfSharp.Pdf.IO;

namespace Zero
{
    internal static partial class Tests
    {
        static BitmapSource StudioPattern(int width,int height,int period=0)
        {
            byte[] data=new byte[width*height*4];
            for(int y=0;y<height;y++)
                for(int x=0;x<width;x++)
                {
                    int index=(y*width+x)*4,row=period==0?y:y%period;
                    data[index]=(byte)((row+3)*(x+1));
                    data[index+1]=(byte)(row*47+x*7);
                    data[index+2]=(byte)(row+x*3);
                    data[index+3]=255;
                }
            return ScreenImages.Freeze(BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,data,width*4));
        }
        static byte[] StudioPixels(BitmapSource image)
        {
            var bgra=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
            var bytes=new byte[image.PixelWidth*image.PixelHeight*4];
            bgra.CopyPixels(bytes,image.PixelWidth*4,0);
            return bytes;
        }
        static void CheckStitching(string folder)
        {
            var pattern=StudioPattern(92,253);
            var first=new CroppedBitmap(pattern,new Int32Rect(0,0,92,161));
            var last=new CroppedBitmap(pattern,new Int32Rect(0,114,92,139));
            Check(StudioImages.Match(first,last)==47,"find exact bottom and top overlap at an odd pixel offset");
            var repeated=StudioPattern(92,147,9);
            Check(StudioImages.Match(repeated,repeated)==0 && StudioImages.Match(first,first)==0,
                "ambiguous repeated rows and duplicate frames do not silently trim content");
            var blank=StudioPattern(92,147,1);
            Check(StudioImages.Match(blank,blank)==0 && StudioImages.Match(first,StudioPattern(91,80))==0,
                "blank rows and mismatched widths require manual arrangement");
            var joined=StudioImages.Join(first,last,false,47);
            Check(joined.IsFrozen && joined.PixelWidth==92 && joined.PixelHeight==253 &&
                StudioPixels(joined).SequenceEqual(StudioPixels(pattern)),"stitch removes exactly one copy of the overlap with no scaling");
            RequireFailure(()=>StudioImages.Join(first,last,false,139),"manual overlap must leave some of the next frame");
            RequireFailure(()=>StudioImages.Join(first,blank,true,5),"horizontal joins never trim vertical overlap");
            RequireFailure(()=>StudioImages.Join(StudioPattern(9000,3),StudioPattern(9000,3),true,0),"joined width checked before allocating output");
            var across=StudioImages.Join(first,last,true,0);
            Check(across.PixelWidth==184 && across.PixelHeight==161 && ScreenImages.Pixel(across,93,0)==ScreenImages.Pixel(pattern,1,114) &&
                StudioPixels(across).Last()==0,"horizontal stitching aligns tops and pads with transparency");
            var taller=StudioImages.Join(last,first,true,0);
            Check(ScreenImages.Pixel(taller,183,160)==ScreenImages.Pixel(pattern,91,160),
                "a taller second strip reaches the final pixel of a horizontal join");
            Check(StudioImages.Join(first,last,false,0).PixelHeight==300,"plain vertical joins keep both complete frames");
            var edited=StudioImages.Mark(joined,true,new Point(45,60),new Point(11,20));
            Check(ScreenImages.Pixel(edited,11,20)==ScreenImages.Pixel(edited,16,22) &&
                ScreenImages.Pixel(edited,11,20)!=ScreenImages.Pixel(pattern,11,20) &&
                ScreenImages.Pixel(edited,10,20)==ScreenImages.Pixel(pattern,10,20) &&
                StudioPixels(joined).SequenceEqual(StudioPixels(pattern)),"reverse mosaic drag flattens only the selected pixels and leaves the undo source intact");
            var arrow=StudioImages.Mark(edited,false,new Point(13,110),new Point(80,110));
            var ink=ScreenImages.Pixel(arrow,36,110);
            Check(ink.R>190 && ink.R>ink.G+60 && ink.R>ink.B+60,"horizontal drag draws a visible arrow in output pixels");
            string path=Path.Combine(folder,"拼接 标注.png");
            StudioFiles.SavePng(arrow,path);
            RequireFailure(()=>StudioFiles.SavePng(joined,path),"flattened PNG never overwrites an existing output");
            Check(StudioPixels(ScreenImages.Read(path)).SequenceEqual(StudioPixels(arrow)),"saved PNG contains the composited pixels only");
            RequireFailure(()=>StudioFiles.SavePng(arrow,Path.Combine(folder,"bad.jpg")),"PNG must have its own extension");
            string target=Path.Combine(folder,"临时冲突.png");
            RequireFailure(()=>StudioFiles.WriteNew(target,".png",CancellationToken.None,stream=>{
                stream.WriteByte(42);
                File.WriteAllText(target,"other writer");
            }),"a late collision fails without replacing another writer's file");
            Check(File.ReadAllText(target)=="other writer" && !Directory.EnumerateFiles(folder,"*.part").Any(),
                "a late collision cleans up only this export's staging file");
            using(var cancel=new CancellationTokenSource())
            {
                string stopped=Path.Combine(folder,"已停止.png");
                RequireFailure(()=>StudioFiles.WriteNew(stopped,".png",cancel.Token,stream=>{
                    stream.WriteByte(1);
                    cancel.Cancel();
                }),"cancellation between encoding and publication is honored");
                Check(!File.Exists(stopped) && !Directory.EnumerateFiles(folder,"*.part").Any(),
                    "cancelled outputs disappear completely");
            }
        }

        static void CheckStudioQr(string folder)
        {
            const string payload="零的工具箱 🐉\r\n地点 A+B & #2 / 100%";
            var code=QrCodec.Encode(payload);
            Check(code.IsFrozen && code.PixelWidth==code.PixelHeight && QrCodec.Decode(code)==payload,
                "UTF-8 QR code including emoji and line breaks round trips locally");
            string path=Path.Combine(folder,"二维码 示例.png");
            StudioFiles.SavePng(code,path);
            Check(QrCodec.Decode(ScreenImages.Read(path))==payload,"reopen and decode the exported QR bitmap");
            RequireFailure(()=>QrCodec.Decode(StudioPattern(88,52)),"a picture without a QR reports no code");
            RequireFailure(()=>QrCodec.Encode(""),"empty QR input rejected");
            RequireFailure(()=>QrCodec.Encode(new string('零',1500)),"oversize UTF-8 QR rejected before encoding");
            Check(QrCodec.Link("https://example.org/入口?a=1&b=2#here")!=null &&
                QrCodec.Link("http://192.168.0.2:9090/open")!=null &&
                new[]{"example.com","https://example.org/ text","file:///C:/demo.txt","data:text/plain,demo","javascript:alert(1)",
                    "https://a:b@example.org","http://example.org\\@test.net","https://example.org/\r\n","https://example.org/\u202Eabc"}.All(v=>QrCodec.Link(v)==null),
                "only an explicit single HTTP or HTTPS URL without credentials or hidden text is actionable");
        }

        static void StudioPdfFile(string target,bool locked,params int[] widths)
        {
            using(var document=new PdfDocument())
            {
                foreach(int width in widths)
                {
                    var page=document.AddPage();
                    page.Width=XUnit.FromPoint(width);
                    page.Height=XUnit.FromPoint(400);
                    using(var graphics=XGraphics.FromPdfPage(page))
                        graphics.DrawRectangle(XBrushes.MediumPurple,10,20,width-20,120);
                }
                if(locked)document.SecuritySettings.UserPassword="sample";
                document.Save(target);
            }
        }
        static bool PdfPageWidths(string path,params int[] widths)
        {
            using(var document=PdfReader.Open(path,PdfDocumentOpenMode.Import))
                return document.PageCount==widths.Length && widths.Select((width,index)=>
                    Math.Abs(document.Pages[index].Width.Point-width)<.01 && document.Pages[index].Contents.Elements.Count>0).All(ok=>ok);
        }
        static void CheckStudioPdf(string folder)
        {
            string a=Path.Combine(folder,"清单 A.pdf"),b=Path.Combine(folder,"清单 B.pdf"),locked=Path.Combine(folder,"受保护.pdf");
            StudioPdfFile(a,false,308,319,334);
            StudioPdfFile(b,false,350);
            StudioPdfFile(locked,true,338);
            RequireFailure(()=>PdfKit.Inspect(locked,false),"password-protected PDF remains untouched");
            string ownerOnly=Path.Combine(folder,"禁止提取.pdf");
            using(var document=new PdfDocument())
            {
                document.AddPage();
                document.SecuritySettings.OwnerPassword="owner";
                document.SecuritySettings.PermitExtractContent=false;
                document.Save(ownerOnly);
            }
            RequireFailure(()=>PdfKit.Inspect(ownerOnly,false),"owner-only PDF protection also prevents extraction");
            string damaged=Path.Combine(folder,"已损坏.pdf");
            File.WriteAllText(damaged,"invalid document");
            RequireFailure(()=>PdfKit.Inspect(damaged,false),"reject malformed PDFs during queue validation");
            string oversized=Path.Combine(folder,"超宽.bmp");
            using(var bitmap=new System.Drawing.Bitmap(16385,1))bitmap.Save(oversized,System.Drawing.Imaging.ImageFormat.Bmp);
            RequireFailure(()=>PdfKit.Inspect(oversized,true),"the image dimension limit applies before PDF export");
            var first=PdfKit.Inspect(a,false);
            var last=PdfKit.Inspect(b,false);
            Check(first.Pages==3 && last.Pages==1,"PDF queue reports actual page counts");
            string merged=Path.Combine(folder,"合并.pdf"),excerpt=Path.Combine(folder,"提取.pdf");
            var token=CancellationToken.None;
            PdfKit.Export(new[]{last,first},PdfTask.Merge,"",merged,token);
            Check(PdfPageWidths(merged,350,308,319,334),"merged PDF follows queue order and retains page content");
            PdfKit.Export(new[]{first},PdfTask.Extract,"3， 1-2",excerpt,token);
            Check(PdfPageWidths(excerpt,334,308,319),"page extraction follows typed order including a Chinese comma");
            foreach(string invalid in new[]{"","0","-1","2-1","4","1-2,2","1-","1,,3","1-2147483647"})
                RequireFailure(()=>PdfKit.Export(new[]{first},PdfTask.Extract,invalid,Path.Combine(folder,"invalid.pdf"),token),
                    "reject invalid or repeated PDF pages "+invalid);
            Check(!File.Exists(Path.Combine(folder,"invalid.pdf")),"failed ranges leave no placeholder PDF");
            RequireFailure(()=>PdfKit.Export(new[]{first},PdfTask.Extract,"1",merged,token),"existing PDF output cannot be replaced");
            RequireFailure(()=>PdfKit.Export(new[]{first},PdfTask.Extract,"2",a,token),"cannot replace the source PDF");
            Check(PdfPageWidths(a,308,319,334) && PdfPageWidths(merged,350,308,319,334),"both originals and prior results survive collisions");
            var directory=Directory.CreateDirectory(Path.Combine(folder,"按页拆分")).FullName;
            PdfKit.Export(new[]{first},PdfTask.Split,"",directory,token);
            var parts=Directory.GetFiles(directory,"*.pdf").OrderBy(p=>p).ToArray();
            Check(parts.Length==3 && PdfPageWidths(parts[0],308) && PdfPageWidths(parts[1],319) && PdfPageWidths(parts[2],334),
                "split PDF produces one readable file per page in order");
            File.Delete(parts[0]);
            RequireFailure(()=>PdfKit.Export(new[]{first},PdfTask.Split,"",directory,token),"split preflights all target names");
            Check(!File.Exists(parts[0]) && PdfPageWidths(parts[1],319),"collision on a later page leaves the folder unchanged");
            var landscape=Path.Combine(folder,"图 A.png");
            var portrait=Path.Combine(folder,"图 B.png");
            StudioFiles.SavePng(ScreenImages.Example(),landscape);
            StudioFiles.SavePng(StudioPattern(96,152),portrait);
            var pictures=new[]{PdfKit.Inspect(landscape,true),PdfKit.Inspect(portrait,true)};
            string outputFile=Path.Combine(folder,"图片.pdf");
            PdfKit.Export(pictures,PdfTask.Images,"",outputFile,token);
            using(var outputDoc=PdfReader.Open(outputFile,PdfDocumentOpenMode.Import))
                Check(outputDoc.PageCount==2 && outputDoc.Pages[0].Width.Point>outputDoc.Pages[0].Height.Point &&
                    outputDoc.Pages[1].Width.Point<outputDoc.Pages[1].Height.Point && outputDoc.Pages[1].Contents.Elements.Count>0,
                    "images become separate A4 pages with orientation matched to each picture");
            string cancelled=Path.Combine(folder,"取消.pdf");
            RequireFailure(()=>PdfKit.Export(new[]{first},PdfTask.Extract,"1",cancelled,new CancellationToken(true)),"PDF cancellation observed");
            File.AppendAllText(b,"changed");
            RequireFailure(()=>PdfKit.Export(new[]{first,last},PdfTask.Merge,"",cancelled,token),"changed PDF must be inspected again");
            Check(!File.Exists(cancelled) && !Directory.EnumerateFiles(folder,"*.part").Any(),"no partial export remains after rejection");
        }

        static Grid StudioView(Desk desk,string id)
        {
            var hub=desk.Pages.OfType<EfficiencyPage>().Single();
            desk.ShowPage(desk.Pages.IndexOf(hub));
            hub.OpenTool(EfficiencyPage.Tools.Single(t=>t.Id==id));
            Dispatch();
            var view=(Grid)hub.Get<ContentControl>("Workbench").Content;
            Check(view.IsVisible && view.ActualHeight>240,"open offline workspace for "+id);
            return view;
        }
        static void CheckStudioUi(Desk desk,string folder)
        {
            var studio=StudioView(desk,"studio");
            Check(Control<Image>(studio,"Photo").Source==null && !Control<Button>(studio,"Continue").IsEnabled &&
                !Control<Button>(studio,"Save").IsEnabled,"studio opens without capture or file access");
            Capture(desk,"studio-empty",870,548);
            var qr=StudioView(desk,"qr");
            Check(Control<TextBox>(qr,"Input").Text.Length==0 && Control<Image>(qr,"Code").Source==null &&
                !Control<Button>(qr,"OpenLink").IsEnabled,"QR starts without clipboard, image or browser activity");
            Capture(desk,"studio-qr-empty",870,548);
            var pdf=StudioView(desk,"pdf");
            Check(Control<DataGrid>(pdf,"Table").Items.Count==0 && !Control<Button>(pdf,"Export").IsEnabled,
                "PDF queue starts empty without enumerating personal files");
            Capture(desk,"studio-pdf-empty",870,548);

            StudioView(desk,"studio");
            var editor=(StudioPane)studio.DataContext;
            var photo=Control<Image>(studio,"Photo");
            var example=ScreenImages.Example();
            var first=ScreenImages.Freeze(new CroppedBitmap(example,new Int32Rect(0,0,800,240)));
            var last=ScreenImages.Freeze(new CroppedBitmap(example,new Int32Rect(0,130,800,230)));
            var bounds=new System.Drawing.Rectangle(-802,10,800,240);
            editor.AddImage(()=>first,bounds);
            FinishStudio(editor);
            Check(photo.Source==first && Control<Button>(studio,"Continue").IsEnabled,
                "a committed rectangle, including negative coordinates, enables explicit repeat capture");
            editor.AddImage(()=>last,System.Drawing.Rectangle.Empty);
            FinishStudio(editor);
            var overlap=Control<TextBox>(studio,"Overlap");
            Check(overlap.Text=="110" && !Control<Button>(studio,"Save").IsEnabled,
                "show the detected overlap for review before applying a new strip");
            overlap.Text="230";Dispatch();
            Check(!Control<Button>(studio,"Apply").IsEnabled,"overlap cannot hide the complete second image");
            overlap.Text="108";
            Check(Control<Button>(studio,"Apply").IsEnabled,"a manual cut overrides the proposal");
            Capture(desk,"studio-join-compact",870,548);
            StudioFits(studio,"Apply","CancelJoin","Overlap","Status");
            Click(Control<Button>(studio,"Apply"));
            FinishStudio(editor);
            Check(((BitmapSource)photo.Source).PixelHeight==362,"manual alignment affects the committed result");
            Click(Control<Button>(studio,"Undo"));
            Check(photo.Source==first && Control<Button>(studio,"Continue").IsEnabled,"undo restores the previous image and capture region");
            editor.AddImage(()=>last,System.Drawing.Rectangle.Empty);
            FinishStudio(editor);
            Click(Control<Button>(studio,"Apply"));
            FinishStudio(editor);
            Click(Control<Button>(studio,"Mosaic"));
            editor.Mark(new Point(265,126),new Point(391,176));
            FinishStudio(editor);
            Click(Control<Button>(studio,"Arrow"));
            editor.Mark(new Point(663,109),new Point(569,226));
            FinishStudio(editor);
            var flattened=(BitmapSource)photo.Source;
            Check(ScreenImages.Pixel(flattened,270,153)==ScreenImages.Pixel(flattened,272,154) &&
                ScreenImages.Pixel(flattened,616,167).R>190 && ScreenImages.Pixel(flattened,616,167).G<130,
                "both annotation tools update the visible composite");
            Capture(desk,"studio-compact",870,548);
            StudioFits(studio,"Grab","Continue","Open","Undo","Save","Arrow","Mosaic","Status");
            Click(Control<Button>(studio,"Zoom"));Dispatch();
            double pixels=photo.PointToScreen(new Point(photo.ActualWidth,0)).X-photo.PointToScreen(new Point()).X;
            Check(Math.Abs(pixels-800)<2,"original-size view accounts for the shell's compact scale");
            Click(Control<Button>(studio,"Zoom"));Dispatch();
            desk.Appearance(true,true);
            Capture(desk,"studio-night",870,548);
            desk.Appearance(false,false);
            Capture(desk,"studio-editor",1220,800);
            Click(Control<Button>(studio,"Clear"));
            Check(photo.Source==null && !Control<Button>(studio,"Undo").IsEnabled &&
                !Control<Button>(studio,"Continue").IsEnabled,"clear releases all studio frames and repeat selection");

            StudioView(desk,"qr");
            var qrPane=(QrPane)qr.DataContext;
            var input=Control<TextBox>(qr,"Input");
            var link=Control<Button>(qr,"OpenLink");
            var hub=desk.Pages.OfType<EfficiencyPage>().Single();
            var original=hub.Favorites;
            string visited=null;
            hub.Favorites=new FavoriteContext(folder,address=>visited=address);
            try
            {
                input.Text=new string('零',800);
                Check(!Control<Button>(qr,"Generate").IsEnabled &&
                    Control<TextBlock>(qr,"Status").Foreground==Glass.Brush("Danger"),
                    "oversize QR text explains why the generate action is disabled");
                input.Text="零的工具箱 · 离线二维码 🐉";
                Click(Control<Button>(qr,"Generate"));
                FinishStudio(qrPane);
                Check(QrCodec.Decode((BitmapSource)Control<Image>(qr,"Code").Source)==input.Text &&
                    Control<Button>(qr,"Save").IsEnabled && !link.IsEnabled,"QR generator uses entered text and offers a PNG without opening anything");
                Capture(desk,"studio-qr",1220,800);
                input.Text+="!";
                Check(Control<Image>(qr,"Code").Source==null && !Control<Button>(qr,"Save").IsEnabled,
                    "editing invalidates stale QR output");
                qrPane.Scan(()=>QrCodec.Encode("https://example.org/zero?mode=demo&n=2"));
                FinishStudio(qrPane);
                Check(link.IsEnabled && input.Text=="https://example.org/zero?mode=demo&n=2" && visited==null,
                    "decoded link stays visible and unopened until an explicit click");
                Capture(desk,"studio-qr-compact",870,548);
                StudioFits(qr,"Grab","Open","Generate","Save","OpenLink","Status");
                desk.Appearance(true,true);
                Capture(desk,"studio-qr-night",870,548);
                desk.Appearance(false,false);
                Click(link);
                Check(visited==input.Text,"open only the verified QR target via the injected browser callback");
                input.Text="https://example.net";
                Check(!link.IsEnabled,"editing a result invalidates its browser action");
                qrPane.Scan(()=>QrCodec.Encode("file:///C:/example.txt"));
                FinishStudio(qrPane);
                Check(!link.IsEnabled && Control<Button>(qr,"Copy").IsEnabled,"non-web QR content is copy-only");
                Click(Control<Button>(qr,"Clear"));
            }
            finally { hub.Favorites=original; }

            StudioView(desk,"pdf");
            var pdfPane=(PdfPane)pdf.DataContext;
            var queue=Control<DataGrid>(pdf,"Table");
            string x=Path.Combine(folder,"活动手册.pdf"),y=Path.Combine(folder,"报名表.pdf");
            StudioPdfFile(x,false,320,321,322);
            StudioPdfFile(y,false,359);
            pdfPane.Add(new[]{x,y,x});
            FinishStudio(pdfPane);
            Check(queue.Items.Count==2 && Control<Button>(pdf,"Export").IsEnabled,
                "PDF queue de-duplicates repeated local paths");
            queue.SelectedIndex=1;
            Click(Control<Button>(pdf,"Up"));
            Capture(desk,"studio-pdf",1220,800);
            string destination=Path.Combine(folder,"桌面导出.pdf");
            pdfPane.Export(destination);
            FinishStudio(pdfPane);
            Check(PdfPageWidths(destination,359,320,321,322),"PDF toolbar order controls the saved document");
            Click(Control<Button>(pdf,"Extract"));
            queue.SelectedIndex=1;
            Control<TextBox>(pdf,"Pages").Text="3, 1-2";
            Capture(desk,"studio-pdf-compact",870,548);
            StudioFits(pdf,"Add","Up","Down","Remove","Table","Pages","Export","Status");
            desk.Appearance(true,true);
            Capture(desk,"studio-pdf-night",870,548);
            desk.Appearance(false,false);
            Click(Control<Button>(pdf,"Images"));
            Check(queue.Items.Count==0 && !Control<Button>(pdf,"Export").IsEnabled,
                "picture mode does not treat queued PDFs as photos");
            Click(Control<Button>(pdf,"Merge"));
            Check(queue.Items.Count==2,"switching back retains PDF order");
            Click(Control<Button>(pdf,"Clear"));
            Check(queue.Items.Count==0 && File.Exists(x) && File.Exists(y),"queue removal leaves test source files alone");
        }
        static void StudioFits(Grid view,params string[] controls)
        {
            foreach(string name in controls)
            {
                var part=Control<FrameworkElement>(view,name);
                Point origin=part.TranslatePoint(new Point(),view);
                Check(part.IsVisible && part.ActualHeight>=14 && part.ActualWidth>=30 &&
                    origin.X>=-1 && origin.Y>=-1 && origin.X+part.ActualWidth<=view.ActualWidth+1 && origin.Y+part.ActualHeight<=view.ActualHeight+1,
                    "compact "+view.DataContext.GetType().Name+" reaches "+name);
            }
        }
        static void FinishStudio(EfficiencyPane pane)
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            do
            {
                Dispatch();
                if(!pane.Busy)return;
                Thread.Sleep(10);
            }while(timer.ElapsedMilliseconds<15000);
            throw new TimeoutException("studio workspace did not return to idle");
        }

        static void CheckStudio(Desk desk,string folder)
        {
            folder=Directory.CreateDirectory(Path.Combine(folder,"图片与文档")).FullName;
            Check(new[]{"studio","pdf","qr"}.All(id=>EfficiencyPage.Tools.Any(tool=>tool.Id==id)),
                "capture studio, PDF and QR are available independently in the tool catalog");
            CheckStitching(folder);
            CheckStudioQr(folder);
            CheckStudioPdf(folder);
            CheckStudioUi(desk,folder);
        }
    }
}
