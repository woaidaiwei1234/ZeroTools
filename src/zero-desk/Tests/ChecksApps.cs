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
        static void RunApps(Desk desk)
        {
            var page = desk.Pages.OfType<AppsPage>().Single();
            desk.ShowPage(desk.Pages.IndexOf(page));

            // 1. Uninstall command parser tests (quoted, MSI /I -> /X, unquoted with spaces)
            string exe, args;
            Check(AppCatalog.ParseCommand("\"C:\\Program Files\\Demo App\\uninst.exe\" /S", out exe, out args)
                && exe == @"C:\Program Files\Demo App\uninst.exe" && args == "/S", "parse quoted uninstall command");
            Check(AppCatalog.ParseCommand("MsiExec.exe /I{12345678-1234-1234-1234-1234567890AB}", out exe, out args)
                && exe.EndsWith("msiexec.exe", StringComparison.OrdinalIgnoreCase)
                && args == "/X{12345678-1234-1234-1234-1234567890AB}", "normalize MSI /I to /X");
            Check(AppCatalog.ParseCommand(@"C:\Tools\My App\uninstall.exe --quiet", out exe, out args)
                && exe == @"C:\Tools\My App\uninstall.exe" && args == "--quiet", "parse unquoted .exe path with spaces");
            Check(AppCatalog.FormatDate("20261225") == "2026-12-25", "format registry install date");

            // 2. Protected names & leftover scan safety in isolated temp roots
            Check(!AppCatalog.IsSafeLeftoverCandidate("Windows") && !AppCatalog.IsSafeLeftoverCandidate("Microsoft")
                && !AppCatalog.IsSafeLeftoverCandidate("Google") && AppCatalog.IsSafeLeftoverCandidate("CloudNote"),
                "protected vendor and system directories excluded");

            string root = Fixture();
            string matchDir = Path.Combine(root, "CloudNote");
            string safeDir = Path.Combine(root, "Microsoft");
            string otherDir = Path.Combine(root, "UnrelatedApp");
            Directory.CreateDirectory(matchDir);
            Directory.CreateDirectory(safeDir);
            Directory.CreateDirectory(otherDir);
            File.WriteAllText(Path.Combine(matchDir, "cache.dat"), new string('x', 2048));
            File.WriteAllText(Path.Combine(safeDir, "keep.dat"), "protected");

            var fakeApp = new AppEntry { Name = "CloudNote 2.11.0", Publisher = "Paperless Lab", IsExample = false };
            var leftovers = AppCatalog.ScanLeftovers(fakeApp, CancellationToken.None, new[] { root });
            Check(leftovers.Count == 1 && leftovers[0].Path == matchDir && leftovers[0].SizeBytes == 2048 && leftovers[0].Selected,
                "exact leftover match without touching protected or unrelated dirs");

            // 3. CSV export + UI example rendering, search filter, and screenshot
            string csvPath = Path.Combine(root, "apps.csv");
            AppCatalog.ExportCsv(AppCatalog.Examples(), csvPath);
            string csvText = File.ReadAllText(csvPath, System.Text.Encoding.UTF8);
            Check(csvText.Contains("Studio Video Editor 2026") && csvText.Contains("2026-10-14"), "export apps list to UTF-8 CSV");
            page.ShowExamples();
            Dispatch();
            Check(page.Get<DataGrid>("Table").Items.Count == 4, "apps page shows examples by default");
            Click(page.Get<Button>("SortDate"));
            Check(((AppEntry)page.Get<DataGrid>("Table").Items[0]).InstallDate == "2026-12-01", "sort apps by install date");
            page.Get<TextBox>("Filter").Text = "Cloud";
            Check(page.Get<DataGrid>("Table").Items.Count == 1, "apps filter narrows list");
            page.Get<TextBox>("Filter").Clear();
            Snap(desk, "apps");

            // Clean up fixture directly so test does not pollute user Recycle Bin
            Directory.Delete(root, true);
        }
    }
}
