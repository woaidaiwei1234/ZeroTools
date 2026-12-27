using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Zero
{
    internal static partial class Tests
    {
        static void FindTool(Desk desk,string query)
        {
            desk.OpenSheet(true);
            desk.Part<TextBox>("Query").Text=query;
            desk.Handle(Key.Enter,ModifierKeys.None);
            Dispatch();
        }

        static void RenderToolExamples()
        {
            int rows=(EfficiencyPage.Tools.Length+2)/3;
            var panel=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Rows=rows,Background=Glass.Brush("Workspace")};
            foreach(var item in EfficiencyPage.Tools)panel.Children.Add(ToolExamples.Picture(item.Id));
            var size=new Size(1020,220*rows);
            panel.Measure(size);panel.Arrange(new Rect(size));panel.UpdateLayout();
            var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(1020,220*rows,96,96,PixelFormats.Pbgra32);
            bmp.Render(panel);
            var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using(var stream=System.IO.File.Create(System.IO.Path.Combine(output,"efficiency-examples.png")))enc.Save(stream);
        }
        static void RunEfficiency(Desk desk)
        {
            desk.Handle(Key.D9,ModifierKeys.Control);
            var page=desk.Current;
            Dispatch();
            Check(page.Title=="效率中心" && page.Get<Grid>("Catalog").IsVisible,"Ctrl+9 opens the catalog");
            var filter=page.Get<TextBox>("Filter");
            var list=page.Get<StackPanel>("Filtered");
            var tools=page.Get<Grid>("Groups");
            var all=tools.Children.OfType<Panel>().SelectMany(g=>g.Children.OfType<Button>()).ToList();
            Check(all.Count==26 && all.Select(b=>AutomationProperties.GetName(b)).Distinct().Count()==26,"each of 26 actions has one named catalog entry");
            Capture(desk,"efficiency-wide",1680,960);
            Check(tools.TranslatePoint(new Point(),page.View).Y<72,"wide screens retain top alignment with the filter bar");
            Snap(desk,"efficiency");
            Capture(desk,"efficiency-compact",870,548);
            Check(all.All(b=>b.IsVisible && b.ActualHeight>=42 && b.ActualHeight<=56 && b.ActualWidth>380),
                "compact launch rows remain comfortably clickable");
            var settings=tools.Children.OfType<Panel>().SelectMany(g=>g.Children.OfType<Border>()).ToList();
            Check(settings.Count==7 && settings.All(b=>b.CornerRadius.TopLeft<=8 && b.ActualHeight>=
                ((Panel)b.Parent).Children.OfType<Button>().Count()*32 && b.IsVisible),
                "each settings group has a single continuous surface");
            var scroll=page.Get<ScrollViewer>("GroupView");
            Check(scroll.ScrollableHeight>0 && scroll.VerticalOffset==0 &&
                all.Zip(all.Skip(1),(a,b)=>a.TranslatePoint(new Point(0,a.ActualHeight),tools).Y<=b.TranslatePoint(new Point(),tools).Y+1).All(ok=>ok),
                "compact groups scroll without overlapping any other tool");
            Check(page.Get<Button>("FavoriteTools").TranslatePoint(new Point(page.Get<Button>("FavoriteTools").ActualWidth,0),filter).X<=0,
                "all category tabs fit before the search field");
            var edges=all.Select(b=>b.Template.FindName("Disclosure",b) as System.Windows.Shapes.Path).ToArray();
            Check(edges.All(g=>g!=null && g.IsVisible && g.ActualWidth>3 && g.ActualHeight>=8),
                "all settings rows have a consistent disclosure icon");
            Check(all.All(b=>((System.Windows.Shapes.Path)((Grid)b.Content).Children[0]).StrokeThickness==1.5),
                "settings rows use a uniform line weight");
            var detail=page.Get<FrameworkElement>("Peek");
            var caption=page.Get<TextBlock>("PeekTitle");
            var description=page.Get<TextBlock>("PeekInfo");
            var launch=page.Get<Button>("OpenSelected");
            Check(detail.IsVisible && detail.ActualWidth>=260 && caption.Text=="快速启动" && launch.IsEnabled,
                "initial tool example needs no personal or system data");
            Check(page.Get<ContentControl>("Workbench").Content==null,"browsing functions leaves all workspaces inactive");
            foreach(var row in all)
            {
                var title=(TextBlock)((Grid)row.Content).Children[1];
                var measure=new FormattedText(title.Text,System.Globalization.CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                    new Typeface(title.FontFamily,title.FontStyle,title.FontWeight,title.FontStretch),title.FontSize,title.Foreground,VisualTreeHelper.GetDpi(title).PixelsPerDip);
                var hint=(TextBlock)((Grid)row.Content).Children[2];
                var info=new FormattedText(hint.Text,System.Globalization.CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                    new Typeface(hint.FontFamily,hint.FontStyle,hint.FontWeight,hint.FontStretch),hint.FontSize,hint.Foreground,VisualTreeHelper.GetDpi(hint).PixelsPerDip);
                Check(hint.ActualWidth+1>=info.Width,"compact hint is readable without truncation for "+title.Text);
                Check(title.ActualWidth+2>=measure.Width && row.TranslatePoint(new Point(0,row.ActualHeight),tools).Y<=tools.ActualHeight+1,
                    "compact list has room for "+title.Text);
            }
            var hub=(EfficiencyPage)page;
            all[2].RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseMoveEvent});
            Check(caption.Text=="快速启动","moving through a row toward the open button does not instantly switch tools");
            all[2].RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseLeaveEvent});
            desk.Handle(Key.LeftCtrl,ModifierKeys.Control);
            Capture(desk,"efficiency-keys",870,548);
            desk.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(desk),Environment.TickCount,Key.LeftCtrl)
                { RoutedEvent=Keyboard.PreviewKeyUpEvent });
            var previews=new System.Collections.Generic.HashSet<string>();
            for(int i=0;i<all.Count;i++)
            {
                string item=AutomationProperties.GetName(all[i]);
                var diagram=page.Get<ContentControl>("ExampleHost").Content;
                Check(caption.Text==item && previews.Add(description.Text) && diagram is FrameworkElement &&
                    AutomationProperties.GetName(launch).Contains(item),"up/down updates the local preview for "+item);
                if(i<all.Count-1)Check(hub.Handle(Key.Down,ModifierKeys.None),"navigate in tool list");
            }
            Capture(desk,"efficiency-peek-maps",870,548);
            Check(scroll.VerticalOffset>0 && all.Last().TranslatePoint(new Point(0,all.Last().ActualHeight),scroll).Y<=scroll.ActualHeight+1 &&
                all.Last().TranslatePoint(new Point(),scroll).Y>=-1 && detail.IsVisible,"the last row and the fixed example are both in view");
            RenderToolExamples();
            Check(!hub.Handle(Key.Down,ModifierKeys.Control),"modified arrow keys are left alone");
            Check(hub.Handle(Key.Down,ModifierKeys.None) && caption.Text=="快速启动" &&
                hub.Handle(Key.Up,ModifierKeys.None) && caption.Text=="地图与路线","keyboard wraps at new last entry");
            Check(hub.Handle(Key.Up,ModifierKeys.None) && caption.Text=="官网收藏","previous tool previews sites");
            Capture(desk,"efficiency-peek-sites",870,548);
            Check(hub.Handle(Key.Up,ModifierKeys.None) && caption.Text=="字数统计","previous tool crosses groups");
            Capture(desk,"efficiency-peek-stats",870,548);
            Check(hub.Handle(Key.Up,ModifierKeys.None) && caption.Text=="提取链接","previous tool preview");
            Check(page.Get<ContentControl>("Workbench").Content==null,"preview navigation never opens tools or reads content");
            desk.Handle(Key.D9,ModifierKeys.Control);
            Check(desk.Menu.Last().ActualHeight>=40 && desk.Menu.Last().TranslatePoint(new Point(0,desk.Menu.Last().ActualHeight),
                (FrameworkElement)desk.Content).Y<desk.Part<TextBlock>("SideTip").TranslatePoint(new Point(),(FrameworkElement)desk.Content).Y,
                "Ctrl+9 button remains above status at minimum size");
            foreach(var pair in new[]{new{Key="DesktopTools",Count=5},new{Key="DailyTools",Count=3},new{Key="ScreenTools",Count=5},
                new{Key="FileTools",Count=4},new{Key="ParcelTools",Count=3},new{Key="FavoriteTools",Count=2},new{Key="WordTools",Count=4}})
            {
                Click(page.Get<Button>(pair.Key));
                Dispatch();
                Check(list.Children.Count==pair.Count && list.IsVisible,"category filters "+pair.Key+" count="+list.Children.Count+" visible="+list.IsVisible);
            }
            Check(hub.Handle(Key.F,ModifierKeys.Control) && list.Children.Count==4 &&
                list.Children.OfType<Button>().All(b=>((EfficiencyTool)b.CommandParameter).Category==3),
                "Ctrl+F keeps the chosen category while searching the catalog");
            filter.Text="not-here";
            Check(page.Get<FrameworkElement>("NoTools").IsVisible && list.Children.Count==0,"no match has a recovery action");
            Capture(desk,"efficiency-empty",870,548);
            Check(!detail.IsVisible && !launch.IsEnabled && !hub.Handle(Key.Enter,ModifierKeys.None),"empty results cannot launch an old selection");
            Click(page.Get<Button>("ShowAll"));
            filter.Text="文件";
            Capture(desk,"efficiency-matches",1220,800);
            Check(page.Get<ContentControl>("ExampleHost").TranslatePoint(new Point(),page.View).Y<95,
                "filtered results and the diagram start near the same baseline");
            Check(list.Children.Count>=3 && detail.IsVisible,"multi-result keyword lookup retains the function preview");
            Check(hub.Handle(Key.Down,ModifierKeys.None) && AutomationProperties.GetName(list.Children[1])==caption.Text,
                "keyboard browsing also works in search results");
            filter.Text="EnGliSh ocr";
            Check(list.Children.Count==1 && AutomationProperties.GetName(list.Children[0])=="英文 OCR 提字","local search accepts mixed-case aliases");
            Check(caption.Text=="英文 OCR 提字" && detail.IsVisible,"filtered results show the corresponding example");
            Capture(desk,"efficiency-matches-small",870,548);
            Click(launch);Dispatch();
            Check(page.Get<Grid>("Detail").IsVisible && !tools.IsVisible && desk.IsVisible,"opening a screen tool only opens its workspace");
            Check(AutomationProperties.GetName(page.Get<Button>("Back"))=="返回工具总览" &&
                AutomationProperties.GetAcceleratorKey(page.Get<Button>("Back"))=="Esc","back action has an accessible label and shortcut");
            Check(desk.Handle(Key.F,ModifierKeys.Control) && filter.IsVisible && filter.SelectedText==filter.Text,"Ctrl+F from detail returns to tool search");
            Click(page.Get<Button>("ClearFilter"));
            foreach(var pair in new[]{new[]{"选区截图","选区截图"},new[]{"贴图","贴图置顶"},new[]{"取色","屏幕取色"},
                new[]{"ocr","英文 OCR 提字"},new[]{"folder compare","双目录对比"},new[]{"SHA256","文件校验"},
                new[]{"diff","文本差异对照"},new[]{"去重","去重排序"},new[]{"清理空白","清理空白"},
                new[]{"URL","提取链接"},new[]{"字数","字数统计"}})
            {
                FindTool(desk,pair[0]);
                var tabs=page.Get<StackPanel>("ToolTabs");
                Check(desk.Current==page && tabs.IsVisible && tabs.Children.OfType<Button>().Any(b=>(string)b.Tag=="selected" &&
                    (string)b.Content==pair[1]),"Ctrl+K opens "+pair[1]);
            }
            Click(page.Get<Button>("Back"));
            Check(tools.IsVisible && filter.Text=="","return to unfiltered tool catalog");
            Click(all.Single(b=>((EfficiencyTool)b.CommandParameter).Id=="ocr"));
            Click(desk.Menu.Last());
            Check(tools.IsVisible && filter.Text=="","click the current efficiency navigation entry to return home");
            desk.Appearance(true,true);
            Capture(desk,"efficiency-compact-night",870,548);
            var surface=(SolidColorBrush)settings[0].Background;
            Check(surface.Color.R<65 && Math.Abs(surface.Color.B-surface.Color.R)<6,"dark group surface remains neutral");
            desk.Appearance(false,false);
            var canvas=((SolidColorBrush)Glass.Brush("Workspace")).Color;
            Check(canvas.R>=238 && Math.Abs(canvas.B-canvas.R)<=4 && settings.All(b=>((SolidColorBrush)b.Background).Color.R>canvas.R),
                "light groups stand out from a restrained neutral base");
            Capture(desk,"efficiency",1220,800);
            CheckFavorites(desk);
            CheckWords(desk);
            CheckEfficiencyFiles(desk);
            CheckScreens(desk);
        }
    }
}
