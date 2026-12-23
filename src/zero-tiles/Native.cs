using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Zero.Tiles
{
    // Enter physical-pixel coordinates only on the background worker. WPF keeps
    // its own DPI context and the thread pool gets the prior context back.
    internal sealed class PhysicalPixels : IDisposable
    {
        [DllImport("user32.dll")]
        static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        readonly IntPtr previous;
        public PhysicalPixels()
        {
            previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
            if(previous==IntPtr.Zero) previous=SetThreadDpiAwarenessContext(new IntPtr(-3));
            if(previous==IntPtr.Zero) throw new InvalidOperationException("无法读取屏幕的实际像素坐标。");
        }
        public void Dispose() { SetThreadDpiAwarenessContext(previous); }
    }

    internal sealed class Native : IWorkspace
    {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Display
        {
            public int Size;
            public Box Full,Work;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Device;
        }
        delegate bool ScreenProc(IntPtr handle,IntPtr dc,IntPtr rect,IntPtr data);
        delegate bool WindowProc(IntPtr handle,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,ScreenProc proc,IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr handle,ref Display info);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowProc proc,IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint command);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);
        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr hwnd,int n);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowTextW(IntPtr hwnd,StringBuilder text,int max);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassNameW(IntPtr hwnd,StringBuilder text,int max);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Box rect);
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr hwnd,ref Placement placement);
        [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr hwnd,ref Placement placement);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int Cloaking(IntPtr hwnd,int attr,out int flags,int size);
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int FrameBounds(IntPtr hwnd,int attr,out Box rect,int size);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] static extern SafeProcessHandle OpenProcess(uint access,bool inherit,uint id);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(SafeProcessHandle p,out long born,out long exit,out long kernel,out long user);
        const int Caption=0xC00000, SizeBox=0x40000, Child=0x40000000;
        const int ToolWindow=0x80,NoActivate=0x08000000,Topmost=8;
        const uint AsyncPlacement=4, ShowNormalQuietly=4,ShowMaximized=3;
        const uint AsyncPosition=0x4000,NoFocus=0x10,NoOwnerOrder=0x0200;

#if TEST
        // A test binary can only see handles supplied by the fixture. The
        // transparent, non-activating fixtures are owned by the test process.
        readonly HashSet<IntPtr> fixtures;
        internal Native(IEnumerable<IntPtr> fixtureHandles)
        {
            fixtures=new HashSet<IntPtr>(fixtureHandles);
        }
#endif
        public List<Screen> Screens()
        {
            var result=new List<Screen>();
            bool ok=EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,delegate(IntPtr handle,IntPtr dc,IntPtr rect,IntPtr data) {
                var info=new Display { Size=Marshal.SizeOf(typeof(Display)) };
                if(!GetMonitorInfoW(handle,ref info) || info.Work.Width<=0 || info.Work.Height<=0) return false;
                result.Add(new Screen { Full=info.Full,Work=info.Work,Device=info.Device,Primary=(info.Flags&1)!=0 });
                return true;
            },IntPtr.Zero);
            if(!ok) return new List<Screen>();
            var ordered=result.OrderByDescending(s=>s.Primary).ThenBy(s=>s.Full.Left).ThenBy(s=>s.Full.Top).ToList();
            for (int i=0;i<ordered.Count;i++) ordered[i].Number=i+1;
            return ordered;
        }
        static long StartTime(uint process)
        {
            long created,terminated,kernel,user;
            using(var p=OpenProcess(0x1000,false,process))
                return p!=null && !p.IsInvalid && GetProcessTimes(p,out created,out terminated,out kernel,out user) ? created : 0;
        }
        bool Identify(IntPtr hwnd,out Key id)
        {
            id=new Key();
            uint process;
            uint thread=GetWindowThreadProcessId(hwnd,out process);
            if (thread==0 || process==0 || hwnd==IntPtr.Zero || hwnd==GetShellWindow()) return false;
#if TEST
            if(!fixtures.Contains(hwnd) || process!=GetCurrentProcessId()) return false;
#else
            if(process==GetCurrentProcessId() || GetWindow(hwnd,4)!=IntPtr.Zero) return false;
            if((GetWindowLongW(hwnd,-20)&(ToolWindow|NoActivate|Topmost))!=0) return false;
#endif
            int style=GetWindowLongW(hwnd,-16);
            if ((style&(Caption|SizeBox|Child))!=(Caption|SizeBox)) return false;
            if(!IsWindowVisible(hwnd) || !IsWindowEnabled(hwnd) || IsIconic(hwnd) || IsHungAppWindow(hwnd)) return false;
            int cloaked;
            if(Cloaking(hwnd,14,out cloaked,4)!=0 || cloaked!=0) return false;
            var name=new StringBuilder(260);
            if(GetClassNameW(hwnd,name,name.Capacity)==0) return false;
            string cls=name.ToString();
            if(cls=="Progman" || cls=="WorkerW" || cls=="Shell_TrayWnd" || cls=="#32770") return false;
            long start=StartTime(process);
            if(start<=0) return false;
            id=new Key {Handle=hwnd,Process=process,Thread=thread,Started=start,Class=cls};
            return true;
        }
        internal Inventory List()
        {
            var inventory=new Inventory { Windows=new List<Item>(), Screens=Screens() };
            if(inventory.Screens.Count==0) throw new InvalidOperationException("没有可用屏幕，请检查显示设置。");
            var handles=new List<IntPtr>();
#if TEST
            handles.AddRange(fixtures);
#else
            if (!EnumWindows(delegate(IntPtr hwnd,IntPtr unused) { handles.Add(hwnd); return true; },IntPtr.Zero))
                throw new InvalidOperationException("暂时无法列出窗口，请稍后重试。");
#endif
            foreach(var hwnd in handles)
            {
                Key id;
                if(!Identify(hwnd,out id)) continue;
                var title=new StringBuilder(512);
                if (GetWindowTextW(hwnd,title,title.Capacity)==0) continue;
                string clean=title.ToString().Replace('\r',' ').Replace('\n',' ').Trim();
                if(clean.Length==0) continue;
                var state=Read(id);
                if(state!=null) inventory.Windows.Add(new Item { Key=id, Title=clean, Zoomed=state.Zoomed, Frame=state.Visible });
            }
            return inventory;
        }
        public State Read(Key id)
        {
            Key now;
            if(!Identify(id.Handle,out now) || !now.Equals(id)) return null;
            var p=new Placement { Length=(uint)Marshal.SizeOf(typeof(Placement)) };
            Box outer,frame;
            if(!GetWindowPlacement(id.Handle,ref p) || !GetWindowRect(id.Handle,out outer) ||
                outer.Width<=0 || outer.Height<=0) return null;
            if(FrameBounds(id.Handle,9,out frame,16)!=0 || !outer.Contains(frame) ||
                !outer.Near(frame,64) || frame.Width<=0 || frame.Height<=0) frame=outer;
            return new State { Key=id, Original=p, Outer=outer, Visible=frame, Zoomed=IsZoomed(id.Handle) };
        }

        // Wait on the worker for observable steady geometry, not just success
        // posting a message. An application may enforce its own minimum size.
        State Settle(Key id,Func<State,bool> target)
        {
            State previous=null;
            var elapsed=Stopwatch.StartNew();
            do
            {
                Thread.Sleep(30);
                var state=Read(id);
                if(state==null) return null;
                if(state.Matches(previous) && target(state)) return state;
                previous=state;
            } while(elapsed.ElapsedMilliseconds<950);
            return previous;
        }
        public bool Place(State before,Box target)
        {
            var current=Read(before.Key);
            if(!before.Matches(current)) return false;
            if(current.Zoomed)
            {
                var p=current.Original;
                p.Flags=AsyncPlacement;
                p.Show=ShowNormalQuietly;
                if(!SetWindowPlacement(current.Key.Handle,ref p)) return false;
                current=Settle(current.Key,s=>!s.Zoomed);
                if(current==null || current.Zoomed) return false;
            }
            if(!current.Matches(Read(current.Key))) return false;
            // GetWindowRect includes invisible resize borders on many apps.
            var o=current.Outer;
            var v=current.Visible;
            bool sent=SetWindowPos(current.Key.Handle,IntPtr.Zero,
                target.Left+o.Left-v.Left,target.Top+o.Top-v.Top,
                target.Width+o.Width-v.Width,target.Height+o.Height-v.Height,
                AsyncPosition|NoFocus|NoOwnerOrder);
            if(!sent) return false;
            return Settle(current.Key,s=>!s.Zoomed && s.Visible.Near(target,3))!=null;
        }
        public bool Restore(State before)
        {
            if(Read(before.Key)==null) return false;
            // Keep WINDOWPLACEMENT in its original workspace coordinate system.
            // Feeding screen coordinates into rcNormalPosition causes drift.
            var p=before.Original;
            p.Flags=AsyncPlacement;
            p.Show=before.Zoomed ? ShowMaximized : ShowNormalQuietly;
            if(!SetWindowPlacement(before.Key.Handle,ref p)) return false;
            return Settle(before.Key,before.Matches)!=null;
        }
    }
}
