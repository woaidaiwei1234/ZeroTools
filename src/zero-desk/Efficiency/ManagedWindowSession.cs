using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ZeroLens;

namespace Zero
{
    internal static class ManagedWindowNative
    {
        internal const int ExStyle=-20,Layered=0x80000,Topmost=8;
        internal const uint Alpha=2,NoActivate=0x10,NoZOrder=4,NoOwnerZOrder=0x200;
        [StructLayout(LayoutKind.Sequential)]
        internal struct Placement
        {
            internal int Length,Flags,Show;
            internal Point Min,Max;
            internal Win.Rect Normal;
        }

        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
        [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr window,int command);
        [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] internal static extern int Style(IntPtr window,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongW")] static extern int SetStyle(IntPtr window,int index,int value);
        [DllImport("user32.dll")] internal static extern bool GetLayeredWindowAttributes(IntPtr window,out uint key,out byte alpha,out uint flags);
        [DllImport("user32.dll")] internal static extern bool SetLayeredWindowAttributes(IntPtr window,uint key,byte alpha,uint flags);
        [DllImport("user32.dll")] internal static extern bool GetWindowPlacement(IntPtr window,ref Placement placement);
        [DllImport("user32.dll")] internal static extern bool SetWindowPlacement(IntPtr window,ref Placement placement);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern bool SetProp(IntPtr window,string key,IntPtr value);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr GetProp(IntPtr window,string key);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr RemoveProp(IntPtr window,string key);

        internal static void Require(bool ok)
        {
            if(!ok)throw new InvalidOperationException("窗口拒绝调整。请检查应用权限或刷新列表。");
        }
        internal static void Layer(IntPtr handle,bool on)
        {
            int style=Style(handle,ExStyle);
            int next=on?style|Layered:style&~Layered;
            if(next==style)return;
            SetStyle(handle,ExStyle,next);
            Require(((Style(handle,ExStyle)&Layered)!=0)==on);
        }
        internal static void Pin(IntPtr handle,bool on)
        {
            Require(Win.SetWindowPos(handle,new IntPtr(on?-1:-2),0,0,0,0,NoActivate|NoOwnerZOrder|3));
        }
        internal static void Move(IntPtr handle,Rectangle box)
        {
            Require(Win.SetWindowPos(handle,IntPtr.Zero,box.X,box.Y,box.Width,box.Height,NoActivate|NoOwnerZOrder|NoZOrder));
        }
    }

    internal sealed class ManagedWindowTarget
    {
        internal readonly IntPtr Handle;
        readonly int pid;
        readonly uint thread;
        readonly string windowClass;
        readonly long started;
        readonly bool visible;
        public string App { get; private set; }
        public string Title { get; private set; }
        public string PinLabel { get { return Pinned?"已置顶":"普通"; } }
        internal bool Pinned { get { return (ManagedWindowNative.Style(Handle,-20)&ManagedWindowNative.Topmost)!=0; } }
        internal int Opacity
        {
            get
            {
                if((ManagedWindowNative.Style(Handle,-20)&ManagedWindowNative.Layered)==0)return 100;
                uint key,flags;
                byte alpha;
                if(!ManagedWindowNative.GetLayeredWindowAttributes(Handle,out key,out alpha,out flags))return -1;
                return (flags&ManagedWindowNative.Alpha)==0?100:(alpha*100+127)/255;
            }
        }
        internal ManagedWindowTarget(IntPtr handle,string app,string title)
        {
            Handle=handle;App=app;Title=title;
            thread=ManagedWindowNative.GetWindowThreadProcessId(handle,out pid);
            windowClass=Win.Class(handle);
            visible=Win.IsWindowVisible(handle);
            using(var process=Process.GetProcessById(pid))started=process.StartTime.Ticks;
        }
        internal bool Alive
        {
            get
            {
                int current;
                if(!Win.IsWindow(Handle) || ManagedWindowNative.GetWindowThreadProcessId(Handle,out current)!=thread ||
                    current!=pid || Win.Class(Handle)!=windowClass)return false;
                try
                {
                    using(var process=Process.GetProcessById(pid))return process.StartTime.Ticks==started;
                }
                catch(Exception ex){if(!Ui.FileError(ex) && !(ex is InvalidOperationException))throw;return false;}
            }
        }
        static bool Ordinary(IntPtr handle)
        {
            return Win.IsWindowEnabled(handle) && !Win.IsHungAppWindow(handle) &&
                ManagedWindowNative.GetWindow(handle,4)==IntPtr.Zero &&
                (ManagedWindowNative.Style(handle,-16)&0x40000000)==0 && // WS_CHILD
                (ManagedWindowNative.Style(handle,-20)&0x08000080)==0;  // NOACTIVATE or TOOLWINDOW
        }
        internal void Check()
        {
            if(!Alive || !Ordinary(Handle) || Win.Title(Handle)!=Title ||
                (visible && (!Win.IsWindowVisible(Handle) || Win.IsIconic(Handle))))
                throw new InvalidOperationException("窗口已关闭、最小化或状态有变，请刷新后重新选择。");
        }
        internal static List<ManagedWindowTarget> Enumerate()
        {
            var windows=new List<ManagedWindowTarget>();
            // Share the overlay's exclusion of this process, shell surfaces,
            // sensitive apps, cloaked windows and off-desktop rectangles.
            foreach(var item in Win.Targets())
            {
                if(!Ordinary(item.Window))continue;
                try
                {
                    var target=new ManagedWindowTarget(item.Window,item.App,item.Title);
                    if(target.pid==item.Pid && target.Alive)windows.Add(target);
                }
                catch(Exception ex){if(!Ui.FileError(ex) && !(ex is InvalidOperationException))throw;}
            }
            return windows;
        }
    }

    internal sealed class ManagedWindowSession : IDisposable
    {
        // A property attached only to a deliberately adjusted window disappears
        // when the window is destroyed, even if the same thread reuses its HWND.
        sealed class Change
        {
            internal readonly ManagedWindowTarget Target;
            readonly string marker="ZeroTools.Window."+Guid.NewGuid().ToString("N");
            readonly IntPtr handle;
            readonly bool pinned,layered;
            readonly Rectangle original;
            ManagedWindowNative.Placement place;
            uint key,flags;
            byte alpha;
            bool faded,moved,raised;

            internal Change(ManagedWindowTarget target)
            {
                Target=target;
                handle=target.Handle;
                original=Win.Bounds(handle);
                place.Length=Marshal.SizeOf(typeof(ManagedWindowNative.Placement));
                ManagedWindowNative.Require(ManagedWindowNative.GetWindowPlacement(handle,ref place));
                pinned=target.Pinned;
                layered=(ManagedWindowNative.Style(handle,-20)&ManagedWindowNative.Layered)!=0;
                ManagedWindowNative.Require(ManagedWindowNative.SetProp(handle,marker,new IntPtr(1)));
            }
            internal bool Matches
            {
                get {return Target.Alive && ManagedWindowNative.GetProp(handle,marker)==new IntPtr(1);}
            }
            internal void Pin(bool on)
            {
                ManagedWindowNative.Pin(handle,on);
                raised=on!=pinned;
            }
            internal void Fade(int value)
            {
                if(!faded && layered && !ManagedWindowNative.GetLayeredWindowAttributes(handle,out key,out alpha,out flags))
                    throw new InvalidOperationException("此窗口使用自绘透明效果，无法安全调整。");
                if(!layered && value==100)
                {
                    if(faded)ManagedWindowNative.Layer(handle,false);
                    faded=false;
                    return;
                }
                if(!layered)ManagedWindowNative.Layer(handle,true);
                if(!ManagedWindowNative.SetLayeredWindowAttributes(handle,key,(byte)Math.Round(value*2.55),flags|ManagedWindowNative.Alpha))
                {
                    if(!layered && !faded)ManagedWindowNative.Layer(handle,false);
                    throw new InvalidOperationException("此窗口不支持透明度调整。");
                }
                faded=true;
            }
            internal void Snap(bool right)
            {
                var work=Screen.FromHandle(handle).WorkingArea;
                int split=work.Width/2;
                var box=right?new Rectangle(work.Left+split,work.Top,work.Width-split,work.Height):
                    new Rectangle(work.Left,work.Top,split,work.Height);
                if(ManagedWindowNative.IsZoomed(handle))
                {
                    var normal=place;
                    normal.Show=4; // SW_SHOWNOACTIVATE
                    ManagedWindowNative.Require(ManagedWindowNative.SetWindowPlacement(handle,ref normal));
                    moved=true;
                }
                ManagedWindowNative.Move(handle,box);
                moved=true;
            }
            void RestorePosition()
            {
                if(Win.IsIconic(handle))
                {
                    var minimized=place;
                    minimized.Show=7; // Keep a window minimized if its user minimized it after splitting.
                    if(place.Show==3)minimized.Flags|=2;
                    ManagedWindowNative.Require(ManagedWindowNative.SetWindowPlacement(handle,ref minimized));
                }
                else if(place.Show==3 && Win.IsWindowVisible(handle))
                    ManagedWindowNative.Require(ManagedWindowNative.SetWindowPlacement(handle,ref place));
                else ManagedWindowNative.Move(handle,original);
            }
            bool TryRestore(Action action)
            {
                if(!Matches || Win.IsHungAppWindow(handle))return false;
                try {action();return true;}
                catch(InvalidOperationException){return false;}
            }
            internal void Restore(bool closing)
            {
                if(!Matches)return;
                // Continue with position and pinning even if one style is no longer supported.
                if(faded)faded=!TryRestore(delegate {
                    ManagedWindowNative.Layer(handle,layered);
                    if(layered)ManagedWindowNative.Require(ManagedWindowNative.SetLayeredWindowAttributes(handle,key,alpha,flags));
                });
                if(raised)raised=!TryRestore(()=>ManagedWindowNative.Pin(handle,pinned));
                if(moved)moved=!TryRestore(RestorePosition);
                if(!closing && (faded || moved || raised))
                    throw new InvalidOperationException("有些调整暂时无法恢复。请确认目标窗口可用后再试。");
                if(Matches)ManagedWindowNative.RemoveProp(handle,marker);
            }
        }

        readonly Dictionary<IntPtr,Change> adjusted=new Dictionary<IntPtr,Change>();
        internal bool CanRestore(ManagedWindowTarget target)
        {
            Change change;
            return target!=null && adjusted.TryGetValue(target.Handle,out change) && change.Matches;
        }
        Change For(ManagedWindowTarget target)
        {
            target.Check();
            Change change;
            if(!adjusted.TryGetValue(target.Handle,out change))
            {
                change=new Change(target);
                adjusted.Add(target.Handle,change);
            }
            else if(!change.Matches)
            {
                adjusted.Remove(target.Handle);
                throw new InvalidOperationException("原窗口已失效。请刷新后重新选择。");
            }
            return change;
        }
        internal void Pin(ManagedWindowTarget target,bool on){For(target).Pin(on);}
        internal void Fade(ManagedWindowTarget target,int value)
        {
            if(value<30 || value>100)throw new ArgumentException("不透明度范围是 30% 至 100%。");
            For(target).Fade(value);
        }
        internal void Snap(ManagedWindowTarget target,bool right){For(target).Snap(right);}
        internal void Restore(ManagedWindowTarget target)
        {
            if(!CanRestore(target))throw new InvalidOperationException("该窗口没有可恢复的调整。");
            adjusted[target.Handle].Restore(false);
            adjusted.Remove(target.Handle);
        }
        public void Dispose()
        {
            foreach(var change in adjusted.Values)change.Restore(true);
            adjusted.Clear();
        }
    }
}
