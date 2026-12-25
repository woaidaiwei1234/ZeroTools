using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Zero
{
    internal sealed class SweepFile
    {
        public string FullPath { get; set; }
        public string Name { get { return Path.GetFileName(FullPath); } }
        public string Folder { get { return Path.GetDirectoryName(FullPath) ?? ""; } }
        public long Size { get; set; }
        public string SizeText { get { return Ui.Bytes(Size); } }
    }

    internal sealed class SweepCategory
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Group { get; set; }
        public string Safety { get; set; }
        public string Description { get; set; }
        public bool Selected { get; set; }
        public bool IsRecycleBin { get; set; }
        public string[] Patterns { get; set; }
        public List<string> Roots = new List<string>();
        public List<SweepFile> PreviewFiles = new List<SweepFile>();
        public int FileCount { get; set; }
        public long TotalBytes { get; set; }
        public int SkippedCount { get; set; }
        public string State { get; set; }

        public string SizeText { get { return Ui.Bytes(TotalBytes); } }
        public string CountText { get { return FileCount.ToString("N0") + " 项"; } }
        public string Tone
        {
            get
            {
                if (State != null && State.StartsWith("已清理")) return "#117762";
                return Safety == "需确认" ? "#975416" : "#326B62";
            }
        }
    }

    internal sealed class SweepSummary
    {
        public long DriveCapacity, DriveFreeBefore, DriveFreeAfter;
        public long ReclaimedBytes;
        public int RemovedFiles, SkippedFiles, CleanedCategories;
        public bool Cancelled;
    }

    // Inspired by krezio/roomy (MIT) and danilovl/win-cleaner (MIT):
    // categorized safe cache & temp rules on C: with read-only preview first.
    internal static class SweepEngine
    {
        const int MaxFilesPerCategory = 100000;
        const int MaxPreviewFiles = 200;

        [StructLayout(LayoutKind.Sequential)]
        struct RecycleBinInfo
        {
            public int Size;
            public long Bytes;
            public long Items;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHQueryRecycleBinW(string rootPath, ref RecycleBinInfo info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHEmptyRecycleBinW(IntPtr hwnd, string rootPath, uint flags);

        public static void ReadSystemDrive(out long capacity, out long free)
        {
            capacity = 0;
            free = 0;
            try
            {
                string sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
                var drive = new DriveInfo(sysRoot);
                if (drive.IsReady)
                {
                    capacity = drive.TotalSize;
                    free = drive.AvailableFreeSpace;
                }
            }
            catch { }
        }

        static void AddIfExists(List<string> roots, string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return;
            try
            {
                if (Directory.Exists(path) && !LocalFiles.Skip(File.GetAttributes(path)))
                    roots.Add(path);
            }
            catch { }
        }

        static void AddBrowserProfiles(List<string> roots, string userDataDir)
        {
            if (String.IsNullOrWhiteSpace(userDataDir) || !Directory.Exists(userDataDir)) return;
            string[] subCaches = new[] {
                @"Cache\Cache_Data", "Cache", @"Code Cache", "GPUCache", "GrShaderCache", "ShaderCache", @"Service Worker\CacheStorage"
            };
            try
            {
                foreach (string profile in Directory.EnumerateDirectories(userDataDir))
                {
                    string leaf = Path.GetFileName(profile);
                    if (!String.Equals(leaf, "Default", StringComparison.OrdinalIgnoreCase) &&
                        !leaf.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (string sub in subCaches) AddIfExists(roots, Path.Combine(profile, sub));
                }
            }
            catch { }
        }

        public static List<SweepCategory> DefaultCategories()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string tempDir = Path.GetTempPath();
            string progX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

            var list = new List<SweepCategory>();

            // 1. User temp
            var userTemp = new SweepCategory {
                Id = "user-temp", Name = "用户临时文件", Group = "系统", Safety = "安全", Selected = true,
                Description = "当前用户的 %TEMP% 目录缓存与安装包解压残留。", State = "待扫描"
            };
            AddIfExists(userTemp.Roots, tempDir);
            list.Add(userTemp);

            // 2. System temp
            var sysTemp = new SweepCategory {
                Id = "sys-temp", Name = "Windows 系统临时文件", Group = "系统", Safety = "安全", Selected = true,
                Description = "C:\\Windows\\Temp 下的临时文件（自动跳过占用或受保护项）。", State = "待扫描"
            };
            AddIfExists(sysTemp.Roots, Path.Combine(winDir, "Temp"));
            list.Add(sysTemp);

            // 3. Browser caches (strictly cache folders only, never cookies/bookmarks/passwords)
            var browser = new SweepCategory {
                Id = "browser-cache", Name = "浏览器网页与脚本缓存", Group = "浏览器", Safety = "安全", Selected = true,
                Description = "Edge / Chrome / Brave / Firefox 的 Cache 与 GPUCache，不碰登录态、书签和密码。", State = "待扫描"
            };
            AddBrowserProfiles(browser.Roots, Path.Combine(local, @"Microsoft\Edge\User Data"));
            AddBrowserProfiles(browser.Roots, Path.Combine(local, @"Google\Chrome\User Data"));
            AddBrowserProfiles(browser.Roots, Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data"));
            string ffRoot = Path.Combine(local, @"Mozilla\Firefox\Profiles");
            if (Directory.Exists(ffRoot))
            {
                try
                {
                    foreach (string prof in Directory.EnumerateDirectories(ffRoot))
                        AddIfExists(browser.Roots, Path.Combine(prof, "cache2"));
                }
                catch { }
            }
            list.Add(browser);

            // 4. GPU shader caches
            var gpu = new SweepCategory {
                Id = "gpu-cache", Name = "显卡着色器缓存", Group = "系统", Safety = "安全", Selected = true,
                Description = "DirectX / NVIDIA / AMD / Intel 着色器缓存，清理后按需自动重建。", State = "待扫描"
            };
            AddIfExists(gpu.Roots, Path.Combine(local, "D3DSCache"));
            AddIfExists(gpu.Roots, Path.Combine(local, @"NVIDIA\DXCache"));
            AddIfExists(gpu.Roots, Path.Combine(local, @"NVIDIA\GLCache"));
            AddIfExists(gpu.Roots, Path.Combine(local, @"AMD\DxCache"));
            AddIfExists(gpu.Roots, Path.Combine(local, @"Intel\ShaderCache"));
            list.Add(gpu);

            // 5. WER & CrashDumps
            var wer = new SweepCategory {
                Id = "wer-dumps", Name = "错误报告与崩溃转储", Group = "系统", Safety = "安全", Selected = true,
                Description = "应用崩溃日志与 Windows 错误报告归档。", State = "待扫描"
            };
            AddIfExists(wer.Roots, Path.Combine(local, "CrashDumps"));
            AddIfExists(wer.Roots, Path.Combine(progData, @"Microsoft\Windows\WER\ReportArchive"));
            AddIfExists(wer.Roots, Path.Combine(progData, @"Microsoft\Windows\WER\ReportQueue"));
            list.Add(wer);

            // 6. Explorer thumbnail caches
            var thumbs = new SweepCategory {
                Id = "thumbs", Name = "缩略图与图标缓存", Group = "系统", Safety = "安全", Selected = true,
                Description = "资源管理器缩略图缓存文件（thumbcache_*.db），重建无损。", State = "待扫描",
                Patterns = new[] { "thumbcache_*.db", "iconcache_*.db" }
            };
            AddIfExists(thumbs.Roots, Path.Combine(local, @"Microsoft\Windows\Explorer"));
            list.Add(thumbs);

            // 7. Common desktop app caches (Roomy-inspired)
            var apps = new SweepCategory {
                Id = "app-cache", Name = "常见桌面应用缓存", Group = "开发与应用", Safety = "安全", Selected = true,
                Description = "VS Code、Discord、Spotify、Steam 的纯缓存目录，不影响账号与配置。", State = "待扫描"
            };
            foreach (string sub in new[] { "Cache", "CachedData", "Code Cache", "GPUCache" })
                AddIfExists(apps.Roots, Path.Combine(roaming, "Code", sub));
            foreach (string sub in new[] { "Cache", "Code Cache", "GPUCache" })
                AddIfExists(apps.Roots, Path.Combine(roaming, "discord", sub));
            AddIfExists(apps.Roots, Path.Combine(local, @"Spotify\Storage"));
            if (!String.IsNullOrEmpty(progX86))
                AddIfExists(apps.Roots, Path.Combine(progX86, @"Steam\appcache\httpcache"));
            list.Add(apps);

            // 8. Package manager caches (opt-in)
            var dev = new SweepCategory {
                Id = "dev-cache", Name = "开发包管理器缓存", Group = "开发与应用", Safety = "需确认", Selected = false,
                Description = "npm / pip / Yarn 本地下载缓存，清理后下次装包需重新拉取。", State = "待扫描"
            };
            AddIfExists(dev.Roots, Path.Combine(local, "npm-cache"));
            AddIfExists(dev.Roots, Path.Combine(roaming, "npm-cache"));
            AddIfExists(dev.Roots, Path.Combine(local, @"pip\Cache"));
            AddIfExists(dev.Roots, Path.Combine(local, @"Yarn\Cache"));
            list.Add(dev);

            // 9. Windows Update & Delivery Optimization cache (opt-in)
            var wu = new SweepCategory {
                Id = "win-update", Name = "Windows 更新与传递缓存", Group = "系统", Safety = "需确认", Selected = false,
                Description = "SoftwareDistribution\\Download 与传递优化缓存（通常需要管理员权限清理）。", State = "待扫描"
            };
            AddIfExists(wu.Roots, Path.Combine(winDir, @"SoftwareDistribution\Download"));
            AddIfExists(wu.Roots, Path.Combine(winDir, @"SoftwareDistribution\DeliveryOptimization\Cache"));
            list.Add(wu);

            // 10. Recycle Bin (opt-in)
            var bin = new SweepCategory {
                Id = "recycle-bin", Name = "C 盘回收站", Group = "回收站", Safety = "需确认", Selected = false, IsRecycleBin = true,
                Description = "清空 C 盘回收站中已删除的文件（清空后无法直接还原）。", State = "待扫描"
            };
            list.Add(bin);

            return list;
        }

        public static List<SweepCategory> ExampleCategories()
        {
            var c1 = new SweepCategory { Id = "user-temp", Name = "用户临时文件", Group = "系统", Safety = "安全", Selected = true,
                FileCount = 412, TotalBytes = 685L * 1024 * 1024, State = "可清理", Description = "当前用户临时解压与缓存文件。" };
            c1.PreviewFiles.Add(new SweepFile { FullPath = @"C:\Users\Demo\AppData\Local\Temp\installer-cache.tmp", Size = 248L * 1024 * 1024 });
            c1.PreviewFiles.Add(new SweepFile { FullPath = @"C:\Users\Demo\AppData\Local\Temp\render-preview.bin", Size = 136L * 1024 * 1024 });
            var c2 = new SweepCategory { Id = "browser-cache", Name = "浏览器网页与脚本缓存", Group = "浏览器", Safety = "安全", Selected = true,
                FileCount = 2890, TotalBytes = 1420L * 1024 * 1024, State = "可清理", Description = "Edge / Chrome 网页与脚本缓存，不碰书签和密码。" };
            c2.PreviewFiles.Add(new SweepFile { FullPath = @"C:\Users\Demo\AppData\Local\Microsoft\Edge\User Data\Default\Cache\f_001a2c", Size = 42L * 1024 * 1024 });
            var c3 = new SweepCategory { Id = "gpu-cache", Name = "显卡着色器缓存", Group = "系统", Safety = "安全", Selected = true,
                FileCount = 148, TotalBytes = 512L * 1024 * 1024, State = "可清理", Description = "DirectX / NVIDIA / AMD 着色器缓存。" };
            var c4 = new SweepCategory { Id = "app-cache", Name = "常见桌面应用缓存", Group = "开发与应用", Safety = "安全", Selected = true,
                FileCount = 960, TotalBytes = 830L * 1024 * 1024, State = "可清理", Description = "VS Code、Discord、Spotify 媒体缓存。" };
            var c5 = new SweepCategory { Id = "win-update", Name = "Windows 更新下载缓存", Group = "系统", Safety = "需确认", Selected = false,
                FileCount = 64, TotalBytes = 1920L * 1024 * 1024, State = "可清理", Description = "系统更新已下载安装包缓存。" };
            var c6 = new SweepCategory { Id = "recycle-bin", Name = "C 盘回收站", Group = "回收站", Safety = "需确认", Selected = false, IsRecycleBin = true,
                FileCount = 37, TotalBytes = 940L * 1024 * 1024, State = "可清理", Description = "回收站内已删除文件。" };
            return new List<SweepCategory> { c1, c2, c3, c4, c5, c6 };
        }

        public static void Scan(IList<SweepCategory> categories, CancellationToken token, IProgress<string> progress, bool skipRecent = false)
        {
            DateTime cutoff = skipRecent ? DateTime.UtcNow.AddHours(-24) : DateTime.MaxValue;
            var watch = Stopwatch.StartNew();
            foreach (var cat in categories)
            {
                token.ThrowIfCancellationRequested();
                cat.FileCount = 0;
                cat.TotalBytes = 0;
                cat.SkippedCount = 0;
                cat.PreviewFiles.Clear();
                if (progress != null) progress.Report("正在扫描 · " + cat.Name);

                if (cat.IsRecycleBin)
                {
                    string sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
                    var info = new RecycleBinInfo { Size = Marshal.SizeOf(typeof(RecycleBinInfo)) };
                    if (SHQueryRecycleBinW(sysRoot, ref info) == 0)
                    {
                        cat.TotalBytes = Math.Max(0, info.Bytes);
                        cat.FileCount = (int)Math.Min(Int32.MaxValue, Math.Max(0, info.Items));
                    }
                    cat.State = cat.TotalBytes > 0 ? "可清理" : "已清空";
                    continue;
                }

                var top = new List<SweepFile>();
                foreach (string root in cat.Roots.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    token.ThrowIfCancellationRequested();
                    if (!Directory.Exists(root)) continue;
                    ScanDirectory(root, cat, top, skipRecent, cutoff, token, watch, progress);
                }
                top.Sort((a, b) => b.Size.CompareTo(a.Size));
                if (top.Count > MaxPreviewFiles) top.RemoveRange(MaxPreviewFiles, top.Count - MaxPreviewFiles);
                cat.PreviewFiles = top;
                cat.State = cat.FileCount > 0 ? "可清理" : "很干净";
            }
        }

        static void ScanDirectory(string root, SweepCategory cat, List<SweepFile> top, bool skipRecent, DateTime cutoff, CancellationToken token, Stopwatch watch, IProgress<string> progress)
        {
            var stack = new Stack<string>();
            stack.Push(root);
            bool patternMode = cat.Patterns != null && cat.Patterns.Length > 0;
            while (stack.Count > 0 && cat.FileCount < MaxFilesPerCategory)
            {
                token.ThrowIfCancellationRequested();
                string dir = stack.Pop();
                try
                {
                    if (LocalFiles.Skip(File.GetAttributes(dir))) { cat.SkippedCount++; continue; }
                    IEnumerable<string> files;
                    if (patternMode)
                    {
                        var matched = new List<string>();
                        foreach (string pat in cat.Patterns)
                        {
                            try { matched.AddRange(Directory.EnumerateFiles(dir, pat)); }
                            catch { cat.SkippedCount++; }
                        }
                        files = matched.Distinct(StringComparer.OrdinalIgnoreCase);
                    }
                    else
                    {
                        files = Directory.EnumerateFiles(dir);
                    }

                    foreach (string f in files)
                    {
                        token.ThrowIfCancellationRequested();
                        if (cat.FileCount >= MaxFilesPerCategory) break;
                        try
                        {
                            var fi = new FileInfo(f);
                            if (LocalFiles.Skip(fi.Attributes)) { cat.SkippedCount++; continue; }
                            if (skipRecent && fi.LastWriteTimeUtc > cutoff) { cat.SkippedCount++; continue; }
                            long sz = fi.Length;
                            cat.FileCount++;
                            cat.TotalBytes += sz;
                            if (top.Count < MaxPreviewFiles * 2) top.Add(new SweepFile { FullPath = f, Size = sz });
                            if (progress != null && watch.ElapsedMilliseconds >= 180)
                            {
                                progress.Report("正在扫描 · " + cat.Name + "（" + cat.FileCount.ToString("N0") + " 项）");
                                watch.Restart();
                            }
                        }
                        catch { cat.SkippedCount++; }
                    }

                    if (!patternMode)
                    {
                        foreach (string sub in Directory.EnumerateDirectories(dir))
                        {
                            try
                            {
                                if (!LocalFiles.Skip(File.GetAttributes(sub))) stack.Push(sub);
                                else cat.SkippedCount++;
                            }
                            catch { cat.SkippedCount++; }
                        }
                    }
                }
                catch { cat.SkippedCount++; }
            }
        }

        public static SweepSummary Clean(IList<SweepCategory> categories, bool toRecycleBin, CancellationToken token, IProgress<string> progress, bool skipRecent = false)
        {
            DateTime cutoff = skipRecent ? DateTime.UtcNow.AddHours(-24) : DateTime.MaxValue;
            var summary = new SweepSummary();
            ReadSystemDrive(out summary.DriveCapacity, out summary.DriveFreeBefore);
            foreach (var cat in categories)
            {
                if (!cat.Selected) continue;
                if (token.IsCancellationRequested) { summary.Cancelled = true; break; }
                if (progress != null) progress.Report("正在清理 · " + cat.Name);

                if (cat.IsRecycleBin)
                {
                    string sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
                    long beforeBytes = cat.TotalBytes;
                    int beforeCount = cat.FileCount;
                    // SHERB_NOCONFIRMATION (1) | SHERB_NOPROGRESSUI (2) | SHERB_NOSOUND (4)
                    int hr = SHEmptyRecycleBinW(IntPtr.Zero, sysRoot, 7);
                    if (hr == 0)
                    {
                        summary.ReclaimedBytes += beforeBytes;
                        summary.RemovedFiles += beforeCount;
                        summary.CleanedCategories++;
                        cat.TotalBytes = 0;
                        cat.FileCount = 0;
                        cat.State = "已清理 " + Ui.Bytes(beforeBytes);
                        cat.Selected = false;
                    }
                    else
                    {
                        cat.State = "回收站已空或跳过";
                    }
                    continue;
                }

                long catRemovedBytes = 0;
                int catRemovedFiles = 0, catSkipped = 0;
                bool patternMode = cat.Patterns != null && cat.Patterns.Length > 0;

                foreach (string root in cat.Roots.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (token.IsCancellationRequested) { summary.Cancelled = true; break; }
                    if (!Directory.Exists(root)) continue;
                    CleanDirectory(root, root, cat.Patterns, patternMode, toRecycleBin, skipRecent, cutoff, token, ref catRemovedFiles, ref catSkipped, ref catRemovedBytes);
                }

                summary.RemovedFiles += catRemovedFiles;
                summary.SkippedFiles += catSkipped;
                summary.ReclaimedBytes += catRemovedBytes;
                if (catRemovedFiles > 0) summary.CleanedCategories++;
                cat.FileCount = Math.Max(0, cat.FileCount - catRemovedFiles);
                cat.TotalBytes = Math.Max(0, cat.TotalBytes - catRemovedBytes);
                cat.SkippedCount = catSkipped;
                cat.PreviewFiles.RemoveAll(f => !File.Exists(f.FullPath));
                cat.State = catRemovedFiles > 0
                    ? "已清理 " + Ui.Bytes(catRemovedBytes) + (catSkipped > 0 ? "（跳过 " + catSkipped + "）" : "")
                    : (catSkipped > 0 ? "占用或无权限跳过 " + catSkipped : "无需清理");
                if (cat.FileCount == 0) cat.Selected = false;
            }
            ReadSystemDrive(out summary.DriveCapacity, out summary.DriveFreeAfter);
            return summary;
        }

        static void CleanDirectory(string root, string current, string[] patterns, bool patternMode, bool toRecycleBin, bool skipRecent, DateTime cutoff,
            CancellationToken token, ref int removed, ref int skipped, ref long bytes)
        {
            if (token.IsCancellationRequested) return;
            try
            {
                if (LocalFiles.Skip(File.GetAttributes(current))) { skipped++; return; }
                IEnumerable<string> files;
                if (patternMode)
                {
                    var matched = new List<string>();
                    foreach (string pat in patterns)
                    {
                        try { matched.AddRange(Directory.EnumerateFiles(current, pat)); }
                        catch { skipped++; }
                    }
                    files = matched.Distinct(StringComparer.OrdinalIgnoreCase);
                }
                else
                {
                    files = Directory.EnumerateFiles(current);
                }

                foreach (string f in files)
                {
                    if (token.IsCancellationRequested) return;
                    try
                    {
                        var fi = new FileInfo(f);
                        if (LocalFiles.Skip(fi.Attributes)) { skipped++; continue; }
                        if (skipRecent && fi.LastWriteTimeUtc > cutoff) { skipped++; continue; }
                        long sz = fi.Length;
                        bool ok;
                        if (toRecycleBin) ok = LocalFiles.MoveToRecycleBin(f);
                        else
                        {
                            if ((fi.Attributes & FileAttributes.ReadOnly) != 0)
                                File.SetAttributes(f, fi.Attributes & ~FileAttributes.ReadOnly);
                            File.Delete(f);
                            ok = true;
                        }
                        if (ok) { removed++; bytes += sz; }
                        else skipped++;
                    }
                    catch { skipped++; }
                }

                if (!patternMode)
                {
                    foreach (string sub in Directory.EnumerateDirectories(current))
                    {
                        if (token.IsCancellationRequested) return;
                        try
                        {
                            if (LocalFiles.Skip(File.GetAttributes(sub))) { skipped++; continue; }
                            CleanDirectory(root, sub, patterns, false, toRecycleBin, skipRecent, cutoff, token, ref removed, ref skipped, ref bytes);
                            if (!String.Equals(sub, root, StringComparison.OrdinalIgnoreCase) &&
                                !Directory.EnumerateFileSystemEntries(sub).Any())
                            {
                                Directory.Delete(sub, false);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { skipped++; }
        }
    }
}
