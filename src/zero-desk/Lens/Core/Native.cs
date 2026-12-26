using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace ZeroLens
{
    // All window and OCR coordinates are physical desktop pixels.
    internal sealed class Target
    {
        internal IntPtr Window;
        internal int Pid;
        public string Title { get; set; }
        public string App { get; set; }
        public string Caption { get { return App + "   ·   " + Title; } }
        public override string ToString(){return Caption;}
        internal bool Alive { get {return Win.IsWindow(Window) && Win.Pid(Window)==Pid;} }
        internal bool Foreground {
            get {
                if(!Alive || Win.IsIconic(Window) || !Win.IsWindowVisible(Window) || !Win.IsWindowEnabled(Window))return false;
                var fg=Win.ActiveWindow();
                return fg==Window || (Win.Pid(fg)==Pid && Win.Class(fg)=="#32768");
            }
        }
    }

    internal static class Win
    {
        [StructLayout(LayoutKind.Sequential)] internal struct Rect {
            public int L,T,R,B;
            public Rectangle AsRect(){return Rectangle.FromLTRB(L,T,R,B);}
        }
        internal delegate bool Each(IntPtr w,IntPtr param);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(Each fn,IntPtr p);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr h,int cmd);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
        [DllImport("user32.dll")] internal static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect r);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rect r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point pt);
        [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder text,int cap);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder text,int cap);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] internal static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] internal static extern bool PrintWindow(IntPtr win,IntPtr dc,uint flags);
        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr win,uint flag);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr win,uint command);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h,int id);
        [DllImport("user32.dll")] internal static extern bool GetWindowDisplayAffinity(IntPtr win,out uint affinity);
        [DllImport("user32.dll")] internal static extern IntPtr GetMenu(IntPtr h);
        [DllImport("user32.dll")] internal static extern int GetMenuItemCount(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool GetMenuItemRect(IntPtr w,IntPtr menu,uint pos,out Rect rect);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetMenuString(IntPtr menu,uint pos,StringBuilder text,int cap,uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int val,int bytes);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int val,int bytes);
        internal static void Round(IntPtr w){int v=2;DwmSetWindowAttribute(w,33,ref v,4);}
        internal static readonly int Self=Process.GetCurrentProcess().Id;
        internal static Rectangle Bounds(IntPtr h) { Rect r; return GetWindowRect(h,out r)?r.AsRect():Rectangle.Empty; }
        internal static Rectangle Client(IntPtr h) {
            Rect r; var pt=new Point();
            if(!GetClientRect(h,out r)|| !ClientToScreen(h,ref pt))return Rectangle.Empty;
            return new Rectangle(pt,r.AsRect().Size);
        }
        internal static Rectangle Desktop {get{return new Rectangle(GetSystemMetrics(76),GetSystemMetrics(77),GetSystemMetrics(78),GetSystemMetrics(79));}}
        internal static int Pid(IntPtr w){int id;GetWindowThreadProcessId(w,out id);return id;}
        internal static string Class(IntPtr w){var s=new StringBuilder(160);GetClassName(w,s,s.Capacity);return s.ToString();}
        internal static string Title(IntPtr w){var s=new StringBuilder(288);GetWindowText(w,s,s.Capacity);return s.ToString().Trim();}
        internal static bool Sensitive(string app){
            string name=(app??"").ToLowerInvariant();
            return new[]{"credentialuibroker","logonui","consent","lockapp","keepass","1password","bitwarden","keepassxc","passwordsafe","windowssecurity","sechealthui","lastpass","dashlane","protonpass","authenticator","microsoftcredentialmanager"}.Any(x=>name.Contains(x));
        }
        internal static Target Describe(IntPtr w){
            if(w==IntPtr.Zero || !IsWindowVisible(w) || IsIconic(w))return null;
            int pid=Pid(w);
            if(pid<=0 || pid==Self || (GetWindowLong(w,-20)&0x08000080)!=0)return null;
            int v;
            if(DwmGetWindowAttribute(w,14,out v,4)==0 && v!=0)return null;
            var rect=Bounds(w);
            if(rect.Width<110 || rect.Height<60 || !rect.IntersectsWith(Desktop))return null;
            string cls=Class(w);
            if(cls=="Shell_TrayWnd" || cls=="Progman" || cls=="WorkerW" || cls=="#32768" || cls=="Shell_SecondaryTrayWnd")return null;
            var title=Title(w);
            if(title.Length==0 || title=="Program Manager")return null;
            string app;
            try {using(var p=Process.GetProcessById(pid)) app=p.ProcessName;}
            catch {return null;}
            if(Sensitive(app)|| app=="ApplicationFrameHost" && title.Contains("安全中心"))return null;
            return new Target{Window=w,Pid=pid,Title=title,App=app};
        }
        internal static bool IsOwnedDialog(Target root,IntPtr candidate){
            if(root==null||!root.Alive||candidate==IntPtr.Zero||candidate==root.Window)return false;
            for(int i=0;i<16&&candidate!=IntPtr.Zero;i++){
                if(Pid(candidate)!=root.Pid)return false;
                candidate=GetWindow(candidate,4); // GW_OWNER is distinct from the process and parent control.
                if(candidate==root.Window)return true;
            }
            return false;
        }
        internal static IntPtr ActiveWindow(){return ResolveActive(GetForegroundWindow());}
        internal static IntPtr ResolveActive(IntPtr foreground){
            if(foreground==IntPtr.Zero||IsWindowEnabled(foreground))return foreground;
            var root=new Target{Window=foreground,Pid=Pid(foreground)};
            var next=GetLastActivePopup(foreground);
            if(next==foreground||!IsWindowVisible(next)||!IsWindowEnabled(next))next=GetWindow(foreground,6);
            if(IsWindowEnabled(next)&&IsWindowVisible(next)&&IsOwnedDialog(root,next))return next;
            return IntPtr.Zero;
        }
        internal static IntPtr DialogRoute(Target root,Target showing,IntPtr foreground,bool follow){
            if(root==null||!root.Alive)return IntPtr.Zero;
            foreground=ResolveActive(foreground);
            if(!follow || foreground==root.Window)return root.Window;
            if(foreground!=IntPtr.Zero && IsOwnedDialog(root,foreground))return foreground;
            if(showing!=null && showing.Window!=root.Window && showing.Alive && IsOwnedDialog(root,showing.Window))
                return showing.Window;
            return root.Window;
        }
        internal static List<Target> Targets(){
            var list=new List<Target>();
            EnumWindows((h,p)=>{var item=Describe(h);if(item!=null)list.Add(item);return true;},IntPtr.Zero);
            return list;
        }
        internal static List<IntPtr> Menus(int pid){
            var list=new List<IntPtr>();
            EnumWindows((h,p)=>{if(IsWindowVisible(h)&&Pid(h)==pid && Class(h)=="#32768")list.Add(h);return list.Count<6;},IntPtr.Zero);
            return list;
        }
        internal static bool Valid(Rectangle r) {return r.Width>1&&r.Height>1;}
        internal static Point Pointer(){Point pt;GetCursorPos(out pt);return pt;}
        internal static Target UnderPointer(){return Describe(GetAncestor(WindowFromPoint(Pointer()),2));}
        internal static Rectangle At(Rectangle r,Rectangle root){r.Offset(-root.X,-root.Y);return r;}
        internal static Rectangle OnScreen(Rectangle r,Rectangle root){r.Offset(root.X,root.Y);return r;}
    }
}
