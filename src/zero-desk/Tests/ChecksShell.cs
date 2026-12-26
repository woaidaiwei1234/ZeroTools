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
            Check(desk.Pages.Count == 8 && desk.Menu.Count == 8, "eight everyday tools including embedded translation");
            Check(desk.Pages.Select(p => p.ToolKey).Distinct().Count() == 8, "stable, unique tool identifiers");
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
            Check(list.Children.Count == 13, "all eight tools and five window actions");
            desk.Handle(Key.Down, ModifierKeys.None);
            Capture(desk, "finder", 1220, 800);
            desk.Handle(Key.Enter, ModifierKeys.None);
            Check(desk.Current.ToolKey == "Space" && !input.IsVisible, "arrow and enter");
            Click(desk.Part<Button>("Find"));
            input.Text = "zzz-missing";
            Check(list.Children.Count == 0 && desk.Part<TextBlock>("NoMatch").IsVisible, "empty results");
            foreach (var keyword in new[]{"一键汉化","翻译","OCR","ZeroLens","Qwen","translation","实时汉化"})
            {
                input.Text=keyword;
                Check(list.Children.Count==1 && AutomationProperties.GetName(list.Children[0])=="实时汉化","find translation using "+keyword);
            }
            input.Text = "DuPLiCate 磁盘";
            Check(list.Children.Count == 1, "case insensitive alias and multiple terms");
            input.Text = "启动";
            desk.Handle(Key.Enter, ModifierKeys.None);
            Check(desk.Current.ToolKey == "Startup" && !input.IsVisible, "Chinese search directly opens startup manager");
            desk.OpenSheet(true);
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
