using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace Zero
{
    internal static partial class Tests
    {
        static void RunFocus(Desk desk)
        {
            var page=desk.Pages.OfType<FocusPage>().Single();
            desk.ShowPage(desk.Pages.IndexOf(page));
            Snap(desk,"focus");
            Check(page.Get<TextBlock>("Time").Text=="25:00" && page.Get<CheckBox>("Awake").IsChecked==false &&
                page.Get<CheckBox>("Sound").IsChecked==false,"quiet start with no power request");
            Click(page.Get<Button>("Float"));
            Check(page.Get<Button>("Float").Content.ToString()=="收起小窗","compact timer opens");
            Click(page.Get<Button>("Float"));
            Check(page.Get<Button>("Float").Content.ToString()=="悬浮小窗","compact timer closes");
            Click(page.Get<Button>("Ninety"));
            Check(page.Get<TextBlock>("Time").Text=="1:30:00","hour formatting");
            page.Get<TextBox>("Minutes").Text="0";
            Check(!page.Get<Button>("Toggle").IsEnabled,"invalid time prevented");
            page.Get<TextBox>("Minutes").Text="720";
            Check(!page.Get<Button>("Extra").IsEnabled && page.Get<TextBlock>("Time").Text=="12:00:00","12-hour limit");
            Click(page.Get<Button>("Five"));
            Click(page.Get<Button>("Extra"));
            Click(page.Get<Button>("Toggle"));
            Check(page.Get<TextBlock>("Phase").Text=="正在计时" && !page.Get<TextBox>("Minutes").IsEnabled,"start through UI with custom duration");
            Click(page.Get<Button>("Toggle"));
            Check(page.Get<TextBlock>("Phase").Text=="已暂停","pause through UI");
            Click(page.Get<Button>("Stop"));
            Check(page.Get<TextBlock>("Time").Text=="10:00","reset after adding five minutes");

            long now=1000;
            var flags=new List<uint>();
            bool accept=true;
            var timer=new Countdown(()=>now, v=>{ flags.Add(v); return accept ? 1u : 0u; });
            timer.Choose(Hold.Computer);
            Check(flags.Count==0,"no request just for choosing a mode while stopped");
            timer.Reset(1);
            timer.Start();
            Check(flags.Single()==0x80000001,"system-only request");
            now+=10001;
            Check(timer.Display=="00:50","ceiling seconds without counting UI ticks");
            timer.Pause();
            Check(flags.Last()==0x80000000 && timer.Applied==Hold.None,"pause clears request");
            now+=600000;
            Check(timer.Display=="00:50" && !timer.Tick(),"paused time is unaffected by a long gap");
            timer.Choose(Hold.Screen);
            timer.Start();
            Check(flags.Last()==0x80000003,"screen option also includes system requirement");
            now+=49998;
            Check(!timer.Tick() && timer.Display=="00:01","last millisecond is not rounded to zero");
            now+=1;
            Check(timer.Tick() && !timer.Tick() && timer.State==Phase.Finished && timer.Completed==1 && timer.CompletedMinutes==1,
                "completion fires once at the exact deadline");
            Check(flags.Last()==0x80000000 && timer.Applied==Hold.None,"deadline releases screen and system");
            timer.Start();
            now+=2500;
            Check(timer.AddFive() && timer.Display=="05:58","extend an active countdown without restarting it");
            timer.Reset(90);
            Check(timer.Applied==Hold.None && flags.Last()==0x80000000,"reset releases power request");
            accept=false;
            timer.Start();
            Check(timer.RequestFailed && timer.Applied==Hold.None && timer.IsRunning,"request denied is not reported as active");
            accept=true;
            timer.Choose(Hold.Computer);
            accept=false;
            timer.Pause();
            Check(timer.RequestFailed && timer.Applied==Hold.Computer,"request release failure remains visible");
            accept=true;
            timer.Tick();
            Check(!timer.RequestFailed && timer.Applied==Hold.None,"retry a failed release");
            timer.Choose(Hold.Screen);
            timer.Start();
            accept=false;
            timer.Choose(Hold.Computer);
            Check(timer.RequestFailed && timer.Applied==Hold.Screen,"failed display downgrade keeps actual state");
            accept=true;
            timer.Tick();
            Check(!timer.RequestFailed && timer.Applied==Hold.Computer,"failed display downgrade is retried");
            timer.Dispose();
            Check(flags.Last()==0x80000000,"exit releases a running hold");
            var untouched=new Countdown(()=>now, f=>{ throw new InvalidOperationException("power invoked without opt-in"); });
            untouched.Start(); now+=1800000;
            Check(untouched.Tick() && untouched.Completed==1 && untouched.Applied==Hold.None,"large scheduler gap, hold stays opt-in");
            untouched.Dispose();
            RequireFailure(()=>untouched.Reset(721),"reject times beyond twelve hours");
            Check(desk.Pages.Count>=4 && desk.Menu.Count==desk.Pages.Count,"all pages linked in one shell");
            foreach(var button in desk.Menu) Click(button);
            Click(desk.Menu[desk.Pages.IndexOf(page)]);
            Check(desk.Current==page,"navigation returns to the timer");
        }
    }
}
