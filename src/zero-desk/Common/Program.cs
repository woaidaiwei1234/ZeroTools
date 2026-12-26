using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

[assembly: AssemblyTitle("ZeroTools")]
[assembly: AssemblyProduct("ZeroTools")]
[assembly: AssemblyVersion("2.0.1.0")]
[assembly: AssemblyFileVersion("2.0.1.0")]

namespace Zero
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            try
            {
#if SUITE || LENS
                if (ZeroLens.LensRuntime.RunWorker(Environment.GetCommandLineArgs().Skip(1).ToArray())) return;
#endif
                var app = Start();
                app.Run(new Desk());
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.GetBaseException().Message, "ZeroTools 启动失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                Environment.ExitCode = 1;
            }
        }
        internal static Application Start()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            var flags = Environment.GetCommandLineArgs();
            Glass.Apply(flags.Contains("--dark"), SystemParameters.HighContrast || flags.Contains("--solid"));
            app.Resources.MergedDictionaries.Add((ResourceDictionary)Ui.Resource("Theme"));
            return app;
        }
    }

    internal sealed partial class Desk : Window
    {
        internal readonly List<ToolPage> Pages = new List<ToolPage>();
        internal readonly List<Button> Menu = new List<Button>();
        readonly Grid root, frame;
        readonly WindowChrome chrome = new WindowChrome {
            CaptionHeight = 80, ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false
        };
        readonly DispatcherTimer sizeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(145) };
        double lastWidth, lastHeight;
        int surfaceVersion;
        internal ToolPage Current;
        public bool Testing { get; private set; }
        public Desk(bool testing = false)
        {
            Testing = testing;
            Style = (Style)Application.Current.FindResource(typeof(Window));
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Icon = Art.Dragon();
            root = (Grid)Ui.Resource("Shell");
            frame = new Grid { Background = Glass.Brush("Canvas") };
            WindowChrome.SetWindowChrome(this,chrome);
            frame.Children.Add(root);
            Content = frame;
            Part<Image>("Badge").Source = Icon;
#if SUITE || SWEEP
            Pages.Add(new SweepPage());
#endif
#if SUITE || SPACE
            Pages.Add(new SpacePage());
#endif
#if SUITE || APPS
            Pages.Add(new AppsPage());
#endif
#if SUITE || STARTUP
            Pages.Add(new StartupPage());
#endif
#if SUITE || CONVERT
            Pages.Add(new ConvertPage());
#endif
#if SUITE || NAMES
            Pages.Add(new NamesPage());
#endif
#if SUITE || PULSE
            Pages.Add(new PulsePage());
#endif
#if SUITE || LENS
            Pages.Add(new LensPage());
#endif
            bool combined = Pages.Count > 1;
            if (!combined)
            {
                Part<Border>("Rail").Visibility = Visibility.Collapsed;
                Part<Grid>("Body").Margin = new Thickness(18,16,18,18);
                Part<Button>("FindSmall").Visibility = Visibility.Visible;
            }
            Rect area = SystemParameters.WorkArea;
            sizeTimer.Tick += delegate { UpdateSurface(); };
            frame.SizeChanged += delegate {
                double fit = Math.Min(1, Math.Min(frame.ActualWidth/(combined ? 1072.0 : 852.0), frame.ActualHeight/664.0));
                if (fit <= 0) return;
                root.LayoutTransform = fit < 1 ? new ScaleTransform(fit,fit) : Transform.Identity;
                chrome.CaptionHeight = Math.Max(0,86*fit-6);
                if (Pages.Count>=8)
                {
                    double navHeight=frame.ActualHeight/fit<705 ? 43 : 47;
                    foreach(var item in Menu)if(item.Height!=navHeight)item.Height=navHeight;
                }
                sizeTimer.Stop();
                if (Testing || lastWidth == 0) UpdateSurface(); else sizeTimer.Start();
            };
            MinWidth = Math.Min(area.Width, combined ? 870 : 690);
            MinHeight = Math.Min(area.Height, 548);
            Width = Math.Min(area.Width, combined ? 1220 : 1000);
            Height = Math.Min(area.Height, 800);
            foreach (var page in Pages)
            {
                page.Owner = this;
                var nav = NavigationButton(page);
                Menu.Add(nav);
                Part<StackPanel>("Nav").Children.Add(nav);
            }
            WireCommands();
            PreviewKeyDown += Shortcut;
            Loaded += delegate {
                if (Current != null && !Testing) Current.SetActive(WindowState != WindowState.Minimized);
            };
            StateChanged += delegate {
                UpdateActions();
                if (Current != null && !Testing && IsLoaded) Current.SetActive(WindowState != WindowState.Minimized);
            };
            string start = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(a=>a.StartsWith("--tool=",StringComparison.OrdinalIgnoreCase));
            int first = start == null ? -1 : Pages.FindIndex(p=>String.Equals(p.ToolKey,start.Substring(7),StringComparison.OrdinalIgnoreCase));
            ShowPage(Testing || first<0 ? 0 : first);
            Closing += BeforeClose;
            Closed += delegate { sizeTimer.Stop(); ReleaseAwake(); foreach (var page in Pages) page.Dispose(); };
        }
        internal T Part<T>(string key) where T:FrameworkElement { return (T)root.FindName(key); }
        void UpdateSurface()
        {
            sizeTimer.Stop();
            double factor = root.LayoutTransform.Value.M11;
            if (factor<=0) return;
            double w=frame.ActualWidth/factor, h=frame.ActualHeight/factor;
            if(w<1 || h<1 || (w==lastWidth && h==lastHeight)) return;
            lastWidth=w;
            lastHeight=h;
            int version = ++surfaceVersion;
            if (Glass.Solid)
            {
                frame.Background = Glass.Brush("Canvas");
                return;
            }
            bool hasRail = Pages.Count > 1;
            bool dark = Glass.Dark;
            if (Testing || !(frame.Background is ImageBrush))
            {
                frame.Background = Glass.Wallpaper(w, h, hasRail, dark);
                return;
            }
            Task.Run(() => Glass.Wallpaper(w, h, hasRail, dark)).ContinueWith(t => {
                if (t.IsFaulted || version != surfaceVersion) return;
                Dispatcher.BeginInvoke(new Action(delegate {
                    if (version == surfaceVersion && !Glass.Solid && Glass.Dark == dark)
                        frame.Background = t.Result;
                }));
            });
        }
        internal void Appearance(bool dark,bool solid)
        {
            Glass.Apply(dark,solid);
            lastWidth=0;
            UpdateSurface();
            UpdateActions();
            foreach(var page in Pages) page.ThemeChanged();
        }
        static string[] Tints(string name)
        {
            switch(name)
            {
                case "Sweep": return new[]{"#58B8FF","#256AE5"};
                case "Space": return new[]{"#FEBD4A","#E57715"};
                case "Apps": return new[]{"#FF8A5B","#E04E39"};
                case "Startup": return new[]{"#AF88FD","#7447DA"};
                case "Convert": return new[]{"#30C7A5","#0A877B"};
                case "Names": return new[]{"#34D5CE","#018781"};
                case "Pulse": return new[]{"#5B9AFF","#4749D9"};
                case "Lens": return new[]{"#CF85FC","#7252DB"};
                default: return new[]{"#8D9CB4","#435576"};
            }
        }
        static Border IconTile(string key,string geometry)
        {
            var tint=Tints(key);
            var brush=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(tint[0]),
                                              (Color)ColorConverter.ConvertFromString(tint[1]),70);
            var icon = new Path {
                Data = Geometry.Parse(geometry), StrokeThickness = 1.6,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round, Stretch = Stretch.Uniform,
                Width = 16, Height = 16, Stroke=Brushes.White, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            return new Border { Width=27,Height=27,CornerRadius=new CornerRadius(8),Background=brush,Child=icon,
                VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,11,0) };
        }
        static Button ToolButton(string title,string key,string glyph,string hint)
        {
            var content = new DockPanel();
            var icon = IconTile(key,glyph);
            DockPanel.SetDock(icon,Dock.Left);
            content.Children.Add(icon);
            var suffix = new TextBlock { Text=hint, FontSize=12, VerticalAlignment=VerticalAlignment.Center,
                FontWeight=FontWeights.Normal, Margin=new Thickness(6,0,2,0) };
            suffix.SetResourceReference(TextBlock.ForegroundProperty,"Quiet");
            DockPanel.SetDock(suffix,Dock.Right);
            content.Children.Add(suffix);
            content.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming=TextTrimming.CharacterEllipsis });
            var button = new Button { Content=content, Style=(Style)Application.Current.FindResource("NavButton") };
            AutomationProperties.SetName(button,title);
            return button;
        }
        Button NavigationButton(ToolPage page)
        {
            int index=Pages.IndexOf(page);
            string slot = index == 9 ? "0" : (index + 1).ToString();
            var button=ToolButton(page.Title,page.ToolKey,page.Icon,slot);
            button.ToolTip = "Ctrl + " + slot;
            AutomationProperties.SetAcceleratorKey(button,"Ctrl+"+slot);
            button.Click += delegate { ShowPage(index); };
            return button;
        }
        internal void ShowPage(int index)
        {
            if (index < 0 || index >= Pages.Count || Current == Pages[index] || (Current != null && Current.Writing)) return;
            if (Current != null) Current.SetActive(false);
            Current = Pages[index];
            Title = Current.Title + "  ·  ZeroTools";
            Part<TextBlock>("Title").Text = Current.Title;
            Part<TextBlock>("Subtitle").Text = Current.Description;
            Part<ContentControl>("Host").Content = Current.View;
            for (int i = 0; i < Menu.Count; ++i)
            {
                Menu[i].Tag = i==index ? "selected" : null;
                AutomationProperties.SetItemStatus(Menu[i],i==index ? "当前工具" : "");
            }
            if (!Testing && IsLoaded) Current.SetActive(WindowState != WindowState.Minimized);
        }
        internal void SideNote(string heading, string note)
        {
            Part<TextBlock>("SideTip").Text = heading;
            Part<TextBlock>("SideNote").Text = note;
        }
        void BeforeClose(object sender, CancelEventArgs e)
        {
            if (Testing) return;
            if (Pages.Any(p => p.Writing))
            {
                e.Cancel = true;
                Ui.ShowInfo(root,"操作正在进行","请等当前操作完成后再关闭，图片导出可在原页面取消。");
                return;
            }
            var notices = Pages.Select(p => p.ExitNotice).Where(t => !String.IsNullOrEmpty(t)).ToArray();
            if (notices.Length > 0 && !Ui.Confirm(root, "退出 ZeroTools", String.Join("\n", notices) + "\n\n确定退出吗？"))
                e.Cancel = true;
        }
    }
}
