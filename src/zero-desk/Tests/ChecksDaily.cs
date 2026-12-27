using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Zero
{
    internal static partial class Tests
    {
        static void CheckNotes(Desk desk,string folder)
        {
            string root=Path.Combine(folder,"便签测试");
            var now=new DateTime(2026,12,27,9,10,20,DateTimeKind.Utc);
            var notes=new NoteLibrary(root);
            notes.Load();
            Check(!Directory.Exists(root),"an empty notebook is read without creating a profile");
            RequireFailure(()=>notes.Save(null,"   ",0),"empty desktop notes are rejected");
            RequireFailure(()=>NoteLibrary.When(1,"0",now),"a countdown must be positive");
            RequireFailure(()=>NoteLibrary.When(2,"not a date",now),"invalid date has an actionable error");
            long due=NoteLibrary.When(1,"5",now);
            Check(new DateTime(due,DateTimeKind.Utc)==now.AddMinutes(5),"a countdown uses the actual save time");
            Check(NoteLibrary.When(2,now.AddDays(1).ToLocalTime().ToString("yyyy-MM-dd HH:mm"),now)==now.AddDays(1).AddSeconds(-20).Ticks,
                "a local clock reminder is stored as UTC");
            string id=notes.Save(null,"   周日计划\r\n逛花市 🐉  ",due);
            Check(notes.Items.Single().Body=="周日计划\r\n逛花市 🐉","note keeps Unicode and line breaks");
            var restored=new NoteLibrary(root);
            restored.Load();
            Check(!restored.TakeDue(now).Any() && restored.Items.Single().DueUtc==due,"future reminders survive another instance");
            Check(restored.TakeDue(now.AddMinutes(5)).Single().Id==id && !restored.TakeDue(now.AddMinutes(6)).Any(),
                "one reminder is delivered just once");
            RequireFailure(()=>notes.TakeDue(now.AddMinutes(6)),"a second instance cannot fire a stale reminder");
            notes.Load();
            Check(!notes.TakeDue(now.AddHours(1)).Any(),"completed reminder delivery survives restart");
            notes.Save(id,"下午取件",NoteLibrary.When(1,"15",now));
            notes.Complete(id,true);
            Check(!notes.TakeDue(now.AddMinutes(20)).Any() && notes.Items.Single().Done,"completed tasks no longer notify");
            notes.Complete(id,false);
            notes.Save(id,"下午取件",0);
            Check(!notes.TakeDue(now.AddHours(1)).Any(),"clearing the alarm prevents delivery");
            notes.Remove(id);
            restored.Load();
            Check(!restored.Items.Any(),"deleted notes stay deleted");
            using(var pane=new NotesPane(desk,root))
            {
                var hub=(EfficiencyPage)desk.Current;
                hub.OpenById("notes");
                var place=hub.Get<ContentControl>("Workbench");
                var prior=place.Content;
                place.Content=pane.View;pane.Enter("notes");Dispatch();
                var view=pane.View;
                var body=Control<TextBox>(view,"Body");
                var kind=Control<ComboBox>(view,"Kind");
                var rows=Control<ListBox>(view,"Rows");
                body.Text="打印旅行清单";
                Click(Control<Button>(view,"Save"));
                Click(Control<Button>(view,"ToggleDone"));
                Click(Control<Button>(view,"New"));
                Check(!Control<TextBlock>(view,"Status").Text.Contains("已标记为完成"),"a new note clears stale completion feedback");
                body.Text="带上相机和电池\r\n出门前检查存储卡";
                kind.SelectedIndex=1;
                var timing=Control<TextBox>(view,"Timing");
                timing.Clear();Dispatch();
                double blankWidth=timing.ActualWidth;
                timing.Text="525600";Dispatch();
                Check(blankWidth>=150 && Math.Abs(timing.ActualWidth-blankWidth)<1,
                    "clearing the reminder input keeps a stable editing width");
                timing.Text="25";
                Capture(desk,"desktop-notes-countdown",870,548);
                Click(Control<Button>(view,"Save"));
                Check(rows.Items.Count==2 && pane.Running && Control<Button>(view,"Pin").IsEnabled,
                    "saving a reminder starts its in-app timer and enables the pin");
                pane.Leave();
                Check(pane.Running,"switching to another workspace keeps reminders alive");
                Click(Control<Button>(view,"Pin"));
                Check(pane.Floating!=null && pane.Floating.IsVisible && pane.Floating.Topmost,"test note opens in an independent floating window");
                desk.WindowState=WindowState.Minimized;Dispatch();
                Check(pane.Floating.IsVisible && pane.Floating.WindowState==WindowState.Normal,"minimizing the main desk keeps a note visible");
                desk.WindowState=WindowState.Normal;Dispatch();
                Click(Control<Button>(view,"Pin"));
                Check(pane.Floating==null,"unpinning a note closes the floating window");
                Capture(desk,"desktop-notes-compact",870,548);
                Snap(desk,"desktop-notes");
                Control<TextBox>(view,"Find").Text="打印";
                Check(rows.Items.Count==1 && ((DeskNote)rows.Items[0]).Done && body.Text=="打印旅行清单",
                    "search displays and edits the same matching completed note");
                Control<TextBox>(view,"Find").Clear();
                Click(Control<Button>(view,"OpenOnly"));
                Check(rows.Items.Count==1 && !((DeskNote)rows.Items[0]).Done,"todo filter excludes completed notes");
                rows.SelectedIndex=0;
                Click(Control<Button>(view,"Pin"));
                pane.Dispose();
                Check(!pane.Running && pane.Floating==null,"disposing notes closes all pins and timers");
                place.Content=prior;hub.Home();
            }
            string secondRoot=Path.Combine(root,"连续提醒");
            var batch=new NoteLibrary(secondRoot);
            batch.Load();
            long initial=DateTime.UtcNow.AddMinutes(20).Ticks;
            var first=batch.Save(null,"先取蛋糕",initial);
            var second=batch.Save(null,"去车站接人",initial+TimeSpan.TicksPerMinute);
            using(var pane=new NotesPane(desk,secondRoot))
            {
                pane.CheckDue(new DateTime(initial,DateTimeKind.Utc));
                pane.CheckDue(new DateTime(initial+TimeSpan.TicksPerMinute,DateTimeKind.Utc));
                Check(pane.AlertCount==2 && pane.AlertId==first,"new reminders do not displace an earlier alert still on screen");
                pane.OpenAlert(value=>false);
                Check(pane.AlertCount==2,"a busy desk or declined draft change preserves the alert");
                pane.OpenAlert(value=>value==first);
                Check(pane.AlertCount==1 && pane.AlertId==second,"opening one notification advances to the right pending note");
                batch.Load();batch.Complete(second,true);
                Click(Control<Button>(pane.View,"Reload"));
                Check(pane.AlertCount==0 && pane.AlertId==null,"a reload clears alerts completed elsewhere");
            }
            var malformed=Path.Combine(secondRoot,"notes.json");
            File.WriteAllText(malformed,"{\"Version\":1,\"Kind\":\"Notebook\",\"Value\":{}}");
            RequireFailure(batch.Load,"missing note list is not a valid empty notebook");
            RequireFailure(()=>batch.Save(null,"不能覆盖",0),"damaged notes are kept after a failed reload");
        }
    }
}
