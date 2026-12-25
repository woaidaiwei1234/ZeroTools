using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Zero
{
    internal sealed class PulsePage : ToolPage
    {
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        readonly List<double> cpu = new List<double>(), memory = new List<double>();
        readonly DataGrid table, portsTable, locksTable;
        Sample previous;
        Metrics latest;
        List<PortRow> portRows = new List<PortRow>();
        enum Order { ByCpu, ByRam, ByGrowth, ByPorts, ByLocks }
        Order order, previousOrder;
        Dictionary<string,long> baseline;
        DateTime sampledAt, comparedAt;
        bool paused, active, reading, readingPorts;
        int epoch;
        public override string Help
        {
            get { return "每两秒读取一次处理器和内存。小图保留最近 30 个有效采样点，切换工具或最小化会停止采样。暂停后可安静地查看名单。"
                + "\n\nCPU 按整机累计处理器时间的差值计算。首个采样、刚启动或无权读取的进程以 — 标记，* 表示同名组内只有部分进程可比较。"
                + "\n\n内存为各进程工作集的和，共享页可能重复计入。上方物理内存单独取系统数据。任务管理器的统计口径可能不同。"
                + "\n\n点「对比内存」记下同名组的工作集。打开文件或执行任务后，查看当前读数相对记录时刻的变化。新出现的组没有可比读数，退出的组不再显示。进程重启或数量变化都会影响差值，单次上升无法判断内存泄漏。"
                + "\n\n切换到「监听端口」可查看本机 TCP/UDP 监听端口及对应进程；切换到「文件占用」可拖入删不掉的文件，通过 Windows Restart Manager 查询锁定进程。"
                + "\n\n这里只读查看，不结束进程。可以先保存工作，再自行退出不用的程序。"; }
        }
        public PulsePage() : base("Pulse","系统速览","查看处理器、内存、磁盘、监听端口与文件占用。",
            "M1,12 L6,12 10,3 15,21 18,12 23,12")
        {
            table = Get<DataGrid>("Table");
            portsTable = Get<DataGrid>("PortsTable");
            locksTable = Get<DataGrid>("LocksTable");
            Ui.Column(table,"进程名称","Name",-1);
            Ui.Column(table,"进程数","Count",78);
            table.Columns.Add(new DataGridTemplateColumn { Header="CPU 占用", Width=182, CellTemplate=(DataTemplate)View.FindResource("UsageCell") });
            table.Columns.Add(new DataGridTemplateColumn { Header="内存工作集", Width=206, CellTemplate=(DataTemplate)View.FindResource("MemoryCell") });
            Ui.Column(table,"工作集变化","Change",120,null,"ChangeTone");
            table.Columns[4].Visibility=Visibility.Collapsed;

            Ui.Column(portsTable,"端口","PortText",88);
            Ui.Column(portsTable,"协议","Protocol",78,null,"Tone");
            Ui.Column(portsTable,"监听地址","Address",-1.1,"Endpoint");
            Ui.Column(portsTable,"PID","PidText",84);
            Ui.Column(portsTable,"进程名称","ProcessName",-1.2);

            Ui.Column(locksTable,"PID","PidText",84);
            Ui.Column(locksTable,"进程名称","Name",-0.9);
            Ui.Column(locksTable,"应用描述","AppTitle",-1.0);
            Ui.Column(locksTable,"可执行文件","PathText",-1.45,"Executable");
            Btn("Compare").Click+=delegate { ToggleComparison(); };
#if SUITE
            Text("DrivesHint").Text="点选磁盘分析   ·   剩余空间";
#endif
            Text("Cores").Text = Environment.ProcessorCount + " 个逻辑处理器";
            timer.Tick += delegate { Refresh(); };
            Btn("Pause").Click += delegate {
                paused = !paused;
                Btn("Pause").Content = paused ? "继续采样" : "暂停采样";
                Arm();
            };
            Btn("SystemTask").Click += delegate {
                try { Process.Start(System.IO.Path.Combine(Environment.SystemDirectory, "Taskmgr.exe")); }
                catch (Exception ex) { Ui.ShowInfo(View, "无法打开任务管理器", ex.Message); }
            };
            Field("Filter").TextChanged += delegate { FilterHint(); RenderRows(); };
            Field("Filter").IsKeyboardFocusedChanged += delegate { FilterHint(); };
            Btn("ByCpu").Click += delegate { Sort(Order.ByCpu); };
            Btn("ByRam").Click += delegate { Sort(Order.ByRam); };
            Btn("ByGrowth").Click += delegate { Sort(Order.ByGrowth); };
            Btn("ByPorts").Click += delegate { Sort(Order.ByPorts); RefreshPorts(); };
            Btn("ByLocks").Click += delegate { Sort(Order.ByLocks); };
            Btn("PickLock").Click += delegate {
                var dlg = new OpenFileDialog { Title = "选择要排查占用的文件", CheckFileExists = true, DereferenceLinks = false };
                if (dlg.ShowDialog(Owner) == true) { Field("LockPath").Text = dlg.FileName; InspectLocks(); }
            };
            Btn("CheckLock").Click += delegate { InspectLocks(); };
            locksTable.SelectionChanged += delegate {
                var h = locksTable.SelectedItem as LockHolder;
                Btn("OpenLockExe").IsEnabled = h != null && !String.IsNullOrEmpty(h.Executable) && File.Exists(h.Executable);
            };
            Btn("OpenLockExe").Click += delegate {
                var h = locksTable.SelectedItem as LockHolder;
                if (h != null && !String.IsNullOrEmpty(h.Executable)) Ui.OpenExplorer(View, h.Executable);
            };
            View.PreviewDragOver += delegate(object s, DragEventArgs e) {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            View.PreviewDrop += delegate(object s, DragEventArgs e) {
                e.Handled = true;
                string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (dropped != null && dropped.Length > 0 && File.Exists(dropped[0]))
                {
                    Sort(Order.ByLocks);
                    Field("LockPath").Text = dropped[0];
                    InspectLocks();
                }
            };
            Get<Canvas>("CpuPlot").SizeChanged += delegate { Draw(); };
            Get<Canvas>("RamPlot").SizeChanged += delegate { Draw(); };
        }
        void FilterHint()
        {
            var field=Field("Filter");
            Get<StackPanel>("SearchHint").Visibility=field.Text.Length==0 && !field.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
        }
        void ToggleComparison()
        {
            if(latest==null) return;
            bool begin=baseline==null;
            if(begin)
            {
                previousOrder=(order==Order.ByPorts||order==Order.ByLocks)?Order.ByCpu:order;
                comparedAt=sampledAt;
                baseline=latest.Rows.ToDictionary(r=>r.Name,r=>r.Resident,StringComparer.OrdinalIgnoreCase);
            }
            else baseline=null;
            Btn("Compare").Content=begin?"结束对比":"对比内存";
            Btn("Compare").ToolTip=begin?"清除本次对比记录":"记下当前工作集。继续操作后，查看哪些同名组增长较多。";
            table.Columns[4].Visibility=Btn("ByGrowth").Visibility=begin?Visibility.Visible:Visibility.Collapsed;
            Sort(begin?Order.ByGrowth:previousOrder);
        }
        void Sort(Order next)
        {
            order=next;
            Ui.SelectTab(Btn(next.ToString()), Btn("ByCpu"), Btn("ByRam"), Btn("ByGrowth"), Btn("ByPorts"), Btn("ByLocks"));
            bool ports = order == Order.ByPorts;
            bool locks = order == Order.ByLocks;
            table.Visibility = (!ports && !locks) ? Visibility.Visible : Visibility.Collapsed;
            portsTable.Visibility = ports ? Visibility.Visible : Visibility.Collapsed;
            Get<Grid>("LocksPane").Visibility = locks ? Visibility.Visible : Visibility.Collapsed;
            Text("TableHeading").Text = locks ? "文件占用排查" : ports ? "本机监听端口" : "应用与进程";
            Text("SearchHintText").Text = ports ? "端口或进程名" : "查找进程";
            RenderRows();
        }
        async void InspectLocks()
        {
            string raw = Field("LockPath").Text.Trim();
            if (raw.Length == 0) return;
            Btn("CheckLock").IsEnabled = false;
            Text("LockSummary").Text = "正在通过 Restart Manager 查询…";
            try
            {
                var found = await Task.Run(() => FileLocks.WhoLocks(raw));
                locksTable.ItemsSource = found;
                Text("LockEmpty").Visibility = found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                Text("LockEmpty").Text = found.Count == 0 ? "当前没有检测到进程锁定该文件。" : "";
                Text("LockSummary").Text = found.Count == 0
                    ? "未发现占用进程（部分内核驱动或系统级句柄可能不向 Restart Manager 公开）。"
                    : "发现 " + found.Count + " 个进程正在占用此文件，可定位程序或在任务管理器中关闭。";
            }
            catch (Exception ex)
            {
                locksTable.ItemsSource = null;
                Text("LockEmpty").Visibility = Visibility.Visible;
                Text("LockEmpty").Text = Ui.Line(ex.Message);
                Text("LockSummary").Text = "查询失败：" + Ui.Line(ex.Message);
            }
            finally { Btn("CheckLock").IsEnabled = true; }
        }
        async void RefreshPorts()
        {
            if (readingPorts) return;
            readingPorts = true;
            try
            {
                var found = await Task.Run(() => Ports.Read());
                portRows = found;
                if (order == Order.ByPorts) RenderRows();
            }
            catch { }
            finally { readingPorts = false; }
        }
        public override void SetActive(bool value)
        {
            if (active == value) return;
            active = value;
            Arm();
        }
        void Arm()
        {
            epoch++;
            timer.Stop();
            previous = null;
            if(paused) Get<Ellipse>("Light").Fill=Ui.Paint("#CD8324");
            else Get<Ellipse>("Light").SetResourceReference(Ellipse.FillProperty,"Success");
            if (paused) Text("Status").Text = "已暂停 · 保留上次采样";
            if (!active || paused) return;
            Text("Status").Text = "正在读取本机数据…";
            Refresh();
            timer.Start();
        }
        async void Refresh()
        {
            if (reading || !active || paused) return;
            reading = true;
            int capture = epoch;
            try
            {
                Sample now = await Task.Run(() => Sensor.Read());
                if (capture != epoch) return;
                Present(Metrics.Compare(previous, now), DateTime.Now);
                previous = now;
            }
            catch (Exception ex)
            {
                if (capture == epoch) { Note("Status", "采样失败，将自动重试。 " + Ui.Line(ex.Message), true); previous = null; }
            }
            finally { reading = false; }
        }
        internal void Present(Metrics data, DateTime now)
        {
            latest = data;
            sampledAt=now;
            Btn("Compare").IsEnabled=baseline!=null || data.Rows.Count>0;
            Note("Status", "每 2 秒更新   ·   " + now.ToString("HH:mm:ss") + (data.Usage < 0 ? "   ·   正在建立 CPU 基线" : ""), false);
            Text("Cpu").Text = Ui.Pct(data.Usage);
            Text("Ram").Text = Ui.Pct(data.Memory);
            Text("RamMeta").Text = data.Ram == 0 ? "暂时无法读取" : Ui.Bytes(data.Available) + " 可用";
            Text("RamMeta").ToolTip = "总计 " + Ui.Bytes(data.Ram);
            if (data.Usage >= 0) cpu.Add(data.Usage);
            if (data.Memory >= 0) memory.Add(data.Memory);
            if (cpu.Count > 30) cpu.RemoveAt(0);
            if (memory.Count > 30) memory.RemoveAt(0);
            Draw();
            RenderRows();
            PresentDrives(data);
        }
        void PresentDrives(Metrics data)
        {
            var drives = Get<StackPanel>("DriveList");
            drives.Children.Clear();
            foreach (var drive in data.Drives)
            {
                var line = new DockPanel { Height = 31, ToolTip = "容量 " + Ui.Bytes(drive.Capacity) + "  ·  已用 " + Ui.Pct(drive.UsedPercent) };
                var name = new TextBlock { Text = drive.Name, VerticalAlignment = VerticalAlignment.Center, Width = 31, FontWeight = FontWeights.SemiBold };
                DockPanel.SetDock(name, Dock.Left);
                line.Children.Add(name);
                var left = new TextBlock { Text = Ui.Bytes(drive.Free), FontSize = 13, TextAlignment = TextAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center, Width = 82 };
                left.SetResourceReference(TextBlock.ForegroundProperty,"Quiet");
                DockPanel.SetDock(left, Dock.Right);
                line.Children.Add(left);
                var band = new Grid { Height = 8 };
                double used = Math.Max(0, Math.Min(100,drive.UsedPercent));
                band.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(used,GridUnitType.Star) });
                band.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100-used,GridUnitType.Star) });
                var fill = new Border { CornerRadius = new CornerRadius(4) };
                if(used>=90) fill.Background=Ui.Paint("#DD762D");
                else fill.SetResourceReference(Border.BackgroundProperty,"Plot");
                band.Children.Add(fill);
                var track=new Border { Child=band, CornerRadius=new CornerRadius(4),
                    Height=8, VerticalAlignment=VerticalAlignment.Center };
                track.SetResourceReference(Border.BackgroundProperty,"Track");
                line.Children.Add(track);
#if SUITE
                string root=drive.Name+@"\";
                var pick=new Button { Content=line, Padding=new Thickness(4,0,4,0), Margin=new Thickness(-5,0,-5,0),
                    BorderThickness=new Thickness(1), Height=32, MinHeight=0,
                    Background=Brushes.Transparent, FontWeight=FontWeights.Normal, FontSize=14,
                    HorizontalContentAlignment=HorizontalAlignment.Stretch, ToolTip=line.ToolTip+"\n打开空间地图并填入路径，等待手动开始分析" };
                line.ToolTip=null;
                AutomationProperties.SetName(pick,"在空间地图中查看 "+drive.Name+"  剩余 "+Ui.Bytes(drive.Free));
                pick.Click+=delegate {
                    var page=Owner.Pages.OfType<SpacePage>().Single();
                    Owner.ShowPage(Owner.Pages.IndexOf(page));
                    page.SuggestRoot(root);
                };
                drives.Children.Add(pick);
#else
                drives.Children.Add(line);
#endif
            }
            if (data.Drives.Count == 0) drives.Children.Add(new TextBlock { Text = "没有可读的固定磁盘" });
        }
        public override void ThemeChanged() { Draw(); }
        void Draw()
        {
            Plot(Get<Canvas>("CpuPlot"),Text("CpuMean"),cpu,"Plot");
            Plot(Get<Canvas>("RamPlot"),Text("RamMean"),memory,"Mint");
        }
        static void Plot(Canvas box, TextBlock summary, List<double> data, string accent)
        {
            double w = box.ActualWidth, h = box.ActualHeight;
            summary.Text = data.Count==0 ? "" : "平均 "+Ui.Pct(data.Average());
            if (w < 10 || h < 10) return;
            box.Children.Clear();
            var color=((SolidColorBrush)Glass.Brush(accent)).Color;
            var transparent=color;
            var soft=color;
            transparent.A=6;
            soft.A=92;
            var fill=new LinearGradientBrush(soft,transparent,90);
            var baseline = new Line { X1=0, X2=w, Y1=h-1, Y2=h-1, Stroke=Glass.Brush("Hairline") };
            box.Children.Add(baseline);
            if(data.Count==0) return;
            var path = new PathFigure();
            var floor = new PathFigure { IsClosed=true };
            Point last = new Point();
            for(int i=0;i<data.Count;i++)
            {
                double x=5+(w-10)*(30-data.Count+i)/29.0, y=h-5-(h-10)*data[i]/100;
                var next = new Point(x,y);
                if(i==0)
                {
                    path.StartPoint=next;
                    floor.StartPoint=new Point(x,h);
                    floor.Segments.Add(new LineSegment(next,true));
                }
                else
                {
                    // Keep each data point and never interpolate outside adjacent sample values.
                    double dx=(x-last.X)*.32;
                    var p1=new Point(last.X+dx,last.Y);
                    var p2=new Point(x-dx,y);
                    path.Segments.Add(new BezierSegment(p1,p2,next,true));
                    floor.Segments.Add(new BezierSegment(p1,p2,next,true));
                }
                last=next;
            }
            floor.Segments.Add(new LineSegment(new Point(last.X,h),true));
            box.Children.Add(new System.Windows.Shapes.Path { Data=new PathGeometry(new[]{floor}),Fill=fill });
            box.Children.Add(new System.Windows.Shapes.Path { Data=new PathGeometry(new[]{path}),Stroke=Glass.Brush(accent),
                StrokeThickness=2.25, StrokeLineJoin=PenLineJoin.Round, StrokeStartLineCap=PenLineCap.Round });
            var dot = new Ellipse { Width=9,Height=9,Fill=Glass.Brush(accent),Stroke=Glass.Brush("Panel"),StrokeThickness=1.5 };
            Canvas.SetLeft(dot,last.X-4.5);
            Canvas.SetTop(dot,last.Y-4.5);
            box.Children.Add(dot);
            summary.ToolTip=box.ToolTip="最近 "+data.Count+" 个有效采样点   ·   最低 "+Ui.Pct(data.Min())+"   ·   最高 "+Ui.Pct(data.Max());
        }
        void RenderRows()
        {
            string filter = Field("Filter").Text.Trim();
            if (order == Order.ByLocks)
            {
                Text("Empty").Visibility = Visibility.Collapsed;
                Text("GroupCount").Text = locksTable.Items.Count + " 个占用";
                SetText("Footer", "拖入删不掉的文件即可定位占用进程，对标 PowerToys File Locksmith。");
                return;
            }
            if (order == Order.ByPorts)
            {
                var matched = portRows.Where(p =>
                    filter.Length == 0 ||
                    p.PortText.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    p.Address.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    p.Protocol.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    p.ProcessName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    p.PidText.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                portsTable.ItemsSource = matched;
                Text("GroupCount").Text = matched.Count + " 个端口";
                Text("Empty").Visibility = matched.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                Text("Empty").Text = filter.Length == 0 ? "正在读取或暂无监听端口" : "没有匹配的端口或进程";
                SetText("Footer", "只读列出本机 TCP/UDP 监听端口及对应进程，再次点击「监听端口」可刷新。");
                return;
            }
            if (latest == null) return;
            var rows = latest.Rows.Where(p => p.Name.IndexOf(filter,StringComparison.OrdinalIgnoreCase) >= 0);
            if(baseline!=null)
            {
                foreach(var row in latest.Rows)
                {
                    long original;
                    row.Delta=baseline.TryGetValue(row.Name,out original) ? (long?)(row.Resident-original) : null;
                }
            }
            SetText("Footer",(baseline==null ? "同名进程已合并。— 表示暂无读数，* 表示部分可读。" :
                "对比 "+comparedAt.ToString("HH:mm:ss")+" 的同名组工作集。变化包含进程数的增减。")+
                (latest.Skipped>0 ? "本次有 "+latest.Skipped+" 个进程读取受限或已退出。" : ""));
            var sorted = (order==Order.ByGrowth ? rows.OrderByDescending(p=>p.Delta??long.MinValue).ThenByDescending(p=>p.Resident)
                : order==Order.ByRam ? rows.OrderByDescending(p=>p.Resident)
                : rows.OrderByDescending(p => p.CpuSamples == 0 ? -1 : p.Cpu).ThenByDescending(p => p.Resident))
                .ThenBy(p => p.Name).ToList();
            var selected = table.SelectedItem as ProcessRow;
            table.ItemsSource = sorted;
            if (selected != null) table.SelectedItem = sorted.FirstOrDefault(p => p.Name == selected.Name);
            Text("GroupCount").Text = sorted.Count + " 组";
            Text("Empty").Visibility = sorted.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Text("Empty").Text = filter.Length == 0 ? "暂时没有进程数据" : "没有匹配的进程名";
        }
        public override void Dispose() { baseline=null; active = false; ++epoch; timer.Stop(); }
    }
}
