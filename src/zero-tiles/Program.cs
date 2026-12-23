using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Zero.Tiles
{
    internal sealed partial class Board : ToolPage
    {
        readonly Grid root;
        readonly History history=new History();
        readonly List<Item> picked=new List<Item>();
        List<Item> choices=new List<Item>();
        readonly Native desktop;
        readonly Pattern[] layouts={ Pattern.Center,Pattern.Center,Pattern.Across,Pattern.LeadLeft,Pattern.Quad };
        readonly int[] ratios={50,74,50,60,50};
        Pattern mode;
        bool busy, demo, loading;
        internal T Part<T>(string name) where T:FrameworkElement { return (T)root.FindName(name); }
        int Gap { get { return (int)Part<Slider>("Gap").Value; } }
        int Share { get { return (int)Part<Slider>("Share").Value; } }
        Screen SelectedScreen { get { return Part<ComboBox>("Displays").SelectedItem as Screen; } }

        public override bool Writing { get { return busy; } }
        public override string ExitNotice
        {
            get { return history.Count==0 ? "" : "当前排布会保留，退出后将丢失 "+history.Count+" 组位置记录。"; }
        }
        public override string Help
        {
            get { return "先用示例调整比例和间距。点击「读取窗口」才会在本机列出可用窗口的标题。请先还原已最小化的窗口。如果列表有变，点「刷新列表」。\n\n"
                +"按顺序选 1 到 4 个窗口。再点一次可取消。点击预览中的区域，可与 1 号互换。选好屏幕与布局再执行。实际尺寸受各程序最小尺寸、边框与缩放限制。\n\n"
                +"程序会调整所选窗口的大小与位置并尝试让它们显示在前面。关闭、最小化、手动移动过的窗口可能无法恢复。改变屏幕配置会暂停恢复。恢复不还原窗口层叠顺序、系统贴靠组或程序内部状态。\n\n"
                +"本次打开期间最多保留 12 组位置记录，每次恢复消费一组。退出后不留记录。分屏台不保存标题、不截屏、不联网。F1 查看说明，Esc 清空搜索。"; }
        }

        internal Board() : base("Tiles","窗口分屏","把 1 至 4 个窗口排到同一屏幕，支持恢复原位置。",
            "M3,3 H21 V21 H3 Z M11,3 V21 M11,12 H21")
        {
            root=View;
#if TEST
            desktop=new Native(new IntPtr[0]);
#else
            desktop=new Native();
#endif
            Part<TextBox>("Filter").TextChanged+=delegate {
                if(loading) return;
                ListRows();
                Part<ScrollViewer>("Scroller").ScrollToTop();
            };
            Part<ComboBox>("Displays").SelectionChanged+=delegate { if(!loading) Preview(true); };
            Part<Canvas>("Canvas").SizeChanged+=delegate { Preview(false); };
            Part<Slider>("Gap").ValueChanged+=delegate { Preview(true); };
            Part<Slider>("Share").ValueChanged+=delegate {
                if(!loading && picked.Count>0) ratios[picked.Count]=Share;
                Preview(true);
            };
            Btn("Clear").Click+=delegate { picked.Clear(); Rebuild(true); };
            Btn("Demo").Click+=delegate { Demo(); };
            Btn("Read").Click+=delegate { Read(); };
            Btn("Undo").Click+=delegate { Execute(true); };
            Btn("Apply").Click+=delegate { if(demo) Read(); else Execute(false); };
            root.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
                if (!busy && e.Key==System.Windows.Input.Key.Escape) { e.Handled=true; Part<TextBox>("Filter").Clear(); }
            };
            Demo();
        }
        void Demo()
        {
            var titles=new[]{"旅行计划 · 周末小岛","地图与路线","备忘清单","音乐播放器","照片整理","收件箱"};
            var items=titles.Select((t,i)=>new Item { Title=t, Frame=new Box(0,0,1100-i*43,730-i*29) }).ToList();
            var area=new Box(0,0,1920,1040);
            SetInventory(new Inventory { Windows=items, Screens=new List<Screen>{
                new Screen { Work=area,Full=new Box(0,0,1920,1080),Device="demo",Primary=true,Number=1 } } },true);
        }
        internal void SetInventory(Inventory data,bool example)
        {
            loading=true;
            string previous=SelectedScreen==null ? "" : SelectedScreen.Device;
            var kept=picked.Select(x=>x.Key).ToList();
            bool preserve=!demo && !example;
            demo=example;
            choices=data.Windows;
            picked.Clear();
            if (example) picked.AddRange(choices.Take(3));
            else if(preserve)
                foreach(var key in kept)
                {
                    var found=choices.FirstOrDefault(item=>item.Key.Equals(key));
                    if(found!=null) picked.Add(found);
                }
            var displays=Part<ComboBox>("Displays");
            displays.ItemsSource=data.Screens;
            displays.SelectedItem=data.Screens.FirstOrDefault(s=>s.Device==previous)??data.Screens.FirstOrDefault();
            Part<TextBox>("Filter").Clear();
            Text("Mode").Text=demo?"示例":"本机";
            Btn("Read").Content=demo?"读取窗口":"刷新列表";
            Btn("Demo").Visibility=demo ? Visibility.Collapsed : Visibility.Visible;
            Text("Privacy").Text=demo ? "仅展示示例。点「读取窗口」后，在本机列出可用窗口标题。" :
                "只列出可调整大小的普通窗口。标题只留在内存里。";
            Part<ScrollViewer>("Scroller").ScrollToTop();
            loading=false;
            Rebuild(!preserve || picked.Count!=kept.Count);
        }
        void SetBusy(bool on,string message)
        {
            busy=on;
            root.IsEnabled=!on;
            if(on) Note(message,false);
        }
        static T InPixels<T>(Func<T> work)
        {
            using(new PhysicalPixels()) return work();
        }
        async void Read()
        {
            if(busy) return;
            SetBusy(true,"正在读取本机窗口…");
            try
            {
                var data=await Task.Run(()=>InPixels(desktop.List));
                SetBusy(false,"");
                SetInventory(data,false);
            }
            catch(Exception) { Note("读取失败。请使用较新版本的 Windows 10 或 11，再尝试刷新。",true); }
            finally { SetBusy(false,""); }
        }
        async void Execute(bool undo)
        {
            if(busy || demo || (!undo && (picked.Count==0 || SelectedScreen==null))) return;
            var keys=picked.Select(p=>p.Key).ToList();
            var screen=SelectedScreen;
            int gap=Gap,share=Share;
            var pattern=mode;
            bool minimize=Part<CheckBox>("Minimize").IsChecked==true;
            SetBusy(true,undo ? "正在恢复上一组位置…" : "正在调整并核对窗口位置…");
            try
            {
                var status=await Task.Run(()=>InPixels(()=>undo ? history.Undo(desktop) :
                    history.Arrange(desktop,screen,keys,pattern,gap,share)));
                SetBusy(false,"");
                foreach(var item in choices)
                {
                    State current;
                    if (status.Observed.TryGetValue(item.Key,out current))
                    {
                        item.Frame=current.Visible;
                        item.Zoomed=current.Zoomed;
                    }
                }
                ListRows();
                Preview(false);
                Note(status.Describe(undo),!status.All);
                if(!undo && status.All && minimize && Owner!=null) Owner.WindowState=WindowState.Minimized;
            }
            catch(Exception) { Note("操作未能完成，请核对窗口现状并刷新列表。",true); }
            finally { SetBusy(false,""); }
        }
    }
}
