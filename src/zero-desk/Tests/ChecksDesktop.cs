using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Zero
{
    internal static partial class Tests
    {
        internal sealed class TrialData
        {
            public string Text { get; set; }
        }
        static void CheckDesktopStorage(string folder)
        {
            string home=Path.Combine(folder,"桌面 🐉");
            var left=new DeskFile<TrialData>(home,"example.json");
            var right=new DeskFile<TrialData>(home,"example.json");
            RequireFailure(()=>left.Save(new TrialData()),"a desktop profile must be loaded before writing");
            Check(left.Load().Text==null && right.Load().Text==null && !Directory.Exists(home),
                "unconfigured tools do not create profile files");
            var value=new TrialData{Text="便签 甲\r\n中文 + &# / 🐉"};
            left.Save(value);
            RequireFailure(()=>right.Save(new TrialData()),"a second window cannot clobber a desktop profile");
            Check(right.Load().Text==value.Text,"newlines and Unicode survive a new instance");
            right.Save(new TrialData{Text="另一个窗口"});
            RequireFailure(()=>left.Save(value),"stale overwrite is caught before replacing a saved profile");
            var path=Path.Combine(home,"example.json");
            File.WriteAllText(path,"{}");
            RequireFailure(()=>right.Load(),"a truncated or unknown desktop profile is invalid");
            RequireFailure(()=>right.Save(value),"unreadable files cannot be replaced with an empty profile");
            Check(File.ReadAllText(path)=="{}","damaged profile kept intact");
            RequireFailure(()=>new DeskFile<TrialData>(home,"../escape.json"),"desktop profiles stay under the configured root");
        }
        static void CheckDesktop(Desk desk)
        {
            string folder=Fixture();
            try
            {
                var hub=desk.Pages.OfType<EfficiencyPage>().Single();
                desk.ShowPage(desk.Pages.IndexOf(hub));hub.Home();Dispatch();
                hub.DataRoot=folder;
                hub.Favorites=new FavoriteContext(folder,x=>{throw new InvalidOperationException("Unexpected browser call.");});
                CheckDesktopStorage(folder);
                var kit=typeof(Desk).Assembly.GetManifestResourceNames().Where(n=>n.StartsWith("DeskKit.")).ToArray();
                Check(kit.Length==16,"the suite carries all offline document and barcode dependencies");
                foreach(var name in new[]{"HtmlAgilityPack","PdfSharp-gdi","zxing","zxing.presentation"})
                    Check(System.Reflection.Assembly.Load(name).Location=="","loaded from the suite: "+name);
                CheckLaunch(desk,folder);
                CheckParcel(desk,folder);
                CheckStudio(desk,folder);
                CheckBookmarkExchange(desk,folder);
                CheckNotes(desk,folder);
                CheckClipboard(desk);
                CheckTransfer(desk,folder);
                CheckDesktopTabs(desk,hub);
                hub.Home();
            }
            finally { Directory.Delete(folder,true); }
        }
        static void CheckDesktopTabs(Desk desk,EfficiencyPage hub)
        {
            desk.Width=870;desk.Height=548;
            Dispatch();
            foreach(var item in EfficiencyPage.Tools)
            {
                hub.OpenTool(item);
                Dispatch();
                var tabs=hub.Get<StackPanel>("ToolTabs");
                var choice=tabs.Children.OfType<Button>().Single(x=>(string)x.Tag=="selected");
                var last=tabs.Children.OfType<Button>().Last();
                var right=last.TranslatePoint(new Point(last.ActualWidth,0),hub.Get<Button>("SearchTools")).X;
                var work=(FrameworkElement)hub.Get<ContentControl>("Workbench").Content;
                Check((string)choice.Content==item.Name && right<=1 && work.IsVisible && work.ActualHeight>340,
                    "compact workspace and sibling tabs fit: "+item.Name+" edge="+right);
            }
            hub.Home();
        }
    }
}
