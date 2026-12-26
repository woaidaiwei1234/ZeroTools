using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Text;
using D=System.Drawing;
using Forms=System.Windows.Forms;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Zero
{
    internal static partial class Tests
    {
        static void CheckPortableWorker(BitmapSource source)
        {
            // Exercise the real winexe without bin/ZeroLens.local.ini. In particular
            // the native data loader must work with a non-ASCII installation path.
            string dir=Fixture();
            string portable=Path.Combine(dir,"效率 工具");
            try
            {
                Directory.CreateDirectory(portable);
                string app=Path.Combine(portable,"ZeroTools.exe");
                File.Copy(Path.GetFullPath(@"bin\ZeroTools.exe"),app);
                int w,h;
                byte[] gray=ScreenImages.Gray(source,out w,out h);
                var start=new ProcessStartInfo(app,"--efficiency-ocr"){
                    WorkingDirectory=portable,UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardOutput=true,RedirectStandardInput=true,RedirectStandardError=true,
                    StandardOutputEncoding=new UTF8Encoding(false)
                };
                using(var child=ZeroLens.Children.Start(start))
                {
                    child.ErrorDataReceived+=(s,e)=>{};child.BeginErrorReadLine();
                    using(var writer=new BinaryWriter(child.StandardInput.BaseStream))
                    {
                        writer.Write(w);writer.Write(h);writer.Write(gray);
                    }
                    var reply=child.StandardOutput.ReadToEndAsync();
                    bool done=child.WaitForExit(30000);
                    Check(done && child.ExitCode==0 && reply.Result=="Hello ZeroTools\r\nOffline text sample 2026",
                        "actual suite worker reads verified English data in a Chinese path with spaces");
                    Check(File.Exists(Path.Combine(portable,"LensData","ocr-5.2.0-en-x64","tessdata","eng.traineddata")),
                        "portable worker uses its own local data directory");
                }
            }
            finally
            {
                if(Path.GetFullPath(dir).StartsWith(output+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) &&
                   Path.GetFileName(dir).StartsWith("generated-"))Directory.Delete(dir,true);
            }
        }
        static void CheckScreenTarget()
        {
            var limits=new D.Rectangle(-100,-20,1200,820);
            var start=new D.Point(820,421);
            var end=new D.Point(109,155);
            var bounds=new D.Rectangle(109,155,712,267);
            var hint=new D.Size(405,37);
            var tl=ScreenSelector.TipPosition(end,hint,limits,bounds);
            Check(new D.Rectangle(tl,hint).Bottom<bounds.Top && limits.Contains(new D.Rectangle(tl,hint)),
                "tooltip moves above a reverse drag instead of hiding the first text line");
            var top=new D.Rectangle(-100,-20,780,251);
            var nearTop=ScreenSelector.TipPosition(top.Location,hint,limits,top);
            Check(nearTop.Y>top.Bottom && limits.Contains(new D.Rectangle(nearTop,hint)),
                "a top-edge selection uses room below it, even on negative-coordinate monitors");
            var tall=new D.Rectangle(limits.Left,limits.Top,360,limits.Height);
            var side=ScreenSelector.TipPosition(tall.Location,hint,limits,tall);
            Check(side.X>tall.Right && limits.Contains(new D.Rectangle(side,hint)),
                "a full-height selection uses room on its side");
            var corner=new D.Point(limits.Right-1,limits.Bottom-1);
            var tight=ScreenSelector.TipPosition(corner,hint,limits,limits);
            Check(limits.Contains(new D.Rectangle(tight,hint)),"full-screen selection keeps the hint on the current display");
            var quick=new ScreenTarget(limits,false,false);
            quick.Begin(start);
            Check(quick.Release(end)==Forms.DialogResult.OK && quick.Area==bounds,
                "quick capture keeps the existing one-drag workflow");
            var held=new ScreenTarget(limits,false,true);
            Check(held.Confirm()==Forms.DialogResult.None && !held.Holding && held.Area.IsEmpty,
                "Enter cannot capture the desktop without a rectangle");
            held.Begin(start);
            held.Move(end);
            Check(held.Dragging && held.Area==bounds && held.Confirm()==Forms.DialogResult.None,
                "unfinished drag cannot trigger early read");
            Check(held.Release(end)==Forms.DialogResult.None && held.Holding && !held.Dragging,
                "optional confirmation locks selection instead of reading on release");
            var away=new D.Point(1020,600);
            held.Move(away);
            held.Begin(away);
            Check(held.Release(away)==Forms.DialogResult.None && held.Area==bounds && held.Confirm()==Forms.DialogResult.OK,
                "moving and clicking away preserves the reverse drag until Enter");
            var empty=new ScreenTarget(limits,false,true);
            empty.Begin(end);
            Check(empty.Release(end)==Forms.DialogResult.Cancel && !empty.Holding,"empty drag never arms the capture");
            var color=new ScreenTarget(limits,true,true);
            color.Begin(end);
            Check(color.Release(end)==Forms.DialogResult.None && color.Holding && color.Area==new D.Rectangle(109,155,1,1),
                "lock a single screen pixel before moving a pointer highlight away");
            color.Move(away);
            Check(color.Pointer==end && color.Area.Location==end,"a locked loupe does not follow the mouse");
            color.Nudge(Forms.Keys.Right|Forms.Keys.Shift);
            Check(color.Confirm()==Forms.DialogResult.OK && color.Area==new D.Rectangle(119,155,1,1),
                "nudges update the actual locked sample without changing its size");
            var keyboard=new ScreenTarget(limits,true,true);
            keyboard.Move(start);
            Check(keyboard.Confirm()==Forms.DialogResult.None && keyboard.Holding &&
                keyboard.Confirm()==Forms.DialogResult.OK && keyboard.Area.Location==start,"keyboard can lock and confirm the loupe");
            var instant=new ScreenTarget(limits,true,false);
            instant.Move(start);
            Check(instant.Confirm()==Forms.DialogResult.OK && instant.Area==new D.Rectangle(820,421,1,1),
                "default Enter takes the current pixel without an extra step");
            var direct=new ScreenTarget(limits,true,false);
            direct.Begin(start);
            Check(direct.Release(end)==Forms.DialogResult.OK && direct.Area.Location==end,"quick click uses the release pixel");
            var outside=new ScreenTarget(limits,true,true);
            outside.Begin(end);
            Check(outside.Release(new D.Point(limits.Right,0))==Forms.DialogResult.Cancel && !outside.Holding,
                "off-desktop pixel cannot be armed for confirmation");
        }
        static void WheelPin(PinnedPicture pin,int delta)
        {
            var args=new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,delta);
            args.RoutedEvent=System.Windows.Input.Mouse.MouseWheelEvent;
            pin.RaiseEvent(args);Dispatch();
        }
        static void CheckTinyPin(BitmapSource frame)
        {
            var pin=new PinnedPicture(new CroppedBitmap(frame,new Int32Rect(60,244,2,2)));
            try
            {
                pin.WindowStartupLocation=WindowStartupLocation.Manual;
                pin.Left=pin.Top=-26000;pin.Opacity=0;pin.ShowActivated=false;
                pin.Show();Dispatch();
                var panel=(DockPanel)((Border)pin.Content).Child;
                var photo=panel.Children.OfType<Image>().Single();
                double scale=VisualTreeHelper.GetDpi(photo).DpiScaleX;
                for(int i=0;i<4;i++)WheelPin(pin,120);
                Check(photo.ActualWidth*scale>3,"wheel steps accumulate for a two-pixel crop");
                for(int i=0;i<4;i++)WheelPin(pin,-120);
                Check(Math.Abs(photo.ActualWidth*scale-2)<.6,"opposite wheel steps return a tiny pin to its original size");
            }
            finally {pin.Close();}
        }
        static void CheckSmallPin(BitmapSource frame)
        {
            // A tiny crop must not expand to fill the minimum toolbar window.
            var source=new CroppedBitmap(frame,new Int32Rect(60,244,88,40));
            var pin=new PinnedPicture(source);
            try
            {
                pin.WindowStartupLocation=WindowStartupLocation.Manual;
                pin.Left=pin.Top=-26000;pin.Opacity=0;pin.ShowActivated=false;
                pin.Show();Dispatch();
                var panel=(DockPanel)((Border)pin.Content).Child;
                var photo=panel.Children.OfType<Image>().Single();
                var bar=panel.Children.OfType<DockPanel>().Single();
                var label=bar.Children.OfType<TextBlock>().Single();
                var dpi=VisualTreeHelper.GetDpi(photo);
                Func<int,int,bool> pixels=(w,h)=>Math.Abs(photo.ActualWidth*dpi.DpiScaleX-w)<.6 &&
                    Math.Abs(photo.ActualHeight*dpi.DpiScaleY-h)<.6;
                Check(pixels(88,40) && label.Text=="100%",
                    "88x40 pin opens at original pixels, actual "+label.Text);
                pin.Zoom(.5);Dispatch();
                Check(pixels(44,20) && label.Text=="50%" && pin.ActualWidth>=pin.MinWidth,
                    "small pin shrinks below the toolbar size without clipping its controls");
                pin.Zoom(2);Dispatch();
                Check(pixels(176,80) && label.Text=="200%","small pin can zoom in past the minimum height");
                Click(bar.Children.OfType<Button>().Single(b=>(string)b.Content=="1:1"));Dispatch();
                Check(pixels(88,40) && label.Text=="100%","1:1 restores a small crop at native resolution");
                WheelPin(pin,-120);
                Check(pixels(75,34),"one downward wheel step reduces a small crop below 100%");
                WheelPin(pin,120);
                Check(pixels(88,40) && label.Text=="100%","an opposite wheel step restores the crop");
                WheelPin(pin,-240);
                Check(pixels(63,29),"two notches in one wheel event apply two zoom steps");
                WheelPin(pin,120);WheelPin(pin,120);
                Check(pixels(88,40),"two separate notches reverse one combined wheel event");
                WheelPin(pin,-60);WheelPin(pin,-60);
                Check(pixels(75,34),"two partial touchpad events have the effect of one wheel notch");
                pin.Width=360;pin.Height=205;Dispatch();
                Check(photo.ActualWidth*dpi.DpiScaleX>160,"manually resizing the window releases extra margins");
                pin.Zoom(1);Dispatch();
                Check(pixels(88,40),"reset after manual resize restores original pixels");
            }
            finally {pin.Close();}
        }
        static void CheckScreenCore(Desk desk)
        {
            var area=ScreenSelector.SelectedArea(new D.Point(12,8),new D.Point(-10,-10),new D.Rectangle(-200,-80,430,170));
            Check(area==new D.Rectangle(-10,-10,23,19),"reverse drag crosses negative monitor coordinates with inclusive end pixels");
            Check(ScreenSelector.SelectedArea(new D.Point(0,5),new D.Point(0,5),new D.Rectangle(0,0,20,20)).IsEmpty,"click is not a capture");
            Check(ScreenSelector.SelectedArea(new D.Point(-50,-50),new D.Point(48,44),new D.Rectangle(0,0,40,40))==
                new D.Rectangle(0,0,40,40),"clamp selection to screen bounds");
            var limits=new D.Rectangle(-12,-9,30,20);
            var cursor=new D.Point(-8,9);
            var right=System.Windows.Forms.Keys.Right;
            Check(ScreenSelector.Nudge(cursor,right,limits)==new D.Point(-7,9) &&
                ScreenSelector.Nudge(cursor,right|System.Windows.Forms.Keys.Shift,limits)==new D.Point(2,9),
                "loupe only moves the sample, with precise and faster keyboard steps");
            Check(ScreenSelector.Nudge(new D.Point(17,0),right,limits)==new D.Point(17,0) &&
                ScreenSelector.Nudge(cursor,System.Windows.Forms.Keys.Left|System.Windows.Forms.Keys.Shift,limits)==new D.Point(-12,9),
                "nudge stays inside virtual screen, including negative edges");
            var frame=ScreenImages.Example();
            CheckPortableWorker(frame);
            var color=ScreenImages.Pixel(frame,85,275);
            Check(ScreenImages.Hex(color)=="#6454ED" && ScreenImages.Rgb(color)=="rgb(100, 84, 237)","sample uses source pixels without resampling or channel swaps");
            RequireFailure(()=>ScreenImages.Pixel(frame,800,360),"out-of-bounds source color rejected");
            string dir=Fixture();
            var file=Path.Combine(dir,"选择区域.png");
            try
            {
                ScreenImages.SavePng(frame,file);
                var restored=ScreenImages.Read(file);
                Check(restored.IsFrozen && restored.PixelWidth==800 && restored.PixelHeight==360 &&
                    ScreenImages.Pixel(restored,85,275)==color,"PNG round trip retains selection pixels and size");
                RequireFailure(()=>ScreenImages.SavePng(frame,file),"save never overwrites a file");
                File.Delete(file);
                Check(ScreenImages.Pixel(restored,85,275)==color,"loaded bitmap is detached and file unlocked");
                RequireFailure(()=>ScreenImages.Read(@"\\server\ignore.png"),"image tool rejects UNC before reading");
                RequireFailure(()=>ScreenImages.SavePng(frame,Path.Combine(dir,"not-an-image.txt")),"reject misleading PNG extension");
            }
            finally{if(File.Exists(file))File.Delete(file);Directory.Delete(dir);}
            RequireFailure(()=>ScreenOcr.Read(frame,new CancellationToken(true)),"cancel before starting native OCR");
            using(var sample=new D.Bitmap(640,112))
            using(var graphics=D.Graphics.FromImage(sample))
            using(var font=new D.Font("Segoe UI",35,D.FontStyle.Regular,D.GraphicsUnit.Pixel))
            {
                graphics.Clear(D.Color.FromArgb(26,32,45));
                graphics.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                graphics.DrawString("Project review 4827",font,D.Brushes.White,30,27);
                var dark=ScreenOcr.Read(ScreenImages.FromDrawing(sample),CancellationToken.None);
                Check(dark=="Project review 4827","separate dark-background English OCR fixture");
            }
            // Match the type and margins of the four digits on the local screen test card.
            using(var card=new D.Bitmap(520,320))
            using(var g=D.Graphics.FromImage(card))
            using(var medium=new D.Font("Segoe UI",31,D.FontStyle.Regular,D.GraphicsUnit.Pixel))
            using(var ink=new D.SolidBrush(D.Color.FromArgb(23,32,53)))
            {
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                foreach(string word in new[]{"482/","4827","7/17","A/7"})
                {
                    g.Clear(D.Color.White);
                    g.DrawString("Project review "+word,medium,ink,146,238);
                    var crop=new CroppedBitmap(ScreenImages.FromDrawing(card),new Int32Rect(344,240,88,40));
                    var single=ScreenOcr.Read(crop,CancellationToken.None);
                    Check(single==word,"single-line OCR distinguishes digits and slashes, expected "+word+", actual "+single);
                }
            }
            CheckSmallPin(frame);
            CheckTinyPin(frame);
            var pin=new PinnedPicture(frame);
            try
            {
                pin.WindowStartupLocation=WindowStartupLocation.Manual;
                pin.Left=pin.Top=-26000;pin.Opacity=0;pin.ShowActivated=false;
                pin.Show();Dispatch();
                Check(pin.Topmost && !pin.ShowInTaskbar && pin.Owner==null && pin.IsVisible,"pin stays independent of the minimized main window");
                double before=pin.Width;
                pin.Zoom(.5);Dispatch();
                Check(pin.Width<before && pin.Width>=pin.MinWidth,"pin zoom changes display size");
                desk.Appearance(true,true);
                Check(((Border)pin.Content).Background==Glass.Brush("Panel"),"open pin follows theme changes");
            }
            finally {pin.Close();desk.Appearance(false,false);}
            Check(!Application.Current.Windows.OfType<PinnedPicture>().Any(),"closing an independent pin releases the window");
        }
        static void CheckScreens(Desk desk)
        {
            CheckScreenTarget();
            CheckScreenCore(desk);
            var screen=Workspace(desk,"选区截图");
            var image=Control<Image>(screen,"Photo");
            Check(image.Source==null && !Control<Button>(screen,"Save").IsEnabled && desk.IsVisible,
                "screen command opens idle without reading screen or clipboard");
            Capture(desk,"efficiency-screen-compact",870,548);
            var wait=Control<CheckBox>(screen,"WaitForEnter");
            Check(wait.IsVisible && wait.IsChecked==false && wait.ActualWidth>=128 && wait.ActualHeight>=20 &&
                wait.TranslatePoint(new Point(wait.ActualWidth,0),screen).X<Control<Button>(screen,"Example").TranslatePoint(new Point(),screen).X,
                "optional pointer confirmation is off and fits the narrow screen toolbar");
            var note=Control<TextBlock>(screen,"Status");
            Check(note.IsVisible && note.Text.Contains("光晕") && note.Text.Contains((string)wait.Content),
                "quick mode points to the available pointer highlight workaround before capture");
            var quickHelp=note.Text;
            wait.IsChecked=true;Dispatch();
            Check(note.Text!=quickHelp && note.Text.Contains("回车") && note.Text.Contains("移开") &&
                image.Source==null,"switching to confirmation explains the gesture without capturing");
            Click(Control<Button>(screen,"Example"));
            Dispatch();
            var bitmap=image.Source as BitmapSource;
            Check(bitmap!=null && bitmap.IsFrozen && bitmap.PixelWidth>=600 && Control<Button>(screen,"Save").IsEnabled,
                "offline sample provides a full-resolution preview");
            Capture(desk,"efficiency-screen",1220,800);
            Workspace(desk,"贴图置顶");
            Check(Control<Button>(screen,"PinImage").IsEnabled && image.Source==bitmap,"pin reuses the explicitly selected image");
            Workspace(desk,"取色");
            Check(Control<TextBox>(screen,"Hex").Text=="" && !Control<Button>(screen,"CopyHex").IsEnabled,
                "color picker waits for an explicit pixel selection");
            Check(wait.IsChecked==true && image.Source==bitmap && Control<TextBox>(screen,"Hex").Text=="",
                "all screen tools share confirmation for this session without triggering a capture");
            Capture(desk,"efficiency-color-confirm-compact",870,548);
            desk.Appearance(true,true);
            Capture(desk,"efficiency-color-confirm-compact-night",870,548);
            Check(wait.IsVisible && wait.IsChecked==true && Control<Button>(screen,"Grab").IsEnabled &&
                wait.ActualWidth>=wait.DesiredSize.Width-1 && wait.ActualWidth>100,"confirmation remains readable and active in dark compact mode");
            desk.Appearance(false,false);
            wait.IsChecked=false;Dispatch();
            Check(note.Text.Contains("光晕") && note.Text.Contains((string)wait.Content) && note.Text.Contains("方向键") &&
                image.Source==bitmap && Control<TextBox>(screen,"Hex").Text=="",
                "returning to direct sampling restores the color warning without taking a sample");
            Click(Control<Button>(screen,"Center"));
            Check(Control<TextBox>(screen,"Hex").Text=="#FFFFFF" && Control<TextBox>(screen,"Rgb").Text=="rgb(255, 255, 255)",
                "sample center in both color formats");
            Workspace(desk,"英文 OCR");
            var read=Control<Button>(screen,"Read");
            var result=Control<TextBox>(screen,"OcrText");
            Check(result.Text=="" && read.IsEnabled && !Control<Button>(screen,"CopyText").IsEnabled,"no OCR before a read request");
            Click(read);
            PumpUntil(()=>Control<Button>(screen,"Grab").IsEnabled,"offline OCR worker",35);
            Check(result.Text.Contains("Hello") && result.Text.Contains("2026") && result.Text.Contains("\n") &&
                Control<Button>(screen,"CopyText").IsEnabled,"embedded English OCR reads real generated lines including numbers");
            Check(result.Text=="Hello ZeroTools\r\nOffline text sample 2026","sample swatches must not become spurious OCR text");
            Snap(desk,"efficiency-ocr");
            Capture(desk,"efficiency-ocr-compact",870,548);
            Check(result.ActualHeight>=85 && image.ActualWidth>260,"image and extracted text both readable at minimum size");
            Click(read);Click(read);
            PumpUntil(()=>Control<Button>(screen,"Grab").IsEnabled,"cancel offline OCR");
            Check(Control<TextBlock>(screen,"Status").Text.Contains("取消") && image.Source==bitmap,"OCR cancellation preserves image");
            Click(Control<Button>(screen,"Clear"));
            Check(image.Source==null && result.Text=="" && !read.IsEnabled && !Control<Button>(screen,"CopyText").IsEnabled &&
                Control<TextBox>(screen,"Hex").Text=="","clear releases preview, color and recognized text");
        }
    }
}
