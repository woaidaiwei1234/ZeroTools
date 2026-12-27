using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Zero
{
    internal static class CheckEntry
    {
        [STAThread]
        static int Main(string[] args) { return ScreenOcr.IsWorker(args)?ScreenOcr.Serve():Tests.RunAll(); }
    }
    internal static partial class Tests
    {
        static int passed;
        static string output;
        static void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException("FAIL " + name);
            Console.WriteLine("  ok " + name);
            passed++;
        }
        static void CloseTo(double actual, double expected, string name)
        {
            Check(Math.Abs(actual-expected) < 0.0001, name);
        }
        static void Click(Button button)
        {
            if (!button.IsEnabled) throw new InvalidOperationException(button.Name + " disabled");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static void Dispatch()
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate {}));
        }
        static void Capture(Desk desk, string name, int width, int height)
        {
            var panel = (FrameworkElement)desk.Content;
            Size size = new Size(width,height);
            desk.Width = width;
            desk.Height = height;
            Dispatch();
            desk.UpdateLayout();
            panel.Measure(size);
            panel.Arrange(new Rect(size));
            Dispatch();
            panel.UpdateLayout();
            Dispatch();
            var bmp = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bmp.Render(panel);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var stream = File.Create(Path.Combine(output,name + ".png"))) enc.Save(stream);
        }
        static void Snap(Desk desk, string key)
        {
            Capture(desk,key+"-small",960,600);
            Capture(desk,key,1220,800);
            desk.Appearance(true,false);
            Capture(desk,key+"-night",1220,800);
            desk.Appearance(false,false);
        }
        internal static int RunAll()
        {
            try
            {
                output = Path.GetFullPath("test-output");
                Directory.CreateDirectory(output);
                Program.Start();
                // Match Application.Run for async button handlers in this off-screen harness.
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                var desk = new Desk(true);
                // Leave the real background in place for deterministic previews.
                // Load real templates and bindings without showing an interactive desktop window.
                desk.WindowStartupLocation = WindowStartupLocation.Manual;
                desk.WindowStyle = WindowStyle.None;
                desk.Left = desk.Top = -26000;
                desk.Opacity = 0;
                desk.MinWidth = desk.MinHeight = 0;
                desk.ShowActivated = desk.ShowInTaskbar = false;
                desk.Show();
                Dispatch();
                RunShell(desk);
                RunSweep(desk);
                RunFind(desk);
                RunEfficiency(desk);
                CheckDesktop(desk);
                RunLens(desk);
#if SUITE || SPACE
                RunSpace(desk);
#endif
#if SUITE || APPS
                RunApps(desk);
#endif
#if SUITE || STARTUP
                RunStartup(desk);
#endif
#if SUITE || CONVERT
                RunConvert(desk);
#endif
#if SUITE || NAMES
                RunNames(desk);
#endif
#if SUITE || PULSE
                RunPulse(desk);
#endif
                desk.Close();
                Console.WriteLine("PASS " + passed + " checks");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        static string Fixture()
        {
            string dir = Path.Combine(output, "generated-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(dir)) throw new IOException("Test folder is not empty");
            Directory.CreateDirectory(dir);
            return dir;
        }
        static void RequireFailure(Action task, string label)
        {
            try { task(); }
            catch (Exception e)
            {
                if (!Ui.FileError(e) && !(e is OperationCanceledException) && !(e is InvalidOperationException)) throw;
                Check(true,label);
                return;
            }
            throw new Exception("Expected rejection: " + label);
        }
        static void RunPulse(Desk desk)
        {
            var page = desk.Pages.OfType<PulsePage>().Single();
            desk.ShowPage(desk.Pages.IndexOf(page));
            var first = new Sample { HasClock = true, Kernel = 100, User = 100, Idle = 100 };
            var last = new Sample { HasClock = true, Kernel = 200, User = 200, Idle = 150, Ram = 100, Available = 26 };
            first.Processes.Add(new SampleProcess { Name="browser", Id=10, Started=3, Ticks=10 });
            first.Processes.Add(new SampleProcess { Name="browser", Id=11, Started=4, Ticks=1 });
            last.Processes.Add(new SampleProcess { Name="Browser", Id=10, Started=3, Ticks=50, Resident=140 });
            last.Processes.Add(new SampleProcess { Name="browser", Id=11, Started=99, Ticks=30, Resident=360 });
            var diff = Metrics.Compare(first,last);
            CloseTo(diff.Usage,75,"kernel includes idle time");
            CloseTo(diff.Memory,74,"RAM used percentage");
            Check(diff.Rows.Count == 1 && diff.Rows[0].Count == 2 && diff.Rows[0].Resident == 500,"group working sets");
            CloseTo(diff.Rows[0].Cpu,20,"ignore reused process id");
            Check(diff.Rows[0].CpuSamples == 1 && diff.Rows[0].Processor.Contains("*"),"show partial samples");
            Check(Metrics.Compare(null,first).Usage < 0 && Metrics.Compare(first,first).Usage < 0,"no baseline or time delta is unknown");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var a = Sensor.Read();
            sw.Stop();
            Thread.Sleep(320);
            var b = Sensor.Read();
            var live = Metrics.Compare(a,b);
            Check(live.Usage >= 0 && live.Usage <= 100 && live.Memory > 0 && live.Memory <= 100 && live.Rows.Count > 0 &&
                live.Rows.Any(r => r.CpuSamples > 0),"live CPU, memory and process data");
            Console.WriteLine("  First sample "+ sw.ElapsedMilliseconds + " ms; "+live.Count+" processes, "+live.Drives.Count+" fixed drives (no names recorded)");
            sw.Restart();
            for (int i = 0; i < 4; i++) Sensor.Read();
            Console.WriteLine("  Warm samples average "+ sw.ElapsedMilliseconds/4.0 + " ms");
            const long gb = 1073741824L;
            var demo = new Metrics {
                Usage = 20, Memory = 46.9, Available = 17*gb, Ram = 32*gb,
                Drives = new List<DriveSpace> {
                    new DriveSpace { Name="C:", Capacity=256*gb, Free=68*gb },
                    new DriveSpace { Name="D:", Capacity=512*gb, Free=289*gb },
                    new DriveSpace { Name="E:", Capacity=480*gb, Free=156*gb },
                    new DriveSpace { Name="F:", Capacity=240*gb, Free=106*gb }
                },
                Rows = new List<ProcessRow>()
            };
            string[] names = {"Video Editor", "Browser", "Photo Studio", "Code", "Music Player", "Explorer", "Search", "ZeroTools", "Notes", "Recorder", "Terminal"};
            for (int i = 0; i < names.Length; ++i)
                demo.Rows.Add(new ProcessRow { Name = names[i], Count = 1 + i % 4, CpuSamples = 1 + i % 4,
                    Physical = demo.Ram, Resident = (long)(gb * 2.15 * Math.Pow(.68,i)), Cpu = Math.Round(13.2*Math.Pow(.59,i),1) });
            int[] values = { 18,22,19,24,26,44,34,40,28,21,29,32,57,71,48,42,31,37,28,24,29,38,45,67,44,32,26,33,28,32 };
            for (int i = 0; i < values.Length; ++i)
            {
                demo.Usage = values[i];
                demo.Memory = i==29 ? 46.9 : 43 + 4*Math.Sin(i*.63)+ i*.19;
                page.Present(demo, new DateTime(2026,12,23,9,43,0));
            }
            page.Get<TextBlock>("Cores").Text = "16 个逻辑处理器";
            page.Get<TextBox>("Filter").Text = "ZeRo";
            Check(page.Get<DataGrid>("Table").Items.Count == 1,"local case-insensitive process search");
            page.Get<TextBox>("Filter").Clear();
            Click(page.Get<Button>("ByRam"));
            Check(page.Get<Button>("ByRam").Tag as string == "selected","switch to memory sort");
            Click(page.Get<Button>("ByCpu"));
            Check(page.Get<TextBlock>("CpuMean").Text=="平均 "+Ui.Pct(values.Average()),"chart uses actual recent samples");
            Check(page.Get<TextBlock>("RamMean").Text.StartsWith("平均 ") && demo.Rows[0].MemoryShare>6.6 && demo.Rows[0].MemoryShare<6.8,"RAM chart and share");
            Snap(desk,"pulse");
            Check(page.Get<DataGrid>("Table").Columns[0].ActualWidth >= 160, "process name column retains a readable width");
            var space=desk.Pages.OfType<SpacePage>().Single();
            Click((Button)page.Get<StackPanel>("DriveList").Children[2]);
            Check(desk.Current==space && space.Get<TextBox>("Root").Text==@"E:\" && space.ExitNotice=="","drive link proposes a root without starting a scan");
            space.Get<TextBox>("Root").Clear();
            space.Get<TextBlock>("Status").Text="";
            desk.ShowPage(desk.Pages.IndexOf(page));
            Dispatch();
            page.Get<TextBox>("Filter").Text="editor";
            Check(desk.Handle(System.Windows.Input.Key.F,System.Windows.Input.ModifierKeys.Control) &&
                page.Get<TextBox>("Filter").SelectedText=="editor","Ctrl+F selects existing search");
            page.Get<TextBox>("Filter").Clear();
            Click(page.Get<Button>("Compare"));
            demo.Rows[2].Resident+=gb/2;
            demo.Rows[0].Resident-=gb/8;
            demo.Rows[1].Name="browser";
            demo.Rows[1].Resident+=gb/4;
            demo.Rows[3].Resident-=gb/4;
            demo.Rows[4].Resident+=gb/64;
            demo.Rows.Add(new ProcessRow { Name="New notes",Count=1,Resident=gb*4,Physical=demo.Ram });
            page.Present(demo,new DateTime(2026,12,23,9,45,30));
            var table=page.Get<DataGrid>("Table");
            Check(table.Columns[4].Visibility==Visibility.Visible && ((ProcessRow)table.Items[0]).Name=="Photo Studio","growth ranks above absolute memory");
            Check(demo.Rows[2].Change=="+512 MiB" && demo.Rows[0].Change=="−128 MiB","signed changes in working set");
            Check(demo.Rows[1].Change=="+256 MiB" && demo.Rows.Last().Change=="新出现","case insensitive snapshot and newly seen groups");
            Check(page.Get<TextBlock>("Footer").Text.Contains("09:43:00"),"snapshot timestamp is stable");
            Capture(desk,"comparison-small",914,564);
            Check(table.Columns[0].ActualWidth>=160,"name readable with change column in compact view");
            Capture(desk,"comparison",1220,800);
            Click(page.Get<Button>("Compare"));
            Check(table.Columns[4].Visibility==Visibility.Collapsed && page.Get<Button>("ByCpu").Tag as string=="selected","release baseline and restore sort");
            // Verify native listening ports and Restart Manager file-lock detection
            Check(Ports.HostPort(0x901F) == 8080, "network-to-host port conversion");
            var livePorts = Ports.Read();
            Check(livePorts.Count >= 0, "native TCP/UDP port table readable");
            string lockDir = Fixture();
            string lockFile = Path.Combine(lockDir, "held.txt");
            File.WriteAllText(lockFile, "locked");
            using (File.Open(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var holders = FileLocks.WhoLocks(lockFile);
                int myPid = System.Diagnostics.Process.GetCurrentProcess().Id;
                Check(holders.Any(h => h.Pid == myPid), "Restart Manager identifies current process locking file");
            }
            Directory.Delete(lockDir, true);
        }
    }
}
