using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;

namespace ZeroLens
{
    internal sealed class Mark
    {
        internal Box From;
        internal string To;
        internal string Source;
        internal bool Matches(string query){
            return String.IsNullOrWhiteSpace(query) || From.Text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 ||
                   (To!=null&&To.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0);
        }
    }

    // A native, non-activating layered window. It never receives mouse or keyboard input.
    internal sealed class Layer : IDisposable
    {
        const uint ExLayered=0x80000,ExTransparent=0x20,ExNoActivate=0x08000000,ExTool=0x80;
        const uint ShowFlags=0x10|0x40|0x01|0x200;
        static readonly IntPtr Top=new IntPtr(-1);
        [StructLayout(LayoutKind.Sequential,Pack=1)]
        struct Blend {public byte Operation,Flags,Alpha,Format;}
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr CreateWindowEx(uint ex,string cls,string name,uint style,int x,int y,int width,int height,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr parameter);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
        [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr wnd, IntPtr dest, ref Point at, ref Size size, IntPtr src, ref Point from, int key, ref Blend blend, int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc,IntPtr bmp);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        IntPtr handle;
        internal IntPtr Handle {get{return handle;}}
        bool visible,ready;
        Rectangle lastArea;
        Point position;
        internal int Count {get;private set;}
        internal Layer(){
            handle=CreateWindowEx(ExLayered|ExTransparent|ExNoActivate|ExTool,"STATIC","ZeroLens Overlay",
                0x80000000u,0,0,1,1,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            if(handle==IntPtr.Zero)throw new InvalidOperationException("无法创建透明浮层");
        }
        internal void Hide(){if(visible && handle!=IntPtr.Zero)Win.ShowWindow(handle,0);visible=false;}
        internal void Clear(){Hide();Count=0;ready=false;}
        public void Dispose(){Clear();if(handle!=IntPtr.Zero)DestroyWindow(handle);handle=IntPtr.Zero;}
        internal void Follow(Rectangle root,bool bring){
            if(!ready)return;
            var next=new Point(root.X+lastArea.X,root.Y+lastArea.Y);
            if(!visible || next!=position || bring){
                SetWindowPos(handle,Top,next.X,next.Y,0,0,ShowFlags);
                position=next;visible=true;
            }
        }
        internal static Rectangle LabelRect(Box item,float scale){
            var b=item.Area;
            int pad=(int)Math.Ceiling(scale);
            if(item.Kind=="check"){
                int cut=(int)Math.Round(15*scale);b.X+=cut;b.Width-=cut;
            }
            if(item.Kind=="popup"){
                int gutter=Math.Min(b.Width/5,(int)(24*scale));
                b.X+=gutter;b.Width-=gutter;
                b.Width=Math.Min(b.Width,(int)((item.Text.Length*8.6+16)*scale));
            }
            if(item.Kind=="button" || item.Menu || item.Kind=="tab"){
                b.Inflate(item.Kind=="button"?-2*pad:-pad,-pad);
                if(b.Height>42*scale){int delta=(int)(b.Height-32*scale);b.Y+=delta/2;b.Height-=delta;}
            }
            else if(item.Kind=="ocr"){b.Inflate(2,1);}
            else {
                if(item.InkWidth>0){
                    int end=item.X+item.Indent+item.InkWidth+(int)(5*scale);
                    b.Width=Math.Min(b.Width,Math.Max((int)(32*scale),end-b.X));
                }else if(b.Width>Math.Max(540,item.Text.Length*16+110)*scale){
                    b.Width=(int)Math.Ceiling((item.Text.Length*16+90)*scale);
                }
                if(b.Height>42*scale && item.Text.Length<26)b.Height=(int)(24*scale);
                if(b.Height<15*scale)b.Inflate(0,1);
            }
            return b;
        }

        static GraphicsPath Rounded(Rectangle b,float r){
            var p=new GraphicsPath();float d=Math.Min(r*2,Math.Min(b.Width,b.Height));
            p.AddArc(b.X,b.Y,d,d,180,90);p.AddArc(b.Right-d,b.Y,d,d,270,90);
            p.AddArc(b.Right-d,b.Bottom-d,d,d,0,90);p.AddArc(b.X,b.Bottom-d,d,d,90,90);p.CloseFigure();return p;
        }
        static bool InColumn(Box label,List<Mark> labels,float scale){
            if(label.Kind!="ocr")return false;
            if(label.Text.EndsWith(":",StringComparison.Ordinal))return true;
            if(label.W<60*scale)return false;
            foreach(var m in labels){
                var other=m.From;
                if(other==label || other.Kind!="ocr" || other.W<60*scale || Math.Abs(other.X-label.X)>4*scale)continue;
                int dy=Math.Abs(other.Y-label.Y);
                if(dy>=Math.Min(other.H,label.H)*.65 && dy<=48*scale)return true;
            }
            return false;
        }
        static bool Paint(Graphics g,Rectangle box,Mark m,float scale,int look,bool hover,float fontScale,List<Mark> labels){
            if(box.Width<9||box.Height<7)return false;
            bool dark=look==2;
            var label=m.From;
            bool native=look==0&&(label.Paper!=0||label.Menu);
            bool left=native && (label.Kind=="text" || label.Kind=="check" || label.Kind=="list" ||
                label.Kind=="link" || label.Kind=="group" || label.Kind=="popup" || InColumn(label,labels,scale));
            bool link=label.Kind=="link";
            var fore=dark?Color.FromArgb(246,244,255):Color.FromArgb(54,39,117);
            var surface=dark?Color.FromArgb(41,37,68):Color.FromArgb(240,237,255);
            if(hover){surface=dark?Color.FromArgb(95,78,169):Color.FromArgb(213,204,255);}
            if(m.From.Kind=="link"||m.From.Kind=="ocr")fore=dark?Color.FromArgb(195,196,255):Color.FromArgb(62,62,169);
            if(m.From.Kind=="button"&&box.Height>=22*scale){
                surface=dark?Color.FromArgb(61,52,101):Color.FromArgb(229,223,255);
                if(hover)surface=dark?Color.FromArgb(98,79,173):Color.FromArgb(204,194,255);
            }
            if(native){
                if(label.Menu){
                    fore=SystemColors.MenuText;
                    surface=label.Paper!=0?Color.FromArgb(label.Paper):label.Popup?SystemColors.Menu:Color.FromArgb(252,252,252);
                    if(surface.GetBrightness()<.45f)fore=Color.White;
                    if(hover){fore=Color.FromArgb(23,36,65);surface=Color.FromArgb(213,229,255);}
                }else{
                    surface=Color.FromArgb(label.Paper);fore=Color.FromArgb(label.Ink);
                    if(label.Kind=="ocr" && fore.B>fore.R+52 && fore.B>fore.G+34)link=true;
                    if(hover && label.Kind=="button"){
                        if(surface.GetBrightness()>.76f)surface=Color.FromArgb(222,233,252);
                        else surface=Color.FromArgb((int)(surface.R*.89),(int)(surface.G*.89),(int)(surface.B*.89));
                    }
                    if(link)left=true;
                }
            }
            using(var bg=new SolidBrush(surface))
            using(var ink=new SolidBrush(fore))
            using(var shape=Rounded(box,Math.Min(box.Height/5f,5*scale)))
            using(var format=(StringFormat)StringFormat.GenericTypographic.Clone()){
                var text=m.To;
                int inset=left?Math.Max(1,Math.Min(box.Width/3,label.Indent+label.X-box.Left)):1;
                var available=new RectangleF(box.X+inset,box.Y,box.Width-inset-1,box.Height);
                bool multiline=box.Height>=36*scale && text.Length>9 && box.Width<text.Length*14*scale;
                format.Alignment=left?StringAlignment.Near:StringAlignment.Center;format.LineAlignment=StringAlignment.Center;
                format.Trimming=StringTrimming.EllipsisCharacter;
                format.FormatFlags&=~StringFormatFlags.LineLimit;
                if(!multiline)format.FormatFlags|=StringFormatFlags.NoWrap;
                float baseSize=(label.Menu?12.8f:13.6f)*scale;
                if(native && label.Bold)baseSize=Math.Max(15*scale,Math.Min(22*scale,label.InkHeight+2*scale));
                else if(native && label.Kind=="text" && label.InkHeight>=16*scale && label.InkHeight<=21*scale)
                    baseSize=Math.Min(18*scale,label.InkHeight+scale);
                float size=Math.Min(baseSize*fontScale,box.Height*.81f);
                if(!multiline && text.EndsWith("：") && text.Length*10*scale>available.Width)
                    text=text.TrimEnd('：');
                var style=native&&label.Bold?FontStyle.Bold:FontStyle.Regular;
                if(native&&link)style|=FontStyle.Underline;
                float min=Math.Min(size,Math.Max(8.4f,9.0f*scale));
                using(var normal=new Font("Microsoft YaHei UI",Math.Max(7f,size),style,GraphicsUnit.Pixel)){
                    var proposed=g.MeasureString(text,normal,2000,format);
                    if(!multiline && proposed.Width>available.Width)
                        size=Math.Max(min,size*(available.Width/proposed.Width)*.986f);
                    else if(multiline && proposed.Width>available.Width*2)
                        size=Math.Max(min,size*.87f);
                }
                if(size<7f)return false;
                if(native)g.FillRectangle(bg,box);else g.FillPath(bg,shape);
                var state=g.Save();g.SetClip(box,CombineMode.Intersect);
                using(var font=new Font("Microsoft YaHei UI",size,style,GraphicsUnit.Pixel)){
                    // Keep ellipses visible even on very narrow controls.
                    if(!multiline && g.MeasureString(text,font,2048,format).Width>available.Width+1){
                        int fit=(int)(available.Width/Math.Max(size,1f));
                        if(fit>=2 && text.Length>fit)text=text.Substring(0,fit-1)+"…";
                    }
                    // GDI+ can omit an entire line if the control is shorter than the
                    // font's line spacing. Centre a full line, clipped to the actual box.
                    if(!multiline){
                        float full=Math.Max(available.Height,font.GetHeight(g)+2);
                        available.Y-=(full-available.Height)/2;available.Height=full;
                    }
                    g.DrawString(text,font,ink,available,format);
                }
                g.Restore(state);
            }
            return true;
        }

        internal static Bitmap Compose(List<Mark> labels,Rectangle root,List<Rectangle> menus,float scale,int look,Point cursor,float zoom,out Rectangle area,out int count){
            count=0;area=Rectangle.Empty;
            Rectangle desktop=Win.At(Win.Desktop,root);
            var limit=Rectangle.Intersect(desktop,new Rectangle(0,0,root.Width,root.Height));
            var rects=new List<Tuple<Rectangle,Mark>>();
            foreach(var item in labels.OrderByDescending(l=>l.From.Popup)){
                var box=LabelRect(item.From,scale);
                if(item.From.Popup){
                    if(!menus.Any(menu=>menu.Contains(box.X+box.Width/2,box.Y+box.Height/2)))continue;
                    box=Rectangle.Intersect(box,desktop);
                }else{
                    box=Rectangle.Intersect(box,limit);
                    if(menus.Any(r=>r.Contains(box)))continue;
                }
                if(box.Width<9||box.Height<8||String.IsNullOrWhiteSpace(item.To))continue;
                if(rects.Any(p=>Words.Close(box,p.Item1)))continue;
                rects.Add(Tuple.Create(box,item));area=area.IsEmpty?box:Rectangle.Union(area,box);
            }
            if(rects.Count==0 || (long)area.Width*area.Height>18000000)return null;
            area.Inflate(1,1);
            var image=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(image)){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.CompositingQuality=CompositingQuality.HighQuality;
                g.TranslateTransform(-area.Left,-area.Top);
                foreach(var elem in rects){
                    GraphicsState saved=null;
                    if(!elem.Item2.From.Popup && menus.Count>0){
                        saved=g.Save();
                        foreach(var menu in menus)g.ExcludeClip(menu);
                    }
                    if(Paint(g,elem.Item1,elem.Item2,scale,look,elem.Item1.Contains(cursor),zoom,labels))count++;
                    if(saved!=null)g.Restore(saved);
                }
            }
            return image;
        }
        internal void Draw(List<Mark> labels,Rectangle root,List<Rectangle> menus,float scale,int look,Point pointer,float zoom){
            Rectangle area;int count;
            var cursor=new Point(pointer.X-root.X,pointer.Y-root.Y);
            using(var image=Compose(labels,root,menus,scale,look,cursor,zoom,out area,out count)){
                if(image==null || count==0){Clear();return;}
                IntPtr dc=CreateCompatibleDC(IntPtr.Zero),bmp=image.GetHbitmap(Color.FromArgb(0)),prev=SelectObject(dc,bmp);
                try{
                    Point at=new Point(root.Left+area.Left,root.Top+area.Top),from=Point.Empty;
                    Size size=image.Size;var blend=new Blend{Alpha=255,Format=1};
                    if(!UpdateLayeredWindow(handle,IntPtr.Zero,ref at,ref size,dc,ref from,0,ref blend,2)){
                        Clear();return;
                    }
                    lastArea=area;Count=count;ready=true;Follow(root,true);
                }finally{
                    SelectObject(dc,prev);DeleteObject(bmp);DeleteDC(dc);
                }
            }
        }
    }
}
