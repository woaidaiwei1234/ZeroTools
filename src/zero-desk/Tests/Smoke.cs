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
            Demand(((TextBlock)shell.FindName("HelpText")).Text.Length>80,"contextual help "+keys[i]);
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
        w.WindowStartupLocation=WindowStartupLocation.Manual;
        w.Left=w.Top=-26000;
        w.ShowInTaskbar=w.ShowActivated=false;
        w.Opacity=0;
        bool ok=false;
        w.Loaded += async delegate {
            try {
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
