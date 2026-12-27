using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Zero
{
    // This window is intentionally not owned by the main window: minimizing
    // the toolbox should leave the optional meter in view. GamePane closes it.
    internal sealed class GameMeter : Window
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MemoryInfo
        {
            public uint Length,Load;
            public ulong Physical,Available,Page,FreePage,Virtual,FreeVirtual,Extended;
        }
        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref MemoryInfo memory);

        readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        readonly TextBlock cpu,memory;
        long lastIdle,lastTotal;
        internal bool Running {get{return timer.IsEnabled;}}

        internal GameMeter(Desk owner,DataTemplate face)
        {
            Title="系统占用   ·   ZeroTools";
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;
            Background=Brushes.Transparent;
            ShowInTaskbar=ShowActivated=false;
            Topmost=!owner.Testing;
            Width=266;Height=56;
            var work=SystemParameters.WorkArea;
            Left=owner.Testing?-26000:Math.Max(work.Left,work.Right-Width-26);
            Top=owner.Testing?-26000:work.Top+24;
            if(owner.Testing)Opacity=0;
            var panel=(FrameworkElement)face.LoadContent();
            Content=panel;
            cpu=(TextBlock)panel.FindName("Cpu");
            memory=(TextBlock)panel.FindName("Ram");
            ((Button)panel.FindName("CloseMeter")).Click+=delegate {Close();};
            panel.MouseLeftButtonDown+=(s,e)=>{
                if(e.LeftButton==MouseButtonState.Pressed)DragMove();
            };
            KeyDown+=(s,e)=>{if(e.Key==Key.Escape)Close();};
            timer.Tick+=Sample;
            Loaded+=delegate {Sample(this,EventArgs.Empty);timer.Start();};
            Closed+=delegate {timer.Stop();timer.Tick-=Sample;};
        }
        void Sample(object sender,EventArgs args)
        {
            long idle,kernel,user;
            double usage=-1;
            if(GetSystemTimes(out idle,out kernel,out user))
            {
                long total=kernel+user;
                if(lastTotal!=0 && total>lastTotal)
                    usage=Math.Min(100,Math.Max(0,100.0*(1-(double)(idle-lastIdle)/(total-lastTotal))));
                lastIdle=idle;lastTotal=total;
            }
            var ram=new MemoryInfo{Length=(uint)Marshal.SizeOf(typeof(MemoryInfo))};
            cpu.Text=Ui.Pct(usage);
            memory.Text=GlobalMemoryStatusEx(ref ram)?ram.Load+"%":"—";
        }
    }
}
