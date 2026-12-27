using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Media.Imaging;

namespace Zero
{
    // Coordinates stay in physical pixels, including monitors left of the primary.
    // Use a live transparent selection instead of caching the entire virtual desktop.
    internal sealed class ScreenSelector : Form
    {
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int id);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();

        readonly Rectangle desktop;
        readonly bool picking,waitForEnter;
        readonly ScreenTarget target;
        readonly Font label=new Font("Microsoft YaHei UI",11,FontStyle.Bold,GraphicsUnit.Point);
        readonly Bitmap zoom=new Bitmap(13,13);
        readonly Timer follow=new Timer{Interval=33};
        readonly System.Diagnostics.Stopwatch stationary=new System.Diagnostics.Stopwatch();
        Point mouse;
        bool ready,closing,enterDown;
        readonly Color accent=Color.FromArgb(188,173,255);

        internal static Rectangle SelectedArea(Point a,Point b,Rectangle limits)
        {
            if(a.X==b.X || a.Y==b.Y)return Rectangle.Empty;
            var area=Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X)+1,Math.Max(a.Y,b.Y)+1);
            return Rectangle.Intersect(area,limits);
        }
        internal static Point Nudge(Point point,Keys key,Rectangle limits)
        {
            int step=(key&Keys.Shift)!=0?10:1;
            switch(key&Keys.KeyCode)
            {
                case Keys.Left:point.X-=step;break;
                case Keys.Right:point.X+=step;break;
                case Keys.Up:point.Y-=step;break;
                case Keys.Down:point.Y+=step;break;
            }
            return new Point(Math.Max(limits.Left,Math.Min(limits.Right-1,point.X)),
                Math.Max(limits.Top,Math.Min(limits.Bottom-1,point.Y)));
        }
        internal static BitmapSource Choose(bool color,bool waitForEnter)
        {
            Rectangle area;
            return Choose(color,waitForEnter,Rectangle.Empty,out area);
        }
        internal static BitmapSource Choose(bool color,bool waitForEnter,Rectangle repeat,out Rectangle area)
        {
            area=Rectangle.Empty;
            IntPtr saved=IntPtr.Zero;
            try
            {
                try { saved=SetThreadDpiAwarenessContext(new IntPtr(-4)); }
                catch(EntryPointNotFoundException){}
                var bounds=new Rectangle(GetSystemMetrics(76),GetSystemMetrics(77),GetSystemMetrics(78),GetSystemMetrics(79));
                DwmFlush();
                // Only the studio's explicit repeat action enters this branch.
                // Use the same physical monitor coordinates as the original drag.
                if(!repeat.IsEmpty)
                {
                    if(color || repeat.Width<=0 || repeat.Height<=0 || !bounds.Contains(repeat))
                        throw new InvalidOperationException("原选区不在当前屏幕内，请重新框选。");
                    area=repeat;
                    return ScreenImages.Grab(area);
                }
                System.Diagnostics.Stopwatch still;
                using(var form=new ScreenSelector(bounds,color,waitForEnter))
                {
                    if(form.ShowDialog()!=DialogResult.OK)return null;
                    area=form.target.Area;
                    still=form.stationary;
                }
                DwmFlush();
                // Pointer highlights are separate animated windows. On a quick
                // drag they can trail the release point by several frames.
                // Never take a second snapshot or delay a stationary selection.
                if(!color && still.ElapsedMilliseconds<200)
                {
                    int remaining=200-(int)still.ElapsedMilliseconds;
                    if(remaining>0)System.Threading.Thread.Sleep(remaining);
                    DwmFlush();
                }
                return ScreenImages.Grab(area);
            }
            finally { if(saved!=IntPtr.Zero)SetThreadDpiAwarenessContext(saved); }
        }
        ScreenSelector(Rectangle virtualScreen,bool color,bool wait)
        {
            desktop=virtualScreen;picking=color;waitForEnter=wait;
            target=new ScreenTarget(desktop,picking,wait);
            FormBorderStyle=FormBorderStyle.None;
            // Keep an Alt+Tab target while the main window is temporarily hidden.
            ShowInTaskbar=true;TopMost=true;StartPosition=FormStartPosition.Manual;
            Icon=Icon.ExtractAssociatedIcon(ZeroLens.Probe.Exe);
            AutoScaleMode=AutoScaleMode.None;
            Cursor=Cursors.Cross;
            DoubleBuffered=true;KeyPreview=true;
            Text=picking?"ZeroTools 取色":"ZeroTools 框选";
            BackColor=Color.FromArgb(19,25,49);
            target.Move(mouse=Cursor.Position);
            if(picking)
            {
                // Only the small loupe is opaque. Mouse capture routes the next
                // click here even while the pointer stays outside this form.
                ClientSize=new Size(205,210);
                FollowPoint();
                follow.Tick+=delegate {
                    var position=Cursor.Position;
                    if(position!=mouse)target.Move(mouse=position);
                    FollowPoint();
                };
            }
            else
            {
                Bounds=desktop;Opacity=.52;TransparencyKey=Color.Fuchsia;
            }
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if(!picking)Bounds=desktop;
            Activate();
            ready=true;
            if(picking){Capture=true;follow.Start();}
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){follow.Dispose();zoom.Dispose();label.Dispose();}
            base.Dispose(disposing);
        }
        void Finish(bool ok)
        {
            if(closing)return;
            closing=true;
            follow.Stop();Capture=false;
            // A non-None result ends ShowDialog. Calling Close as well sends
            // WM_CLOSE and can turn an accepted modal selection into Cancel.
            DialogResult=ok?DialogResult.OK:DialogResult.Cancel;
        }
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if(ready && !closing)Finish(false);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if(!ready || closing || Capture || !(picking || target.Dragging || target.Holding))return;
            // WinForms normally releases capture after MouseUp. When a target
            // is locked, the next click must not go to the underlying window.
            BeginInvoke(new Action(delegate {
                if(closing || Capture)return;
                if(target.Holding && ActiveForm==this)Capture=true;
                if(!Capture)Finish(false);
            }));
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            var key=keyData&Keys.KeyCode;
            if(picking && (key==Keys.Left || key==Keys.Right || key==Keys.Up || key==Keys.Down))
            {
                target.Nudge(keyData);FollowPoint();
                return true;
            }
            return base.ProcessCmdKey(ref msg,keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if(e.KeyCode==Keys.Escape){e.Handled=true;Finish(false);}
            else if(e.KeyCode==Keys.Enter)
            {
                e.Handled=true;
                // Holding down Return must never both lock and confirm a point.
                if(enterDown)return;
                enterDown=true;
                Resolve(target.Confirm());
            }
        }
        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if(e.KeyCode==Keys.Enter)enterDown=false;
        }
        void Resolve(DialogResult result)
        {
            if(result!=DialogResult.None){Finish(result==DialogResult.OK);return;}
            if(target.Holding)
            {
                Capture=true;
                if(picking)FollowPoint();
                else Invalidate();
            }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button==MouseButtons.Right){Finish(false);return;}
            if(e.Button!=MouseButtons.Left || target.Holding)return;
            // Use the coordinates recorded with the event even if the pointer
            // has already moved by the time the UI thread dequeues it.
            target.Begin(mouse=PointToScreen(e.Location));
            stationary.Restart();
            Capture=true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(picking)return;
            var location=PointToScreen(e.Location);
            if(target.Dragging && location!=mouse)stationary.Restart();
            target.Move(mouse=location);
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(e.Button!=MouseButtons.Left || !target.Dragging)return;
            var point=PointToScreen(e.Location);
            if(point!=mouse)stationary.Restart();
            Resolve(target.Release(mouse=point));
        }
        static Point Near(Point point,Size size,Rectangle limits)
        {
            int x=point.X+22,y=point.Y+24;
            if(x+size.Width>limits.Right)x=point.X-size.Width-20;
            if(y+size.Height>limits.Bottom)y=point.Y-size.Height-20;
            return new Point(Math.Max(limits.Left,x),Math.Max(limits.Top,y));
        }
        internal static Point TipPosition(Point pointer,Size size,Rectangle monitor,Rectangle area)
        {
            var near=Near(pointer,size,monitor);
            if(area.Width<=0 || area.Height<=0 || !area.IntersectsWith(new Rectangle(near,size)))return near;
            // A reverse drag puts the default hint inside the upper-left corner.
            // Move as little as possible while keeping the full label visible.
            const int gap=10;
            var best=near;
            long distance=long.MaxValue;
            foreach(var place in new[]{
                new Point(near.X,area.Top-gap-size.Height),new Point(near.X,area.Bottom+gap),
                new Point(area.Left-gap-size.Width,near.Y),new Point(area.Right+gap,near.Y)})
            {
                if(!monitor.Contains(new Rectangle(place,size)))continue;
                long dx=place.X-near.X,dy=place.Y-near.Y;
                long d=dx*dx+dy*dy;
                if(d<distance){best=place;distance=d;}
            }
            return best;
        }
        void FollowPoint()
        {
            var pointer=target.Pointer;
            var place=Near(pointer,Size,Screen.FromPoint(pointer).Bounds);
            if(place!=Location)Location=place;
            var area=Rectangle.Intersect(new Rectangle(pointer.X-6,pointer.Y-6,13,13),desktop);
            using(var graphics=Graphics.FromImage(zoom))
            {
                graphics.Clear(Color.Black);
                try
                {
                    graphics.CopyFromScreen(area.Left,area.Top,area.Left-pointer.X+6,area.Top-pointer.Y+6,area.Size);
                }
                catch(System.ComponentModel.Win32Exception){graphics.Clear(Color.DimGray);}
            }
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            if(picking)
            {
                g.InterpolationMode=InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.DrawImage(zoom,new Rectangle(37,10,130,130),0,0,13,13,GraphicsUnit.Pixel);
                using(var outer=new Pen(Color.Black,3))g.DrawRectangle(outer,96,69,12,12);
                g.DrawRectangle(Pens.White,96,69,12,12);
                Color pixel=zoom.GetPixel(6,6);
                using(var brush=new SolidBrush(pixel))g.FillRectangle(brush,38,150,23,23);
                g.DrawString("#"+(pixel.ToArgb()&0xffffff).ToString("X6"),label,Brushes.White,69,150);
                string action=target.Holding?"移开后按回车  ·  Esc 取消":waitForEnter?"单击锁定  ·  Esc 取消":"单击或回车  ·  Esc 取消";
                var textSize=g.MeasureString(action,label);
                float scale=Math.Min(1,(Width-12)/textSize.Width);
                g.TranslateTransform((Width-textSize.Width*scale)/2,194-textSize.Height*scale/2);
                g.ScaleTransform(scale,scale);
                g.DrawString(action,label,Brushes.White,0,0);
                return;
            }
            var r=target.Area;
            if((target.Dragging || target.Holding) && r.Width>0 && r.Height>0)
            {
                r.Offset(-desktop.Left,-desktop.Top);
                g.FillRectangle(Brushes.Fuchsia,r);
                using(var line=new Pen(accent,3))g.DrawRectangle(line,r);
                g.DrawRectangle(Pens.White,r);
            }
            string tip=target.Dragging || target.Holding ? r.Width+" × "+r.Height+" px" :
                waitForEnter?"拖动框选，松开后固定选区":"拖动框选";
            if(target.Holding)tip+="     移开指针后按回车";
            tip+="     右键或 Esc 取消";
            var size=Size.Ceiling(g.MeasureString(tip,label));
            size.Width+=26;size.Height+=16;
            var pos=TipPosition(mouse,size,Screen.FromPoint(mouse).Bounds,target.Area);
            pos.Offset(-desktop.Left,-desktop.Top);
            g.FillRectangle(Brushes.Black,new Rectangle(pos,size));
            g.DrawString(tip,label,Brushes.White,pos.X+13,pos.Y+8);
        }
    }
}
