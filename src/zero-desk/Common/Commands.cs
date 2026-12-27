using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace Zero
{
    internal sealed partial class Desk
    {
        const string SearchGlyph="M15,9 A6,6 0 1 1 3,9 A6,6 0 1 1 15,9 M13.5,13.5 L20,20";
        const string AwakeGlyph="M4,8 H15 V14 A4,4 0 0 1 11,18 H8 A4,4 0 0 1 4,14 Z M15,9 H17.5 A2,2 0 0 1 17.5,13 H15 M6,4 V6 M10,3 V6 M13,4 V6";
        const string PinGlyph="M10,2 L20,12 M11,3 L7,9 3,10 12,19 13,15 19,11 M7.5,14.5 L2,20";
        const uint EsContinuous = 0x80000000, EsSystem = 0x1, EsDisplay = 0x2;
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        internal bool AwakeOn { get; private set; }
        const string TransparencyGlyph="M2,8 L11,3 20,8 11,13 Z M2,12 L11,17 20,12 M2,16 L11,21 20,16";
        const string NightGlyph="M10,2 A9.6,9.6 0 1 0 20,14 A8,8 0 0 1 10,2 Z";
        const string DayGlyph="M16,11 A5,5 0 1 1 6,11 A5,5 0 1 1 16,11 M11,0 V2 M11,20 V22 M0,11 H2 M20,11 H22 M3,3 L4.5,4.5 M17.5,17.5 L19,19 M3,19 L4.5,17.5 M17.5,4.5 L19,3";
        const string HelpGlyph="M21,11 A10,10 0 1 1 1,11 A10,10 0 1 1 21,11 M8,8 C8,4 14,4 14,8 Q14,10 11,11 V13 M11,16 V16.2";
        readonly List<Button> hits = new List<Button>();
        int cursor;
        IInputElement returnFocus;

        void IconButton(string id,string glyph,string tip,int size,bool on=false)
        {
            var button=Part<Button>(id);
            var path=new Path { Data=Geometry.Parse(glyph), Stretch=Stretch.Uniform,
                StrokeLineJoin=PenLineJoin.Round, StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round,
                StrokeThickness=size<=14 ? 1.15 : 1.5, Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center,
                HorizontalAlignment=HorizontalAlignment.Center };
            path.SetBinding(Path.StrokeProperty,new System.Windows.Data.Binding("Foreground") { Source=button });
            button.Content=path;
            button.ToolTip=tip;
            button.Tag=on?"selected":null;
            AutomationProperties.SetName(button,tip);
        }
        void WireCommands()
        {
            WindowChrome.SetIsHitTestVisibleInChrome(Part<StackPanel>("Tools"),true);
            WindowChrome.SetIsHitTestVisibleInChrome(Part<Button>("Find"),true);
            WindowChrome.SetIsHitTestVisibleInChrome(Part<Grid>("Overlay"),true);
            IconButton("FindSmall",SearchGlyph,"搜索命令   Ctrl + K",17);
            IconButton("Help",HelpGlyph,"使用说明   F1",18);
            IconButton("HideWindow","M1,6 H13","最小化",12);
            IconButton("Exit","M1,1 L13,13 M1,13 L13,1","关闭",12);
            UpdateActions();
            Part<Button>("HideWindow").Click+=delegate { SystemCommands.MinimizeWindow(this); };
            Part<Button>("Exit").Click+=delegate { Close(); };
            Part<Button>("Zoom").Click+=delegate {
                if(WindowState==WindowState.Maximized) SystemCommands.RestoreWindow(this);
                else SystemCommands.MaximizeWindow(this);
            };
            Part<Button>("Awake").Click+=delegate { ToggleAwake(); };
            Part<Button>("Pin").Click+=delegate { TogglePin(); };
            Part<Button>("Reduce").Click+=delegate { Appearance(Glass.Dark,!Glass.Solid); };
            Part<Button>("Night").Click+=delegate { Appearance(!Glass.Dark,Glass.Solid); };
            Part<Button>("Help").Click+=delegate { OpenSheet(false); };
            Part<Button>("Find").Click+=delegate { OpenSheet(true); };
            Part<Button>("FindSmall").Click+=delegate { OpenSheet(true); };
#if SUITE
            Part<Button>("ClipActive").Click+=delegate { Pages.OfType<EfficiencyPage>().Single().OpenById("clip"); };
            Part<Button>("LanActive").Click+=delegate { Pages.OfType<EfficiencyPage>().Single().OpenById("transfer"); };
#endif
            Part<Button>("Dismiss").Click+=delegate { CloseSheet(); };
            Part<Border>("Veil").MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){ e.Handled=true; CloseSheet(); };
            Part<TextBox>("Query").TextChanged+=delegate { BuildResults(); };
        }
        internal void ToggleAwake()
        {
            SetAwake(!AwakeOn);
        }
        internal void SetAwake(bool enable)
        {
            if (AwakeOn == enable) return;
            uint flags = enable ? (EsContinuous | EsSystem | EsDisplay) : EsContinuous;
            if (!Testing && SetThreadExecutionState(flags) == 0 && enable)
            {
                Ui.ShowInfo(root, "无法开启防休眠", "系统拒绝了保持唤醒请求。");
                return;
            }
            AwakeOn = enable;
            UpdateActivity();
            UpdateActions();
        }
        internal void UpdateActivity()
        {
            bool session=Part<Button>("ClipActive").Visibility==Visibility.Visible ||
                Part<Button>("LanActive").Visibility==Visibility.Visible;
            var tip=Part<TextBlock>("SideTip");
            tip.Text=AwakeOn?"防休眠已开启":"本机运行";
            tip.Visibility=AwakeOn || !session?Visibility.Visible:Visibility.Collapsed;
            var note=Part<TextBlock>("SideNote");
            note.Text="保持屏幕与系统唤醒";
            note.Visibility=AwakeOn && !session?Visibility.Visible:Visibility.Collapsed;
        }
        internal void ReleaseAwake()
        {
            if (AwakeOn) SetAwake(false);
        }
        void TogglePin()
        {
            Topmost=!Topmost;
            UpdateActions();
        }
        void UpdateActions()
        {
            bool max=WindowState==WindowState.Maximized;
            IconButton("Zoom",max?"M1,4 H10 V13 H1 Z M4,4 V1 H13 V10 H10":"M1,1 H13 V13 H1 Z",max?"还原":"最大化",12);
            IconButton("Awake",AwakeGlyph,AwakeOn?"关闭防休眠":"保持不休眠（Awake）",17,AwakeOn);
            IconButton("Pin",PinGlyph,Topmost?"取消置顶":"窗口置顶",17,Topmost);
            IconButton("Reduce",TransparencyGlyph,Glass.Solid?"恢复透明度":"减少透明度",18,Glass.Solid);
            IconButton("Night",Glass.Dark?DayGlyph:NightGlyph,Glass.Dark?"切换到浅色":"切换到深色",18);
        }
        bool SheetOpen { get { return Part<Grid>("Overlay").Visibility==Visibility.Visible; } }
        bool Searching { get { return SheetOpen && Part<StackPanel>("Palette").Visibility==Visibility.Visible; } }
        internal void OpenSheet(bool isSearch)
        {
            if(!SheetOpen) returnFocus=Keyboard.FocusedElement;
            Part<Grid>("Overlay").Visibility=Visibility.Visible;
            Part<Border>("Rail").IsEnabled=Part<Grid>("Body").IsEnabled=false;
            Part<StackPanel>("Palette").Visibility=isSearch?Visibility.Visible:Visibility.Collapsed;
            Part<ScrollViewer>("HelpPane").Visibility=isSearch?Visibility.Collapsed:Visibility.Visible;
            Part<TextBlock>("DialogTitle").Text=isSearch ? "快速切换" : Current.Title+"  ·  使用说明";
            if(isSearch)
            {
                var query=Part<TextBox>("Query");
                query.Clear();
                BuildResults();
                query.Focus();
            }
            else
            {
                Part<TextBlock>("HelpText").Text=Current.Help+
                    "\n\nCtrl + K 搜索工具和操作。Ctrl + F 定位本页筛选框（如有）。"+(Pages.Count>1?"Ctrl + 1 到 "+Pages.Count+" 切换工具。":"")+
                    "\n顶栏咖啡杯图标可一键保持系统与屏幕不休眠（关闭窗口自动释放）。切换外观仅在本次运行中有效。"+
#if PREVIEW
                    "\n\nZeroTools 效率中心本机预览   ·   基于 "+Program.ReleaseVersion+"。";
#else
                    "\n\nZeroTools "+Program.ReleaseVersion+"   ·   本机处理，无需登录。";
#endif
                Part<ScrollViewer>("HelpPane").ScrollToTop();
                Part<Button>("Dismiss").Focus();
            }
        }
        internal void CloseSheet()
        {
            if(!SheetOpen) return;
            Part<Grid>("Overlay").Visibility=Visibility.Collapsed;
            Part<Border>("Rail").IsEnabled=Part<Grid>("Body").IsEnabled=true;
            var restore=returnFocus as UIElement;
            returnFocus=null;
            if(restore!=null && restore.IsEnabled && restore.IsVisible) restore.Focus();
            else Focus();
        }
        static string Keywords(string key)
        {
            switch(key)
            {
                case "Sweep": return "c盘 清理 垃圾 缓存 临时 回收站 空间 释放 浏览器 temp cache junk sweep cleaner";
                case "Space": return "查重 重复文件 大文件 文件夹 空间 清理 占用 硬盘 磁盘 duplicate disk wiztree";
                case "Apps": return "卸载 应用 软件 删除 程序 残留 注册表 商店 快捷方式 uninstall app software leftover remove";
                case "Startup": return "开机 启动 自启 加速 后台 autorun startup boot disable";
                case "Convert": return "格式 转换 图片 压缩 缩放 尺寸 图标 文本 编码 音视频 utf8 gbk json csv tsv base64 ico bmp tiff gif mp3 mp4 wav flac ffmpeg convert resize";
                case "Names": return "文件 批量 重命名 序号 替换 撤销 rename";
                case "Efficiency": return "效率中心 生产力 productivity toolkit";
                case "Pulse": return "cpu ram memory process port tcp udp netstat lock file locksmith 内存 性能 监控 进程 磁盘 处理器 任务管理器 端口 监听 文件占用 解除占用";
                case "Lens": return "实时翻译 英文 中文 英译中 一键汉化 翻译 文字识别 术语表 窗口 浮层 OCR qwen 35b translation translate overlay localization";
                default: return "";
            }
        }
        void BuildResults()
        {
            var query=Part<TextBox>("Query");
            Part<TextBlock>("Hint").Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            Part<StackPanel>("Matches").Children.Clear();
            hits.Clear();
            string[] words=query.Text.Split(new[]{' ','\t','　'},StringSplitOptions.RemoveEmptyEntries);
#if SUITE
            var hub=Pages.OfType<EfficiencyPage>().Single();
            Action addTools=delegate {
                foreach(var tool in EfficiencyPage.Tools.OrderByDescending(t=>t.Rank(words)))
                {
                    var choice=tool;
                    AddHit(words,tool.Name,tool.GroupKey,tool.Icon,tool.Keywords,"效率中心 / "+tool.Group,
                        delegate {
                            ShowPage(Pages.IndexOf(hub));
                            if(Current==hub)hub.OpenTool(choice);
                        },!Current.Writing || Current==hub);
                }
            };
            // A title starting with 地图 should outrank the suffix in 空间地图.
            bool leading=words.Length==1 && EfficiencyPage.Tools.Any(t=>t.Name.StartsWith(words[0],StringComparison.OrdinalIgnoreCase)) &&
                !Pages.Any(p=>p.Title.StartsWith(words[0],StringComparison.OrdinalIgnoreCase));
            bool direct=leading || (words.Length>0 && EfficiencyPage.Tools.Any(t=>t.Matches(words)) &&
                !Pages.Any(p=>words.All(w=>p.Title.IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0)));
            if(direct)addTools();
#endif
            for(int i=0;i<Pages.Count;i++)
            {
                int index=i;
                var p=Pages[i];
                string slot = i == 9 ? "0" : (i + 1).ToString();
                AddHit(words,p.Title,p.ToolKey,p.Icon,p.Description+" "+Keywords(p.ToolKey),
                    p==Current?"当前工具":("Ctrl + "+slot),delegate { ShowPage(index); },!Current.Writing || p==Current);
            }
#if SUITE
            if(!direct)addTools();
#endif
            AddHit(words,AwakeOn?"关闭防休眠":"保持系统不休眠","Awake",AwakeGlyph,"唤醒 休眠 常亮 咖啡 awake sleep","电源",ToggleAwake,true);
            AddHit(words,Topmost?"取消置顶":"窗口置顶","Pin",PinGlyph,"保持在前 最前 topmost","窗口",TogglePin,true);
            AddHit(words,Glass.Dark?"切换到浅色":"切换到深色","Theme",Glass.Dark?DayGlyph:NightGlyph,
                "亮色 夜间模式 暗色 dark light 外观","外观",delegate { Appearance(!Glass.Dark,Glass.Solid); },true);
            AddHit(words,Glass.Solid?"开启玻璃效果":"减少透明度","Glass",TransparencyGlyph,
                "半透明 毛玻璃 液态 solid 外观","外观",delegate { Appearance(Glass.Dark,!Glass.Solid); },true);
            AddHit(words,"本页使用说明","Help",HelpGlyph,"帮助 快捷键 关于","F1",delegate { OpenSheet(false); },true);
            Part<TextBlock>("NoMatch").Visibility=hits.Count==0?Visibility.Visible:Visibility.Collapsed;
            Part<ScrollViewer>("Results").ScrollToTop();
            Highlight(0);
        }
        void AddHit(string[] words,string title,string key,string icon,string extra,string tip,Action run,bool enabled)
        {
            string full=title+" Zero"+key+" "+extra;
            if(!words.All(word=>full.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0)) return;
            var b=ToolButton(title,icon,enabled?tip:"操作进行中");
            b.Height=43;
            b.Margin=new Thickness(2,0,4,3);
            b.IsEnabled=enabled;
            b.Click+=delegate { CloseSheet(); run(); };
            Part<StackPanel>("Matches").Children.Add(b);
            if(enabled) hits.Add(b);
        }
        void Highlight(int index)
        {
            if(hits.Count==0) return;
            cursor=(index+hits.Count)%hits.Count;
            for(int i=0;i<hits.Count;i++)
            {
                hits[i].SetResourceReference(Button.BackgroundProperty,i==cursor?"Select":"Panel");
                hits[i].FontWeight=i==cursor?FontWeights.SemiBold:FontWeights.Normal;
            }
        }
        internal bool Handle(Key key,ModifierKeys mods)
        {
            if(key==Key.LeftCtrl || key==Key.RightCtrl) { ShowMenuHints(true); return false; }
            if(key==Key.Escape && SheetOpen) { CloseSheet(); return true; }
            if(key==Key.F1) { OpenSheet(false); return true; }
            if(key==Key.K && mods==ModifierKeys.Control)
            {
                if(Searching) CloseSheet(); else OpenSheet(true);
                return true;
            }
            if(SheetOpen)
            {
                if(Searching && mods==ModifierKeys.None && hits.Count>0)
                {
                    if(key==Key.Up || key==Key.Down)
                    {
                        Highlight(cursor+(key==Key.Up?-1:1));
                        hits[cursor].BringIntoView();
                        Part<TextBox>("Query").Focus();
                        return true;
                    }
                    if(key==Key.Enter && !(Keyboard.FocusedElement is Button))
                    {
                        hits[cursor].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        return true;
                    }
                }
                return false;
            }
#if SUITE
            var hub=Current as EfficiencyPage;
            if(hub!=null && hub.Handle(key,mods)) return true;
#endif
            if(key==Key.F && mods==ModifierKeys.Control)
            {
                var filter=Current.View.FindName("Filter") as TextBox;
                if(filter==null || !filter.IsVisible) filter=Current.View.FindName("Root") as TextBox;
                if(filter==null || !filter.IsVisible || !filter.IsEnabled) return false;
                filter.Focus();
                filter.SelectAll();
                return true;
            }
            if(mods!=ModifierKeys.Control) return false;
            if(key>=Key.D1 && key<=Key.D9)
            {
                int idx=(int)key-(int)Key.D1;
                if(idx<Pages.Count) { ShowPage(idx); return true; }
            }
            if(key==Key.D0 && Pages.Count>=10) { ShowPage(9); return true; }
            return false;
        }
        void Shortcut(object sender,KeyEventArgs e)
        {
            if(Handle(e.Key,Keyboard.Modifiers)) e.Handled=true;
        }
    }
}
