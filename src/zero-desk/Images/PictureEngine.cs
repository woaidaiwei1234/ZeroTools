using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Zero
{
    internal enum SaveAs { Original, Jpeg, Png }
    internal sealed class PictureSettings
    {
        public int LongEdge = 1600;
        public int Quality = 85;
        public SaveAs Format = SaveAs.Original;

        public void Validate()
        {
            if (LongEdge<160 || LongEdge>4096 || Quality<50 || Quality>96)
                throw new ArgumentException("长边范围 160 到 4096 像素，JPEG 质量 50 到 96。");
        }
    }
    internal sealed class Picture
    {
        public string Full { get; set; }
        public string Name { get { return Path.GetFileName(Full); } }
        public Stamp Stamp;
        public int Width, Height, Orientation = 1;
        public bool Png;
        public string Error="";
        public string State { get; set; }
        public string Dimensions { get { return Width==0 ? "—" : (Orientation>=5 ? Height+" × "+Width : Width+" × "+Height); } }
        public string OriginalSize { get { return Width==0 ? "—" : Ui.Bytes(Stamp.Size); } }
        public string Tone { get { return Error.Length>0 ? "#AB394E" : "#326B62"; } }
        public bool AsPng(PictureSettings options)
        {
            return options.Format==SaveAs.Png || (options.Format==SaveAs.Original && Png);
        }
        public void Fit(int cap, out int w, out int h)
        {
            double ratio = Math.Min(1.0,(double)cap / Math.Max(Width,Height));
            w = Math.Max(1,(int)Math.Round(Width*ratio));
            h = Math.Max(1,(int)Math.Round(Height*ratio));
        }
        public string Target(PictureSettings options)
        {
            if (Error.Length>0) return Error;
            int w,h;
            Fit(options.LongEdge,out w,out h);
            return (Orientation>=5 ? h+" × "+w : w+" × "+h) + (AsPng(options) ? "   PNG" : "   JPEG");
        }
    }
    internal sealed class ExportReport
    {
        public string Directory;
        public int Saved, Skipped;
        public long Before, After;
        public bool Cancelled;
    }

    internal static class PictureEngine
    {
        public const int MaxImages=80;
        const string OrientationPath="/app1/ifd/{ushort=274}";

        static string SourcePath(string raw)
        {
            string full=LocalFiles.LocalPath(raw);
            string folder=LocalFiles.DirectoryPath(Path.GetDirectoryName(full));
            return Path.Combine(folder,Path.GetFileName(full));
        }
        static FileStream Read(Picture pic, bool probing)
        {
            if (!String.Equals(SourcePath(pic.Full),pic.Full,StringComparison.Ordinal)) throw new IOException("源目录发生变化");
            var handle=LocalFiles.OpenFile(pic.Full,LocalFiles.ReadData,FileShare.Read);
            try
            {
                var current=LocalFiles.Info(handle);
                if (current.Size==0 || current.Size>40L*1024*1024) throw new IOException("空文件或超过 40 MiB");
                if (probing) pic.Stamp=current;
                else if (!pic.Stamp.SameFile(current)) throw new IOException("源文件变化，请重选");
                return new FileStream(handle,FileAccess.Read,65536,false);
            }
            catch { handle.Dispose(); throw; }
        }
        static void CheckPng(Stream input)
        {
            var r = new BinaryReader(input,Encoding.ASCII,true);
            if (r.ReadUInt64()!=0x0A1A0A0D474E5089UL) throw new IOException("PNG 格式不正确");
            while(input.Position+12<=input.Length)
            {
                var len=System.Net.IPAddress.NetworkToHostOrder(r.ReadInt32());
                if(len<0 || len>input.Length-input.Position-8) throw new IOException("PNG 数据不完整");
                string key=Encoding.ASCII.GetString(r.ReadBytes(4));
                if(key=="acTL") throw new IOException("不处理动画 PNG");
                if(key=="IDAT") break;
                input.Position += len+4;
            }
            input.Position=0;
        }

        static void Inspect(Picture pic)
        {
            pic.Full=SourcePath(pic.Full);
            string ext=Path.GetExtension(pic.Full).ToLowerInvariant();
            if(ext!=".png" && ext!=".jpg" && ext!=".jpeg") throw new IOException("仅支持 JPG 和 PNG");
            pic.Png=ext==".png";
            using(var input=Read(pic,true))
            {
                if(pic.Png) CheckPng(input);
                BitmapDecoder decoder = pic.Png ?
                    (BitmapDecoder)new PngBitmapDecoder(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None) :
                    new JpegBitmapDecoder(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
                if(decoder.Frames.Count!=1) throw new IOException("只支持单帧图片");
                var frame=decoder.Frames[0];
                int w=frame.PixelWidth, h=frame.PixelHeight;
                if(w<=0 || h<=0 || w>32000 || h>32000 || (long)w*h>48000000L)
                    throw new IOException("像素数过大或无效");
                if(!pic.Png)
                {
                    var metadata = frame.Metadata as BitmapMetadata;
                    if(metadata!=null && metadata.ContainsQuery(OrientationPath))
                    {
                        var value=metadata.GetQuery(OrientationPath);
                        int o=Convert.ToInt32(value,CultureInfo.InvariantCulture);
                        if(o>=1 && o<=8) pic.Orientation=o;
                    }
                }
                pic.Width=w; pic.Height=h;
            }
        }

        public static List<Picture> InspectAll(IEnumerable<string> paths, CancellationToken token)
        {
            var names=paths.Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxImages+1).ToList();
            if(names.Count==0 || names.Count>MaxImages) throw new ArgumentException("每批请选择 1 到 80 张图片。");
            var list=new List<Picture>();
            foreach(var path in names)
            {
                token.ThrowIfCancellationRequested();
                var pic=new Picture { Full=path };
                try { Inspect(pic); }
                catch(Exception ex)
                {
                    if (ex is OutOfMemoryException) throw;
                    pic.Error=ex is IOException ? Ui.Line(ex.Message) : "无法读取此图片";
                    pic.State=pic.Error;
                }
                list.Add(pic);
            }
            return list;
        }

        // Transform into a fresh pixel buffer. No camera metadata or thumbnail
        // is carried across. JPEG uses a white matte for transparent content.
        internal static BitmapSource Orient(BitmapSource input,int orientation,bool png,CancellationToken cancel)
        {
            int w=input.PixelWidth,h=input.PixelHeight;
            int width=orientation>=5 ? h : w, height=orientation>=5 ? w : h;
            int channels=png ? 4 : 3;
            var image=input.Format==PixelFormats.Bgra32 ? input :
                new FormatConvertedBitmap(input,PixelFormats.Bgra32,null,0);
            byte[] source=new byte[checked(w*h*4)];
            image.CopyPixels(source,w*4,0);
            byte[] output=new byte[checked(width*height*channels)];
            for(int y=0;y<h;y++)
            {
                if((y&31)==0) cancel.ThrowIfCancellationRequested();
                for(int x=0;x<w;x++)
                {
                    int dx=x,dy=y;
                    switch(orientation)
                    {
                        case 2: dx=w-1-x; break;
                        case 3: dx=w-1-x;dy=h-1-y; break;
                        case 4: dy=h-1-y; break;
                        case 5: dx=y;dy=x; break;
                        case 6: dx=h-1-y;dy=x; break;
                        case 7: dx=h-1-y;dy=w-1-x; break;
                        case 8: dx=y;dy=w-1-x; break;
                    }
                    int pos=(y*w+x)*4, dest=(dy*width+dx)*channels, alpha=source[pos+3];
                    if(png || alpha==255)
                    {
                        output[dest]=source[pos]; output[dest+1]=source[pos+1]; output[dest+2]=source[pos+2];
                        if(png) output[dest+3]=(byte)alpha;
                    }
                    else
                    {
                        for(int c=0;c<3;c++) output[dest+c]=(byte)((source[pos+c]*alpha+255*(255-alpha)+127)/255);
                    }
                }
            }
            var result=BitmapSource.Create(width,height,96,96,png?PixelFormats.Bgra32:PixelFormats.Bgr24,null,output,width*channels);
            result.Freeze();
            return result;
        }
        public static byte[] Encode(Picture pic, PictureSettings options, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            options.Validate();
            if (pic.Error!="") throw new IOException(pic.Error);
            int w,h;
            pic.Fit(options.LongEdge,out w,out h);
            bool png=pic.AsPng(options);
            var image=new BitmapImage();
            using(var file=Read(pic,false))
            {
                image.BeginInit();
                image.CacheOption=BitmapCacheOption.OnLoad;
                image.StreamSource=file;
                image.DecodePixelWidth=w;
                image.DecodePixelHeight=h;
                image.EndInit();
                image.Freeze();
            }
            token.ThrowIfCancellationRequested();
            var pixels=Orient(image,pic.Orientation,png,token);
            BitmapEncoder encoder=png ? (BitmapEncoder)new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel=options.Quality };
            encoder.Frames.Add(BitmapFrame.Create(pixels));
            using(var output=new MemoryStream())
            {
                encoder.Save(output);
                token.ThrowIfCancellationRequested();
                return output.ToArray();
            }
        }

        public static string Destination(string parent)
        {
            string prefix="ZeroImages-"+DateTime.Now.ToString("yyyyMMdd-HHmmss",CultureInfo.InvariantCulture);
            var path=Path.Combine(LocalFiles.DirectoryPath(parent),prefix+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
            if (path.Length>212) throw new PathTooLongException("请使用较短的输出路径。");
            if(Directory.Exists(path)||File.Exists(path)) throw new IOException("目标已存在，请重新选择。");
            return path;
        }
        internal static string OutputName(Picture file,int index,bool png,int available)
        {
            string stem=Path.GetFileNameWithoutExtension(file.Full);
            int n=Math.Min(stem.Length,Math.Min(96,available-10));
            if(n>0 && Char.IsHighSurrogate(stem[n-1])) --n;
            if(n<0) throw new PathTooLongException();
            return (index+1).ToString("D3",CultureInfo.InvariantCulture)+"_"+stem.Substring(0,n)+(png?".png":".jpg");
        }
        public static ExportReport Export(IList<Picture> selection,PictureSettings options,string folder,CancellationToken token,IProgress<string> progress)
        {
            options.Validate();
            if (selection.Count>MaxImages || selection.Count==0) throw new ArgumentException("请选择 1 到 80 张图片。");
            if (Directory.Exists(folder)||File.Exists(folder)) throw new IOException("目标已存在，请重新选择。");
            var result=new ExportReport { Directory=folder };
            for (int i=0;i<selection.Count;i++)
            {
                var pic=selection[i];
                if(token.IsCancellationRequested) { result.Cancelled=true; break; }
                if (pic.Error!="") { result.Skipped++; continue; }
                if(progress!=null) progress.Report("正在导出 "+(i+1)+" / "+selection.Count+"    ·    "+pic.Name);
                try
                {
                    byte[] bytes=Encode(pic,options,token);
                    token.ThrowIfCancellationRequested();
                    if(result.Saved==0) Directory.CreateDirectory(folder);
                    if(!String.Equals(LocalFiles.DirectoryPath(folder),folder,StringComparison.Ordinal))
                        throw new IOException("输出位置发生变化");
                    string target=Path.Combine(folder,OutputName(pic,i,pic.AsPng(options),258-folder.Length));
                    // Only a new path is opened for writing. Publish only after
                    // a complete write. A failed write may leave an explicit .part.
                    string pending=Path.Combine(folder,Guid.NewGuid().ToString("N")+".part");
                    using(var stream=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    {
                        stream.Write(bytes,0,bytes.Length);
                        stream.Flush(true);
                    }
                    File.Move(pending,target);
                    pic.State="已导出   "+Ui.Bytes(bytes.Length);
                    result.Before+=pic.Stamp.Size;
                    result.After+=bytes.Length;
                    result.Saved++;
                }
                catch(OperationCanceledException) { result.Cancelled=true; break; }
                catch(Exception ex)
                {
                    if (ex is OutOfMemoryException) throw;
                    result.Skipped++;
                    pic.State="失败   "+Ui.Line(ex.Message);
                }
            }
            return result;
        }
    }
}
