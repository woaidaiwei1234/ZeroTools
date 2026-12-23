using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Zero
{
    internal sealed class BatchResult
    {
        // Only operations still in effect after any attempted rollback.
        public readonly List<Change> Applied = new List<Change>();
        public string Error = "";
        public bool Ok { get { return Error == ""; } }
        public int Restored;
    }

    internal static class RenameBatch
    {
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct RenameInfo
        {
            public uint Flags;
            public IntPtr Directory;
            public uint Length;
            public char Name;
        }
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle handle, int kind, byte[] data, int size);

        // FILE_RENAME_INFO, relative to no directory handle. All zero flags mean
        // ReplaceIfExists is FALSE. A competing file can never be overwritten.
        static void Rename(SafeFileHandle source, string destination)
        {
            byte[] name = Encoding.Unicode.GetBytes(destination);
            int lengthAt = Marshal.OffsetOf(typeof(RenameInfo),"Length").ToInt32();
            int nameAt = Marshal.OffsetOf(typeof(RenameInfo),"Name").ToInt32();
            byte[] packet = new byte[Marshal.SizeOf(typeof(RenameInfo)) + name.Length];
            Buffer.BlockCopy(BitConverter.GetBytes(name.Length),0,packet,lengthAt,4);
            Buffer.BlockCopy(name,0,packet,nameAt,name.Length);
            if (!SetFileInformationByHandle(source,3,packet,packet.Length)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        static void CheckFolder(string path)
        {
            if (!String.Equals(LocalFiles.DirectoryPath(path),path,StringComparison.Ordinal))
                throw new IOException("目录映射已变化，请重新选择。");
        }

        public static BatchResult Apply(IList<Change> steps)
        {
            var result = new BatchResult();
            var locks = new List<SafeFileHandle>();
            var active = "";
            try
            {
                if (steps.Count == 0 || steps.Count > Planning.Limit || steps.Any(s => s.File.Example || s.Reason.Length != 0))
                    throw new InvalidOperationException("必须先通过整批预览。");
                var moves = steps.Where(s => s.Needed).ToList();
                if (moves.Count == 0) throw new InvalidOperationException("没有需要更改的名称。");
                var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var folder = Path.GetDirectoryName(moves[0].File.Path);
                CheckFolder(folder);
                // Pin every source before renaming the first one. File contents
                // are not read. Concurrent writers or delete handles fail closed.
                foreach (var change in moves)
                {
                    active = change.From;
                    if (!String.Equals(Path.GetDirectoryName(change.File.Path),folder,StringComparison.Ordinal))
                        throw new IOException("不支持跨目录改名。");
                    string problem = Planning.ValidateTarget(change);
                    if (problem != "") throw new IOException(problem);
                    if (!targets.Add(change.To)) throw new IOException("存在重复的目标名。");
                    var h = LocalFiles.OpenFile(change.File.Path,LocalFiles.ReadAttributes | LocalFiles.RenameAccess,FileShare.Read);
                    locks.Add(h);
                    var info = LocalFiles.Info(h);
                    if (!Planning.Allowed(info) || !info.SameFile(change.File.Stamp))
                        throw new IOException("文件内容、属性或身份已变化，请重新选择。");
                }
                for (int i=0; i<moves.Count; ++i)
                {
                    var step = moves[i];
                    active = step.From;
                    CheckFolder(folder);
#if TEST
                    if (BeforeMove != null) BeforeMove(i);
#endif
                    Rename(locks[i],step.Destination);
                    result.Applied.Add(step);
                    // Windows may reuse a recently vacated name's creation time.
                    // Get the actual post-rename stamp from the pinned handle.
                    step.After = LocalFiles.Info(locks[i]);
                }
            }
            catch (Exception ex)
            {
                result.Error = (active.Length == 0 ? "" : active + "  ·  ") + Ui.Line(ex.Message);
                for (int i = result.Applied.Count-1; i >= 0; i--)
                {
                    var step = result.Applied[i];
                    try
                    {
                        CheckFolder(Path.GetDirectoryName(step.File.Path));
                        Rename(locks[i],step.File.Path);
                        result.Applied.RemoveAt(i);
                        ++result.Restored;
                        step.After = null;
                        step.File.Stamp = LocalFiles.Info(locks[i]);
                    }
                    catch (Exception rollback)
                    {
                        result.Error += "\n未恢复 " + step.To + "  ·  " + Ui.Line(rollback.Message);
                    }
                }
            }
            finally { foreach (var handle in locks) handle.Dispose(); }
            return result;
        }
#if TEST
        internal static Action<int> BeforeMove { get; set; }
#endif
    }
}
