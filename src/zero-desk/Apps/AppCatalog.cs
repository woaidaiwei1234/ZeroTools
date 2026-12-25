using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace Zero
{
    internal sealed class AppEntry
    {
        public string Name { get; set; }
        public string Publisher { get; set; }
        public string Version { get; set; }
        public string InstallLocation { get; set; }
        public string UninstallCommand { get; set; }
        public string QuietCommand { get; set; }
        public string RegistryHive { get; set; }
        public string RegistrySubKey { get; set; }
        public string PackageFullName { get; set; }
        public string InstallDate { get; set; }
        public long EstimatedBytes { get; set; }
        public bool IsStore { get; set; }
        public bool IsExample { get; set; }

        public string SourceLabel { get { return IsStore ? "商店应用" : (RegistryHive == "HKCU" ? "当前用户" : "桌面应用"); } }
        public string SizeText { get { return EstimatedBytes > 0 ? Ui.Bytes(EstimatedBytes) : "—"; } }
        public string DateText { get { return String.IsNullOrEmpty(InstallDate) ? "—" : InstallDate; } }
        public string PublisherText { get { return String.IsNullOrEmpty(Publisher) ? "—" : Publisher; } }
        public string VersionText { get { return String.IsNullOrEmpty(Version) ? "—" : Version; } }
        public string Tone { get { return IsStore ? "#3F62BB" : "#272B45"; } }
    }

    internal sealed class LeftoverItem
    {
        public bool Selected { get; set; }
        public string Path { get; set; }
        public string Kind { get; set; }
        public long SizeBytes { get; set; }
        public string Reason { get; set; }
        public string Risk { get; set; }
        public string RegistryHive { get; set; }
        public string RegistrySubKey { get; set; }
        public string Status { get; set; }

        public string SizeText { get { return Kind == "注册表" ? "注册表项" : Ui.Bytes(SizeBytes); } }
        public string Tone { get { return Risk == "需核对" ? "#975416" : Status == "已移入回收站" || Status == "已移除" ? "#117762" : "#326B62"; } }
    }

    internal sealed class CleanupOutcome
    {
        public int Removed, Skipped;
        public long ReclaimedBytes;
    }

    // Inspired by Bulk Crap Uninstaller (Apache-2.0): registry enumeration,
    // uninstall string normalization, and strict allowlisted leftover scanning.
    internal static class AppCatalog
    {
        static readonly HashSet<string> ProtectedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "windows", "system32", "syswow64", "winsxs", "microsoft", "microsoft corporation",
            "common files", "windowsapps", "windows defender", "windows nt", "windows powershell",
            "internet explorer", "temp", "tmp", "packages", "program files", "program files (x86)",
            "programdata", "users", "default", "public", "roaming", "local", "locallow",
            "google", "adobe", "jetbrains", "nvidia", "nvidia corporation", "amd", "intel",
            "mozilla", "valve", "steam", "dotnet", "python", "nodejs", "java", "oracle",
            "apple", "apple computer", "tencent", "alibaba", "bytedance", "netease",
            "drivers", "fonts", "logs", "cache", "appdata", "application data", "desktop",
            "documents", "downloads", "pictures", "videos", "music", "favorites", "start menu"
        };

        public static List<AppEntry> Examples()
        {
            return new List<AppEntry> {
                new AppEntry { Name = "Studio Video Editor 2026", Publisher = "Northwind Media", Version = "4.8.2",
                    InstallDate = "2026-10-14", EstimatedBytes = 642L * 1024 * 1024, InstallLocation = @"C:\Program Files\Northwind\VideoEditor",
                    RegistryHive = "HKLM64", IsExample = true },
                new AppEntry { Name = "Cloud Note Desktop", Publisher = "Paperless Lab", Version = "2.11.0",
                    InstallDate = "2026-11-02", EstimatedBytes = 218L * 1024 * 1024, InstallLocation = @"C:\Users\Demo\AppData\Local\CloudNote",
                    RegistryHive = "HKCU", IsExample = true },
                new AppEntry { Name = "Pixel Paint Classic", Publisher = "RasterWorks", Version = "1.9.4",
                    InstallDate = "2026-08-21", EstimatedBytes = 94L * 1024 * 1024, InstallLocation = @"C:\Program Files (x86)\PixelPaint",
                    RegistryHive = "HKLM32", IsExample = true },
                new AppEntry { Name = "Quick Weather Tile", Publisher = "Contoso Apps", Version = "3.2.15",
                    InstallDate = "2026-12-01", EstimatedBytes = 48L * 1024 * 1024, IsStore = true,
                    RegistryHive = "Store", IsExample = true }
            };
        }

        public static List<AppEntry> LoadInstalled(bool includeStore, CancellationToken token)
        {
            var seen = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);
            ReadUninstallRoot(RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM64", seen, token);
            ReadUninstallRoot(RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM32", seen, token);
            ReadUninstallRoot(RegistryHive.CurrentUser, RegistryView.Default, "HKCU", seen, token);
            if (includeStore) ReadStoreApps(seen, token);
            return seen.Values.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static void ReadUninstallRoot(RegistryHive hive, RegistryView view, string label, Dictionary<string, AppEntry> seen, CancellationToken token)
        {
            const string basePath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                using (var key = root.OpenSubKey(basePath))
                {
                    if (key == null) return;
                    foreach (string sub in key.GetSubKeyNames())
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            using (var item = key.OpenSubKey(sub))
                            {
                                if (item == null) continue;
                                object sysObj = item.GetValue("SystemComponent");
                                if (sysObj is int && (int)sysObj == 1) continue;
                                if (!String.IsNullOrEmpty(item.GetValue("ParentKeyName") as string)) continue;
                                string releaseType = item.GetValue("ReleaseType") as string ?? "";
                                if (releaseType.IndexOf("Update", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    releaseType.IndexOf("Hotfix", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                                string name = (item.GetValue("DisplayName") as string ?? "").Trim();
                                string uninstall = (item.GetValue("UninstallString") as string ?? "").Trim();
                                string quiet = (item.GetValue("QuietUninstallString") as string ?? "").Trim();
                                if (name.Length == 0 || (uninstall.Length == 0 && quiet.Length == 0)) continue;

                                string version = (item.GetValue("DisplayVersion") as string ?? "").Trim();
                                string publisher = (item.GetValue("Publisher") as string ?? "").Trim();
                                string loc = (item.GetValue("InstallLocation") as string ?? "").Trim().Trim('"');
                                string dateRaw = (item.GetValue("InstallDate") as string ?? "").Trim();
                                long bytes = 0;
                                object sizeObj = item.GetValue("EstimatedSize");
                                if (sizeObj != null)
                                {
                                    long kb;
                                    if (Int64.TryParse(Convert.ToString(sizeObj, CultureInfo.InvariantCulture), out kb) && kb > 0)
                                        bytes = kb * 1024L;
                                }
                                var entry = new AppEntry {
                                    Name = name,
                                    Publisher = publisher,
                                    Version = version,
                                    InstallLocation = loc,
                                    UninstallCommand = uninstall,
                                    QuietCommand = quiet,
                                    RegistryHive = label,
                                    RegistrySubKey = basePath + "\\" + sub,
                                    InstallDate = FormatDate(dateRaw),
                                    EstimatedBytes = bytes
                                };
                                string dedupKey = name + "|" + version + "|" + label;
                                if (!seen.ContainsKey(dedupKey)) seen.Add(dedupKey, entry);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        static void ReadStoreApps(Dictionary<string, AppEntry> seen, CancellationToken token)
        {
            try
            {
                string script = "Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.NonRemovable -and $_.SignatureKind -ne 'System' } | "
                    + "ForEach-Object { ($_.Name + \"`t\" + $_.PublisherId + \"`t\" + $_.Version + \"`t\" + $_.PackageFullName + \"`t\" + $_.InstallLocation) }";
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + script + "\"") {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                using (var proc = Process.Start(psi))
                {
                    if (proc == null) return;
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(5000);
                    foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        token.ThrowIfCancellationRequested();
                        string[] cols = line.Split('\t');
                        if (cols.Length < 4) continue;
                        string rawName = cols[0].Trim();
                        if (rawName.Length == 0 || rawName.StartsWith("Microsoft.Windows.", StringComparison.OrdinalIgnoreCase)) continue;
                        string friendly = rawName.Contains(".") ? rawName.Substring(rawName.LastIndexOf('.') + 1) : rawName;
                        string fullName = cols[3].Trim();
                        string key = "Store|" + fullName;
                        if (seen.ContainsKey(key)) continue;
                        seen.Add(key, new AppEntry {
                            Name = friendly + " (" + rawName + ")",
                            Publisher = cols[1].Trim(),
                            Version = cols[2].Trim(),
                            PackageFullName = fullName,
                            InstallLocation = cols.Length > 4 ? cols[4].Trim() : "",
                            RegistryHive = "Store",
                            IsStore = true
                        });
                    }
                }
            }
            catch { }
        }

        internal static string FormatDate(string raw)
        {
            if (raw != null && raw.Length == 8 && raw.All(Char.IsDigit))
                return raw.Substring(0, 4) + "-" + raw.Substring(4, 2) + "-" + raw.Substring(6, 2);
            return raw ?? "";
        }

        internal static bool ParseCommand(string raw, out string fileName, out string arguments)
        {
            fileName = "";
            arguments = "";
            if (String.IsNullOrWhiteSpace(raw)) return false;
            string cmd = raw.Trim();

            // Normalize MSI repair/install switches (/I) into uninstall (/X).
            if (cmd.StartsWith("msiexec", StringComparison.OrdinalIgnoreCase) ||
                cmd.IndexOf("msiexec.exe", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var guid = Regex.Match(cmd, @"\{[0-9A-Fa-f-]{36}\}");
                if (guid.Success)
                {
                    fileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe");
                    arguments = "/X" + guid.Value;
                    return true;
                }
            }

            if (cmd[0] == '"')
            {
                int close = cmd.IndexOf('"', 1);
                if (close > 1)
                {
                    fileName = cmd.Substring(1, close - 1).Trim();
                    arguments = cmd.Substring(close + 1).Trim();
                    return fileName.Length > 0;
                }
            }

            int exeIdx = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0)
            {
                int end = exeIdx + 4;
                if (end == cmd.Length || Char.IsWhiteSpace(cmd[end]))
                {
                    fileName = cmd.Substring(0, end).Trim().Trim('"');
                    arguments = end < cmd.Length ? cmd.Substring(end).Trim() : "";
                    return fileName.Length > 0;
                }
            }

            int space = cmd.IndexOf(' ');
            if (space > 0)
            {
                fileName = cmd.Substring(0, space).Trim();
                arguments = cmd.Substring(space + 1).Trim();
            }
            else
            {
                fileName = cmd;
                arguments = "";
            }
            return fileName.Length > 0;
        }

        public static Process LaunchUninstaller(AppEntry app)
        {
            if (app.IsExample) throw new InvalidOperationException("当前为示例模式，请先读取本机应用。");
            if (app.IsStore)
            {
                if (String.IsNullOrWhiteSpace(app.PackageFullName) || !Regex.IsMatch(app.PackageFullName, @"^[A-Za-z0-9._-]+$"))
                    throw new IOException("无法识别商店应用包名。");
                var psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"Remove-AppxPackage -Package '" + app.PackageFullName + "'\"") {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                return Process.Start(psi);
            }
            string exe, args;
            if (!ParseCommand(app.UninstallCommand, out exe, out args))
                throw new IOException("无法解析该应用的卸载命令。");
            var start = new ProcessStartInfo(exe, args) { UseShellExecute = true };
            return Process.Start(start);
        }

        internal static bool IsSafeLeftoverCandidate(string folderName)
        {
            if (String.IsNullOrWhiteSpace(folderName)) return false;
            string clean = folderName.Trim();
            if (clean.Length < 3) return false;
            if (ProtectedNames.Contains(clean)) return false;
            return true;
        }

        internal static string NormalizeToken(string text)
        {
            if (String.IsNullOrWhiteSpace(text)) return "";
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (Char.IsLetterOrDigit(c)) sb.Append(Char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        static long FolderSize(string dir, CancellationToken token, int maxFiles)
        {
            long sum = 0;
            int count = 0;
            var stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0 && count < maxFiles)
            {
                token.ThrowIfCancellationRequested();
                string cur = stack.Pop();
                try
                {
                    if (LocalFiles.Skip(File.GetAttributes(cur))) continue;
                    foreach (string f in Directory.EnumerateFiles(cur))
                    {
                        if (++count > maxFiles) break;
                        try
                        {
                            var info = new FileInfo(f);
                            if (!LocalFiles.Skip(info.Attributes)) sum += info.Length;
                        }
                        catch { }
                    }
                    foreach (string sub in Directory.EnumerateDirectories(cur))
                    {
                        try
                        {
                            if (!LocalFiles.Skip(File.GetAttributes(sub))) stack.Push(sub);
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return sum;
        }

        static bool IsSafeInstallDirectory(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return false;
            try
            {
                string full = LocalFiles.LocalPath(path).TrimEnd('\\');
                string root = Path.GetPathRoot(full).TrimEnd('\\');
                if (String.Equals(full, root, StringComparison.OrdinalIgnoreCase)) return false;
                string[] parts = full.Substring(root.Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) return false; // Never target top-level C:\Program Files or C:\Windows
                string leaf = parts[parts.Length - 1];
                if (!IsSafeLeftoverCandidate(leaf)) return false;
                if (String.Equals(parts[0], "Windows", StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            }
            catch { return false; }
        }

        public static List<LeftoverItem> ScanLeftovers(AppEntry app, CancellationToken token, IEnumerable<string> customRoots = null)
        {
            var found = new List<LeftoverItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (app == null || app.IsExample) return found;

            // 1. Original install folder (only if safe non-system subdirectory).
            if (!String.IsNullOrWhiteSpace(app.InstallLocation) && IsSafeInstallDirectory(app.InstallLocation))
            {
                try
                {
                    string full = LocalFiles.LocalPath(app.InstallLocation);
                    if (Directory.Exists(full) && !LocalFiles.Skip(File.GetAttributes(full)) && seen.Add(full))
                    {
                        found.Add(new LeftoverItem {
                            Selected = false,
                            Path = full,
                            Kind = "目录",
                            SizeBytes = FolderSize(full, token, 4000),
                            Reason = "原安装目录（请确认卸载已完成）",
                            Risk = "需核对",
                            Status = "待确认"
                        });
                    }
                }
                catch { }
            }

            // Build strict match tokens from app display name (excluding version numbers).
            string strippedName = Regex.Replace(app.Name ?? "", @"\s+\d+(?:\.\d+)*.*$", "").Trim();
            string appNorm = NormalizeToken(strippedName);
            var scanRoots = new List<Tuple<string, string>>();
            if (customRoots != null)
            {
                foreach (string r in customRoots) scanRoots.Add(Tuple.Create(r, "配置/缓存目录"));
            }
            else
            {
                scanRoots.Add(Tuple.Create(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalAppData 残留"));
                scanRoots.Add(Tuple.Create(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Roaming AppData 残留"));
                scanRoots.Add(Tuple.Create(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ProgramData 残留"));
            }

            if (appNorm.Length >= 4 && IsSafeLeftoverCandidate(strippedName))
            {
                foreach (var pair in scanRoots)
                {
                    token.ThrowIfCancellationRequested();
                    string root = pair.Item1;
                    if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                    try
                    {
                        foreach (string sub in Directory.EnumerateDirectories(root))
                        {
                            token.ThrowIfCancellationRequested();
                            string leaf = Path.GetFileName(sub);
                            if (!IsSafeLeftoverCandidate(leaf)) continue;
                            string leafNorm = NormalizeToken(leaf);
                            if (leafNorm.Length < 4) continue;
                            bool exact = String.Equals(leafNorm, appNorm, StringComparison.OrdinalIgnoreCase);
                            if (!exact) continue;
                            if (LocalFiles.Skip(File.GetAttributes(sub)) || !seen.Add(sub)) continue;
                            found.Add(new LeftoverItem {
                                Selected = true,
                                Path = sub,
                                Kind = "目录",
                                SizeBytes = FolderSize(sub, token, 4000),
                                Reason = pair.Item2 + "（精确同名匹配）",
                                Risk = "低风险",
                                Status = "待确认"
                            });
                        }
                    }
                    catch { }
                }
            }

            // 3. Dead .lnk shortcuts on Desktop / Start Menu pointing into a missing install folder.
            if (!app.IsStore && customRoots == null && !String.IsNullOrWhiteSpace(app.InstallLocation) && IsSafeInstallDirectory(app.InstallLocation))
            {
                ScanDeadShortcuts(app.InstallLocation, found, seen, token);
            }

            // 4. Orphaned Uninstall registry key when uninstaller binary no longer exists.
            if (!app.IsStore && !String.IsNullOrEmpty(app.RegistrySubKey) && customRoots == null)
            {
                string exe, args;
                bool missingExe = ParseCommand(app.UninstallCommand, out exe, out args)
                    && exe.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) < 0
                    && Path.IsPathRooted(exe) && !File.Exists(exe);
                bool missingDir = String.IsNullOrEmpty(app.InstallLocation) || !Directory.Exists(app.InstallLocation);
                if (missingExe && missingDir)
                {
                    found.Add(new LeftoverItem {
                        Selected = false,
                        Path = app.RegistryHive + "\\" + app.RegistrySubKey,
                        Kind = "注册表",
                        SizeBytes = 0,
                        Reason = "卸载程序与安装目录均已消失的孤儿注册表项",
                        Risk = "需核对",
                        RegistryHive = app.RegistryHive,
                        RegistrySubKey = app.RegistrySubKey,
                        Status = "待确认"
                    });
                }
            }

            return found.OrderByDescending(i => i.SizeBytes).ToList();
        }

        public static CleanupOutcome RemoveLeftovers(IList<LeftoverItem> items, CancellationToken token)
        {
            var outcome = new CleanupOutcome();
            foreach (var item in items)
            {
                token.ThrowIfCancellationRequested();
                if (!item.Selected) continue;
                try
                {
                    if (item.Kind == "注册表")
                    {
                        RemoveRegistryEntry(item.RegistryHive, item.RegistrySubKey);
                        item.Status = "已移除";
                        item.Selected = false;
                        outcome.Removed++;
                    }
                    else
                    {
                        if (LocalFiles.MoveToRecycleBin(item.Path))
                        {
                            item.Status = "已移入回收站";
                            item.Selected = false;
                            outcome.Removed++;
                            outcome.ReclaimedBytes += item.SizeBytes;
                        }
                        else
                        {
                            item.Status = "跳过（无权限或已不存在）";
                            outcome.Skipped++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    item.Status = "跳过：" + Ui.Line(ex.Message);
                    outcome.Skipped++;
                }
            }
            return outcome;
        }

        static void RemoveRegistryEntry(string hiveLabel, string subKey)
        {
            if (String.IsNullOrEmpty(subKey) || !subKey.StartsWith(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("仅允许清理 Uninstall 子项。");
            RegistryHive hive = hiveLabel == "HKCU" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
            RegistryView view = hiveLabel == "HKLM32" ? RegistryView.Registry32 : hiveLabel == "HKLM64" ? RegistryView.Registry64 : RegistryView.Default;
            using (var root = RegistryKey.OpenBaseKey(hive, view))
            {
                root.DeleteSubKeyTree(subKey, false);
            }
        }

        static void ScanDeadShortcuts(string installDir, List<LeftoverItem> found, HashSet<string> seen, CancellationToken token)
        {
            string normalizedDir;
            try { normalizedDir = LocalFiles.LocalPath(installDir).TrimEnd('\\') + "\\"; }
            catch { return; }
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            object shell = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                string[] folders = new[] {
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs)
                };
                foreach (string dir in folders)
                {
                    if (String.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                    foreach (string lnk in Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories))
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            object sc = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                            if (sc == null) continue;
                            string target = sc.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, sc, null) as string ?? "";
                            if (target.Length > 0 && target.StartsWith(normalizedDir, StringComparison.OrdinalIgnoreCase) && !File.Exists(target) && seen.Add(lnk))
                            {
                                found.Add(new LeftoverItem {
                                    Selected = true,
                                    Path = lnk,
                                    Kind = "快捷方式",
                                    SizeBytes = new FileInfo(lnk).Length,
                                    Reason = "指向已消失安装目录的失效快捷方式",
                                    Risk = "低风险",
                                    Status = "待确认"
                                });
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            finally
            {
                if (shell != null) try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); } catch { }
            }
        }

        public static void ExportCsv(IList<AppEntry> apps, string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("应用名称,发布商,版本,安装日期,估算大小,来源,安装路径");
            foreach (var a in apps)
            {
                sb.Append(CsvCell(a.Name)).Append(',')
                  .Append(CsvCell(a.Publisher)).Append(',')
                  .Append(CsvCell(a.Version)).Append(',')
                  .Append(CsvCell(a.InstallDate)).Append(',')
                  .Append(CsvCell(a.SizeText)).Append(',')
                  .Append(CsvCell(a.SourceLabel)).Append(',')
                  .AppendLine(CsvCell(a.InstallLocation));
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        static string CsvCell(string value)
        {
            string s = value ?? "";
            if (s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0) return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }
    }
}
