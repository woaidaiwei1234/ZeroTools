using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;
using ZeroLens;

namespace Zero
{
    internal sealed class LensPage : ToolPage
    {
        // Acquire the native overlay, settings and shortcuts only when this page opens.
        // Constructing the other seven utilities must not inspect another window.
        Live live;
        readonly DispatcherTimer aiming, watch;
        readonly LensLease lease=new LensLease();
        IntPtr handle;
        HwndSource source;
        Target selected;
        Process sample;
        int visit;
        string lastRender="",hint="";
        bool closing,hotStart,hotStop,hotPeek,busyDemo,settingsWarning,blocked,classic,configured;
        bool Interactive {get{return Owner!=null&&!Owner.Testing && Assembly.GetEntryAssembly()==typeof(LensPage).Assembly;}}
        bool OnPage {get{return !closing && Owner!=null && Owner.Current==this && View.IsLoaded;}}
        internal bool Translating {get{return live!=null && live.Running;}}
        public override string Help
        {
            get { return
                "按 Ctrl + Alt + Z 汉化前台英文窗口，或拖动准星选取。F8 切换原文和译文，Ctrl + Alt + X 停止并释放模型。点「打开示例」即可试用。\n\n"+
                "浮层不会拦截鼠标。切到其他软件时浮层自动隐藏。最小化工具箱仍能使用快捷键，切换工具或关闭工具箱会停止汉化。独立版和本页轮流使用，请先关闭上一个汉化窗口。\n\n"+
                "默认只跟踪选中的窗口。开启「跟随所属弹窗」还可翻译同一进程中明确归属于它的对话框。独立窗口需要重新选择。\n\n"+
                "在对照栏查找中文或英文，点击识别结果可改译或保留原文。术语可按进程名称或所有程序保存，同名程序会共用规则。\n\n"+
                "先查本地术语和词典，有未收录文字才会加载本机 Qwen3.6 35B。关闭模型后仍能使用词典。首次加载需等待几秒到几十秒。\n\n"+
                "「自动补全」读取控件并按需识图，「增强识别」定期识别窗口，「仅控件」不取画面。识图和取色仅在本机内存中处理。自绘输入框可能漏判。请勿用于登录、密钥或支付，重要操作先按 F8 核对。"; }
        }
        void Click(string name,Action act){Btn(name).Click+=(s,e)=>act();}
        internal LensPage() : base("Lens","实时汉化","英文 → 简体中文   ·   点击译文即可操作原按钮",
            "M2,5 H16 M9,2 V5 M13,5 Q12,12 3,17 M5,8 Q7,12 12,14 M12,21 L17,9 22,21 M14,17 H20")
        {
            View.Loaded+=(s,e)=>Enter();
            View.Unloaded+=(s,e)=>Leave();
            // The original standalone registers its shortcuts once during startup.
            // Yield them promptly as soon as its named mutex appears.
            watch=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
            watch.Tick+=(s,e)=>Coordinate();
            Click("Terms",()=>EditTerm(null));
            Get<TextBox>("Filter").TextChanged+=(s,e)=>{
                Get<ScrollViewer>("Feed").ScrollToTop();
                Display();
            };
            Click("ClearSearch",()=>{Get<TextBox>("Filter").Clear();Get<TextBox>("Filter").Focus();});
            Click("Demo",()=>Demo());
            Click("Select",OpenList);
            Click("RefreshList",Populate);
            Click("ShowTarget",()=>live.ShowTarget());
            Click("Redetect",()=>{
                if(live.Running){
                    if(live.Failed&&live.Ai)live.ChangeModel(true);
                    live.Refresh();live.ShowTarget();
                }else Demo();
            });
            Click("Smaller",()=>Zoom(-.1f));Click("Larger",()=>Zoom(.1f));
            Click("StyleMode",()=>{
                live.Look=(live.Look+1)%3;
                SaveSettings();
                live.Restyle();live.ShowTarget();
            });
            Click("OcrMode",()=>{
                live.ChangeRecognition();SaveSettings();
            });
            Get<CheckBox>("Follow").Click+=(s,e)=>{
                live.FollowDialogs=Get<CheckBox>("Follow").IsChecked==true;
                live.ShowTarget();Display();
            };
            Get<CheckBox>("ModelToggle").Click+=(s,e)=>{
                if(!configured){Get<CheckBox>("ModelToggle").IsChecked=false;Ui.ShowInfo(View,"配置本机模型","可在程序旁的 ZeroLens.local.ini 中指定本地 Qwen3.6 35B 和 llama-server.exe。配置后重新打开工具箱。\n\n本地词典和英文识别可独立使用。");return;}
                live.ChangeModel(Get<CheckBox>("ModelToggle").IsChecked==true);SaveSettings();live.ShowTarget();
            };
            Click("Action",()=>{
                if(blocked){if(classic)ActivateClassic();else Coordinate();return;}
                if(live.Running){Stop("已停止，模型和本次翻译缓存已释放");return;}
                if(selected==null||!selected.Alive){selected=null;OpenList();return;}
                Start(selected);
            });
            Click("Original",()=>{live.Toggle();live.ShowTarget();});
            Get<ListBox>("Windows").SelectionChanged+=(s,e)=>{
                var target=Get<ListBox>("Windows").SelectedItem as Target;
                if(target==null)return;
                Get<Popup>("Selector").IsOpen=false;
                selected=target;hint="";
                if(live.Running)Start(target);else Display();
            };
            aiming=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(95)};
            var aim=Btn("Aim");
            aiming.Tick+=(s,e)=>{
                var target=Win.UnderPointer();Text("Current").Text=target==null?"移到一个应用窗口上":target.Title;
            };
            aim.PreviewMouseLeftButtonDown+=(s,e)=>{
                e.Handled=true;Mouse.Capture(aim);Mouse.OverrideCursor=Cursors.Cross;aiming.Start();
                Text("ChosenHint").Text="移动到目标窗口后松开鼠标";
            };
            aim.PreviewMouseLeftButtonUp+=(s,e)=>{
                if(!aiming.IsEnabled)return;
                var target=Win.UnderPointer();e.Handled=true;ReleaseAim();
                if(target!=null)Start(target);else{hint="没有选中窗口，请重试";Display();}
            };
            aim.LostMouseCapture+=(s,e)=>{if(aiming.IsEnabled){aiming.Stop();Mouse.OverrideCursor=null;Display();}};
            View.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape && aiming.IsEnabled){ReleaseAim();Display();e.Handled=true;}
                if(e.Key==Key.Escape && Field("Filter").IsKeyboardFocused){Field("Filter").Clear();e.Handled=true;}
            };
        }
        void Enter()
        {
            if(closing || live!=null || Owner==null)return;
            ++visit;
            live=new Live(View.Dispatcher);
            live.Notify=Display;
            live.Ended=msg=>{hint=msg;selected=null;Display();};
            if(Interactive)
            {
                watch.Interval=TimeSpan.FromMilliseconds(100);
                ReadSettings();
                handle=new WindowInteropHelper(Owner).Handle;
                source=HwndSource.FromHwnd(handle);
                if(source!=null)source.AddHook(Messages);
                Coordinate();watch.Start();
            }
            OptionLabels();
            Display();
        }
        void Leave()
        {
            if(live==null)return;
            visit++;watch.Stop();
            if(aiming.IsEnabled)ReleaseAim();
            Get<Popup>("Selector").IsOpen=false;
            Get<ListBox>("Windows").ItemsSource=null;
            if(source!=null && !source.IsDisposed)source.RemoveHook(Messages);
            source=null;
            DropKeys();
            live.Dispose();live=null;
            lease.Release();
            if(sample!=null){Children.Finish(sample);sample=null;}
            handle=IntPtr.Zero;
            hint="";selected=null;lastRender="";
            busyDemo=blocked=classic=false;
            Get<StackPanel>("Lines").Children.Clear();
            Field("Filter").Clear();
            Get<CheckBox>("Follow").IsChecked=false;
            Text("Current").Text="选择一个英文窗口";
            Text("Current").ToolTip=null;
            Text("ChosenHint").Text="也可以把准星拖到目标窗口";
        }
        public override void Dispose()
        {
            closing=true;Leave();
            Children.Close();
        }
        void DropKeys()
        {
            if(hotStart)Win.UnregisterHotKey(handle,331);
            if(hotStop)Win.UnregisterHotKey(handle,332);
            if(hotPeek)Win.UnregisterHotKey(handle,333);
            hotStart=hotStop=hotPeek=false;
            Text("KeyPeek").Text="F8";
        }
        void ActivateClassic()
        {
            foreach(var p in Process.GetProcessesByName("ZeroLens"))
            {
                using(p){
                    if(p.Id==Win.Self)continue;
                    try{
                        if(p.MainWindowTitle!="ZeroLens · 零的实时汉化")continue;
                        var h=p.MainWindowHandle;
                        if(h==IntPtr.Zero)continue;
                        if(Win.IsIconic(h))Win.ShowWindow(h,9);
                        Win.SetForegroundWindow(h);return;
                    }catch(InvalidOperationException){}
                }
            }
            Coordinate();
        }
        void ReadSettings()
        {
            configured=LensPaths.Current.Value.Available;
            settingsWarning=!live.LoadOptions(LensPaths.Current.Value.Options);
            if(!configured)live.Ai=false;
        }
        internal void SetWaiting(bool waiting,bool original)
        {
            if(blocked==waiting && classic==original)return;
            blocked=waiting;classic=original;
            watch.Interval=TimeSpan.FromMilliseconds(blocked?500:100);
            if(blocked)
            {
                DropKeys();
                if(live.Running)live.Stop();
                lease.Release();
                Get<Popup>("Selector").IsOpen=false;
                Get<ListBox>("Windows").ItemsSource=null;
                if(aiming.IsEnabled)ReleaseAim();
                selected=null;
            }
            else if(Interactive)
            {
                live.Personal.Reload();
                ReadSettings();OptionLabels();
                hint="已接管汉化，可以选择窗口";
            }
            Display();
        }
        void Coordinate()
        {
            if(!Interactive || !OnPage || live==null)return;
            bool original=LensLease.ClassicOpen();
            if(!original && !blocked && lease.Held && hotStart && hotStop &&
               (live.Running || selected==null || selected.Alive))return;
            SetWaiting(original || !lease.TryTake(),original);
            if(!blocked)
            {
                if(!hotStart)hotStart=Win.RegisterHotKey(handle,331,0x4003,0x5A);
                if(!hotStop)hotStop=Win.RegisterHotKey(handle,332,0x4003,0x58);
                if(!live.Running && selected!=null && !selected.Alive){
                    selected=null;hint="上次选择的窗口已关闭";Display();
                }
            }
            Text("KeyStart").Text=blocked||hotStart?"Ctrl + Alt + Z":"快捷键被占用";
            Text("KeyStop").Text=blocked||hotStop?"Ctrl + Alt + X":"快捷键被占用";
        }
        bool CanStart()
        {
            if(!Interactive || !OnPage || live==null || !View.IsEnabled || !Owner.IsEnabled)return false;
            Coordinate();return !blocked&&lease.Held;
        }
        void ReleaseAim(){aiming.Stop();Mouse.Capture(null);Mouse.OverrideCursor=null;}
        void Populate(){
            var items=Win.Targets();
            Get<ListBox>("Windows").ItemsSource=items;
            Get<TextBlock>("NoTargets").Visibility=items.Count==0?Visibility.Visible:Visibility.Collapsed;
        }
        void OpenList(){
            if(!CanStart())return;
            var popup=Get<Popup>("Selector");
            if(popup.IsOpen){popup.IsOpen=false;return;}
            Populate();popup.IsOpen=true;
        }
        void EditTerm(Mark suggestion){
            if(closing||!Owner.IsEnabled)return;
            var editor=new TermEditor(Owner,live.Personal,live.Running?live.Root.App:"",suggestion);
            editor.View.ShowDialog();
            if(closing||live==null)return;
            if(editor.Changed){
                lastRender="";hint="已更新术语表 · 下次识别时自动应用";
                if(live.Running){live.Refresh();live.ShowTarget();}
                Display();
            }
        }
        void OptionLabels(){
            Btn("StyleMode").Content=new[]{"贴合原色","浅紫底","深靛底"}[live.Look];
            Btn("OcrMode").Content=new[]{"自动补全","增强识别","仅控件"}[live.OcrMode];
            Text("Zoom").Text=Math.Round(live.Zoom*100)+"%";
            Get<CheckBox>("ModelToggle").IsChecked=live.Ai;
        }
        void SaveSettings(){
            if(Interactive)settingsWarning=!live.SaveOptions(LensPaths.Current.Value.Options);
            OptionLabels();Display();
        }
        void Zoom(float delta){
            live.Zoom=(float)Math.Round(Math.Max(.8,Math.Min(1.2,live.Zoom+delta)),1);
            SaveSettings();live.Restyle();live.ShowTarget();
        }
        IntPtr Messages(IntPtr w,int msg,IntPtr id,IntPtr param,ref bool handled){
            if(msg!=0x0312 || !OnPage || !lease.Held || live==null || id.ToInt32()<331 || id.ToInt32()>333)return IntPtr.Zero;
            handled=true;
            switch(id.ToInt32()){
                case 331:
                    if(!CanStart())break;
                    var t=Win.Describe(Win.ActiveWindow());
                    if(t!=null)Start(t);else if(!live.Running&&Owner.IsActive)OpenList();break;
                case 332:if(live.Running)Stop("已停止，模型和本次翻译缓存已释放");break;
                case 333:if(live.Running)live.Toggle();break;
            }
            return IntPtr.Zero;
        }
        void Start(Target target){
            if(!CanStart())return;
            if(aiming.IsEnabled)ReleaseAim();
            if(!target.Alive){hint="目标已关闭，重新选择一个窗口";selected=null;Display();return;}
            selected=target;hint="";
            Get<TextBox>("Filter").Clear();Get<ScrollViewer>("Feed").ScrollToTop();
            live.Start(target);selected=live.Root;live.ShowTarget();Display();
        }
        void Stop(string why){hint=why;live.Stop();}
        async void Demo(){
            if(busyDemo||!CanStart())return;
            int mine=visit;
            busyDemo=true; Btn("Demo").IsEnabled=false;
            try{
                bool newWindow=sample==null || sample.HasExited;
                if(newWindow){
                    if(sample!=null)sample.Dispose();
                    sample=Children.Start(new ProcessStartInfo(Probe.Exe,"--sample-window"){WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory},true);
                }
                Target target=null;
                for(int i=0;i<80 && !closing;i++){
                    await Task.Delay(65);
                    if(closing||visit!=mine||!OnPage||blocked||sample==null||sample.HasExited)return;
                    sample.Refresh();
                    if(sample.MainWindowHandle!=IntPtr.Zero)target=Win.Describe(sample.MainWindowHandle);
                    if(target!=null)break;
                }
                if(target!=null&&!closing){
                    if(newWindow){
                        var main=Win.Bounds(handle);var child=Win.Bounds(target.Window);
                        var work=System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
                        int gap=(int)(17*Math.Max(1,Win.GetDpiForWindow(handle)/96f));
                        int right=main.Right+gap, left=main.Left-child.Width-gap;
                        int y=Math.Max(work.Top,Math.Min(work.Bottom-child.Height,main.Top+(main.Height-child.Height)/2));
                        if(right+child.Width<=work.Right||left>=work.Left){
                            int x=right+child.Width<=work.Right?right:left;
                            Win.SetWindowPos(target.Window,IntPtr.Zero,x,y,0,0,0x15);
                        }
                    }
                    Start(target);
                }
                else{hint="示例未启动，请重试";Display();}
            }catch(Exception){if(!closing&&visit==mine){hint="示例未启动，请重试";Display();}}
            finally{if(mine==visit&&!closing){busyDemo=false;Display();}}
        }
        static readonly string[,] Examples={
            {"Open containing folder","打开所在文件夹"},
            {"Save changes","保存更改"},
            {"Keep window on top","窗口置顶"},
            {"Check for updates","检查更新"},
            {"Show hidden files","显示隐藏文件"}
        };
        void Display()
        {
            if(closing||live==null||aiming.IsEnabled)return;
            bool running=live.Running;
            bool peek=running && lease.Held && (live.Current.Foreground || Owner.IsActive);
            if(!peek && hotPeek){Win.UnregisterHotKey(handle,333);hotPeek=false;Text("KeyPeek").Text="F8";}
            if(peek && !hotPeek){
                hotPeek=Win.RegisterHotKey(handle,333,0x4000,0x77);
                Text("KeyPeek").Text=hotPeek?"F8":"F8 已被占用";
            }
            Btn("Demo").IsEnabled=!busyDemo&&!blocked;
            Btn("Aim").IsEnabled=Btn("Select").IsEnabled=Btn("Terms").IsEnabled=!blocked;
            Get<CheckBox>("ModelToggle").IsEnabled=Get<Grid>("Modes").IsEnabled=!blocked;
            Btn("Redetect").IsEnabled=!busyDemo&&!blocked;
            Btn("Action").Content=blocked?(classic?"切到独立版":"重新检查"):running?"停止汉化":selected==null?"选择窗口":"开始汉化";
            Btn("Action").SetResourceReference(Control.BackgroundProperty,running?"Danger":"Accent");
            if(running)Btn("Action").SetResourceReference(Control.ForegroundProperty,"Panel");else Btn("Action").Foreground=Brushes.White;
            Btn("Original").Visibility=running?Visibility.Visible:Visibility.Collapsed;
            Btn("Original").Content=live.Paused?"恢复译文":"查看原文";
            Btn("Redetect").Content=running?"重新识别":"试用浮层";
            Text("Current").Text=selected==null?"选择一个英文窗口":running?live.Current.Title:selected.Title;
            Text("Current").ToolTip=selected==null?null:Text("Current").Text;
            Text("ChosenHint").Text=blocked?(classic?"独立版正在使用汉化快捷键":"另一个汉化页面已打开"):
                selected==null?"也可以按住准星拖到目标窗口":live.InDialog?"跟随弹窗   ·   "+selected.Title:selected.App+"   ·   "+(running?"已绑定窗口":"准备就绪");
            Text("Engine").Text=!configured&&Interactive?"未配置模型 · 可使用词典":!live.Ai?"仅使用词典和个人术语":
                !running?"遇到未收录的英文时加载":live.EngineStatus+(live.Ready?"  ·  "+live.Learned+" 条模型译文":"");
            bool showing=running&&live.InFront&&!live.Paused&&!live.Protected;
            Text("LiveState").Text=blocked?"等待接管":!running?(selected==null?"待选择":"已选择"):live.Paused?"原文":
                !live.InFront?"后台隐藏":live.Protected?"已保护":live.Shown>0?"汉化中":"识别中";
            Get<System.Windows.Shapes.Ellipse>("Dot").SetResourceReference(System.Windows.Shapes.Shape.FillProperty,showing?"Success":"Quiet");
            Text("LiveState").SetResourceReference(TextBlock.ForegroundProperty,showing?"Success":"Quiet");
            string status=blocked?(classic?"请先退出独立版，本页会自动接管快捷键和本地模型。":"请先离开另一个工具箱的汉化页面，本页会自动接管。"):
                running?live.Info:hint.Length>0?hint:"以下是译文示例。点「打开示例」即可实际操作。";
            Text("Status").Text=settingsWarning?status+"\n设置文件不可用，本次更改可能无法保存":status;
            Text("Status").SetResourceReference(TextBlock.ForegroundProperty,blocked||settingsWarning?"Danger":"Quiet");
            Text("Counts").Text=running?(live.InFront?"已显示 "+live.Shown+"    ·    控件 "+live.UiCount+"    ·    识图 "+live.OcrCount:"上次识别 "+live.Review.Count+" 条   ·   点击可改译"):
                "离线词典 "+live.Terms+" 条";
            Text("Counts").ToolTip=running?"控件读取 "+live.UiMs+" ms，画面处理 "+live.OcrMs+" ms。合并后有 "+live.Found+" 个标签。":null;
            var query=Field("Filter").Text.Trim();
            Text("SearchHint").Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;
            Btn("ClearSearch").Visibility=query.Length==0?Visibility.Collapsed:Visibility.Visible;
            string key=query+"\n"+(running?String.Join("\n",live.Review.Select(x=>x.From.Text+"|"+x.To+x.Source+x.From.Kind)):"examples");
            if(running&&live.Review.Count==0 && query.Length==0)Text("EmptyText").Text=live.Info;
            if(lastRender==key)return;
            lastRender=key;
            var panel=Get<StackPanel>("Lines");panel.Children.Clear();
            if(!running)
            {
                for(int i=0;i<Examples.GetLength(0);i++){
                    if(Examples[i,0].IndexOf(query,StringComparison.OrdinalIgnoreCase)<0 && !Examples[i,1].Contains(query))continue;
                    Line(Examples[i,0],Examples[i,1],"示例");
                }
            }
            else
            {
                foreach(var x in live.Review.Where(l=>l.Matches(query)).GroupBy(l=>l.From.Text).Select(g=>g.First()).Take(200))
                    Line(x.From.Text,x.To??"点击补充译文",(x.From.Pixel?"OCR · ":"")+x.Source,x);
            }
            bool noMatches=panel.Children.Count==0 && query.Length>0;
            Get<Border>("Empty").Visibility=panel.Children.Count==0?Visibility.Visible:Visibility.Collapsed;
            if(noMatches)Text("EmptyText").Text="没有匹配的原文或译文";
            Btn("ShowTarget").Visibility=!running||noMatches?Visibility.Collapsed:Visibility.Visible;
        }
        void Line(string en,string cn,string origin,Mark mark=null)
        {
            var row=new DockPanel();
            var badge=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,1,0)};
            var label=new TextBlock{Text=origin,FontSize=12,VerticalAlignment=VerticalAlignment.Center};
            label.SetResourceReference(TextBlock.ForegroundProperty,mark==null?"Quiet":"Violet");
            badge.Children.Add(label);
            if(mark!=null){
                var pen=new TextBlock{Text="\uE70F",FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=12,Margin=new Thickness(6,1,0,0),VerticalAlignment=VerticalAlignment.Center};
                pen.SetResourceReference(TextBlock.ForegroundProperty,"Violet");badge.Children.Add(pen);
            }
            DockPanel.SetDock(badge,Dock.Right);row.Children.Add(badge);
            var pair=new StackPanel();
            var english=new TextBlock{Text=en,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Segoe UI"),FontSize=13};
            english.SetResourceReference(TextBlock.ForegroundProperty,"Quiet");
            var chinese=new TextBlock{Text=cn,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0),FontWeight=FontWeights.SemiBold,FontSize=15};
            chinese.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
            pair.Children.Add(english);pair.Children.Add(chinese);row.Children.Add(pair);
            var lines=Get<StackPanel>("Lines");
            if(mark==null){
                var box=new Border{Child=row,CornerRadius=new CornerRadius(12),Margin=new Thickness(0,0,3,8),Padding=new Thickness(15,11,14,12)};
                box.SetResourceReference(Border.BackgroundProperty,"PanelAlt");lines.Children.Add(box);
                return;
            }
            var edit=new Button{Content=row,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                FontWeight=FontWeights.Normal,Margin=new Thickness(0,0,3,7),Padding=new Thickness(14,9,13,10),ToolTip="点击修改译文，或保留这条英文原文"};
            edit.SetResourceReference(Control.BackgroundProperty,"PanelAlt");
            System.Windows.Automation.AutomationProperties.SetName(edit,"编辑术语 "+en);
            edit.Click+=(s,e)=>EditTerm(mark);
            lines.Children.Add(edit);
        }
    }
}
