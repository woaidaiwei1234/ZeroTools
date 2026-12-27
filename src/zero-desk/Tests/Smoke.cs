using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Shell;

// Load each shipping executable in a fresh process. No TEST conditional code
// is compiled into those assemblies. All UI stays off-screen and silent.
internal static class Smoke
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    static object Field(object o,string name)
    {
        return o.GetType().GetField(name,Any).GetValue(o);
    }
    static void Demand(bool yes,string description)
    {
        if (!yes) throw new Exception(description);
    }
    static async Task Until(Func<bool> ready, string label)
    {
        var timer=Stopwatch.StartNew();
        while (!ready())
        {
            if (timer.Elapsed.TotalSeconds>10) throw new Exception(label);
            await Task.Delay(75);
        }
    }
    static void Click(FrameworkElement root,string id)
    {
        var button=(Button)root.FindName(id);
        Demand(button.IsEnabled,"unavailable "+id);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static async Task<FrameworkElement> OpenEfficiency(Grid shell,FrameworkElement view,string term)
    {
        Click(shell,"Find");
        var input=(TextBox)shell.FindName("Query");
        input.Text=term;
        var hits=(StackPanel)shell.FindName("Matches");
        Demand(hits.Children.Count>0,"no command hit for "+term);
        ((Button)hits.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(60);
        var content=(FrameworkElement)((ContentControl)view.FindName("Workbench")).Content;
        Demand(content!=null && content.IsVisible && !input.IsVisible,"open efficiency workspace "+term);
        return content;
    }
    static async Task ExerciseFavorites(Grid shell,FrameworkElement view,object page,string folder)
    {
        // Test the packaged XAML and event handlers without reading a user's library
        // or starting a real browser. Only use this smoke run's unique test directory.
        int visits=0;
        string url=null;
        Action<string> open=delegate(string address){ visits++;url=address; };
        var context=page.GetType().GetField("Favorites",Any);
        context.SetValue(page,Activator.CreateInstance(context.FieldType,Any,null,new object[]{folder,open},null));
        var sites=await OpenEfficiency(shell,view,"网址");
        var directory=(ListBox)sites.FindName("Entries");
        int total=directory.Items.Count;
        Demand(total>=500,"domestic and international websites in the suite");
        Click(sites,"International");
        ((ComboBox)sites.FindName("GroupFilter")).SelectedItem="视频直播";
        ((TextBox)sites.FindName("Query")).Text="油管";
        Demand(directory.Items.Count==1 && directory.Items[0].ToString().Contains("www.youtube.com/"),
            "international official site by Chinese alias");
        Click(sites,"Domestic");
        Demand(directory.Items.Count==0,"domestic filter excludes overseas video sites");
        Click(sites,"ResetFilters");
        Demand(directory.Items.Count==total,"reset all directory filters");
        Click(sites,"New");
        ((TextBox)sites.FindName("NameField")).Text="示例站";
        ((TextBox)sites.FindName("Address")).Text="example.org";
        Click(sites,"Save");
        Demand(((ListBox)sites.FindName("Entries")).Items.Count==1 &&
            File.ReadAllText(Path.Combine(folder,"sites.tsv")).Contains("https://example.org/"),"save a personal website");
        var maps=await OpenEfficiency(shell,view,"地图");
        Click(maps,"New");
        ((TextBox)maps.FindName("NameField")).Text="出发站";
        ((TextBox)maps.FindName("Address")).Text="北京站";
        ((TextBox)maps.FindName("Memo")).Text="本机备注";
        Click(maps,"Save");
        ((TextBox)maps.FindName("Query")).Text="备注";
        Demand(((ListBox)maps.FindName("Entries")).Items.Count==1 &&
            File.ReadAllText(Path.Combine(folder,"places.tsv")).Contains("本机备注"),"save and search a place");
        ((TextBox)maps.FindName("From")).Text="北京站";
        ((TextBox)maps.FindName("To")).Text="北京南站";
        Demand(visits==0,"no implicit browser requests");
        Click(maps,"Route");
        Demand(visits==1 && Uri.UnescapeDataString(url).StartsWith(
            "https://api.map.baidu.com/direction?origin=北京站&destination=北京南站&mode=driving&"),"named route");
        ((ComboBox)maps.FindName("Provider")).SelectedIndex=1;
        Demand(!((Button)maps.FindName("Route")).IsEnabled,"no text-only Amap routing");
        ((TextBox)maps.FindName("Query")).Text="测试站 A+B & #2?/100% 西门";
        Click(maps,"Lookup");
        Demand(visits==2 && Uri.UnescapeDataString(url)==
            "https://www.amap.com/search?query=测试站 A+B & #2?/100% 西门&src=ZeroTools&callnative=0","Amap reserved characters");
    }
    static async Task ExerciseDesktop(Grid shell,FrameworkElement view,object page,string folder)
    {
        page.GetType().GetField("DataRoot",Any).SetValue(page,folder);
        var launch=await OpenEfficiency(shell,view,"快速启动");
        ((TextBox)launch.FindName("Query")).Text="示例站";
        Demand(((ListBox)launch.FindName("Results")).Items.Count==1 && ((CheckBox)launch.FindName("Hotkey")).IsChecked==false,
            "the launcher searches the isolated personal library without a global registration");
        var work=await OpenEfficiency(shell,view,"一键工作模式");
        Demand(((ComboBox)work.FindName("Groups")).Items.Count==0,"empty work groups do not launch anything");
        var windows=await OpenEfficiency(shell,view,"窗口管理");
        Demand(((DataGrid)windows.FindName("Windows")).Items.Count==0,"window list waits for refresh");
        var games=await OpenEfficiency(shell,view,"游戏助手");
        Demand(games.FindName("Backup")!=null && !File.Exists(Path.Combine(folder,"games.json")),"game helper does not auto-scan or save");
        var orb=await OpenEfficiency(shell,view,"龙娘悬浮球");
        Demand(((Image)orb.FindName("Portrait")).Source!=null,"orb preview uses the embedded art");
        var notes=await OpenEfficiency(shell,view,"桌面便签");
        ((TextBox)notes.FindName("Body")).Text="行前准备 · 示例";
        Click(notes,"Save");
        Demand(((ListBox)notes.FindName("Rows")).Items.Count==1 && File.Exists(Path.Combine(folder,"notes.json")),
            "shipping assembly saves a local note to the injected profile");
        Click(notes,"ToggleDone");Click(notes,"Reload");
        Demand(((ListBox)notes.FindName("Rows")).Items[0].ToString().Contains("已完成"),"note completion survives reloading");
        var clipboard=await OpenEfficiency(shell,view,"剪贴板历史");
        Demand(((ListBox)clipboard.FindName("Rows")).Items.Count==0 && ((Button)clipboard.FindName("Listen")).Content.ToString()=="开启记录",
            "history starts disabled");
        var qr=await OpenEfficiency(shell,view,"二维码");
        ((TextBox)qr.FindName("Input")).Text="ZeroTools · 本机验证 + 🐉";
        Click(qr,"Generate");
        await Until(()=>((Image)qr.FindName("Code")).Source!=null,"embedded QR generation");
        var studio=await OpenEfficiency(shell,view,"截图增强");
        Demand(((Image)studio.FindName("Photo")).Source==null,"screenshot studio starts empty");
        var pdf=await OpenEfficiency(shell,view,"PDF 工具");
        Demand(!((Button)pdf.FindName("Export")).IsEnabled,"PDF export requires inputs");
        var parcel=await OpenEfficiency(shell,view,"文件中转站");
        Demand(((DataGrid)parcel.FindName("Table")).Items.Count==0,"new file shelf starts empty");
        var organize=await OpenEfficiency(shell,view,"下载整理");
        Demand(!((Button)organize.FindName("MoveFiles")).IsEnabled,"a move needs a preview");
        var transfer=await OpenEfficiency(shell,view,"局域网互传");
        Demand(!((Button)transfer.FindName("Begin")).IsEnabled && ((ComboBox)transfer.FindName("Network")).Items.Count==0 &&
            ((Image)transfer.FindName("Code")).Source==null,"no network collection or session on entry");
        Console.WriteLine("  Desktop workspaces: 13 via command palette, isolated profile, no hooks or sharing");
    }
    static async Task ExerciseEfficiency(Grid shell,FrameworkElement view,object page)
    {
        Demand(((Grid)view.FindName("Catalog")).IsVisible,"catalog is initially visible");
        var words=await OpenEfficiency(shell,view,"去重");
        var original=(TextBox)words.FindName("Input");
        original.Text=new string('a',6100);
        Demand(!((Button)words.FindName("Example")).IsEnabled && ((Button)words.FindName("Clear")).IsEnabled,
            "long input protected before the preview timer");
        original.Text="a\r\nb\r\na";
        Demand(((TextBox)words.FindName("Output")).Text=="a\r\nb","real suite word tools");
        var links=await OpenEfficiency(shell,view,"提取链接");
        original.Text="[A](https://example.org/a)和[B](https://example.org/b)";
        Demand(((TextBox)links.FindName("Output")).Text=="https://example.org/a\r\nhttps://example.org/b",
            "adjacent Markdown destinations in the real application");
        string folder=Path.GetFullPath(Path.Combine("test-output","efficiency-"+Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(folder);
        var a=Path.Combine(folder,"A");
        var b=Path.Combine(folder,"B");
        Directory.CreateDirectory(a);Directory.CreateDirectory(b);
        string file=Path.Combine(a,"sample.txt");
        string other=Path.Combine(b,"sample.txt");
        try
        {
            File.WriteAllBytes(file,new byte[]{97,98,99});
            var hash=await OpenEfficiency(shell,view,"sha256");
            ((TextBox)hash.FindName("Path")).Text=file;
            Click(hash,"Run");
            await Until(()=>((FrameworkElement)hash.FindName("Inputs")).IsEnabled,"hash progress did not finish");
            Demand(((TextBox)hash.FindName("Actual")).Text=="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad","actual hash in suite");
            File.WriteAllBytes(other,new byte[]{97,98,100});
            var folders=await OpenEfficiency(shell,view,"双目录对比");
            ((TextBox)folders.FindName("LeftPath")).Text=a;
            ((TextBox)folders.FindName("RightPath")).Text=b;
            Click(folders,"Run");
            await Until(()=>((FrameworkElement)folders.FindName("Inputs")).IsEnabled,"folder comparison did not finish");
            var table=(DataGrid)folders.FindName("Table");
            Demand(table.Items.Count==1 && table.Items[0].ToString().Contains("SHA-256 不同"),"same size, different bytes");
            Click(folders,"Run");
            Demand(((TextBlock)folders.FindName("Count")).Text.Contains("上次结果") &&
                !((Button)folders.FindName("Copy")).IsEnabled,"recheck never exports unverified rows");
            await Until(()=>((FrameworkElement)folders.FindName("Inputs")).IsEnabled,"folder recheck failed");
            Demand(((Button)folders.FindName("Copy")).IsEnabled,"a fresh comparison permits copying again");
            table.SelectedIndex=0;
            Click(folders,"Inspect");
            await Task.Delay(80);
            var diff=(FrameworkElement)((ContentControl)view.FindName("Workbench")).Content;
            Demand(((TextBox)diff.FindName("LeftText")).Text=="abc" && ((TextBox)diff.FindName("RightText")).Text=="abd" &&
                ((DataGrid)diff.FindName("Table")).Items.Count==1,"open changed files as text");
            var changes=(DataGrid)diff.FindName("Table");
            ((TextBox)diff.FindName("LeftText")).Text="one\u2028before";
            ((TextBox)diff.FindName("RightText")).Text="one\u2028after";
            Click(diff,"Compare");
            changes.SelectedIndex=-1;
            Click(diff,"Previous");
            Demand(changes.SelectedIndex==1 && ((TextBox)diff.FindName("LeftText")).SelectedText=="before",
                "previous from an empty selection highlights the final change");
            await ExerciseFavorites(shell,view,page,folder);
            await ExerciseDesktop(shell,view,page,folder);
        }
        finally
        {
            File.Delete(file);File.Delete(other);
            File.Delete(Path.Combine(folder,"sites.tsv"));File.Delete(Path.Combine(folder,"places.tsv"));
            File.Delete(Path.Combine(folder,"notes.json"));
            Directory.Delete(a);Directory.Delete(b);Directory.Delete(folder);
        }
        var screen=await OpenEfficiency(shell,view,"ocr");
        Demand(((Image)screen.FindName("Photo")).Source==null && !((Button)screen.FindName("Read")).IsEnabled,"idle OCR");
        var hold=(CheckBox)screen.FindName("WaitForEnter");
        Demand(hold.IsVisible && hold.IsChecked==false && hold.IsEnabled,"screen confirmation starts off");
        hold.IsChecked=true;
        Demand(((Image)screen.FindName("Photo")).Source==null,"arming confirmation never samples the screen");
        Click(screen,"Example");Click(screen,"Read");
        await Until(()=>((Button)screen.FindName("Grab")).IsEnabled,"English OCR child did not finish");
        Demand(((TextBox)screen.FindName("OcrText")).Text=="Hello ZeroTools\r\nOffline text sample 2026","actual offline OCR result");
        Demand(hold.IsEnabled && hold.IsChecked==true,"screen confirmation survives an OCR run");
        Click(view,"Back");
        Demand(((Grid)view.FindName("Catalog")).IsVisible,"back to catalog");
    }
    static async Task Exercise(Window window, string[] keys)
    {
        var pages = (IList)Field(window,"Pages");
        var show=window.GetType().GetMethod("ShowPage",Any);
        Demand(pages.Count==keys.Length,"wrong number of tools");
        var frame=(Grid)window.Content;
        var shell=(Grid)frame.Children[0];
        Demand(((FrameworkElement)shell.FindName("Rail")).IsVisible==(keys.Length>1),"correct standalone layout");
        Demand(WindowChrome.GetWindowChrome(window)!=null,"window frame");
        Click(shell,"Reduce");
        Demand(frame.Background is SolidColorBrush,"solid mode");
        Click(shell,"Night");
        Click(shell,"Reduce");
        Demand(frame.Background is ImageBrush,"glass restored in dark mode");
        Click(shell,keys.Length>1?"Find":"FindSmall");
        var query=(TextBox)shell.FindName("Query");
        query.Text="Theme";
        Demand(query.IsVisible && ((StackPanel)shell.FindName("Matches")).Children.Count==1,"appearance search");
        Click(shell,"Dismiss");
        Demand(!query.IsVisible,"search closes");
        Click(shell,"Night");
        DispatcherTimer sampling=null;
        for(int i=0;i<pages.Count;++i)
        {
            show.Invoke(window,new object[]{i});
            await Task.Delay(120);
            var page=pages[i];
            var view=(FrameworkElement)Field(page,"View");
            Demand(view.IsLoaded && view.ActualWidth>550 && view.ActualHeight>300,"layout "+keys[i]);
            Demand((string)Field(page,"ToolKey")==keys[i],"unexpected tool");
            Click(shell,"Help");
            var help=((TextBlock)shell.FindName("HelpText")).Text;
            var version=window.GetType().Assembly.GetName().Version.ToString(3);
            Demand(help.Length>80 && help.Contains(version),"contextual help and version "+keys[i]);
            Click(shell,"Dismiss");
            if (keys[i]=="Pulse")
            {
                sampling=(DispatcherTimer)Field(page,"timer");
                await Until(()=>((TextBlock)view.FindName("Cpu")).Text.Contains("%"),"real sampling did not reach UI");
                var table=(DataGrid)view.FindName("Table");
                Demand(table.Items.Count>0 && table.Columns[0].ActualWidth>100,"live table");
                Click(view,"Pause");
                Demand(!sampling.IsEnabled,"pause should stop sampling");
                Click(view,"Pause");
                Demand(sampling.IsEnabled,"sampling should resume");
            }
            else if (keys[i]=="Efficiency")
            {
                Demand(sampling==null || !sampling.IsEnabled,"monitor stays idle in the efficiency center");
                await ExerciseEfficiency(shell,view,page);
            }
            else if (keys[i]=="Lens")
            {
                Demand(sampling==null || !sampling.IsEnabled,"leaving the monitor for translation stops sampling");
                var state=(TextBlock)view.FindName("LiveState");
                var filter=(TextBox)view.FindName("Filter");
                var rows=(StackPanel)view.FindName("Lines");
                Demand(state.Text=="待选择" && ((TextBlock)view.FindName("Counts")).Text.Contains("733"),"translation starts idle in suite and standalone");
                Demand(!((CheckBox)view.FindName("Follow")).IsChecked.Value && rows.Children.Count>=4,"translation preview, no implicit dialog tracking");
                filter.Text="Save changes";
                Demand(rows.Children.Count==1,"translation search");
                Click(view,"ClearSearch");
                Demand(rows.Children.Count>=4 && filter.Text=="","translation search cleared");
                using(var payload=page.GetType().Assembly.GetManifestResourceStream("EnglishOcr"))
                    Demand(payload!=null && payload.Length>4000000,"offline English OCR must be embedded");
            }
            else if (keys[i]=="Space")
            {
                Demand(sampling==null || !sampling.IsEnabled,"leaving monitor must stop the timer");
                string dir=Path.GetFullPath(Path.Combine("test-output","scan-"+Guid.NewGuid().ToString("N")));
                Directory.CreateDirectory(dir);
                string file=Path.Combine(dir,"sample.txt");
                File.WriteAllText(file,"test");
                var input=(TextBox)view.FindName("Root");
                input.Text=dir;
                Click(view,"Scan");
                await Until(()=>Field(page,"job")==null,"worker failed to exit");
                var table=(DataGrid)view.FindName("Table");
                Demand(table.Items.Count==1,"standalone scan failed " + ((TextBlock)view.FindName("Status")).Text);
                Click(view,"Scan");
                Click(view,"Scan");
                await Until(()=>Field(page,"job")==null,"worker failed to cancel");
                Demand(table.Items.Count==1,"cancellation lost previous data");
                File.Delete(file); Directory.Delete(dir);
            }
            else if (keys[i]=="Names")
            {
                Click(view,"Sequence");
                Demand(((DataGrid)view.FindName("Table")).Items.Count>1 && !((Button)view.FindName("Apply")).IsEnabled,"examples");
            }
            else if (keys[i]=="Startup")
            {
                Demand(((DataGrid)view.FindName("Table")).Items.Count==4 && !((Button)view.FindName("Toggle")).IsEnabled,"startup example mode");
                Click(view,"ShowOff");
                Demand(((DataGrid)view.FindName("Table")).Items.Count==1,"startup disabled filter");
                Click(view,"ShowAll");
            }
            else if (keys[i]=="Convert")
            {
                Click(view,"ModeText");
                Demand(((ComboBox)view.FindName("Target")).Items.Count>=10 && !((Button)view.FindName("Save")).IsEnabled,"convert text mode");
                Click(view,"ModeImage");
            }
            else if (keys[i]=="Apps")
            {
                Demand(((DataGrid)view.FindName("Table")).Items.Count==4 && !((Button)view.FindName("Uninstall")).IsEnabled,"apps example mode");
                Click(view,"SortDate");
            }
            else if (keys[i]=="Sweep")
            {
                Demand(((DataGrid)view.FindName("Table")).Items.Count>=5 && !((Button)view.FindName("Clean")).IsEnabled,"sweep example mode");
                Click(view,"SelectSafe");
            }
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        if(args.Length<2) return 1;
        var assembly=Assembly.LoadFrom(Path.GetFullPath(Path.Combine("bin",args[0]+".exe")));
        var start=assembly.GetType("Zero.Program").GetMethod("Start",BindingFlags.Static|BindingFlags.NonPublic);
        var app=(Application)start.Invoke(null,null);
        var w=(Window)Activator.CreateInstance(assembly.GetType("Zero.Desk"),new object[]{false});
        // Bind a fresh, nonexistent profile before Loaded can resume reminders.
        foreach(var page in (IList)Field(w,"Pages"))
        {
            var data=page.GetType().GetField("DataRoot",Any);
            if(data!=null)data.SetValue(page,Path.GetFullPath(Path.Combine("test-output","unused-"+Guid.NewGuid().ToString("N"))));
        }
        w.WindowStartupLocation=WindowStartupLocation.Manual;
        w.Left=w.Top=-26000;
        w.ShowInTaskbar=w.ShowActivated=false;
        w.Opacity=0;
        bool ok=false;
        w.Loaded += async delegate {
            try {
                if(args[0].EndsWith("ZeroTools-Preview",StringComparison.OrdinalIgnoreCase))
                    Demand((string)Field(Field(w,"Current"),"ToolKey")=="Efficiency" && w.Title.Contains("本机预览"),
                        "preview starts on its own marked home page");
                else
                {
                    Demand(!w.Title.Contains("本机预览"),"release has no preview title");
                    if(args.Length==2)
                        Demand((string)Field(Field(w,"Current"),"ToolKey")==args[1].Split(',')[0],
                            "release default page matches the first tool");
                }
                if(args.Length==2) await Exercise(w,args[1].Split(','));
                else
                {
                    Demand((string)Field(Field(w,"Current"),"ToolKey")==args[1],"startup tool");
                    Demand(((Grid)w.Content).Background is SolidColorBrush,"startup solid option");
                    Demand(((SolidColorBrush)w.Foreground).Color.R>220,"startup dark option");
                }
                ok=true;
            }
            catch(Exception e) { Console.Error.WriteLine(e); }
            finally { app.Shutdown(); }
        };
        app.Run(w);
        Console.WriteLine((ok ? "SMOKE PASS " : "SMOKE FAIL ") + args[0]);
        return ok?0:1;
    }
}
