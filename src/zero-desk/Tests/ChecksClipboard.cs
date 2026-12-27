using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Zero
{
    internal static partial class Tests
    {
        sealed class MockClipboard : IClipboardSession
        {
            internal Action<ClipEntry> Notify;
            internal int Opened,Closed;
            internal ClipEntry Written;
            internal ClipEntry Waiting;
            public void Start(Action<ClipEntry> receive,Action<string> warn){Notify=receive;Opened++;}
            public void Stop(){Notify=null;Closed++;}
            public void Copy(ClipEntry item){Written=item;}
            public void DiscardPending(){Waiting=null;}
        }
        static void CheckClipboard(Desk desk)
        {
            Check(!ClipboardSession.Allowed(true,null) && !ClipboardSession.Allowed(false,new byte[4]) &&
                !ClipboardSession.Allowed(false,new byte[]{1}) && ClipboardSession.Allowed(false,new byte[]{1,0,0,0}) &&
                ClipboardSession.Allowed(false,null),"Windows privacy exclusions win even when a history marker opts in");
            var sample=new byte[48];
            sample[0]=40;sample[4]=1;sample[8]=2;sample[12]=1;sample[14]=24;
            sample[40]=255;sample[46]=255;
            var picture=ClipboardSession.Dib((byte[])sample.Clone());
            var pixels=new byte[8];
            picture.CopyPixels(pixels,4,0);
            Check(picture.IsFrozen && picture.PixelWidth==1 && picture.PixelHeight==2 && pixels[2]==255 && pixels[4]==255,
                "clipboard bitmap rows are decoded bottom-up with aligned strides");
            sample[7]=0x7f;
            RequireFailure(()=>ClipboardSession.Dib(sample),"oversized DIB dimensions rejected before allocating pixels");
            RequireFailure(()=>ClipboardSession.Dib(new byte[10]),"truncated image fallback is safe");
            var v5=new byte[128];
            v5[0]=124;v5[4]=v5[8]=v5[12]=1;v5[14]=32;v5[16]=3;
            v5[42]=v5[45]=v5[48]=v5[55]=255;
            v5[127]=110;
            var alpha=ClipboardSession.Dib(v5);
            alpha.CopyPixels(pixels,4,0);
            Check(pixels[3]==110 && alpha.Format==System.Windows.Media.PixelFormats.Bgra32,"V5 alpha is preserved for transparent clipboard images");
            var history=new ClipHistory(3,4096);
            var pin=ClipEntry.Plain("固定 A");
            history.Insert(pin);pin.Pinned=true;
            history.Insert(ClipEntry.Plain("一"));history.Insert(ClipEntry.Plain("二"));history.Insert(ClipEntry.Plain("三"));
            Check(history.Entries.First()==pin && history.Entries.Count()==3 && history.Entries.All(x=>x.Content!="一"),
                "pinned data survives eviction of the oldest unpinned entry");
            history.Insert(ClipEntry.Plain("二"));
            Check(history.Entries.Count()==3 && history.Entries.ElementAt(1).Content=="二","duplicate content is promoted without another copy");
            foreach(var it in history.Entries)it.Pinned=true;
            RequireFailure(()=>history.Insert(ClipEntry.Plain("四")),"new records do not evict pins when full");
            RequireFailure(()=>history.Insert(ClipEntry.Plain(new string('x',3000))),"clipboard total byte limit includes pinned content");
            Check(history.Entries.Count()==3,"a rejected item leaves all pins intact");
            history.Clear();
            Check(!history.Entries.Any() && history.Used==0,"clearing drops every record including pinned data");

            var hub=(EfficiencyPage)desk.Current;
            hub.OpenById("clip");
            var workbench=hub.Get<ContentControl>("Workbench");
            var prior=workbench.Content;
            var driver=new MockClipboard();
            var pane=new ClipboardPane(desk,driver);
            try
            {
                workbench.Content=pane.View;
                var view=pane.View;
                var toggle=Control<Button>(view,"Listen");
                var rows=Control<ListBox>(view,"Rows");
                Check(driver.Opened==0 && driver.Notify==null && rows.Items.Count==0,"opening a clipboard pane never registers or reads");
                Capture(desk,"desktop-clipboard-off",870,548);
                Click(toggle);
                Check(driver.Notify!=null && rows.Items.Count==0,"explicit opt-in listens without reading previous clipboard contents");
                Check(desk.Part<Button>("ClipActive").IsVisible && !desk.Part<TextBlock>("SideTip").IsVisible,
                    "the rail identifies a running clipboard session without exposing any content");
                driver.Notify(ClipEntry.Plain("示例文字 · 周末的行程\r\n下午两点，到展馆门口集合。"));
                Click(Control<Button>(view,"Pin"));
                driver.Notify(ClipEntry.Picture(picture));
                driver.Notify(ClipEntry.Files(new[]{@"X:\示例\旅行.jpg",@"X:\示例\相册.pdf"}));
                Check(rows.Items.Count==3 && ((ClipEntry)rows.Items[0]).Pinned,"text, image and file paths coexist in memory");
                rows.SelectedIndex=2;
                Click(Control<Button>(view,"Copy"));
                Check(driver.Written.Image!=null,"copying a selected image uses the injected sink");
                rows.SelectedIndex=1;
                Click(Control<Button>(view,"Copy"));
                Check(driver.Written.Paths.Length==2,"copying file paths preserves the entire list");
                rows.SelectedIndex=0;
                Capture(desk,"desktop-clipboard",1220,800);
                desk.Appearance(true,false);Capture(desk,"desktop-clipboard-night",870,548);desk.Appearance(false,false);
                var find=Control<TextBox>(view,"Find");
                find.Text="行程";
                Check(rows.Items.Count==1,"clipboard search finds a substring in a pinned record");
                Click(Control<Button>(view,"Forget"));
                find.Clear();
                Check(rows.Items.Count==2,"removing a history entry does not alter other items");
                driver.Waiting=ClipEntry.Plain("清空时仍在等待");
                pane.Clear();
                Check(driver.Waiting==null && rows.Items.Count==0 && driver.Notify!=null,
                    "clear cancels pending delayed clipboard reads and leaves future listening enabled");
                driver.Notify(ClipEntry.Plain(new string('龙',15000)));
                Click(Control<Button>(view,"Copy"));
                Check(Control<TextBox>(view,"Value").Text.Length<15000 && driver.Written.Content.Length==15000,
                    "long text preview is bounded but copy retains all characters");
                Click(toggle);
                Check(driver.Notify==null && rows.Items.Count==0 && driver.Closed==1,"turning history off unregisters and clears the session");
                Check(!desk.Part<Button>("ClipActive").IsVisible && desk.Part<TextBlock>("SideTip").IsVisible,
                    "disabling clipboard history restores the regular rail status");
                Click(toggle);
                driver.Notify(ClipEntry.Plain("退出释放"));
            }
            finally
            {
                pane.Dispose();
                workbench.Content=prior;hub.Home();
            }
            Check(driver.Notify==null && driver.Closed==2 && Control<ListBox>(pane.View,"Rows").Items.Count==0,
                "closing the application releases the memory history and its callback");
        }
    }
}
