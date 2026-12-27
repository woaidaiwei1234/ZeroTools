using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace Zero
{
    internal static partial class Tests
    {
        static void RunShell(Desk desk)
        {
            Check(desk.Pages.Count == 9 && desk.Menu.Count == 9, "suite includes the efficiency center as ninth tool");
            Check(desk.Pages.Select(p => p.ToolKey).Distinct().Count() == 9, "stable, unique tool identifiers");
            Check(WindowChrome.GetWindowChrome(desk).CaptionHeight > 0, "native draggable title area");
            var badge = desk.Part<Image>("Badge");
            var avatar = badge.Source as BitmapSource;
            Check(avatar != null && avatar.IsFrozen && avatar.PixelWidth >= 128 &&
                avatar.PixelWidth == avatar.PixelHeight && Object.ReferenceEquals(avatar, desk.Icon),
                "sidebar and window share a high-resolution avatar");
            Check(badge.IsVisible && badge.ActualWidth >= 48 && badge.ActualHeight == badge.ActualWidth,
                "square sidebar avatar has enough room");
            Check(desk.Menu.All(b => AutomationProperties.GetName(b).Length > 0), "navigation accessible names");
            Check(desk.Menu.All(b => b.IsVisible && b.ActualHeight >= 40), "navigation targets");
            var hints=desk.Menu.Select(b=>(TextBlock)((DockPanel)b.Content).Children[1]).ToList();
            Check(hints.All(h=>h.Opacity==0) && hints.Select(h=>h.Text).SequenceEqual(desk.Menu.Select(b=>AutomationProperties.GetAcceleratorKey(b))),
                "shortcuts stay quiet at rest and have accessible equivalents");
            Check(!desk.Handle(Key.LeftCtrl,ModifierKeys.Control) && hints.All(h=>h.Opacity==1),
                "holding Ctrl reveals all nine navigation shortcuts without consuming the key");
            desk.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(desk),Environment.TickCount,Key.LeftCtrl)
                { RoutedEvent=Keyboard.PreviewKeyUpEvent });
            Check(hints.All(h=>h.Opacity==0),"key release restores the quiet sidebar");
            var markers=desk.Menu.Select(b=>b.Template.FindName("NavMark",b) as Border).ToArray();
            Check(markers.All(m=>m!=null && m.Width==3 && m.Height>=16) && markers.Count(m=>m.IsVisible)==1 && markers[0].IsVisible,
                "navigation uses a single Windows-style selection indicator");
            string[] order={"Sweep","Space","Apps","Startup","Convert","Names","Pulse","Lens","Efficiency"};
            for(int i=0;i<order.Length;i++)
                Check(desk.Handle((Key)((int)Key.D1+i),ModifierKeys.Control) && desk.Current.ToolKey==order[i],"Ctrl+"+(i+1)+" opens "+order[i]);
            Check(markers.Last().IsVisible && markers.Count(m=>m.IsVisible)==1,"navigation indicator follows Ctrl+9");
            Check(desk.Handle(Key.D8, ModifierKeys.Control) && desk.Current.ToolKey == "Lens" && desk.Current.Title=="实时汉化", "Ctrl+8 opens the built-in translator");
            Check(desk.Handle(Key.D7, ModifierKeys.Control) && desk.Current.ToolKey == "Pulse", "Ctrl+7 opens system monitor");
            Check(desk.Handle(Key.D1, ModifierKeys.Control) && desk.Current.ToolKey == "Sweep", "Ctrl+1 opens C: sweep");
            Check(!desk.Handle(Key.D2, ModifierKeys.None) && desk.Current.ToolKey == "Sweep", "number keys remain editable");
            Click(desk.Part<Button>("Awake"));
            Check(desk.AwakeOn && desk.Part<TextBlock>("SideTip").Text == "防休眠已开启", "toolbar awake toggle on");
            Click(desk.Part<Button>("Awake"));
            Check(!desk.AwakeOn && desk.Part<TextBlock>("SideTip").Text == "本机运行", "toolbar awake toggle off");
            Click(desk.Part<Button>("Night"));
            Check(Glass.Dark && (string)desk.Part<Button>("Night").ToolTip == "切换到浅色", "night toggle");
            Click(desk.Part<Button>("Reduce"));
            Check(Glass.Solid && ((Grid)desk.Content).Background is SolidColorBrush, "solid accessibility option");
            Click(desk.Part<Button>("Night"));
            Check(!Glass.Dark && Glass.Solid, "appearance preferences independent");
            Click(desk.Part<Button>("Reduce"));
            Check(!Glass.Solid && ((Grid)desk.Content).Background is ImageBrush, "restore generated backdrop");
            Click(desk.Part<Button>("Pin"));
            Check(desk.Topmost, "pin tool");
            Click(desk.Part<Button>("Pin"));
            Check(!desk.Topmost, "unpin tool");
            desk.Handle(Key.F1, ModifierKeys.None);
            Dispatch();
            Check(desk.Part<TextBlock>("HelpText").Text.Replace("\r", "").Contains(desk.Current.Help.Replace("\r", "")), "F1 opens contextual help");
            Check(!desk.Part<Grid>("Body").IsEnabled && !desk.Current.View.IsEnabled, "deactivate body while help is open");
            Check(!desk.Handle(Key.D7, ModifierKeys.Control) && desk.Current.ToolKey == "Sweep", "modal prevents switching behind it");
            Click(desk.Part<Button>("Dismiss"));
            Check(desk.Current.View.IsEnabled, "return from help");
        }
        static void RunFind(Desk desk)
        {
            var input = desk.Part<TextBox>("Query");
            var list = desk.Part<StackPanel>("Matches");
            Check(desk.Handle(Key.K, ModifierKeys.Control) && input.IsVisible, "command search shortcut");
            Check(list.Children.Count == 40, "nine pages, twenty-six efficiency actions and five window actions");
            desk.Handle(Key.Down, ModifierKeys.None);
            Capture(desk, "finder", 1220, 800);
            desk.Handle(Key.Enter, ModifierKeys.None);
            Check(desk.Current.ToolKey == "Space" && !input.IsVisible, "arrow and enter");
            Click(desk.Part<Button>("Find"));
            input.Text = "zzz-missing";
            Check(list.Children.Count == 0 && desk.Part<TextBlock>("NoMatch").IsVisible, "empty results");
            foreach (var keyword in new[]{"一键汉化","翻译","ZeroLens","Qwen","translation","实时汉化"})
            {
                input.Text=keyword;
                Check(list.Children.Count==1 && AutomationProperties.GetName(list.Children[0])=="实时汉化","find translation using "+keyword);
            }
            input.Text="OCR";
            Check(list.Children.Count==2 && AutomationProperties.GetName(list.Children[0])=="英文 OCR 提字" &&
                AutomationProperties.GetName(list.Children[1])=="实时汉化","OCR prioritizes extraction and keeps the translation alias");
            input.Text = "DuPLiCate 磁盘";
            Check(list.Children.Count == 1, "case insensitive alias and multiple terms");
            input.Text="地图";
            Check(list.Children.Count>=2 && AutomationProperties.GetName(list.Children[0])=="地图与路线" &&
                AutomationProperties.GetName(list.Children[1])=="空间地图","geographic map leads, disk map remains accessible");
            Capture(desk,"finder-maps",960,600);
            input.Text="空间地图";
            Check(list.Children.Count==1 && AutomationProperties.GetName(list.Children[0])=="空间地图","disk map stays unambiguous");
            input.Text="官网";
            Check(list.Children.Count>0 && AutomationProperties.GetName(list.Children[0])=="官网收藏","official sites stand apart from text extraction");
            foreach(var term in new[]{"国外网站","国内网站","常用网址","网站导航"})
            {
                input.Text=term;
                Check(list.Children.Count>0 && AutomationProperties.GetName(list.Children[0])=="官网收藏",
                    "quick switch leads to official sites for "+term);
            }
            input.Text="网址";
            Check(list.Children.Count>=2 && AutomationProperties.GetName(list.Children[0])=="官网收藏" &&
                AutomationProperties.GetName(list.Children[1])=="提取链接","direct website keyword takes priority over extraction");
            input.Text="提取网址";
            Check(list.Children.Count==1 && AutomationProperties.GetName(list.Children[0])=="提取链接","explicit extraction stays on the text tool");
            foreach(var item in new[]{"快速启动","一键工作模式","游戏助手","窗口管理","龙娘悬浮球","桌面便签","剪贴板历史",
                "二维码","截图增强","PDF 工具","文件中转站","下载整理","局域网互传"})
            {
                input.Text=item;
                Check(list.Children.Count>0 && AutomationProperties.GetName(list.Children[0])==item,"direct command for "+item);
            }
            input.Text = "启动";
            desk.Handle(Key.Enter, ModifierKeys.None);
            Check(desk.Current.ToolKey == "Startup" && !input.IsVisible, "Chinese search directly opens startup manager");
            desk.OpenSheet(true);
            foreach(var words in new[]{"游戏存档|游戏助手","快捷启动|快速启动","浏览器书签|官网收藏","网址管理|官网收藏",
                "文件传输|局域网互传","长截屏|截图增强","悬浮球|龙娘悬浮球","屏幕截图|选区截图","地图|地图与路线"})
            {
                var pair=words.Split('|');
                input.Text=pair[0];
                Check(list.Children.Count>0 && AutomationProperties.GetName(list.Children[0])==pair[1],"common search term "+pair[0]);
            }
            input.Clear();
            desk.Handle(Key.Up, ModifierKeys.None);
            desk.Handle(Key.Enter, ModifierKeys.None);
            Check(desk.Part<ScrollViewer>("HelpPane").IsVisible, "search wraps to last item");
            desk.Handle(Key.Escape, ModifierKeys.None);
            Check(!desk.Part<Grid>("Overlay").IsVisible, "Escape closes sheets");
            desk.OpenSheet(true);
            input.Text = "locksmith";
            Check(list.Children.Count == 1 && AutomationProperties.GetName(list.Children[0]) == "系统速览", "English locksmith alias");
            input.Text = "CPU";
            Click((Button)list.Children[0]);
            Check(desk.Current.ToolKey == "Pulse", "mouse search match opens correct tool");
            desk.Appearance(true, false);
            desk.OpenSheet(true);
            input.Text = "清理";
            Capture(desk, "finder-night", 1220, 800);
            desk.Handle(Key.K, ModifierKeys.Control);
            Check(!input.IsVisible && desk.Current.ToolKey == "Pulse", "cancel preserves active tool");
            desk.Appearance(false, true);
            Capture(desk, "solid", 1100, 710);
            desk.Appearance(false, false);
        }
    }
}
