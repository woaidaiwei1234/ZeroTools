using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace Zero
{
    internal sealed class Folder
    {
        public readonly string Path;
        public readonly Folder Parent;
        public readonly List<Folder> Children = new List<Folder>();
        public long Total, Direct;
        public int Count, DirectCount;
        public Folder(string path, Folder parent)
        {
            Path = path; Parent = parent;
            if (parent != null) parent.Children.Add(this);
        }
        public string Name { get { return System.IO.Path.GetFileName(Path); } }
    }
    internal sealed class DiskFile
    {
        public string Path;
        public Folder Folder;
        public long Size, Modified;
        public string Name { get { return System.IO.Path.GetFileName(Path); } }
    }
    internal sealed class MatchSet
    {
        public readonly List<List<DiskFile>> Groups = new List<List<DiskFile>>();
        public long Extra;
        public int Skipped, Checked;
    }

    internal sealed class Inventory
    {
        public readonly Folder Root;
        public readonly List<DiskFile> Files = new List<DiskFile>();
        public readonly List<Folder> Folders = new List<Folder>();
        public int Skipped;
        public bool Limited;
        public const int MaxEntries = 180000;
        public const long MatchThreshold = 1024*1024;

        internal Inventory(string root)
        {
            Root = new Folder(root,null);
            Folders.Add(Root);
        }
        internal void AddFile(Folder folder, string path, long size, long modified)
        {
            Files.Add(new DiskFile { Path = path, Folder = folder, Size = size, Modified = modified });
            folder.Direct += size; folder.DirectCount++;
        }
        internal void Summarize()
        {
            foreach (var folder in Folders) { folder.Total = folder.Direct; folder.Count = folder.DirectCount; }
            for (int i = Folders.Count-1; i > 0; i--)
            {
                Folder f = Folders[i];
                f.Parent.Total += f.Total;
                f.Parent.Count += f.Count;
            }
            Files.Sort((a,b) => a.Size != b.Size ? b.Size.CompareTo(a.Size) : StringComparer.Ordinal.Compare(a.Path,b.Path));
            foreach (var f in Folders) f.Children.Sort((a,b) => b.Total.CompareTo(a.Total));
        }

        public static Inventory Scan(string path, CancellationToken cancel, IProgress<string> progress, int limit = MaxEntries)
        {
            cancel.ThrowIfCancellationRequested();
            var map = new Inventory(LocalFiles.DirectoryPath(path));
            var watch = Stopwatch.StartNew();
            for (int n = 0; n < map.Folders.Count && !map.Limited; ++n)
            {
                cancel.ThrowIfCancellationRequested();
                var folder = map.Folders[n];
                try
                {
                    if (LocalFiles.Skip(File.GetAttributes(folder.Path))) { map.Skipped++; continue; }
                    var dir = new DirectoryInfo(folder.Path);
                    foreach (FileSystemInfo item in dir.EnumerateFileSystemInfos())
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (map.Files.Count + map.Folders.Count >= limit) { map.Limited = true; break; }
                        if (progress != null && watch.ElapsedMilliseconds >= 180)
                        {
                            progress.Report("正在分析   ·   " + map.Files.Count.ToString("N0") + " 个文件，" + map.Folders.Count.ToString("N0") + " 个目录");
                            watch.Restart();
                        }
                        try
                        {
                            if (LocalFiles.Skip(item.Attributes)) { map.Skipped++; continue; }
                            var file = item as FileInfo;
                            if (file == null) map.Folders.Add(new Folder(item.FullName,folder));
                            else map.AddFile(folder,file.FullName,file.Length,file.LastWriteTimeUtc.ToFileTimeUtc());
                        }
                        catch (Exception err) { if (!Ui.FileError(err)) throw; map.Skipped++; }
                    }
                }
                catch (Exception err)
                {
                    if (!Ui.FileError(err) || n == 0) throw;
                    map.Skipped++;
                }
            }
            cancel.ThrowIfCancellationRequested();
            map.Summarize();
            cancel.ThrowIfCancellationRequested();
            return map;
        }

        static string Digest(DiskFile file, byte[] buffer, CancellationToken cancel, Action<int> report)
        {
            var parent = LocalFiles.DirectoryPath(file.Folder.Path);
            if (!String.Equals(parent,file.Folder.Path,StringComparison.OrdinalIgnoreCase)) throw new IOException("目录映射已变化。");
            using (var handle = LocalFiles.OpenFile(file.Path,LocalFiles.ReadData,FileShare.Read))
            {
                Stamp info = LocalFiles.Info(handle);
                if (info.Links != 1 || info.Size != file.Size || info.Modified != file.Modified)
                    throw new IOException("文件有硬链接或扫描后发生变化。");
                using (var stream = new FileStream(handle,FileAccess.Read,65536,false))
                using (var hash = SHA256.Create())
                {
                    long total = 0;
                    int read;
                    while ((read = stream.Read(buffer,0,buffer.Length)) > 0)
                    {
                        cancel.ThrowIfCancellationRequested();
                        hash.TransformBlock(buffer,0,read,buffer,0);
                        total += read;
                        report(read);
                    }
                    hash.TransformFinalBlock(buffer,0,0);
                    if (total != file.Size) throw new IOException("读取的长度发生变化。");
                    return Convert.ToBase64String(hash.Hash);
                }
            }
        }

        public MatchSet Duplicates(CancellationToken cancel, IProgress<string> progress)
        {
            var result = new MatchSet();
            var watch = Stopwatch.StartNew();
            var buffer = new byte[128*1024];
            var candidates = Files.Where(f => f.Size >= MatchThreshold)
                .GroupBy(f => f.Size).Where(g => g.Count() > 1).ToList();
            long target = candidates.Sum(g => (long)g.Count() * g.Key), completed = 0;
            Action<int> report = bytes => {
                completed += bytes;
                if (progress != null && watch.ElapsedMilliseconds >= 180)
                {
                    progress.Report("比对内容   ·   已读取 " + Ui.Bytes(completed) + "，候选总量 " + Ui.Bytes(target));
                    watch.Restart();
                }
            };
            cancel.ThrowIfCancellationRequested();
            foreach (var bucket in candidates)
            {
                var matches = new Dictionary<string,List<DiskFile>>();
                foreach (var file in bucket)
                {
                    cancel.ThrowIfCancellationRequested();
                    try
                    {
                        string key = Digest(file,buffer,cancel,report);
                        List<DiskFile> group;
                        if (!matches.TryGetValue(key,out group)) { group = new List<DiskFile>(); matches.Add(key,group); }
                        group.Add(file);
                        result.Checked++;
                    }
                    catch (Exception err) { if (!Ui.FileError(err)) throw; result.Skipped++; }
                }
                foreach (var group in matches.Values.Where(g => g.Count > 1))
                {
                    result.Groups.Add(group);
                    result.Extra += (group.Count-1)*group[0].Size;
                }
            }
            result.Groups.Sort((a,b) => ((b.Count-1)*b[0].Size).CompareTo((a.Count-1)*a[0].Size));
            return result;
        }
    }
}
