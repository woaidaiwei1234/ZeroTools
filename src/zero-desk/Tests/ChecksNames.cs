using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Controls;

namespace Zero
{
    internal static partial class Tests
    {
        static void RunNames(Desk desk)
        {
            var page = desk.Pages.OfType<NamesPage>().Single();
            desk.ShowPage(desk.Pages.IndexOf(page));
            Snap(desk,"names");
            var table = page.Get<DataGrid>("Table");
            Check(!page.Get<Button>("Apply").IsEnabled && table.Items.Count == 6,"examples cannot be applied");
            var examples=table.Items.Cast<Change>().ToList();
            Check(!RenameBatch.Apply(examples).Ok,"engine independently rejects example records");
            Click(page.Get<Button>("Sequence"));
            Check(table.Items.Cast<Change>().First().To=="旅行_001.jpg","sequence preview on examples");
            page.Get<TextBox>("Digits").Text="0";
            page.Preview();
            Check(!page.Get<Button>("Apply").IsEnabled && table.Items.Count==0,"invalid numbering clears old preview");
            Click(page.Get<Button>("ClearRule"));
            Check(new[]{"CON","com1.txt","lpt².png","CONOUT$.txt","nul .log","bad:stream","../escape","bad.","A ","","a\u202Eb"}
                .All(x=>Planning.Problem(x)!=""),"block devices, traversal, streams, trailing dots and direction controls");
            Check(Planning.Problem("龙娘和星星 07.png")=="" && Planning.Problem("ordinary+test.txt")=="","Unicode and normal punctuation");
            string temp = Fixture();
            string a=Path.Combine(temp,"相片2.txt"), b=Path.Combine(temp,"相片10.txt"), other=Path.Combine(temp,"unrelated.txt");
            File.WriteAllText(a,"alpha");
            File.WriteAllText(b,"bravo");
            File.SetLastWriteTimeUtc(b,DateTime.UtcNow.AddDays(-1));
            File.WriteAllText(other,"untouched");
            var chosen=Planning.Read(new[]{b,a});
            page.AcceptFiles(chosen);
            Check(!page.Get<Button>("Apply").IsEnabled,"real inputs reset demo rules");
            var rules=new Rules { Number=true, Label="旅行_", Start=7, Digits=3 };
            var plan=Planning.Preview(chosen,rules);
            Check(plan[0].From=="相片2.txt" && plan[1].From=="相片10.txt" && plan[1].To=="旅行_008.txt","natural sort with leading zeroes");
            rules.ByTime=true;
            rules.KeepOriginal=true;
            Check(Planning.Preview(chosen,rules)[0].To=="旅行_007_相片10.txt","modification order and keep name");
            Check(new Rules { Prefix="new-",Find="老",Replace="旧",Suffix="-备份" }.Format("老文件.tar.gz",0)=="new-旧文件.tar-备份.gz","literal edits preserve final extension");
            RequireFailure(()=>new Rules { Suffix=".exe" }.Format("notes",0),"disallow adding an extension");
            var longName=Planning.Preview(chosen,new Rules { Find="片", Replace=new String('字',255) });
            Check(longName.All(n=>n.Reason!="" && n.To.Length<=255),"keep oversized replacements out of the preview table");
            var conflict=Planning.Preview(chosen,new Rules { Find="10",Replace="2" });
            Check(conflict.Any(r=>r.Reason!="") && !RenameBatch.Apply(conflict).Ok,"existing selected file blocks collision");
            var unsafePlan=Planning.Preview(chosen,new Rules { Prefix=@"..\" });
            Check(unsafePlan.All(r=>r.Reason!="") && !RenameBatch.Apply(unsafePlan).Ok,"no parent-path injection");
            string a2 = plan[0].Destination, b2 = plan[1].Destination;
            File.WriteAllText(b2,"other app");
            var blocked = RenameBatch.Apply(plan);
            Check(!blocked.Ok && blocked.Applied.Count==0 && File.ReadAllText(a)=="alpha" && File.ReadAllText(b2)=="other app",
                "late target before commit leaves all sources untouched");
            File.Delete(b2);
            using (var hold = File.Open(b,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                var locked=RenameBatch.Apply(plan);
                Check(!locked.Ok && locked.Applied.Count==0 && File.Exists(a),"locked source fails before first move");
            }
            var result=RenameBatch.Apply(plan);
            if (!result.Ok) throw new InvalidOperationException("rename fixture " + result.Error);
            Check(result.Applied.Count==2 && !File.Exists(a) && !File.Exists(b) && File.ReadAllText(a2)=="alpha" && File.ReadAllText(b2)=="bravo",
                "real handle-based Unicode batch changes names and preserves content");
            foreach(var step in plan)
            {
                var prior=step.Reverse().File.Stamp;
                var post=LocalFiles.Inspect(step.Destination);
                Check(prior.SameFile(post),"keep final metadata for undo, including recycled destination names");
            }
            var reverse=plan.Select(s=>s.Reverse()).ToList();
            page.Finish(false,plan,result);
            Check(page.Get<Button>("Undo").IsEnabled && page.ExitNotice.Length>0,"session keeps undo information");
            var undone=RenameBatch.Apply(reverse);
            if (!undone.Ok) throw new InvalidOperationException("undo fixture " + undone.Error);
            page.Finish(true,reverse,undone);
            Check(!page.Get<Button>("Undo").IsEnabled && File.ReadAllText(a)=="alpha" && File.ReadAllText(b)=="bravo","restore both original names");
            // Rename the same two files twice, then walk the real undo stack.
            foreach (string prefix in new[]{"第一批_","第二批_"})
            {
                var consecutive=Planning.Read(new[]{a,b});
                page.AcceptFiles(consecutive);
                var next=Planning.Preview(consecutive,new Rules { Prefix=prefix });
                var renamed=RenameBatch.Apply(next);
                page.Finish(false,next,renamed);
                Check(renamed.Ok && renamed.Applied.Count==2,"stack another batch "+prefix);
                a=Path.Combine(temp,prefix+Path.GetFileName(a)); b=Path.Combine(temp,prefix+Path.GetFileName(b));
            }
            for(int k=0;k<2;k++)
            {
                var saved=page.PendingUndo;
                var reversed=RenameBatch.Apply(saved);
                page.Finish(true,saved,reversed);
                Check(reversed.Ok && reversed.Applied.Count==2,"undo stacked batch "+(k+1));
            }
            a=Path.Combine(temp,"相片2.txt"); b=Path.Combine(temp,"相片10.txt");
            Check(page.PendingUndo==null && File.ReadAllText(a)=="alpha" && File.ReadAllText(b)=="bravo",
                "two undos restore both files and clear the stack");
            rules.ByTime=false; rules.KeepOriginal=false;
            plan=Planning.Preview(Planning.Read(new[]{a,b}),rules);
            try
            {
                RenameBatch.BeforeMove = i=>{ if(i==1) File.WriteAllText(b2,"race"); };
                var raced=RenameBatch.Apply(plan);
                if (raced.Ok || raced.Restored!=1) throw new Exception("race outcome: " + raced.Error);
                Check(!raced.Ok && raced.Restored==1 && raced.Applied.Count==0 &&
                    File.ReadAllText(a)=="alpha" && File.ReadAllText(b2)=="race","no overwrite at system call; reverse prior rename");
                File.Delete(b2);
                plan=Planning.Preview(Planning.Read(new[]{a,b}),rules);
                RenameBatch.BeforeMove = i=>{ if(i==1) { File.WriteAllText(a,"newcomer"); File.WriteAllText(b2,"race"); } };
                var partial=RenameBatch.Apply(plan);
                Check(!partial.Ok && partial.Applied.Count==1 && File.ReadAllText(a)=="newcomer" &&
                    File.ReadAllText(a2)=="alpha" && File.ReadAllText(b2)=="race","rollback also respects an occupied original name");
                page.Finish(false,plan,partial);
                Check(page.Get<Button>("Undo").IsEnabled,"unrestored subset remains recoverable");
                RenameBatch.BeforeMove=null;
                File.Delete(a);
                File.Delete(b2);
                var pending=partial.Applied.Select(s=>s.Reverse()).ToList();
                var recovered=RenameBatch.Apply(pending);
                page.Finish(true,pending,recovered);
                Check(recovered.Ok && File.ReadAllText(a)=="alpha","retry only the remaining reversal");
            }
            finally { RenameBatch.BeforeMove=null; }
            plan=Planning.Preview(Planning.Read(new[]{a,b}),rules);
            File.AppendAllText(a," changed");
            Check(!RenameBatch.Apply(plan).Ok && !File.Exists(b2),"changed source invalidates stored preview");
            // Two-phase chained renumbering (002, 003 -> 001, 002) and undo
            string c1 = Path.Combine(temp, "shot_002.txt"), c2 = Path.Combine(temp, "shot_003.txt");
            File.WriteAllText(c1, "first");
            File.WriteAllText(c2, "second");
            var chainFiles = Planning.Read(new[] { c1, c2 });
            var chainPlan = Planning.Preview(chainFiles, new Rules { Number = true, Label = "shot_", Start = 1, Digits = 3 });
            Check(chainPlan.All(s => s.Reason == "") && chainPlan[0].To == "shot_001.txt" && chainPlan[1].To == "shot_002.txt",
                "chained renumbering allowed in preview");
            var chainRes = RenameBatch.Apply(chainPlan);
            Check(chainRes.Ok && chainRes.Applied.Count == 2
                && File.ReadAllText(Path.Combine(temp, "shot_001.txt")) == "first"
                && File.ReadAllText(Path.Combine(temp, "shot_002.txt")) == "second"
                && !File.Exists(c2), "two-phase chained rename preserves contents without collision");
            var chainUndo = RenameBatch.Apply(chainPlan.Select(s => s.Reverse()).ToList());
            Check(chainUndo.Ok && File.ReadAllText(c1) == "first" && File.ReadAllText(c2) == "second"
                && !File.Exists(Path.Combine(temp, "shot_001.txt")), "two-phase undo restores chained names");
            File.Delete(c1); File.Delete(c2);
            Check(File.ReadAllText(other)=="untouched","unrelated file unchanged");
            File.Delete(a); File.Delete(b); File.Delete(other); Directory.Delete(temp);
        }
    }
}
