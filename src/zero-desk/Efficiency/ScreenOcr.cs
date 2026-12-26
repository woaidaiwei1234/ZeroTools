using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Media.Imaging;
using ZeroLens;

namespace Zero
{
    // A separate, short-lived worker shares only the verified English payload
    // with Lens. Its stdin is a bounded grey raster; stdout contains plain text.
    internal static class ScreenOcr
    {
        const string Argument="--efficiency-ocr";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false);
        internal static bool IsWorker(string[] args){return args.Length==1 && args[0]==Argument;}

        sealed class Reading
        {
            internal string Text;
            internal double Confidence;
            internal int Height;
            internal bool SingleLine {get{return Text.Length>0 && Text.IndexOf('\n')<0;}}
        }
        static Reading Transcript(string tsv)
        {
            int tallest=0,words=0;
            double total=0;
            string line=null;
            var output=new StringBuilder();
            using(var rows=new StringReader(tsv))
            {
                string row;
                while((row=rows.ReadLine())!=null)
                {
                    if(!row.StartsWith("5\t",StringComparison.Ordinal))continue;
                    var fields=row.Split('\t');
                    if(fields.Length!=12 || String.IsNullOrWhiteSpace(fields[11]))continue;
                    string key=fields[1]+"/"+fields[2]+"/"+fields[3]+"/"+fields[4];
                    if(line!=null)output.Append(key==line?" ":"\r\n");
                    line=key;
                    output.Append(fields[11].Trim());
                    int height;double confidence;
                    if(Int32.TryParse(fields[9],NumberStyles.Integer,CultureInfo.InvariantCulture,out height))
                        tallest=Math.Max(tallest,height);
                    if(Double.TryParse(fields[10],NumberStyles.Float,CultureInfo.InvariantCulture,out confidence) &&
                        confidence>=0 && confidence<=100){total+=confidence;words++;}
                }
            }
            return new Reading {Text=output.ToString(),Height=tallest,Confidence=words==0?0:total/words};
        }
        static Reading Recognize(Optical engine,byte[] gray,int w,int h)
        {
            // Automatic layout ignores swatches. A very tight selection may
            // require the block layout before it yields any text.
            var result=Transcript(engine.Recognize(gray,w,h,3));
            return result.Text.Length==0?Transcript(engine.Recognize(gray,w,h,6)):result;
        }
        static string Extract(Optical engine,byte[] gray,int w,int h)
        {
            var first=Recognize(engine,gray,w,h);
            // Small screenshots are enlarged for fine print. Already-large
            // letters can lose detail in OCR at that scale. Retry only an
            // uncertain single line, using the same pixels in the same worker.
            if(h>256 || w>2048 || !first.SingleLine || first.Height<40 || first.Confidence>=90)
                return first.Text;
            int width=(w+1)/2,height=(h+1)/2;
            var smaller=new byte[width*height];
            for(int y=0,i=0;y<h;y+=2)
            {
                int a=y*w,b=Math.Min(y+1,h-1)*w;
                for(int x=0;x<w;x+=2)
                {
                    int end=Math.Min(x+1,w-1);
                    smaller[i++]=(byte)((gray[a+x]+gray[a+end]+gray[b+x]+gray[b+end]+2)/4);
                }
            }
            var second=Recognize(engine,smaller,width,height);
            // Retain the first reading on a tie, a missing line or a fragment.
            return second.SingleLine && second.Text.Length*2>=first.Text.Length &&
                second.Confidence>=65 && second.Confidence>first.Confidence+5?second.Text:first.Text;
        }
        internal static int Serve()
        {
            try
            {
                using(var input=new BinaryReader(Console.OpenStandardInput()))
                using(var output=new StreamWriter(Console.OpenStandardOutput(),Utf8))
                using(var engine=new Optical())
                {
                    int w=input.ReadInt32(),h=input.ReadInt32();
                    if(w<1 || h<1 || w>6200 || h>6200 || w*h>5300000)return 2;
                    var gray=input.ReadBytes(w*h);
                    if(gray.Length!=w*h)return 2;
                    output.Write(Extract(engine,gray,w,h));
                    return 0;
                }
            }
            catch(InvalidDataException){return 3;}
            catch(DllNotFoundException){return 4;}
            catch(UnauthorizedAccessException){return 5;}
            catch(Exception){return 1;}
        }

        internal static string Read(BitmapSource source,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            int width,height;
            var gray=ScreenImages.Gray(source,out width,out height);
            cancel.ThrowIfCancellationRequested();
            var start=new ProcessStartInfo(Probe.Exe,Argument){
                WorkingDirectory=Path.GetDirectoryName(Probe.Exe),RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Utf8
            };
            var process=Children.Start(start);
            try
            {
                process.ErrorDataReceived+=(s,e)=>{};
                process.BeginErrorReadLine();
                using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel))
                using(timeout.Token.Register(delegate {
                    try { if(!process.HasExited)process.Kill(); }
                    catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                }))
                {
                    timeout.CancelAfter(30000);
                    try
                    {
                        using(var pipe=new BinaryWriter(process.StandardInput.BaseStream))
                        {
                            pipe.Write(width);pipe.Write(height);pipe.Write(gray);
                        }
                        var text=process.StandardOutput.ReadToEnd();
                        process.WaitForExit();
                        cancel.ThrowIfCancellationRequested();
                        if(timeout.IsCancellationRequested)throw new IOException("识别超时，请缩小选区。");
                        switch(process.ExitCode)
                        {
                            case 0:return text;
                            case 3:throw new IOException("内置英文识别组件校验不通过。");
                            case 4:throw new IOException("缺少识别组件或 VC++ 运行库。");
                            case 5:throw new IOException("无法写入本机识别组件目录。");
                            default:throw new IOException("识别失败，请换用更清晰、更小的图片。");
                        }
                    }
                    catch(IOException)
                    {
                        cancel.ThrowIfCancellationRequested();
                        if(timeout.IsCancellationRequested)throw new IOException("识别超时，请缩小选区。");
                        throw;
                    }
                }
            }
            finally { Children.Finish(process); }
        }
    }
}
