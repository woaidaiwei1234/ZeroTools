using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Text.RegularExpressions;

namespace ZeroLens
{
    internal sealed partial class Optical
    {
        // Some owner-drawn Win32 menus expose item bounds without accessible names.
        // Ask only the visible popup belonging to the selected process to render itself.
        Frame CaptureMenus(IntPtr win,ReadRequest request,Rectangle root){
            var sw=Stopwatch.StartNew();
            var frame=new Frame{Window=root};
            var target=new Target{Window=win,Pid=request.Pid};
            float scale=Math.Max(1,Win.GetDpiForWindow(win)/96f);
            foreach(var menu in Win.Menus(request.Pid)){
                uint flags;
                if(!target.Foreground || (Win.GetWindowDisplayAffinity(menu,out flags)&&flags!=0))continue;
                var bounds=Win.Bounds(menu);
                if(bounds.Width<36 || bounds.Width>1400 || bounds.Height<12 || bounds.Height>2500)continue;
                var rel=Win.At(bounds,root);
                using(var pixels=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppRgb)){
                    using(var g=Graphics.FromImage(pixels)){
                        g.Clear(Color.White);var dc=g.GetHdc();bool ok;
                        try{ok=Win.PrintWindow(menu,dc,2);}finally{g.ReleaseHdc(dc);}
                        if(!ok)continue;
                    }
                    foreach(var item in request.MenuSlots.Take(32)){
                        if(!target.Foreground || !Win.IsWindowVisible(menu) || sw.ElapsedMilliseconds>2400)break;
                        var part=Win.At(item.Area,rel);
                        if(!new Rectangle(Point.Empty,pixels.Size).Contains(part) || part.Height>76)continue;
                        Color bg;
                        Rectangle name=NameColumn(pixels,part,scale,out bg);
#if CHECKS
                        frame.Geometry.Add("row "+part+" ink "+name+" paper="+bg);
#endif
                        if(name.Width<8 || name.Height<7)continue;
                        int zoom=Math.Max(2,Math.Min(4,(int)Math.Round(3.3/scale)));
                        int margin=12;
                        using(var big=new Bitmap(zoom*name.Width+margin*2,zoom*name.Height+margin*2,PixelFormat.Format24bppRgb)){
                            using(var g=Graphics.FromImage(big)){
                                g.Clear(bg);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                                g.PixelOffsetMode=PixelOffsetMode.Half;
                                g.DrawImage(pixels,new Rectangle(margin,margin,name.Width*zoom,name.Height*zoom),name,GraphicsUnit.Pixel);
                            }
                            var tsv=Recognize(Gray(big),big.Width,big.Height,7);
#if CHECKS
                            frame.Geometry.Add("tsv "+String.Join(", ",tsv.Split('\n').Where(s=>s.StartsWith("5\t"))));
#endif
                            var lines=Parse(tsv,zoom,0,0);
                            if(lines.Count==0)continue;
                            var line=lines[0];
                            var label=Regex.Replace(line.Text,@"\s*\.\.+$","...");
                            if(Regex.IsMatch(label,@"(?i)\b(ctrl|alt|shift)[-+ ]"))continue;
                            var actual=new Rectangle(name.X+rel.X-1,item.Y,Math.Max(name.Width+4,(int)(32*scale)),item.H);
                            actual=Rectangle.Intersect(actual,item.Area);
                            var box=Box.Make(label,"popocr",actual,line.Score);
                            box.Paper=bg.ToArgb();box.Indent=Math.Max(1,(int)(2*scale));
                            Words.Add(frame.Items,box);
                        }
                    }
                }
            }
            frame.Cost=(int)sw.ElapsedMilliseconds;return frame;
        }
        // Ignore the icon gutter, and stop at the gap before the hotkey column.
        internal static Rectangle NameColumn(Bitmap image,Rectangle part,float scale,out Color paper){
            int margin=Math.Max(1,(int)Math.Round(2*scale));
            int first=part.X+Math.Min(part.Width/4,(int)Math.Round(15*scale));
            int right=part.Right-margin;
            int top=part.Top+margin,bottom=part.Bottom-margin;
            paper=image.GetPixel(first,top);
            if(bottom-top<6)return Rectangle.Empty;
            int start=-1,end=-1;
            int gap=Math.Max(6,(int)(8*scale));
            for(int x=first;x<right;x++){
                bool ink=false;
                for(int y=top;y<bottom;y++){
                    var c=image.GetPixel(x,y);
                    if(Math.Abs(c.R-paper.R)+Math.Abs(c.G-paper.G)+Math.Abs(c.B-paper.B)>155){
                        ink=true;break;
                    }
                }
                if(ink){
                    if(start<0)start=x;
                    end=x;
                }else if(end>=0&&x-end>gap)break;
            }
            if(start<0)return Rectangle.Empty;
            return Rectangle.FromLTRB(Math.Max(first,start-margin),top,Math.Min(right,end+margin+1),bottom);
        }
    }
}
