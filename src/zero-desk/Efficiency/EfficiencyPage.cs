using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Zero
{
    internal sealed partial class EfficiencyPage : ToolPage
    {
        readonly Button[] categories;
        int category;
        readonly List<Button> matches=new List<Button>();
        Button selected,hovered;
        readonly DispatcherTimer hoverDelay=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(105)};
        EfficiencyTool current;
        EfficiencyPane active;
        readonly Dictionary<string,EfficiencyPane> panes=new Dictionary<string,EfficiencyPane>();
        internal FavoriteContext Favorites=new FavoriteContext();
        internal string DataRoot=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify),"ZeroTools","Desktop");
        public override bool Writing { get { return panes.Values.Any(p=>p.Busy); } }
        public override string ExitNotice
        {
            get { return panes.Values.OfType<NotesPane>().Any(p=>p.Dirty)?"当前便签尚未保存，退出后会丢失修改。":""; }
        }
        internal void ResumeReminders()
        {
            // Read only our own known profile if present. No directory scan or desktop hooks.
            if(System.IO.File.Exists(System.IO.Path.Combine(DataRoot,"notes.json")))
                Resolve(Tools.Single(t=>t.Id=="notes"));
        }
        internal void OpenById(string id)
        {
            var item=Tools.FirstOrDefault(t=>t.Id==id);
            if(item==null || Owner.Current.Writing)return;
            if(Owner.WindowState==WindowState.Minimized)Owner.WindowState=WindowState.Normal;
            if(!Owner.IsVisible)Owner.Show();
            if(!Owner.Testing)Owner.Activate();
            Owner.CloseSheet();
            Owner.ShowPage(Owner.Pages.IndexOf(this));
            if(Owner.Current==this)OpenTool(item);
        }
        public override string Help
        {
            get { return "在总览按分类浏览，或按 Ctrl + F 输入工具名。按 ↑ ↓ 预览，Enter 打开选中项，Esc 返回总览。Ctrl + K 可从任何页面直接找工具。\n\n"+
                "点击框选或取色后才读取画面。若指针有光晕，勾选「移开指针后按回车」，选好位置后移开鼠标，再按回车确认。右键或 Esc 取消。贴图可拖动和缩放，英文提字在本机完成。\n\n"+
                "文件按你选定的范围处理。下载整理先预览，游戏存档只在点击时备份。便签保存在本机，提醒只在工具箱运行时显示。\n\n"+
                "剪贴板历史默认关闭，记录只存在内存中。局域网互传仅适合可信网络，使用临时明文 HTTP。关闭工具箱后，临时热键、监听、提醒和浮窗都会停止。\n\n"+
                "官网和地点收藏保存在本机。Ctrl + L 查找收藏，Ctrl + N 新增，Esc 取消编辑。点击打开时才交给默认浏览器。"+
                "百度路线可填地名，高德路线需两端坐标。工具箱不自动定位，不发送收藏备注。"; }
        }

        internal EfficiencyPage() : base("Efficiency","效率中心","桌面、日用、屏幕、文件、传送、文字与收藏   ·   "+Tools.Length+" 个工具",
            "M3,3 H9 V9 H3 Z M13,3 H19 V9 H13 Z M3,13 H9 V19 H3 Z M16,12 V20 M12,16 H20")
        {
            categories=EfficiencyTool.GroupKeys.Select(key=>Btn(key)).ToArray();
            for(int i=0;i<categories.Length;i++)
            {
                int index=i;
                categories[i].Click+=delegate { SelectCategory(index); };
            }
            Field("Filter").TextChanged+=delegate { Filter(); };
            Btn("OpenSelected").Click+=delegate { if(selected!=null)OpenTool((EfficiencyTool)selected.CommandParameter); };
            Btn("ClearFilter").Click+=delegate { Field("Filter").Clear(); Field("Filter").Focus(); };
            Btn("ShowAll").Click+=delegate { Reset(); };
            Btn("Back").Click+=delegate { Catalog(false); };
            Btn("SearchTools").Click+=delegate { Catalog(true); };
            hoverDelay.Tick+=delegate {
                var row=hovered;
                CancelHover();
                if(row!=null && row.IsMouseOver && row.IsVisible && current==null && matches.Contains(row))Preview(row);
            };
            View.Unloaded+=delegate { CancelHover(); if(active!=null)active.Leave(); };
            foreach(int index in Tools.Select(t=>t.Category).Distinct())AddGroup(index);
            SelectCategory(0);
        }

        static Visibility Visible(bool condition) { return condition?Visibility.Visible:Visibility.Collapsed; }
        static TextBlock Label(string value,double size,string color,bool strong=false)
        {
            var label=new TextBlock { Text=value, FontSize=size, FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis };
            label.SetResourceReference(TextBlock.ForegroundProperty,color);
            return label;
        }
        static Path Glyph(string data,string color,double size)
        {
            var glyph=new Path{ Data=Geometry.Parse(data), Width=size,Height=size,Stretch=Stretch.Uniform,
                StrokeThickness=1.5,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
            glyph.SetResourceReference(Path.StrokeProperty,color);
            return glyph;
        }
        Button ToolRow(EfficiencyTool item,bool hasPredecessor)
        {
            var content=new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(35)});
            content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=139,MaxWidth=220});
            content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(2,GridUnitType.Star)});
            var icon=Glyph(item.Icon,"Secondary",19);
            icon.HorizontalAlignment=HorizontalAlignment.Left;
            var name=Label(item.Name,14,"Ink");
            var hint=Label(item.Hint,13,"Quiet");
            Grid.SetColumn(name,1);Grid.SetColumn(hint,2);
            content.Children.Add(icon);content.Children.Add(name);content.Children.Add(hint);
            if(hasPredecessor)
            {
                var rule=new Border {Height=1,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,-1,-19,0),IsHitTestVisible=false};
                rule.SetResourceReference(Border.BackgroundProperty,"RowRule");
                Grid.SetColumn(rule,1);
                Grid.SetColumnSpan(rule,2);
                content.Children.Add(rule);
            }
            var row=new Button{Content=content,CommandParameter=item,Style=(Style)View.FindResource("ToolRow")};
            icon.SetBinding(Path.StrokeProperty,new System.Windows.Data.Binding("Foreground"){Source=row});
            name.SetBinding(TextBlock.ForegroundProperty,new System.Windows.Data.Binding("Foreground"){Source=row});
            AutomationProperties.SetName(row,item.Name);
            AutomationProperties.SetHelpText(row,item.Hint);
            row.Click+=delegate { Preview(row); OpenTool(item); };
            // A diagonal move to the open button often crosses other rows.
            // Keep the previous example until the pointer rests on a new one.
            row.MouseMove+=delegate {
                if(hovered==row || selected==row)return;
                CancelHover();
                hovered=row;
                hoverDelay.Start();
            };
            row.MouseLeave+=delegate { if(hovered==row)CancelHover(); };
            row.GotKeyboardFocus+=delegate { Preview(row); };
            return row;
        }
        void AddGroup(int index)
        {
            var group=Tools.Where(t=>t.Category==index).ToArray();
            var groups=Get<Grid>("Groups");
            groups.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var panel=new Grid{Margin=new Thickness(0,0,0,9)};
            panel.RowDefinitions.Add(new RowDefinition{Height=new GridLength(35)});
            var surface=new Border {Style=(Style)View.FindResource("SettingsGroup"),IsHitTestVisible=false};
            Grid.SetRow(surface,1);
            Grid.SetRowSpan(surface,group.Length);
            panel.Children.Add(surface);
            var label=Label(group[0].Group+"工具",14,"Ink",true);
            label.Margin=new Thickness(1,0,0,1);
            panel.Children.Add(label);
            for(int i=0;i<group.Length;i++)
            {
                panel.RowDefinitions.Add(new RowDefinition{Height=new GridLength(47)});
                var row=ToolRow(group[i],i>0);
                Grid.SetRow(row,i+1);
                panel.Children.Add(row);
            }
            Grid.SetRow(panel,groups.Children.Count);
            groups.Children.Add(panel);
        }
        void SelectCategory(int next)
        {
            category=next;
            Ui.SelectTab(categories[category],categories);
            Filter();
        }
        void CancelHover()
        {
            if(hovered==null)return;
            hoverDelay.Stop();
            hovered=null;
        }
        void Preview(Button row)
        {
            CancelHover();
            if(selected==row)return;
            if(selected!=null)
            {
                selected.Tag=null;
                AutomationProperties.SetItemStatus(selected,"");
            }
            selected=row;
            ShowPreview(row!=null);
            if(row==null)return;
            row.Tag="selected";
            AutomationProperties.SetItemStatus(row,"当前预览");
            var item=(EfficiencyTool)row.CommandParameter;
            Text("PeekTitle").Text=item.Name;
            Text("PeekInfo").Text=ToolExamples.Tip(item.Id);
            Get<ContentControl>("ExampleHost").Content=ToolExamples.Picture(item.Id);
            AutomationProperties.SetName(Btn("OpenSelected"),"打开"+item.Name);
        }
        void ShowPreview(bool show)
        {
            Get<FrameworkElement>("Peek").Visibility=Visible(show);
            Btn("OpenSelected").IsEnabled=show;
            if(!show)
            {
                Get<ContentControl>("ExampleHost").Content=null;
                Text("PeekTitle").Text=Text("PeekInfo").Text="";
            }
        }
        void Filter()
        {
            var query=Field("Filter").Text;
            var words=query.Split(new[]{' ','\t','　'},StringSplitOptions.RemoveEmptyEntries);
            bool home=category==0 && words.Length==0;
            Text("SearchTip").Visibility=Text("FindKey").Visibility=Visible(query.Length==0);
            Btn("ClearFilter").Visibility=Visible(query.Length>0);
            var groups=Get<Grid>("Groups");
            var catalog=Get<ScrollViewer>("GroupView");
            catalog.Visibility=Visible(home);
            if(home)catalog.ScrollToTop();
            Get<Border>("Peek").VerticalAlignment=home?VerticalAlignment.Stretch:VerticalAlignment.Top;
            var list=Get<StackPanel>("Filtered");
            list.Children.Clear();
            matches.Clear();
            if(home)matches.AddRange(groups.Children.OfType<Panel>().SelectMany(p=>p.Children.OfType<Button>()));
            else
            {
                foreach(var item in Tools.Where(t=>(category==0 || t.Category==category) && t.Matches(words)).OrderByDescending(t=>t.Rank(words)))
                {
                    var row=ToolRow(item,matches.Count>0);
                    row.Height=49;
                    list.Children.Add(row);
                    matches.Add(row);
                }
            }
            var viewer=Get<ScrollViewer>("FilteredView");
            viewer.Visibility=Visible(!home && matches.Count!=0);
            viewer.ScrollToTop();
            Get<StackPanel>("NoTools").Visibility=Visible(matches.Count==0);
            Preview(matches.FirstOrDefault());
        }
        void Reset()
        {
            Field("Filter").Clear();
            SelectCategory(0);
        }
        internal void Home()
        {
            Catalog(false);
            Reset();
        }
        void Catalog(bool search)
        {
            bool fromTool=current!=null;
            if(active!=null)active.Leave();
            active=null;
            current=null;
            Get<Grid>("Detail").Visibility=Visibility.Collapsed;
            Get<Grid>("Catalog").Visibility=Visibility.Visible;
            if(search)
            {
                if(fromTool)SelectCategory(0);
                Field("Filter").Focus();
                Field("Filter").SelectAll();
            }
        }
        void OpenFiles(FolderResult row)
        {
            var tool=Tools.Single(t=>t.Id=="diff");
            var pane=(DiffPane)Resolve(tool);
            if(pane.LoadPair(row))OpenTool(tool);
        }
        EfficiencyPane Resolve(EfficiencyTool tool)
        {
            string key=tool.Category==1 && tool.Id!="studio"?"screen":tool.Category==3?"words":tool.Id;
            EfficiencyPane pane;
            if(!panes.TryGetValue(key,out pane))
            {
                switch(key)
                {
                    case "screen": pane=new ScreenPane(Owner); break;
                    case "hash": pane=new HashPane(Owner); break;
                    case "diff": pane=new DiffPane(Owner); break;
                    case "folders": pane=new FolderPane(Owner,OpenFiles); break;
                    case "words": pane=new WordPane(Owner); break;
                    case "sites": case "maps": pane=new FavoritesPane(Owner,Favorites,key=="maps"); break;
                    case "launch": case "work": pane=new LaunchPane(Owner,Favorites,DataRoot,key=="work");break;
                    case "windows": pane=new ManagedWindowPane(Owner);break;
                    case "orb": pane=new DragonOrbPane(Owner);break;
                    case "notes": pane=new NotesPane(Owner,DataRoot);break;
                    case "clip": pane=new ClipboardPane(Owner);break;
                    case "game": pane=new GamePane(Owner,DataRoot);break;
                    case "parcel": pane=new ParcelPane(Owner);break;
                    case "organize": pane=new OrganizerPane(Owner);break;
                    case "transfer": pane=new TransferPane(Owner);break;
                    case "qr": pane=new QrPane(Owner);break;
                    case "pdf": pane=new PdfPane(Owner);break;
                    case "studio": pane=new StudioPane(Owner);break;
                }
                if(pane==null)throw new InvalidOperationException("不支持的工具。");
                panes.Add(key,pane);
            }
            return pane;
        }
        internal void OpenTool(EfficiencyTool tool)
        {
            CancelHover();
            var pane=Resolve(tool);
            if(active!=null && active!=pane)active.Leave();
            active=pane;
            current=tool;
            Get<ContentControl>("Workbench").Content=pane.View;
            pane.Enter(tool.Id);
            Get<Grid>("Detail").Visibility=Visibility.Visible;
            Get<Grid>("Catalog").Visibility=Visibility.Collapsed;
            var tabs=Get<StackPanel>("ToolTabs");
            tabs.Children.Clear();
            foreach(var item in Tools.Where(t=>t.Category==tool.Category))
            {
                var choice=item;
                var button=new Button { Content=item.Name, Tag=item==tool?"selected":null, ToolTip=item.Hint,
                    Style=(Style)View.FindResource("SectionTab") };
                button.Click+=delegate { OpenTool(choice); };
                tabs.Children.Add(button);
            }
        }
        public override void Dispose()
        {
            CancelHover();
            foreach(var pane in panes.Values)pane.Dispose();
        }
        internal bool Handle(Key key,ModifierKeys modifiers)
        {
            if(modifiers==ModifierKeys.Control && key==Key.F){Catalog(true);return true;}
            if(modifiers==ModifierKeys.Control && key==Key.D9){Home();return true;}
            var favorites=active as FavoritesPane;
            if(favorites!=null && modifiers==ModifierKeys.Control)return favorites.Shortcut(key);
            if(modifiers!=ModifierKeys.None)return false;
            if(current==null && matches.Count>0)
            {
                if(key==Key.Down || key==Key.Up)
                {
                    int next=(matches.IndexOf(selected)+(key==Key.Down?1:-1)+matches.Count)%matches.Count;
                    var activeRow=Keyboard.FocusedElement as Button;
                    Preview(matches[next]);
                    if(activeRow!=null)selected.Focus();
                    if(next==0)Get<ScrollViewer>(Get<ScrollViewer>("GroupView").IsVisible?"GroupView":"FilteredView").ScrollToTop();
                    else selected.BringIntoView();
                    return true;
                }
                if(key==Key.Enter && (!(Keyboard.FocusedElement is Button) || matches.Contains(Keyboard.FocusedElement as Button)))
                {
                    OpenTool((EfficiencyTool)selected.CommandParameter);
                    return true;
                }
            }
            if(key!=Key.Escape)return false;
            if(favorites!=null && favorites.Dismiss())return true;
            var combo=Keyboard.FocusedElement as ComboBox;
            if(combo!=null && combo.IsDropDownOpen)return false;
            if(current!=null)Catalog(false);
            else Reset();
            return true;
        }
    }
}
