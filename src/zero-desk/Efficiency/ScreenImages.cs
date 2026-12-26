using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using D=System.Drawing;
using Imaging=System.Drawing.Imaging;

namespace Zero
{
    internal static class ScreenImages
    {
        static void Limit(int w,int h)
        {
            if(w<1 || h<1 || w>16384 || h>16384 || (long)w*h>32000000)
                throw new ArgumentException("图像尺寸超出范围，请选择较小的区域或图片。");
        }
        internal static BitmapSource Freeze(BitmapSource image)
        {
            if(image==null)throw new ArgumentException("没有可用的图片。");
            Limit(image.PixelWidth,image.PixelHeight);
            if(!image.IsFrozen)
            {
                if(!image.CanFreeze)image=new WriteableBitmap(image);
                image.Freeze();
            }
            return image;
        }
        internal static BitmapSource FromDrawing(D.Bitmap frame)
        {
            Limit(frame.Width,frame.Height);
            var rect=new D.Rectangle(0,0,frame.Width,frame.Height);
            var bits=frame.LockBits(rect,Imaging.ImageLockMode.ReadOnly,Imaging.PixelFormat.Format32bppRgb);
            try
            {
                return Freeze(BitmapSource.Create(frame.Width,frame.Height,96,96,PixelFormats.Bgr32,null,
                    bits.Scan0,bits.Stride*frame.Height,bits.Stride));
            }
            finally { frame.UnlockBits(bits); }
        }
        internal static BitmapSource Example()
        {
            using(var frame=new D.Bitmap(800,360,Imaging.PixelFormat.Format32bppRgb))
            using(var g=D.Graphics.FromImage(frame))
            using(var title=new D.Font("Segoe UI",48,D.FontStyle.Bold,D.GraphicsUnit.Pixel))
            using(var subtitle=new D.Font("Segoe UI",34,D.FontStyle.Regular,D.GraphicsUnit.Pixel))
            using(var ink=new D.SolidBrush(D.Color.FromArgb(23,32,53)))
            {
                g.Clear(D.Color.White);
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.DrawString("Hello ZeroTools",title,ink,52,55);
                g.DrawString("Offline text sample 2026",subtitle,ink,54,131);
                int[] colors={0x6454ed,0x9085ff,0x439ce7,0x20b798,0xffae60,0xf17c9d};
                for(int i=0;i<colors.Length;i++)
                    using(var brush=new D.SolidBrush(D.Color.FromArgb(unchecked((int)0xff000000)|colors[i])))
                        g.FillRectangle(brush,60+i*115,241,104,60);
                return FromDrawing(frame);
            }
        }
        internal static BitmapSource Read(string path)
        {
            string full=FileChecks.FilePath(path);
            using(var handle=LocalFiles.OpenFile(full,LocalFiles.ReadData,FileShare.Read))
            {
                var stamp=LocalFiles.Info(handle);
                if(stamp.Size>96L*1024*1024)throw new IOException("图片文件过大，请选择不超过 96 MiB 的本机图片。");
                using(var stream=new FileStream(handle,FileAccess.Read))
                {
                    var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
                    if(decoder.Frames.Count==0)throw new IOException("未找到图片。");
                    var source=decoder.Frames[0];
                    Limit(source.PixelWidth,source.PixelHeight);
                    // Detach from the decoder so no file stays locked by the preview.
                    return Freeze(new WriteableBitmap(source));
                }
            }
        }
        internal static void SavePng(BitmapSource source,string file)
        {
            var path=FileChecks.FilePath(file);
            if(!String.Equals(Path.GetExtension(path),".png",StringComparison.OrdinalIgnoreCase))
                throw new IOException("请使用 .png 扩展名。");
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                encoder.Save(stream);
        }
        internal static Color Pixel(BitmapSource image,int x,int y)
        {
            if(x<0 || y<0 || x>=image.PixelWidth || y>=image.PixelHeight)throw new ArgumentOutOfRangeException();
            var area=new CroppedBitmap(image,new Int32Rect(x,y,1,1));
            var pixel=new FormatConvertedBitmap(area,PixelFormats.Bgra32,null,0);
            var bytes=new byte[4];pixel.CopyPixels(bytes,4,0);
            return Color.FromRgb(bytes[2],bytes[1],bytes[0]);
        }
        internal static string Hex(Color c){return String.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B);}
        internal static string Rgb(Color c){return String.Format("rgb({0}, {1}, {2})",c.R,c.G,c.B);}

        // No desktop snapshot is held while dragging. Read just the committed
        // rectangle after the selection window has left the compositor.
        internal static BitmapSource Grab(D.Rectangle area)
        {
            Limit(area.Width,area.Height);
            using(var frame=new D.Bitmap(area.Width,area.Height,Imaging.PixelFormat.Format32bppRgb))
            using(var graphics=D.Graphics.FromImage(frame))
            {
                graphics.CopyFromScreen(area.Location,D.Point.Empty,area.Size,D.CopyPixelOperation.SourceCopy);
                return FromDrawing(frame);
            }
        }
        internal static byte[] Gray(BitmapSource original,out int width,out int height)
        {
            int w=original.PixelWidth,h=original.PixelHeight;
            Limit(w,h);
            double factor=Math.Min(2.4,Math.Sqrt(5200000.0/(w*(double)h)));
            factor=Math.Min(factor,Math.Min(6200.0/w,6200.0/h));
            width=Math.Max(1,(int)Math.Round(w*factor));
            height=Math.Max(1,(int)Math.Round(h*factor));
            using(var source=new D.Bitmap(w,h,Imaging.PixelFormat.Format32bppArgb))
            {
                var pixels=source.LockBits(new D.Rectangle(0,0,w,h),Imaging.ImageLockMode.WriteOnly,Imaging.PixelFormat.Format32bppArgb);
                try
                {
                    var converted=new FormatConvertedBitmap(original,PixelFormats.Bgra32,null,0);
                    converted.CopyPixels(new Int32Rect(0,0,w,h),pixels.Scan0,pixels.Stride*h,pixels.Stride);
                }
                finally { source.UnlockBits(pixels); }
                using(var scaled=new D.Bitmap(width,height,Imaging.PixelFormat.Format24bppRgb))
                {
                    using(var g=D.Graphics.FromImage(scaled))
                    {
                        g.Clear(D.Color.White);
                        g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
                        g.DrawImage(source,new D.Rectangle(0,0,width,height),0,0,w,h,D.GraphicsUnit.Pixel);
                    }
                    return ZeroLens.Optical.Gray(scaled);
                }
            }
        }
    }
}
