#if SUITE || PULSE || SPACE || NAMES || CONVERT || APPS || SWEEP || STARTUP
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Zero
{
    internal struct Stamp
    {
        public uint Volume, Links, Flags;
        public ulong Index;
        public long Size, Modified, Created;
        public bool SameFile(Stamp other)
        {
            return Index != 0 && Volume == other.Volume && Index == other.Index &&
                Size == other.Size && Created == other.Created && Modified == other.Modified;
        }
    }

    internal static class LocalFiles
    {
        // Do not hydrate cloud placeholders or traverse nested reparse points.
        const uint Reparse = 0x400, Offline = 0x1000, RecallOpen = 0x40000, RecallData = 0x400000;
        const uint DirectoryFlag = 0x10, OpenReparse = 0x00200000, BackupSemantics = 0x02000000;
        internal const uint ReadAttributes = 0x80, ReadData = 0x80000000, RenameAccess = 0x10000;
        internal static bool Skip(FileAttributes attributes)
        {
            return ((uint)attributes & (Reparse | Offline | RecallOpen | RecallData)) != 0;
        }
        [StructLayout(LayoutKind.Sequential, Pack=4)]
        struct FileDetails
        {
            public uint Attributes;
            public long Creation, Access, Modified;
            public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
            uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileDetails details);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool DeviceIoControl(SafeFileHandle file, uint code, IntPtr input, int inputSize,
            [Out] byte[] output, int outputSize, out int returned, IntPtr overlapped);

        static SafeFileHandle Open(string path, uint rights, FileShare share, uint extra)
        {
            var h = CreateFileW(path, rights, (uint)share, IntPtr.Zero, 3, OpenReparse | extra, IntPtr.Zero);
            if (!h.IsInvalid) return h;
            int error = Marshal.GetLastWin32Error();
            h.Dispose();
            throw new Win32Exception(error);
        }
        internal static SafeFileHandle OpenFile(string path, uint rights, FileShare share)
        {
            var attrs = File.GetAttributes(path);
            if (Skip(attrs) || (attrs & FileAttributes.Directory) != 0) throw new IOException("跳过非普通文件。");
            return Open(path, rights, share, 0);
        }
        internal static Stamp Info(SafeFileHandle handle)
        {
            FileDetails d;
            if (!GetFileInformationByHandle(handle,out d)) throw new Win32Exception(Marshal.GetLastWin32Error());
            if ((d.Attributes & DirectoryFlag) != 0 || Skip((FileAttributes)d.Attributes))
                throw new IOException("文件类型已改变，请重新选择。");
            return new Stamp { Volume=d.Volume, Index=((ulong)d.IndexHigh << 32) | d.IndexLow,
                Size=((long)d.SizeHigh << 32) | d.SizeLow, Modified=d.Modified, Created=d.Creation,
                Links=d.Links, Flags=d.Attributes };
        }
        internal static Stamp Inspect(string path)
        {
            using (var h = OpenFile(path,ReadAttributes,FileShare.ReadWrite | FileShare.Delete)) return Info(h);
        }

        // Resolve explicit local drive junctions (for example a relocated workspace).
        // The directory walker never calls this to follow a child link.
        static string JunctionTarget(string path)
        {
            using (var h = Open(path,0,FileShare.ReadWrite | FileShare.Delete,BackupSemantics))
            {
                byte[] data = new byte[16384];
                int returned;
                if (!DeviceIoControl(h,0x900A8,IntPtr.Zero,0,data,data.Length,out returned,IntPtr.Zero))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                if (returned < 16 || BitConverter.ToUInt32(data,0) != 0xA0000003)
                    throw new IOException("请直接选择本机实际目录，跳过符号链接或云端目录。");
                int offset = 16 + BitConverter.ToUInt16(data,8);
                int length = BitConverter.ToUInt16(data,10);
                if (length == 0 || length % 2 != 0 || offset+length > returned) throw new IOException("无法解析目录映射。");
                var target = Encoding.Unicode.GetString(data,offset,length);
                if (!target.StartsWith(@"\??\",StringComparison.Ordinal)) throw new IOException("不支持此目录映射。");
                return target.Substring(4);
            }
        }
        internal static string LocalPath(string raw)
        {
            if (String.IsNullOrWhiteSpace(raw)) throw new ArgumentException("请先选择本机路径。");
            string path = raw.Replace('/','\\');
            if (path.Length < 3 || !Char.IsLetter(path[0]) || path[1] != ':' || path[2] != '\\' ||
                path.IndexOf(':',2) >= 0 || path.IndexOfAny(new []{'*','?','\0','"'}) >= 0)
                throw new ArgumentException("请使用带盘符的本机完整路径。");
            var full = Path.GetFullPath(path);
            var drive = new DriveInfo(Path.GetPathRoot(full));
            if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable)
                throw new IOException("仅支持本机固定磁盘和可移动磁盘。");
            return full;
        }
        internal static string DirectoryPath(string raw)
        {
            string next = raw;
            for (int attempt = 0; attempt < 9; ++attempt)
            {
                var full = LocalPath(next);
                string current = Path.GetPathRoot(full);
                var parts = full.Substring(current.Length).Split(new[]{'\\'},StringSplitOptions.RemoveEmptyEntries);
                bool mapped = false;
                for (int i = 0; i < parts.Length; ++i)
                {
                    current = Path.Combine(current,parts[i]);
                    var attrs = File.GetAttributes(current);
                    if ((attrs & FileAttributes.Directory) == 0) throw new IOException("请选择文件夹。");
                    if (((uint)attrs & (Offline|RecallOpen|RecallData)) != 0) throw new IOException("请先将云端目录下载到本机。");
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                    {
                        next = JunctionTarget(current);
                        for (int j = i+1; j < parts.Length; ++j) next = Path.Combine(next,parts[j]);
                        mapped = true;
                        break;
                    }
                }
                if (!mapped)
                {
                    if (!Directory.Exists(current)) throw new DirectoryNotFoundException("找不到文件夹或无法读取。");
                    return current;
                }
            }
            throw new IOException("目录映射层级过多。请选择实际目录。");
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ShFileOpStruct
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperationW(ref ShFileOpStruct op);

        // Safely move a local file or directory to the Recycle Bin so the user
        // can undo if needed. Refuses reparse points and drive roots.
        internal static bool MoveToRecycleBin(string raw)
        {
            string full = LocalPath(raw);
            if (String.Equals(full, Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase))
                throw new IOException("不能删除磁盘根目录。");
            if (!File.Exists(full) && !Directory.Exists(full)) return false;
            var attrs = File.GetAttributes(full);
            if (Skip(attrs)) throw new IOException("跳过符号链接或云端占位项。");
            var op = new ShFileOpStruct {
                wFunc = 3, // FO_DELETE
                pFrom = full + "\0\0",
                fFlags = 0x0040 | 0x0010 | 0x0004 | 0x0400 // ALLOWUNDO | NOCONFIRMATION | SILENT | NOERRORUI
            };
            int code = SHFileOperationW(ref op);
            return code == 0 && !op.fAnyOperationsAborted;
        }
    }
}
#endif
