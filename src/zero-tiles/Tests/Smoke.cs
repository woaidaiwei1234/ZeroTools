using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

// Load the actual shipping assembly in a new process. Never invoke the button
// that enumerates desktop windows. Only interact with its synthetic examples.
internal static class Smoke
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var a=Assembly.LoadFrom(Path.GetFullPath(args[0]));
            var flags=BindingFlags.Static|BindingFlags.NonPublic;
            var app=(Application)a.GetType("Zero.Program").GetMethod("Start",flags).Invoke(null,null);
            var w=(Window)Activator.CreateInstance(a.GetType("Zero.Desk"),new object[]{false});
            w.WindowStartupLocation=WindowStartupLocation.Manual;
            w.Top=w.Left=-26000;
            w.ShowInTaskbar=w.ShowActivated=false;
            w.Opacity=0;
            w.Show();
            w.UpdateLayout();
            var grid=(Grid)((ContentControl)((Grid)((Grid)w.Content).Children[0]).FindName("Host")).Content;
            var preview=(Canvas)grid.FindName("Canvas");
            if(preview.Children.Count!=3 || preview.ActualWidth<=250 || ((TextBlock)grid.FindName("Mode")).Text!="示例")
                throw new Exception("demo initial layout");
            var list=(StackPanel)grid.FindName("Items");
            ((Button)list.Children[3]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(preview.Children.Count!=4) throw new Exception("demo selection");
            ((Button)grid.FindName("Clear")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(preview.Children.Count!=0 || ((Button)grid.FindName("Undo")).IsEnabled)
                throw new Exception("clear selection");
            w.Close();
            app.Shutdown();
            Console.WriteLine("SMOKE PASS "+Path.GetFileName(args[0]));
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
