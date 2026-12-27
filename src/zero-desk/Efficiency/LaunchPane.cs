using System;
using System.Collections.Generic;
using System.Threading;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace Zero
{
    internal sealed class LaunchRow
    {
        internal const string Globe="M20,11 A9,9 0 1 1 2,11 A9,9 0 1 1 20,11 M2,11 H20 M11,2 C5,5 5,17 11,20 C17,17 17,5 11,2";
        internal const string Folder="M2,5 H9 L11,7 H20 V18 H2 Z M2,10 H20";
        internal const string File="M5,2 H13 L18,7 V20 H5 Z M13,2 V7 H18 M8,11 H15 M8,15 H14";
        internal const string App="M2,3 H20 V19 H2 Z M2,8 H20 M5,5.5 H6 M9,5.5 H10";
        public string Name { get; internal set; }
        public string Detail { get; internal set; }
        public string Source { get; internal set; }
        public string Icon { get; internal set; }
        public string Message { get; internal set; }
        public bool Failed { get {return !String.IsNullOrEmpty(Message);} }
        internal Action Navigate;
        internal LaunchTarget Target;
        internal Favorite Site;
        internal string Keywords;

        internal static LaunchRow Entry(LaunchTarget target,string source)
        {
            bool app=target.Address.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ||
                target.Address.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase);
            return new LaunchRow {Name=target.Caption,Detail=target.Address,Source=source,Target=target,
                Icon=target.Kind=="site"?Globe:target.Kind=="folder"?Folder:app?App:File};
        }
        internal bool Matches(string[] words)
        {
            if(words.Length==0)return true;
            if(Site!=null)return Site.Matches(words);
            string value=Name+" "+Detail+" "+Keywords;
            return words.All(x=>value.IndexOf(x,StringComparison.OrdinalIgnoreCase)>=0);
        }
        internal int Rank(string term)
        {
            if(Site!=null && Site.Region!="")return Site.DirectoryRank(term);
            if(Name.Equals(term,StringComparison.OrdinalIgnoreCase))return 0;
            if(Name.StartsWith(term,StringComparison.OrdinalIgnoreCase))return 2;
            return Name.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0?3:4;
        }
    }

    internal sealed partial class LaunchPane : EfficiencyPane
    {
        readonly FavoriteContext context;
        readonly Action<string> openFile;
        CancellationTokenSource loading;
        readonly bool work;
        readonly DeskFile<LaunchList> quickFile;
        readonly DeskFile<LaunchGroups> workFile;
        readonly List<LaunchRow> index=new List<LaunchRow>();
        readonly List<Favorite> personal=new List<Favorite>();
        List<LaunchTarget> menu=new List<LaunchTarget>();
        List<LaunchTarget> local=new List<LaunchTarget>();
        LaunchShortcut shortcut;
        bool disposed;
        static readonly string[] Sources={"全部来源","本机项目","开始菜单","我的收藏","内置工具","内置官网"};
        const string QuickHint="↑ ↓ 选择项目，Enter 打开。全局快捷键只在本次运行中生效。";

        internal LaunchPane(Desk owner,FavoriteContext context,string root,bool work)
            : this(owner,context,root,work,LaunchTarget.ShellOpen) {}
        internal LaunchPane(Desk owner,FavoriteContext context,string root,bool work,Action<string> openFile)
            : base(owner,work?"LaunchWork":"Launch")
        {
            this.openFile=openFile;
            this.context=context;
            this.work=work;
            Click("AddFile",()=>Try(()=>Pick(false)));
            Click("AddFolder",()=>Try(()=>Pick(true)));
            if(work)
            {
                workFile=new DeskFile<LaunchGroups>(root,"work.json");
                WireWork();
            }
            else
            {
                quickFile=new DeskFile<LaunchList>(root,"launch.json");
                WireQuick();
            }
        }

        void Try(Action action)
        {
            try {action();}
            catch(Exception ex)
            {
                if(!Ui.FileError(ex) && !(ex is InvalidOperationException))throw;
                Status(Ui.Line(ex.Message),true);
            }
        }
        void Pick(bool folder)
        {
            List<LaunchTarget> items;
            if(folder)
            {
                using(var picker=new Forms.FolderBrowserDialog {Description="选择要打开的本机文件夹",ShowNewFolderButton=false})
                {
                    if(picker.ShowDialog()!=Forms.DialogResult.OK)return;
                    items=new List<LaunchTarget>{LaunchTarget.Local(picker.SelectedPath,true)};
                }
            }
            else
            {
                var picker=new OpenFileDialog{Title="选择本机程序、快捷方式或文件",CheckFileExists=true,Multiselect=true,
                    DereferenceLinks=false,RestoreDirectory=true,Filter="所有文件|*.*|程序和快捷方式|*.exe;*.lnk"};
                if(picker.ShowDialog(Owner)!=true)return;
                items=picker.FileNames.Select(path=>LaunchTarget.Local(path,false)).ToList();
            }
            if(work)AddMembers(items);
            else AddLocalTargets(items);
        }
        internal void AddLocalTargets(IEnumerable<LaunchTarget> items)
        {
            var next=new List<LaunchTarget>(local);
            foreach(var item in items)
                if(!next.Any(x=>x.Same(item)))next.Add(item);
            int added=next.Count-local.Count;
            if(added>0)SaveLocal(next);
            Scope.SelectedIndex=1;
            Field("Query").Clear();
            if(added>0)SelectResult(Results.Items.Count-1);
            Status(added==0?"所选项目已经在快速启动里。":"已保存 "+added+" 个本机项目。");
        }
        internal override void Enter(string id)
        {
            if(work)
            {
                if(draft==null)LoadWork();
                return;
            }
            Status(QuickHint);
            local.Clear();
            personal.Clear();
            Btn("AddFile").IsEnabled=Btn("AddFolder").IsEnabled=false;
            Try(delegate {
                var data=quickFile.Load();
                LaunchList.Validate(data.Items,true);
                local=data.Items;
                Btn("AddFile").IsEnabled=Btn("AddFolder").IsEnabled=true;
            });
            Try(delegate {
                var sites=new FavoriteStore(context.Root,false);
                sites.Load();
                personal.AddRange(sites.Items);
            });
            Rebuild();
            View.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate {
                if(View.IsVisible){Field("Query").Focus();Field("Query").SelectAll();}
            }));
        }

        ComboBox Scope {get {return Part<ComboBox>("Scope");}}
        ListBox Results {get {return Part<ListBox>("Results");}}
        void WireQuick()
        {
            Scope.ItemsSource=Sources;
            Scope.SelectedIndex=0;
            Scope.SelectionChanged+=delegate {Status(QuickHint);Filter();};
            Field("Query").TextChanged+=delegate {Status(QuickHint);Filter();};
            Field("Query").PreviewKeyDown+=(s,e)=>{
                if(Keyboard.Modifiers!=ModifierKeys.None || Results.Items.Count==0)return;
                if(e.Key==Key.Enter){e.Handled=true;OpenSelected();}
                else if(e.Key==Key.Up || e.Key==Key.Down)
                {
                    e.Handled=true;
                    SelectResult((Results.SelectedIndex+(e.Key==Key.Down?1:-1)+Results.Items.Count)%Results.Items.Count);
                }
            };
            Results.SelectionChanged+=delegate {
                var row=Results.SelectedItem as LaunchRow;
                Btn("Open").IsEnabled=row!=null;
                Btn("Open").ToolTip=row==null?null:row.Detail;
                Show("Remove",row!=null && row.Source==Sources[1]);
            };
            Results.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;OpenSelected();}
            };
            Results.MouseDoubleClick+=(s,e)=>{
                var item=ItemsControl.ContainerFromElement(Results,e.OriginalSource as DependencyObject) as ListBoxItem;
                if(e.ChangedButton==MouseButton.Left && item!=null && item.IsSelected){e.Handled=true;OpenSelected();}
            };
            Click("Clear",delegate {Field("Query").Clear();Field("Query").Focus();});
            Click("AddSite",()=>Navigate("sites"));
            Click("Open",OpenSelected);
            Click("Remove",()=>Try(RemoveSelected));
            Click("LoadMenu",LoadMenu);
            Part<CheckBox>("Hotkey").Click+=delegate {ToggleShortcut();};
        }
        void Navigate(string id)
        {
            Owner.Pages.OfType<EfficiencyPage>().Single().OpenById(id);
        }
        void ToggleShortcut()
        {
            if(IsOn("Hotkey"))
            {
                if(shortcut==null)
                    shortcut=new LaunchShortcut(PresentationSource.FromVisual(Owner) as HwndSource,()=>Navigate("launch"),
                        ZeroLens.Win.RegisterHotKey,ZeroLens.Win.UnregisterHotKey);
                if(!shortcut.Start())
                {
                    Part<CheckBox>("Hotkey").IsChecked=false;
                    Status("Ctrl + Alt + Space 已被占用或无法注册。请关闭冲突的快捷键后再试。",true);
                }
                else Status("按 Ctrl + Alt + Space 唤起快速启动，退出工具箱后失效。");
            }
            else
            {
                if(shortcut!=null)shortcut.Stop();
                Status("已关闭全局快捷键。");
            }
        }
        void SaveLocal(List<LaunchTarget> next)
        {
            LaunchList.Validate(next,true);
            quickFile.Save(new LaunchList { Items=next });
            local=next;
            Rebuild();
        }
        void RemoveSelected()
        {
            var row=Results.SelectedItem as LaunchRow;
            if(row==null || !local.Contains(row.Target))return;
            int old=Results.SelectedIndex;
            SaveLocal(local.Where(x=>x!=row.Target).ToList());
            SelectResult(Math.Min(old,Results.Items.Count-1));
            Status("已从快速启动移除，原文件或文件夹仍然保留。");
        }
        void OpenSelected()
        {
            var row=Results.SelectedItem as LaunchRow;
            if(row==null)return;
            Try(delegate {
                if(row.Navigate!=null){row.Navigate();return;}
                if(row.Site!=null)context.Open(row.Site.Address);
                else row.Target.Open(context,openFile);
                Status("已请求打开「"+row.Name+"」。");
            });
        }
        async void LoadMenu()
        {
            if(loading!=null)return;
            loading=new CancellationTokenSource();
            var cancel=loading.Token;
            Btn("LoadMenu").IsEnabled=false;
            Status("正在读取开始菜单中的快捷方式…");
            try
            {
                var result=await Task.Run(()=>LaunchMenu.Find(new[]{
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)},cancel),cancel);
                if(disposed)return;
                menu=result;
                Rebuild();
                Scope.SelectedIndex=2;
                Field("Query").Clear();
                Btn("LoadMenu").Content="重载开始菜单";
                Status("已载入 "+menu.Count+" 个快捷方式，仅本次运行有效。请只打开可信的项目。");
            }
            catch(Exception ex)
            {
                if(!disposed)Status("读取开始菜单失败。"+Ui.Line(ex.Message),true);
            }
            finally
            {
                loading.Dispose();
                loading=null;
                if(!disposed)Btn("LoadMenu").IsEnabled=true;
            }
        }
        void Rebuild()
        {
            index.Clear();
            index.AddRange(local.Select(x=>LaunchRow.Entry(x,Sources[1])));
            index.AddRange(menu.Select(x=>LaunchRow.Entry(x,Sources[2])));
            foreach(var site in personal)
                index.Add(new LaunchRow {Name=site.Name,Detail=site.Address,Source=Sources[3],Site=site,Icon=LaunchRow.Globe});
            foreach(var tool in EfficiencyPage.Tools.Where(t=>t.Id!="launch"))
                index.Add(new LaunchRow {Name=tool.Name,Detail=tool.Hint,Source=Sources[4],Icon=tool.Icon,
                    Keywords=tool.Keywords,Navigate=()=>Navigate(tool.Id)});
            foreach(var page in Owner.Pages.Where(p=>!(p is EfficiencyPage)))
                index.Add(new LaunchRow {Name=page.Title,Detail=page.Description,Source=Sources[4],Icon=page.Icon,
                    Keywords=page.ToolKey,Navigate=()=>Owner.ShowPage(Owner.Pages.IndexOf(page))});
            foreach(var site in OfficialSites.All)
                index.Add(new LaunchRow {Name=site.Name,Detail=site.Address,Source=Sources[5],Site=site,Icon=LaunchRow.Globe});
            Filter();
        }
        void Filter()
        {
            string query=Field("Query").Text;
            string[] words=query.Split(new[]{' ','\t','　'},StringSplitOptions.RemoveEmptyEntries);
            int scope=Scope.SelectedIndex;
            Show("Clear",query.Length>0);Show("Hint",query.Length==0);
            var rows=index.Where(x=>(scope<=0 || x.Source==Sources[scope]) && x.Matches(words));
            if(words.Length==1)rows=rows.OrderBy(x=>x.Rank(words[0]));
            Results.ItemsSource=rows.ToList();
            SelectResult(0);
            int count=Results.Items.Count;
            Show("Empty",count==0);
            Btn("Open").IsEnabled=count>0;
            Text("Count").Text=count+" 项";
            Text("EmptyTitle").Text=words.Length>0?"没有匹配的项目":"暂无启动项目";
            Text("EmptyHint").Text=words.Length>0?"缩短关键词，或选择全部来源。":
                scope==2?"点击下方的「载入开始菜单」查找程序快捷方式。":
                scope==3?"在「管理网址」中添加你的收藏。":"选择上方按钮，添加本机项目。";
        }
        void SelectResult(int index)
        {
            if(index<0 || index>=Results.Items.Count)return;
            Results.SelectedIndex=index;
            Results.ScrollIntoView(Results.SelectedItem);
        }
        public override void Dispose()
        {
            disposed=true;
            if(loading!=null)loading.Cancel();
            if(shortcut!=null)shortcut.Dispose();
            base.Dispose();
        }
    }
}
