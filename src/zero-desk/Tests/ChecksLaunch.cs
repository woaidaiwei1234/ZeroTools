using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Zero
{
    internal static partial class Tests
    {
        static Grid LaunchView(Desk desk,string id)
        {
            var page=desk.Pages.OfType<EfficiencyPage>().Single();
            var tool=EfficiencyPage.Tools.SingleOrDefault(x=>x.Id==id);
            Check(tool!=null,"desktop workspace available: "+id);
            desk.ShowPage(desk.Pages.IndexOf(page));
            page.OpenTool(tool);
            Dispatch();
            return (Grid)page.Get<ContentControl>("Workbench").Content;
        }
        static void CheckLaunchTargets(string folder)
        {
            string root=Path.Combine(folder,"synthetic-launch");
            Directory.CreateDirectory(root);
            string file=Path.Combine(root,"测试 & 备注.txt");
            File.WriteAllText(file,"demo");
            var item=LaunchTarget.Local(file,false);
            var directory=LaunchTarget.Local(root,true);
            var opened=new List<string>();
            var browser=new FavoriteContext(root,opened.Add);
            RequireFailure(()=>LaunchTarget.Local("tool.exe -arg",false),"no relative paths or command lines");
            RequireFailure(()=>LaunchTarget.Local(@"\\server\share\unknown.exe",false),"reject UNC before filesystem access");
            RequireFailure(()=>LaunchTarget.Local(file+" /new",false),"no arguments appended to a chosen local file");
            RequireFailure(()=>LaunchTarget.Web("javascript:alert(0)"),"group URL requires HTTP(S)");
            var quick=new DeskFile<LaunchList>(root,"launch.json");
            var items=quick.Load();
            items.Items.Add(item);items.Items.Add(directory);
            quick.Save(items);
            var again=new DeskFile<LaunchList>(root,"launch.json").Load();
            Check(again.Items.Count==2 && again.Items[0].Address==file && again.Items[1].Address==root,
                "local file and folder survive restart separately");
            again.Items[0].Open(browser,opened.Add);
            Check(opened.SequenceEqual(new[]{file}),"local target passes exactly one chosen path to the opener");
            File.Delete(file);
            Directory.CreateDirectory(file);
            RequireFailure(()=>item.Open(browser,opened.Add),"file replaced with folder is never opened");
            Directory.Delete(file);
            var group=new LaunchGroup {Name="示例桌面",Items=new List<LaunchTarget>{
                item,LaunchTarget.Web("example.org/1"),directory,LaunchTarget.Web("example.org/2")}};
            var reports=group.Run(browser,delegate {throw new IOException("example refusal");});
            Check(reports.Count==4 && reports[0].Length>0 && reports[1]=="" && reports[2].Length>0 && reports[3]=="" &&
                opened.SequenceEqual(new[]{file,"https://example.org/1","https://example.org/2"}),
                "missing paths and shell failures do not block later work items");
            string sub=Path.Combine(root,"programs");
            Directory.CreateDirectory(sub);
            File.WriteAllText(Path.Combine(sub,"示例程序.lnk"),"example");
            File.WriteAllText(Path.Combine(sub,"忽略.url"),"example");
            var starts=LaunchMenu.Find(new[]{sub,sub});
            Check(starts.Count==1 && starts[0].Address==Path.Combine(sub,"示例程序.lnk") && opened.Count==3,
                "explicit menu scan lists only unique shortcuts and opens none");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
        static extern IntPtr SendLaunchMessage(IntPtr handle,uint message,IntPtr id,IntPtr data);
        static void CheckMinimizedLaunch(Desk desk)
        {
            var source=(System.Windows.Interop.HwndSource)PresentationSource.FromVisual(desk);
            var page=desk.Pages.OfType<EfficiencyPage>().Single();
            int shortcutId=0;
            using(var key=new LaunchShortcut(source,()=>page.OpenById("launch"),
                delegate(IntPtr handle,int id,uint flags,uint vk){shortcutId=id;return true;},delegate {return true;}))
            {
                try
                {
                    Check(desk.Testing && key.Start(),"temporary shortcut active on test host only");
                    desk.OpenSheet(true);
                    desk.WindowState=WindowState.Minimized;
                    Dispatch();
                    SendLaunchMessage(source.Handle,0x0312,new IntPtr(shortcutId+1),new IntPtr(0x200003));
                    Check(desk.WindowState==WindowState.Minimized,"unrelated hotkeys leave minimized toolbox untouched");
                    SendLaunchMessage(source.Handle,0x0312,new IntPtr(shortcutId),new IntPtr(0x200003));
                    Dispatch();
                    var view=page.Get<ContentControl>("Workbench").Content as Grid;
                    Check(desk.WindowState==WindowState.Normal && desk.Current==page && view!=null &&
                        view.FindName("Results") is ListBox && desk.Part<Grid>("Overlay").Visibility==Visibility.Collapsed,
                        "synthetic shortcut restores the minimized toolbox into quick launch and dismisses command palette");
                }
                finally {desk.WindowState=WindowState.Normal;}
            }
        }

        static void CheckLaunchHotkey(Desk desk)
        {
            var source=(System.Windows.Interop.HwndSource)PresentationSource.FromVisual(desk);
            var registrations=new List<int>();
            var releases=new List<int>();
            using(var key=new LaunchShortcut(source,delegate {},
                delegate(IntPtr host,int id,uint flags,uint keyCode)
                {
                    Check(host==source.Handle && flags==0x4003 && keyCode==0x20,
                        "temporary hotkey uses Ctrl+Alt+Space without auto-repeat");
                    registrations.Add(id);
                    return registrations.Count>1;
                },
                delegate(IntPtr host,int id){releases.Add(id);return true;}))
            {
                Check(!key.Enabled && registrations.Count==0,"opening launcher does not register a hotkey");
                Check(!key.Start() && !key.Enabled && releases.Count==0,"hotkey conflict stays off");
                Check(key.Start() && key.Enabled && key.Start() && registrations.Count==2,"enabled hotkey registered once");
                key.Stop();
                Check(!key.Enabled && releases.SequenceEqual(registrations.Skip(1)),"manual stop releases the right registration");
                key.Start();
            }
            Check(releases.SequenceEqual(registrations.Skip(1)),"disposing an active shortcut unregisters it");
        }

        static void CheckManagedWindows()
        {
            using(var test=new System.Windows.Forms.Form {Text="示例窗口 A"})
            using(var second=new System.Windows.Forms.Form {Text="示例窗口 B"})
            using(var changes=new ManagedWindowSession())
            {
                var first=new ManagedWindowTarget(test.Handle,"示例","示例窗口 A");
                var other=new ManagedWindowTarget(second.Handle,"示例","示例窗口 B");
                var before=ZeroLens.Win.Bounds(test.Handle);
                var untouched=ZeroLens.Win.Bounds(second.Handle);
                Check(!test.Visible && !second.Visible && first.Alive && other.Alive,"window fixture starts hidden");
                test.Text="标题已更换";
                RequireFailure(()=>changes.Pin(first,true),"changed title requires a fresh explicit selection");
                test.Text="示例窗口 A";
                changes.Pin(first,true);
                Check(first.Pinned && !other.Pinned,"only the selected private fixture is pinned");
                changes.Fade(first,70);
                Check(first.Opacity==70,"opacity applied to the selected hidden window");
                RequireFailure(()=>changes.Fade(first,0),"never hide a window with zero opacity");
                changes.Snap(first,false);
                var left=ZeroLens.Win.Bounds(test.Handle);
                changes.Snap(first,true);
                var right=ZeroLens.Win.Bounds(test.Handle);
                Check(left.Right==right.Left && left.Height==right.Height && left.Width>0 &&
                    ZeroLens.Win.Bounds(second.Handle)==untouched && !test.Visible && !second.Visible,
                    "half-screen placements share one edge and never show or move another hidden fixture");
                changes.Restore(first);
                Check(!first.Pinned && first.Opacity==100 && ZeroLens.Win.Bounds(test.Handle)==before && !test.Visible,
                    "restore returns the first rectangle and styles");
                ManagedWindowNative.Layer(second.Handle,true);
                ManagedWindowNative.Pin(second.Handle,true);
                Check(ManagedWindowNative.SetLayeredWindowAttributes(second.Handle,7,153,3),"layered fixture prepared");
                changes.Fade(other,80);
                changes.Fade(other,95);
                changes.Pin(other,false);
                ManagedWindowNative.Layer(second.Handle,false);
                changes.Restore(other);
                uint color,mode;
                byte alpha;
                Check(other.Pinned && ManagedWindowNative.GetLayeredWindowAttributes(second.Handle,out color,out alpha,out mode) &&
                    color==7 && mode==3 && alpha==153,"restore preserves an existing topmost flag and layered color key");
                changes.Pin(first,true);
                changes.Dispose();
                Check(!first.Pinned,"session cleanup returns adjusted windows to their prior state");
                second.Dispose();
                Check(!other.Alive,"destroyed handle detected");
                using(var next=new ManagedWindowSession())
                    RequireFailure(()=>next.Pin(other,true),"stale window cannot be targeted");
            }
        }

        static void CheckWindowActions(Desk desk)
        {
            int reads=0;
            using(var a=new System.Windows.Forms.Form {Text="示例文件"})
            using(var b=new System.Windows.Forms.Form {Text="工作记录"})
            using(var pane=new ManagedWindowPane(desk,delegate {
                reads++;
                return new List<ManagedWindowTarget> {
                    new ManagedWindowTarget(a.Handle,"文档编辑器","示例文件"),
                    new ManagedWindowTarget(b.Handle,"便笺","工作记录")
                };
            }))
            {
                var host=((EfficiencyPage)desk.Current).Get<ContentControl>("Workbench");
                var previous=host.Content;
                try
                {
                    host.Content=pane.View;
                    pane.Enter("windows");
                    var table=Control<DataGrid>(pane.View,"Windows");
                    var pin=Control<Button>(pane.View,"Pin");
                    Check(reads==0,"entering window workspace never enumerates the desktop");
                    Click(Control<Button>(pane.View,"Refresh"));
                    Check(reads==1 && table.Items.Count==2 && !pin.IsEnabled,"refresh lists fixtures without automatic selection");
                    table.SelectedIndex=0;
                    Click(pin);
                    Check(((ManagedWindowTarget)table.SelectedItem).Pinned,"window action applies to explicit selection");
                    Control<Slider>(pane.View,"Opacity").Value=65;
                    Click(Control<Button>(pane.View,"Apply"));
                    Check(((ManagedWindowTarget)table.SelectedItem).Opacity==65,"manual apply adjusts selected window");
                    desk.Appearance(true,false);
                    Capture(desk,"launch-windows-night",870,548);
                    desk.Appearance(false,false);
                    pane.Leave();
                    pane.Enter("windows");
                    Check(reads==1 && table.Items.Count==0 && !pin.IsEnabled,"leaving the manager releases the visible list without losing tracked changes");
                    Click(Control<Button>(pane.View,"Refresh"));
                    table.SelectedIndex=0;
                    Click(Control<Button>(pane.View,"Restore"));
                    Control<TextBox>(pane.View,"Query").Text="记录";
                    Check(reads==2 && table.Items.Count==1 && !pin.IsEnabled && !a.Visible && !b.Visible,
                        "local filter clears selection without requesting a new enumeration");
                }
                finally { host.Content=previous; }
            }
        }

        static void CheckOrbActions(Desk desk)
        {
            DragonOrbWindow orb=null;
            var page=desk.Pages.OfType<EfficiencyPage>().Single();
            var host=page.Get<ContentControl>("Workbench");
            using(var pane=new DragonOrbPane(desk,window=>{
                orb=window;
                orb.Left=orb.Top=-26000;
                orb.Opacity=0;
                orb.Menu.StaysOpen=true;
                orb.Menu.Child.Opacity=0;
                orb.Show();
            }))
            try
            {
                host.Content=pane.View;
                var toggle=Control<Button>(pane.View,"Toggle");
                Check(orb==null && !Application.Current.Windows.OfType<DragonOrbWindow>().Any(),"orb pane starts disabled");
                Click(toggle);
                Dispatch();
                Check(orb.Topmost && !orb.ShowActivated && orb.Owner==null && !orb.ShowInTaskbar &&
                    !orb.Menu.IsOpen && host.Content==pane.View,"orb is independent of a minimized owner and performs no action at startup");
                Capture(desk,"launch-orb-active",870,548);
                desk.WindowState=WindowState.Minimized;
                Dispatch();
                var hwnd=new System.Windows.Interop.WindowInteropHelper(orb).Handle;
                Check(desk.WindowState==WindowState.Minimized && orb.IsVisible && ZeroLens.Win.IsWindowVisible(hwnd) &&
                    !ZeroLens.Win.IsIconic(hwnd),"orb remains a visible normal window while its toolbox is minimized");
                Click(orb.Face);
                Dispatch();
                Check(orb.Menu.IsOpen && host.Content==pane.View,"single face click opens a menu only");
                var tool=RowActions(orb.Menu.Child).Single(b=>b.Tag as string=="launch");
                Click(tool);
                Dispatch();
                Check(!orb.Menu.IsOpen && desk.WindowState==WindowState.Normal &&
                    ((Grid)host.Content).FindName("Results") is ListBox,"orb menu opens quick launch and restores the minimized host");
                desk.WindowState=WindowState.Minimized;
                Dispatch();
                Click(orb.Face);
                Dispatch();
                Click(RowActions(orb.Menu.Child).Single(b=>b.Tag as string=="home"));
                Check(!orb.Menu.IsOpen && desk.WindowState==WindowState.Normal,"orb can return to the main window");
                Click(orb.Face);
                Dispatch();
                Click(RowActions(orb.Menu.Child).Single(b=>b.Tag as string=="close"));
                Check(!orb.IsVisible && !orb.Menu.IsOpen,"close action releases the menu and orb");
                Click(toggle);
                pane.Leave();
                Check(orb.IsVisible,"orb stays available when navigating away from settings");
            }
            finally {desk.WindowState=WindowState.Normal;}
            Check(!Application.Current.Windows.OfType<DragonOrbWindow>().Any(),"no floating orb remains after closing");
        }

        static void CheckLocalLauncher(Desk desk,string folder)
        {
            string root=Path.Combine(folder,"launcher-ui");
            Directory.CreateDirectory(root);
            string path=Path.Combine(root,"模拟 资料 & 计划.txt");
            File.WriteAllText(path,"example");
            var calls=new List<string>();
            var context=new FavoriteContext(root,delegate {throw new Exception("unexpected URL");});
            using(var pane=new LaunchPane(desk,context,root,false,calls.Add))
            {
                pane.Enter("launch");
                var target=LaunchTarget.Local(path,false);
                pane.AddLocalTargets(new[]{target,target,LaunchTarget.Local(root,true)});
                var list=Control<ListBox>(pane.View,"Results");
                Check(list.Items.Count==2 && calls.Count==0,"local picker deduplicates explicit targets without opening them");
                Control<TextBox>(pane.View,"Query").Text="模拟 计划";
                Check(list.Items.Count==1 && calls.Count==0,"local keywords match without starting a process");
                Click(Control<Button>(pane.View,"Open"));
                Check(calls.SequenceEqual(new[]{path}),"launcher opens exactly the selected synthetic file");
                Click(Control<Button>(pane.View,"Remove"));
                Check(list.Items.Count==0 && File.ReadAllText(path)=="example","removing local shortcut leaves original intact");
            }
            var after=new DeskFile<LaunchList>(root,"launch.json").Load();
            Check(after.Items.Single().Address==root,"local removal survives an independent load");
            RequireFailure(()=>LaunchMenu.Find(new[]{root},new System.Threading.CancellationToken(true)),
                "menu scan can be cancelled at exit before enumerating a directory");
        }

        static void CheckLaunch(Desk desk,string folder)
        {
            var page=desk.Pages.OfType<EfficiencyPage>().Single();
            var host=page.Get<ContentControl>("Workbench");
            var opened=new List<string>();
            CheckLaunchHotkey(desk);
            CheckLaunchTargets(folder);
            CheckLocalLauncher(desk,folder);
            CheckManagedWindows();
            string root=Path.Combine(folder,"launch-sites");
            var sites=new FavoriteStore(root,false);
            sites.Load();
            sites.Save(null,Favorite.Site("示例资料库","example.org/A?x=1&y=2","学习","小龙课堂"));
            var context=new FavoriteContext(root,opened.Add);
            // Keep every activation behind a local recorder even when the host
            // has already cached a workspace with its own favorite context.
            using(var quick=new LaunchPane(desk,context,root,false,opened.Add))
            using(var work=new LaunchPane(desk,context,root,true,opened.Add))
            try
            {
                var available=Control<ListBox>(LaunchView(desk,"launch"),"Results");
                Check(available.Items.OfType<LaunchRow>().Count(x=>x.Site!=null && x.Site.Region!="")==640,
                    "integrated launcher exposes the entire official directory");
                var view=quick.View;
                host.Content=view;quick.Enter("launch");Dispatch();
                var query=Control<TextBox>(view,"Query");
                var list=Control<ListBox>(view,"Results");
                query.Text="nonexistent.exe /target";
                Check(list.Items.Count==0 && !Control<Button>(view,"Open").IsEnabled && opened.Count==0,
                    "unmatched command-like text is never executable");
                query.Text="油管";
                Check(list.Items.Count>0 && opened.Count==0,"search includes official directory aliases without launching");
                query.Text="小龙课堂";
                Check(list.Items.Count==1 && opened.Count==0,"personal favorites searchable by notes");
                Click(Control<Button>(view,"Open"));
                Check(opened.SequenceEqual(new[]{"https://example.org/A?x=1&y=2"}),"only the selected saved URL reaches the browser callback");
                query.Text="地图与路线";
                Check(list.Items.Count>=1 && opened.Count==1,"catalog workspace can be found without opening it");
                query.Clear();
                Capture(desk,"launch-compact",870,548);
                desk.Appearance(true,false);
                Capture(desk,"launch-night",1100,710);
                desk.Appearance(false,false);
                Check(Control<Button>(LaunchView(desk,"work"),"New").IsEnabled,"integrated work view can create groups");
                view=work.View;
                host.Content=view;work.Enter("work");Dispatch();
                Click(Control<Button>(view,"New"));
                Control<TextBox>(view,"GroupName").Text="资料整理";
                var address=Control<TextBox>(view,"Address");
                address.Text="file:///C:/fake.exe";
                Click(Control<Button>(view,"AddUrl"));
                Check(Control<ListBox>(view,"Members").Items.Count==0,"work editor refuses file URIs");
                address.Text="example.org/reading";
                Click(Control<Button>(view,"AddUrl"));
                address.Text="https://example.net/studio";
                Click(Control<Button>(view,"AddUrl"));
                Capture(desk,"launch-work-editor",870,548);
                Click(Control<Button>(view,"Save"));
                Check(Control<ListBox>(view,"Members").Items.Count==2 && opened.Count==1,
                    "saving a group does not run its members");
                Capture(desk,"launch-work",870,548);
                Click(Control<Button>(view,"Run"));
                Check(opened.Skip(1).SequenceEqual(new[]{"https://example.org/reading","https://example.net/studio"}),
                    "group opens its displayed members in order");
                var concurrent=new DeskFile<LaunchGroups>(root,"work.json");
                var latest=concurrent.Load();
                Check(latest.Groups.Single().Name=="资料整理" && latest.Groups[0].Items.Count==2,"workspaces survive a fresh store instance");
                Click(Control<Button>(view,"Edit"));
                Control<TextBox>(view,"GroupName").Text="本次修改";
                latest.Groups[0].Name="另一个窗口";
                concurrent.Save(latest);
                Click(Control<Button>(view,"Save"));
                Check(Control<FrameworkElement>(view,"Editor").IsVisible && concurrent.Load().Groups[0].Name=="另一个窗口",
                    "stale work editor cannot overwrite an independent update");
                Click(Control<Button>(view,"Cancel"));
                Click(Control<Button>(view,"Edit"));
                Check(Control<TextBox>(view,"GroupName").Text=="另一个窗口","leaving stale edit reloads updated workspace");
                Control<ListBox>(view,"Members").SelectedIndex=0;
                Click(Control<Button>(view,"Remove"));
                Click(Control<Button>(view,"Save"));
                Check(concurrent.Load().Groups[0].Items.Single().Address=="https://example.net/studio",
                    "removing a work item persists only the remaining target");
                latest=concurrent.Load();
                latest.Groups[0].Items.Insert(0,new LaunchTarget {Kind="file",Address=Path.Combine(root,"已移动.txt")});
                concurrent.Save(latest);
                work.Enter("work");
                Click(Control<Button>(view,"Run"));
                var outcome=Control<ListBox>(view,"Members").Items.OfType<LaunchRow>().ToList();
                Check(outcome[0].Failed && !outcome[1].Failed && opened.Count==4 && opened.Last()=="https://example.net/studio",
                    "a work group reports its failed target and still submits later URLs");
                view=LaunchView(desk,"windows");
                Check(Control<DataGrid>(view,"Windows").Items.Count==0 && !Control<Button>(view,"Pin").IsEnabled,
                    "window management starts empty until refresh and selection");
                Capture(desk,"launch-windows",870,548);
                CheckWindowActions(desk);
                view=LaunchView(desk,"orb");
                Check(Control<Image>(view,"Portrait").Source!=null,"orb preview uses local dragon art");
                Capture(desk,"launch-orb",870,548);
                desk.Appearance(true,false);
                Capture(desk,"launch-orb-night",1120,700);
                desk.Appearance(false,false);
                CheckOrbActions(desk);
                CheckMinimizedLaunch(desk);
            }
            finally { page.Home(); }
        }
    }
}
