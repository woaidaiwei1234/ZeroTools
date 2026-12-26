using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ZeroLens
{
    // Sample only the masked, in-memory client image of the selected window.
    // The main program receives paint colors and text metrics, never this bitmap.
    internal static class Appearance
    {
        static int Difference(int a,int b){
            return Math.Abs(((a>>16)&255)-((b>>16)&255))*3+
                   Math.Abs(((a>>8)&255)-((b>>8)&255))*5+Math.Abs((a&255)-(b&255))*2;
        }
        internal static void Measure(Bitmap image,List<Box> items,int dx,int dy,float scale){
            if(items==null||items.Count==0)return;
            var extent=new Rectangle(0,0,image.Width,image.Height);
            var data=image.LockBits(extent,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try{
                foreach(var item in items){
                    if(item.Menu || item.W<10 || item.H<8)continue;
                    var part=item.Area;part.Offset(-dx,-dy);
                    int left=0;
                    if(item.Kind=="check")left=(int)Math.Round(16*scale);
                    else if(item.Kind=="button"||item.Kind=="tab")left=(int)Math.Ceiling(3*scale);
                    int margin=Math.Min(part.Height/6,(int)(3*scale));
                    if(item.Kind=="ocr")margin=0;
                    part.X+=left;part.Y+=margin;part.Height-=2*margin;
                    part.Width-=left+(item.Kind=="button"||item.Kind=="tab"?left:0);
                    part=Rectangle.Intersect(part,extent);
                    if(part.Width<6||part.Height<6||(long)part.Width*part.Height>280000)continue;
                    var pixels=new int[part.Width*part.Height];
                    for(int y=0;y<part.Height;y++)
                        Marshal.Copy(IntPtr.Add(data.Scan0,(part.Top+y)*data.Stride+part.Left*4),pixels,y*part.Width,part.Width);
                    Analyze(item,pixels,part.Width,part.Height,part.Left+dx-item.X,scale);
                }
            } finally {image.UnlockBits(data);}
        }
        static void Analyze(Box item,int[] px,int w,int h,int offset,float scale){
            var hist=new Dictionary<int,int>();
            int bg=0,peak=0,n=0,step=Math.Max(1,px.Length/2200);
            for(int i=0;i<px.Length;i+=step){
                int rgb=px[i]&0xffffff,freq;
                hist.TryGetValue(rgb,out freq);hist[rgb]=++freq;n++;
                if(freq>peak){peak=freq;bg=rgb;}
            }
            if(peak<n*.21)return; // Photographs and complex gradients use a plain label.
            int best=0,fg=0,l=w,r=-1,t=h,b=-1,mass=0;
            for(int y=0;y<h;y++){
                int count=0,min=w,max=-1,contrast=0,ink=0;
                for(int x=0;x<w;x++){
                    int rgb=px[y*w+x]&0xffffff;
                    int d=Difference(rgb,bg);
                    if(d<440)continue;
                    if(x<min)min=x;max=x;count++;
                    if(d>contrast){contrast=d;ink=rgb;}
                }
                if(count==0 || count>w*.91 && w>18)continue;
                if(contrast>best){best=contrast;fg=ink;}
                l=Math.Min(min,l);r=Math.Max(max,r);
                t=Math.Min(t,y);b=y;mass+=count;
            }
            if(r-l<3 || b-t<3 || mass<7 || best<555)return;
            // Estimate the text colour from several strokes, so ClearType fringe pixels
            // do not turn grey labels into saturated blue or red.
            long red=0,green=0,blue=0;int amount=0;
            foreach(int rgb in px){
                if(Difference(rgb,bg)<best*.90)continue;
                red+=(rgb>>16)&255;green+=(rgb>>8)&255;blue+=rgb&255;amount++;
            }
            if(amount>0)fg=(int)(red/amount)*65536+(int)(green/amount)*256+(int)(blue/amount);
            if(Difference(fg,bg)<970)fg=Difference(bg,0)>1280?0x353545:0xf5f4ff;
            item.Paper=unchecked((int)0xff000000)|bg;
            item.Ink=unchecked((int)0xff000000)|fg;
            item.InkHeight=b-t+1;item.InkWidth=r-l+1;item.Indent=l+offset;
            item.Bold=(item.Kind=="text"||item.Kind=="group") &&
                (item.InkHeight>=16*scale||item.InkHeight>=10*scale && mass>item.InkHeight*item.InkWidth*.34);
        }
    }
}
