using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace ZeroLens
{
    // Runs only inside the replaceable OCR worker. No images are saved or sent to the model.
    internal sealed partial class Optical : IDisposable
    {
        const string Dll="tesseract50.dll";
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr TessBaseAPICreate();
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int TessBaseAPIInit3(IntPtr api,byte[] path,string lang);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern void TessBaseAPISetImage(IntPtr api,byte[] data,int w,int h,int bpp,int stride);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern void TessBaseAPISetSourceResolution(IntPtr api,int dpi);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern void TessBaseAPISetPageSegMode(IntPtr api,int mode);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int TessBaseAPISetVariable(IntPtr api,string name,string value);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr TessBaseAPIGetTsvText(IntPtr api,int page);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern void TessBaseAPIClear(IntPtr api);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern void TessBaseAPIDelete(IntPtr api);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern void TessDeleteText(IntPtr ptr);

        IntPtr api;
        string previous;
        Frame previousResult;
        readonly OcrMemory memory=new OcrMemory();
        void EnsureEngine(){
            if(api!=IntPtr.Zero)return;
            Environment.SetEnvironmentVariable("OMP_THREAD_LIMIT","2");
            string path=LensRuntime.EnglishData();
            api=TessBaseAPICreate();
            // The bundled Windows engine opens traineddata through narrow paths.
            // Use a relative ASCII name in this private worker during native init;
            // the verified DLLs were already loaded by full Unicode paths.
            string original=Environment.CurrentDirectory;
            try{
                Environment.CurrentDirectory=Path.GetDirectoryName(path);
                if(api==IntPtr.Zero||TessBaseAPIInit3(api,Encoding.ASCII.GetBytes("tessdata\0"),"eng")!=0){
                    Dispose();throw new InvalidOperationException("英文识别组件未就绪");
                }
            }finally{Environment.CurrentDirectory=original;}
            TessBaseAPISetPageSegMode(api,11); // Sparse text, including separated menu items.
            TessBaseAPISetVariable(api,"debug_file","NUL");
            TessBaseAPISetVariable(api,"user_defined_dpi","220");
        }
        public void Dispose(){if(api!=IntPtr.Zero){TessBaseAPIDelete(api);api=IntPtr.Zero;}}
        internal Frame Capture(IntPtr win,ReadRequest req){
            var timer=Stopwatch.StartNew();
            var root=Win.Bounds(win); var client=Win.Client(win);
            var frame=new Frame{Window=root};
            if(req.MenuSlots.Count!=0)return CaptureMenus(win,req,root);
            if(client.Width<35||client.Height<28||(long)client.Width*client.Height>12500000||client.Width>7200 || client.Height>6000){
                frame.Note="请缩小目标窗口后再识别";return frame;
            }
            int dx=client.Left-root.Left,dy=client.Top-root.Top;
            using(var image=new Bitmap(client.Width,client.Height,PixelFormat.Format32bppRgb)){
                using(var g=Graphics.FromImage(image)){
                    g.Clear(Color.White);
                    IntPtr dc=g.GetHdc();bool ok;
                    try{ok=Win.PrintWindow(win,dc,3);}finally{g.ReleaseHdc(dc);}
                    if(!ok){frame.Note="窗口不提供可识别的画面";return frame;}
                    foreach(var item in req.Mask){
                        var r=item.Area;r.Offset(-dx,-dy);r.Inflate(1,1);
                        g.FillRectangle(Brushes.White,r);
                    }
                }
                if(Win.ActiveWindow()!=win || root.Size!=Win.Bounds(win).Size)return frame;
                float dpi=Math.Max(1f,Win.GetDpiForWindow(win)/96f);
                frame.Hints=req.Hints;
                Appearance.Measure(image,frame.Hints,dx,dy,dpi);
                if(req.StyleOnly){
                    frame.Cost=(int)timer.ElapsedMilliseconds;
                    return frame;
                }
                double scale=Math.Min(2.4,Math.Max(.74,Math.Sqrt(2650000.0/(client.Width*(double)client.Height))));
                if(client.Width*scale>4550 || client.Height*scale>4500)scale=Math.Min(4550.0/client.Width,4500.0/client.Height);
                int w=(int)Math.Round(client.Width*scale),h=(int)Math.Round(client.Height*scale);
                using(var prepared=new Bitmap(w,h,PixelFormat.Format24bppRgb)){
                    using(var g=Graphics.FromImage(prepared)){
                        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode=PixelOffsetMode.Half;
                        using(var attr=new ImageAttributes()){
                            attr.SetWrapMode(WrapMode.TileFlipXY);
                            g.DrawImage(image,new Rectangle(0,0,w,h),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attr);
                        }
                    }
                    var gray=Gray(prepared);
                    // Avoid another OCR pass for an unchanged window.
                    string identity=win.ToInt64()+"/"+req.Pid+"/"+client.Size+"/"+w+"/"+h+"/"+dx+"/"+dy;
                    string signature;
                    using(var hash=System.Security.Cryptography.SHA256.Create())
                        signature=identity+":"+Convert.ToBase64String(hash.ComputeHash(gray));
                    if(!req.Force && signature==previous && previousResult!=null){
                        frame.Items=previousResult.Items;
                        frame.Cost=(int)timer.ElapsedMilliseconds;return frame;
                    }
                    string tsv=Recognize(gray,w,h);
                    if(req.Force)memory.Clear();
                    frame.Items=memory.Reconcile(Parse(tsv,scale,dx,dy),gray,w,h,scale,dx,dy,identity);
                    Appearance.Measure(image,frame.Items,dx,dy,dpi);
                    frame.Cost=(int)timer.ElapsedMilliseconds;
                    previous=signature;previousResult=frame;
                    return frame;
                }
            }
        }
        internal static byte[] Gray(Bitmap source){
            int w=source.Width,h=source.Height;byte[] dest=new byte[w*h];
            var raw=source.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            try{
                var row=new byte[w*3]; long total=0;
                for(int y=0;y<h;y++){
                    Marshal.Copy(IntPtr.Add(raw.Scan0,y*raw.Stride),row,0,row.Length);
                    for(int x=0,p=0;x<w;x++,p+=3){
                        int v=(row[p]*29+row[p+1]*150+row[p+2]*77)>>8;
                        dest[y*w+x]=(byte)v;total+=v;
                    }
                }
                if(total<dest.Length*119L)for(int i=0;i<dest.Length;i++)dest[i]=(byte)(255-dest[i]);
            }finally{source.UnlockBits(raw);}
            return dest;
        }
        internal string Recognize(byte[] img,int w,int h,int segmentation=11){
            EnsureEngine();
            TessBaseAPISetPageSegMode(api,segmentation);
            var ptr=IntPtr.Zero;
            try{
                TessBaseAPISetImage(api,img,w,h,1,w);
                TessBaseAPISetSourceResolution(api,220);
                ptr=TessBaseAPIGetTsvText(api,0);
                if(ptr==IntPtr.Zero)return "";
                // English traineddata produces UTF-8. Non-ASCII punctuation is retained.
                int n=0;
                while(n<1500000&&Marshal.ReadByte(ptr,n)!=0)n++;
                byte[] buf=new byte[n];Marshal.Copy(ptr,buf,0,n);
                return Encoding.UTF8.GetString(buf);
            }finally{
                if(ptr!=IntPtr.Zero)TessDeleteText(ptr);
                TessBaseAPIClear(api);GC.KeepAlive(img);
            }
        }
        internal static List<Box> Parse(string tsv,double scale,int dx,int dy){
            var boxes=new List<Box>();
            string last="";var words=new List<string>();var line=Rectangle.Empty;
            double score=0;
            Action flush=delegate{
                if(words.Count==0)return;
                string clean=Words.Clean(String.Join(" ",words));
                int avg=(int)Math.Round(score/words.Count);
                if(clean!=null && avg>=65 && line.Height>=6 && line.Height<=76 && clean.Count(Char.IsLetter)>=2 &&
                    (clean.Length>2||avg>86) && clean.Count(c=>c==' '||Char.IsLetter(c))>=clean.TrimEnd('.','…',':').Length*.62){
                    line.Offset(dx,dy);line.Inflate(1,2);
                    Words.Add(boxes,Box.Make(clean,"ocr",line,avg));
                }
                words.Clear();score=0;line=Rectangle.Empty;
            };
            foreach(var row in tsv.Split('\n')){
                if(!row.StartsWith("5\t",StringComparison.Ordinal))continue;
                var p=row.TrimEnd('\r').Split('\t');
                int x,y,w,h;double conf;
                if(p.Length!=12 || !Int32.TryParse(p[6],out x)|| !Int32.TryParse(p[7],out y)||!Int32.TryParse(p[8],out w)||!Int32.TryParse(p[9],out h)||
                !Double.TryParse(p[10],NumberStyles.Float,CultureInfo.InvariantCulture,out conf))continue;
                string id=p[2]+"/"+p[3]+"/"+p[4],word=p[11].Trim();
                if(word.Length==0 || conf<28 || w<2 || h<3 || (word=="|" && w<=4*scale)){flush();continue;}
                if(word.EndsWith(":|",StringComparison.Ordinal)){
                    word=word.TrimEnd('|');w=Math.Max(2,w-(int)Math.Ceiling(4*scale));
                }
                var r=Rectangle.FromLTRB((int)(x/scale),(int)(y/scale),(int)Math.Ceiling((x+w)/scale),(int)Math.Ceiling((y+h)/scale));
                if(last!=id || (words.Count>0 && r.X-line.Right>Math.Max(12,line.Height*1.08)))flush();
                last=id;
                // A leading square often represents a radio or checkbox, not text.
                if(words.Count==0 && w>=h*.62 && w<=h*1.45 &&
                   (word=="@" || word=="©" || word=="○" || word=="☑" || word=="□" || word=="[]" || word=="☐" ||word=="®"))continue;
                line=words.Count==0?r:Rectangle.Union(line,r);
                words.Add(word);score+=conf;
            }
            flush();return boxes;
        }
    }
}
