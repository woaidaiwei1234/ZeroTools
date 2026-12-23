using System;
using System.Globalization;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Zero
{
    internal sealed class FocusPage : ToolPage
    {
        readonly Countdown clock;
        readonly DispatcherTimer tick = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(300) };
        readonly ImageSource eyes = Art.Dragon(170,false), rest = Art.Dragon(170,true);
        readonly string[] buttons = {"Five","TwentyFive","FortyFive","Ninety"};
        readonly int[] minutes = {5,25,45,90};
        Window mini;
        TextBlock miniTime;
        Button miniPlay;
        bool updating;
        int displayed = -1;
        public override string ExitNotice { get { return clock.IsRunning ? "当前计时将结束，并释放本窗口的唤醒请求。" : ""; } }
        public override string Help
        {
            get { return "选择预设或输入 1 到 720 分钟。可以暂停、继续或增加 5 分钟，悬浮小窗可以单独关闭。最小化主窗口不影响计时。计时依据实际经过时间，不是系统闹钟。"
                + "\n\n保持唤醒默认关闭。勾选后，仅在计时运行时向 Windows 请求阻止空闲睡眠，可选同时保持亮屏。暂停、重置、到时和退出都会请求释放。"
                + "\n\n此项会增加用电，不修改电源计划，不能阻止手动睡眠、合盖或系统电源策略。电脑睡眠期间无法即时提醒。"; }
        }
        public FocusPage() : this(Countdown.Live()) {}
        internal FocusPage(Countdown timer) : base("Focus","专注时钟","定一段专注时间，或在编译和下载时临时保持电脑唤醒。",
            "M12,2 A10,10 0 1 1 11.99,2 M12,6 L12,12 16,15")
        {
            clock=timer;
            var marks=Get<Canvas>("Ticks");
            for (int i=0; i<60; ++i)
            {
                double theta=i*Math.PI/30, u=Math.Sin(theta), v=Math.Cos(theta);
                double r=i%5==0 ? 114 : 118;
                marks.Children.Add(new Line {
                    X1=168+u*r, Y1=168-v*r, X2=168+u*122, Y2=168-v*122,
                    StrokeThickness=i%5==0 ? 2.5 : 1, Stroke=Ui.Paint(i%5==0 ? "#9D8FCA" : "#D7D0E7")
                });
            }
            for (int i=0; i<buttons.Length; ++i)
            {
                int value=minutes[i];
                Btn(buttons[i]).Click += delegate { Configure(value); };
            }
            Field("Minutes").TextChanged += delegate {
                if (updating) return;
                int value;
                if (Valid(out value)) { clock.Reset(value); Update(); }
                else
                {
                    Btn("Toggle").IsEnabled = Btn("Extra").IsEnabled = false;
                    if (miniPlay!=null) miniPlay.IsEnabled=false;
                    Note("Status","请输入 1 到 720 之间的整数分钟。",true);
                }
            };
            Btn("Stop").Click += delegate { Configure((int)(clock.Total/60000)); };
            Btn("Toggle").Click += delegate { Toggle(); };
            Btn("Float").Click += delegate { if (mini==null) Float(false); else mini.Close(); };
            Btn("Extra").Click += delegate {
                if (!clock.AddFive()) return;
                SetMinutes((int)(clock.Total/60000));
                Update();
            };
            foreach (string choice in new[]{"Awake","Display"}) Get<CheckBox>(choice).Click += delegate { Power(); };
            tick.Tick += delegate { Advance(); };
            Update();
        }

        bool Valid(out int value)
        {
            return Int32.TryParse(Field("Minutes").Text, NumberStyles.None,CultureInfo.InvariantCulture,out value)
                && value>=1 && value<=720;
        }
        void SetMinutes(int amount)
        {
            updating=true;
            Field("Minutes").Text=amount.ToString(CultureInfo.InvariantCulture);
            updating=false;
        }
        void Configure(int amount)
        {
            clock.Reset(amount);
            SetMinutes(amount);
            Update();
        }
        void Power()
        {
            bool keep=Get<CheckBox>("Awake").IsChecked==true;
            Get<CheckBox>("Display").IsEnabled=keep;
            if (!keep) Get<CheckBox>("Display").IsChecked=false;
            clock.Choose(!keep ? Hold.None : Get<CheckBox>("Display").IsChecked==true ? Hold.Screen : Hold.Computer);
            Update();
        }
        void Toggle()
        {
            int value;
            if (!Valid(out value)) return;
            if (clock.IsRunning)
            {
                if (clock.Left == 0) { Advance(); return; }
                clock.Pause();
            }
            else clock.Start();
            Update();
        }
        internal void Advance()
        {
            bool retrying=clock.RequestFailed;
            bool done=clock.Tick();
            if (done && Owner!=null && !Owner.Testing)
            {
                if (Get<CheckBox>("Notify").IsChecked==true) Float(true);
                if (Get<CheckBox>("Sound").IsChecked==true) SystemSounds.Asterisk.Play();
            }
            if (done || displayed!=clock.Seconds || retrying!=clock.RequestFailed || !clock.IsRunning) Update();
        }

        void Update()
        {
            displayed=clock.Seconds;
            bool live=clock.IsRunning, ready=clock.State==Phase.Ready, finished=clock.State==Phase.Finished;
            bool editable=ready || finished;
            int minutesValue;
            bool valid=Valid(out minutesValue);
            string action=live ? "暂停" : ready ? "开始计时" : finished ? "再来一轮" : "继续计时";
            Text("Phase").Text=live ? "正在计时" : ready ? "准备开始" : finished ? "时间到了" : "已暂停";
            Text("Time").Text=clock.Display;
            Text("Time").FontSize=clock.Seconds>=3600 ? 41 : 55;
            Get<Image>("Mascot").Source=finished || (!ready && !live) ? rest : eyes;
            Text("Ends").Text=live ? "预计 " + DateTime.Now.AddMilliseconds(clock.Left).ToString("HH:mm") + " 结束" :
                finished ? "伸个懒腰吧" : "本轮 " + (clock.Total / 60000) + " 分钟";
            Text("Summary").Text="本次已完成 " + clock.Completed + " 轮    ·    " + clock.CompletedMinutes + " 分钟";
            Btn("Toggle").Content=action;
            Btn("Toggle").IsEnabled=valid;
            Btn("Extra").IsEnabled=valid && !finished && clock.Total<=715*60000L;
            Get<System.Windows.Controls.Primitives.UniformGrid>("Presets").IsEnabled=editable;
            Field("Minutes").IsEnabled=editable;
            for (int i=0; i<buttons.Length; ++i)
                Btn(buttons[i]).Tag=minutes[i]*60000L==clock.Total ? "selected" : null;
            Text("PowerNote").Text=clock.Desired==Hold.None ?
                "沿用系统电源设置。电脑睡眠时无法即时提醒。" :
                "只在计时运行时生效。手动睡眠、合盖和系统策略仍可能使电脑休眠。";
            if (clock.RequestFailed)
                Note("Status",clock.Applied==Hold.None ? "Windows 未接受唤醒请求，计时仍在继续。" : "电源请求未能更新，原有请求可能仍有效。",true);
            else if (!valid) Note("Status","请输入 1 到 720 之间的整数分钟。",true);
            else if (clock.Applied!=Hold.None)
                Note("Status",clock.Applied==Hold.Screen ? "已请求保持电脑和屏幕唤醒。暂停或结束时释放。" :
                    "已请求阻止空闲睡眠，屏幕可自行关闭。暂停或结束时释放。",false);
            else Note("Status",ready || finished ? "可输入 1 到 720 分钟。最小化后仍会计时，关闭主窗口后退出。" :
                "暂停后可继续，重置后可更改时长。",false);
            if (Owner!=null)
            {
                Owner.SideNote(live || clock.State==Phase.Paused ? (live?"计时中  ":"已暂停  ") + clock.Display :
                    finished ? "本轮已完成" : "本机运行",live && clock.Applied!=Hold.None ? "已请求保持唤醒" :
                    finished ? "休息一下吧" : "不驻留 · 不联网");
                if (!Owner.Testing)
                {
                    if (Owner.TaskbarItemInfo==null) Owner.TaskbarItemInfo=new TaskbarItemInfo();
                    Owner.TaskbarItemInfo.ProgressState=live ? TaskbarItemProgressState.Normal :
                        clock.State==Phase.Paused ? TaskbarItemProgressState.Paused : TaskbarItemProgressState.None;
                    Owner.TaskbarItemInfo.ProgressValue=Math.Min(1,Math.Max(0,1.0-(double)clock.Left/clock.Total));
                }
            }
            PaintRing();
            if (mini != null)
            {
                miniTime.Text=finished ? "时间到了" : clock.Display;
                miniPlay.Content=action;
                miniPlay.IsEnabled=valid;
            }
            bool releasing=clock.RequestFailed && clock.Applied!=Hold.None && (!live || clock.Desired==Hold.None);
            if (live || releasing) { if(!tick.IsEnabled) tick.Start(); } else tick.Stop();
        }

        void PaintRing()
        {
            var arc=Get<Path>("Arc");
            double fraction=(double)clock.Left/clock.Total;
            if (fraction>=.999999) { arc.Data=new EllipseGeometry(new Point(168,168),133.5,133.5); return; }
            if (fraction<=0) { arc.Data=null; return; }
            var end=new Point(168+133.5*Math.Sin(fraction*Math.PI*2),168-133.5*Math.Cos(fraction*Math.PI*2));
            var curve=new PathFigure { StartPoint=new Point(168,34.5) };
            curve.Segments.Add(new ArcSegment(end,new Size(133.5,133.5),0,fraction>.5,SweepDirection.Clockwise,true));
            arc.Data=new PathGeometry(new[]{curve});
        }
        void Float(bool notify)
        {
            if (mini!=null)
            {
                if (mini.WindowState==WindowState.Minimized) mini.WindowState=WindowState.Normal;
                return;
            }
            var area=SystemParameters.WorkArea;
            var win=new Window {
                Title="零的专注时钟", Width=312, Height=113, WindowStyle=WindowStyle.ToolWindow,
                Left=area.Right-334, Top=area.Top+25, Topmost=true, ShowInTaskbar=false,
                ShowActivated=!notify, ResizeMode=ResizeMode.NoResize
            };
            win.SetResourceReference(Window.BackgroundProperty,"Clock");
            win.SetResourceReference(Window.ForegroundProperty,"Ink");
            var body=new DockPanel { Margin=new Thickness(13,8,13,8) };
            miniPlay=new Button { Content=Btn("Toggle").Content, IsEnabled=Btn("Toggle").IsEnabled,
                VerticalAlignment=VerticalAlignment.Center, Padding=new Thickness(13,6,13,6), Style=(Style)View.FindResource("Primary") };
            miniPlay.Click += delegate { Toggle(); };
            DockPanel.SetDock(miniPlay,Dock.Right);
            body.Children.Add(miniPlay);
            miniTime=new TextBlock { Text=clock.Display, FontSize=29, VerticalAlignment=VerticalAlignment.Center,
                HorizontalAlignment=HorizontalAlignment.Center, FontWeight=FontWeights.SemiBold };
            body.Children.Add(miniTime);
            win.Content=body;
            win.Closed += delegate { mini=null; miniPlay=null; miniTime=null; Btn("Float").Content="悬浮小窗"; };
            if (Owner!=null && Owner.Testing) { win.ShowActivated=false; win.Opacity=0; win.Left=win.Top=-26000; win.Topmost=false; }
            mini=win;
            Btn("Float").Content="收起小窗";
            win.Show();
        }
        public override void Dispose()
        {
            tick.Stop();
            clock.Dispose();
            if (mini!=null) mini.Close();
        }
    }
}
