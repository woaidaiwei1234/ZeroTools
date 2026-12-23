using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Forms=System.Windows.Forms;

namespace Zero.Tiles
{
    internal static partial class Verify
    {
        sealed class Sample:Forms.Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override Forms.CreateParams CreateParams
            {
                get
                {
                    var cp=base.CreateParams;
                    cp.ExStyle|=0x08000000|0x80|0x20; // no activation, taskbar entry or mouse input
                    return cp;
                }
            }
            internal Sample(string title,int offset)
            {
                Text=title;
                ShowInTaskbar=false;
                Opacity=0;
                StartPosition=Forms.FormStartPosition.Manual;
                Bounds=new Rectangle(65+offset,65+offset,420,320);
            }
        }
        static void RealChecks()
        {
            using (var ready=new ManualResetEvent(false))
            {
                IntPtr a=IntPtr.Zero, b=IntPtr.Zero;
                Sample first=null;
                Exception startup=null;
                var pump=new Thread(delegate() {
                    try
                    {
                        using (var main=first=new Sample("Zero fixture A",0))
                        using (var second=new Sample("Zero fixture B",46))
                        {
                            main.Shown+=delegate {
                                second.Show();
                                second.WindowState=Forms.FormWindowState.Maximized;
                                a=main.Handle;
                                b=second.Handle;
                                ready.Set();
                            };
                            Forms.Application.Run(main);
                        }
                    }
                    catch(Exception ex) { startup=ex; ready.Set(); }
                });
                pump.IsBackground=true;
                pump.SetApartmentState(ApartmentState.STA);
                pump.Start();
                if (!ready.WaitOne(7000)) throw new Exception("synthetic form startup timeout");
                if (startup!=null) throw startup;
                try
                {
                    Thread.Sleep(250);
                    using(new PhysicalPixels())
                    {
                        var live=new Native(new[]{a,b});
                        var inventory=live.List();
                        Require(inventory.Screens.Any(s=>s.Primary),"work area available");
                        Require(inventory.Windows.Count==2 && inventory.Windows.All(x=>x.Title.StartsWith("Zero fixture")),
                            "only our two transparent fixtures");
                        var keys=inventory.Windows.OrderBy(x=>x.Title).Select(x=>x.Key).ToList();
                        var screen=inventory.Screens.First(s=>s.Primary);
                        var before=keys.Select(live.Read).ToList();
                        Require(!before[0].Zoomed && before[1].Zoomed,"capture normal and maximized states");
                        var h=new History();
                        var desired=Layout.Make(screen.Work,2,Pattern.Across,8,55);
                        var outcome=h.Arrange(live,screen,keys,Pattern.Across,8,55);
                        for (int i=0;i<2;i++) {
                            var item=live.Read(keys[i]);
                            Console.WriteLine("Fixture {0}: expected {1}, actual {2}, zoomed={3}",i,desired[i],item.Visible,item.Zoomed);
                        }
                        Require(outcome.All && outcome.Matched==2 && h.Count==1,"real placement of two fixtures");
                        Require(keys.Select((id,i)=>live.Read(id).Visible.Near(desired[i],3)).All(ok=>ok),"visible frame verified");
                        var undo=h.Undo(live);
                        Console.WriteLine("Restore: matched {0}, adjusted {1}, skipped {2}",undo.Matched,undo.Adjusted,undo.Skipped);
                        Require(undo.Matched==2 && h.Count==0,"real undo");
                        Require(before.All(prior=>prior.Matches(live.Read(prior.Key))),"restored position, size and maximization");
                        var notOurs=keys[0];
                        notOurs.Started++;
                        Require(live.Read(notOurs)==null,"wrong creation time rejected");
                        Require(new Native(new IntPtr[0]).List().Windows.Count==0,"empty test allowlist");
                    }
                }
                finally
                {
                    if(first!=null && first.IsHandleCreated) first.BeginInvoke(new Action(first.Close));
                    if (!pump.Join(5000)) throw new Exception("fixture pump did not exit");
                }
            }
        }
#if NATIVE_CHECK
        [STAThread]
        static int Main()
        {
            try { ShapeChecks(); RealChecks(); Console.WriteLine("PASS "+checks); return 0; }
            catch(Exception ex){ Console.Error.WriteLine(ex); return 1; }
        }
#endif
    }
}
