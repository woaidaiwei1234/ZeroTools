using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Controls;

namespace Zero
{
    internal static partial class Tests
    {
        static void RunSweep(Desk desk)
        {
            var page = desk.Pages.OfType<SweepPage>().Single();
            desk.ShowPage(desk.Pages.IndexOf(page));

            // 1. Default rules sanity
            var defaults = SweepEngine.DefaultCategories();
            Check(defaults.Count >= 8 && defaults.Any(c => c.Id == "user-temp" && c.Selected)
                && defaults.Any(c => c.Id == "recycle-bin" && !c.Selected && c.Safety == "需确认"),
                "default C: sweep rules keep risky categories opt-in");

            // 2. End-to-end scan & clean in isolated fixture folder (direct delete to avoid touching user Recycle Bin)
            string root = Fixture();
            string sub = Path.Combine(root, "nested");
            Directory.CreateDirectory(sub);
            string f1 = Path.Combine(root, "a.tmp");
            string f2 = Path.Combine(sub, "b.tmp");
            string keep = Path.Combine(root, "keep.txt");
            File.WriteAllBytes(f1, new byte[4096]);
            File.WriteAllBytes(f2, new byte[8192]);
            File.WriteAllText(keep, "do not touch");

            var catAll = new SweepCategory { Id = "test-all", Name = "测试临时目录", Safety = "安全", Selected = true };
            catAll.Roots.Add(sub);
            var catPat = new SweepCategory { Id = "test-pat", Name = "测试通配清理", Safety = "安全", Selected = true, Patterns = new[] { "*.tmp" } };
            catPat.Roots.Add(root);

            var cats = new List<SweepCategory> { catAll, catPat };
            SweepEngine.Scan(cats, CancellationToken.None, null);
            Check(catAll.FileCount == 1 && catAll.TotalBytes == 8192, "scan recursive category");
            Check(catPat.FileCount == 1 && catPat.TotalBytes == 4096, "scan pattern-filtered category ignores keep.txt");

            var summary = SweepEngine.Clean(cats, false, CancellationToken.None, null);
            Check(summary.RemovedFiles == 2 && summary.ReclaimedBytes == 12288 && !File.Exists(f1) && !File.Exists(f2) && File.Exists(keep),
                "clean removes targeted files while preserving unmatched files and root folder");
            Check(Directory.Exists(root) && Directory.Exists(sub), "rule roots are never deleted");

            // 3. UI example & screenshot
            page.ShowExamples();
            Dispatch();
            Check(page.Get<DataGrid>("Table").Items.Count >= 5 && !page.Get<Button>("Clean").IsEnabled,
                "sweep example mode disables real clean button");
            Snap(desk, "sweep");

            Directory.Delete(root, true);
        }
    }
}
