using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Zero
{
    // Keep each directory in the selected path open without delete sharing. A
    // later rename cannot silently redirect a write into another directory.
    internal sealed class ParcelDirectory : IDisposable
    {
        readonly List<SafeFileHandle> handles=new List<SafeFileHandle>();
        internal readonly string Folder;

        internal ParcelDirectory(string path,bool allowRoot=true)
        {
            Folder=LocalFiles.LocalPath(path);
            string drive=Path.GetPathRoot(Folder),current=drive;
            var parts=Folder.Substring(drive.Length).Split(new[]{'\\'},StringSplitOptions.RemoveEmptyEntries);
            if(!allowRoot && parts.Length==0)throw new IOException("请选择具体的文件夹，不能使用整块磁盘。");
            if(parts.Length!=0)Folder=Folder.TrimEnd('\\');
            try
            {
                foreach(var part in parts)
                {
                    ParcelFiles.CheckName(part);
                    current=Path.Combine(current,part);
                    var handle=ParcelFiles.OpenDirectory(current);
                    handles.Add(handle);
                    var attributes=ParcelFiles.Basic(handle).Attributes;
                    if(LocalFiles.Skip(attributes) || (attributes&FileAttributes.Directory)==0)
                        throw new IOException("请使用本机实际目录，不能经过链接或云端占位项。");
                }
            }
            catch { Dispose();throw; }
        }
        internal string Physical
        {
            get
            {
                return handles.Count==0?@"\\?\"+Folder:ParcelFiles.FinalName(handles[handles.Count-1]).TrimEnd('\\')+"\\";
            }
        }
        public void Dispose()
        {
            for(int i=handles.Count-1;i>=0;--i)handles[i].Dispose();
            handles.Clear();
        }
    }

    internal struct ParcelVersion
    {
        internal Stamp Stamp;
        internal long Change;
        internal static ParcelVersion Read(SafeFileHandle file)
        {
            var stamp=LocalFiles.Info(file);
            if(stamp.Index==0 || stamp.Links!=1)throw new IOException("跳过硬链接或身份不明的文件。");
            return new ParcelVersion{Stamp=stamp,Change=ParcelFiles.Basic(file).Change};
        }
        internal void Verify(SafeFileHandle file)
        {
            var current=Read(file);
            if(!current.Stamp.SameFile(Stamp) || current.Change!=Change || current.Stamp.Flags!=Stamp.Flags)
                throw new IOException("文件已变化，请重新选择或预览。");
        }
    }

    internal static class ParcelFiles
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct BasicInfo
        {
            internal long Created,Access,Write,Change;
            internal FileAttributes Attributes;
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct RenameInfo
        {
            public uint Flags;
            public IntPtr Directory;
            public uint Length;
            public char Name;
        }
        delegate uint CopyProgress(long total,long copied,long streamSize,long streamCopied,uint number,
            uint reason,IntPtr from,IntPtr to,IntPtr state);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFileW(string path,uint access,FileShare share,IntPtr security,
            uint creation,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle file,int kind,out BasicInfo info,int size);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern uint GetFinalPathNameByHandleW(SafeFileHandle file,StringBuilder name,uint count,uint flags);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle file,int kind,byte[] data,int size);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool CopyFileExW(string source,string destination,CopyProgress progress,IntPtr state,IntPtr cancel,uint flags);

        static SafeFileHandle Checked(SafeFileHandle file)
        {
            if(!file.IsInvalid)return file;
            int error=Marshal.GetLastWin32Error();
            file.Dispose();
            throw new Win32Exception(error);
        }
        internal static SafeFileHandle OpenDirectory(string path)
        {
            const uint backupSemantics=0x02000000,openReparsePoint=0x00200000;
            return Checked(CreateFileW(path,LocalFiles.ReadAttributes,FileShare.ReadWrite,IntPtr.Zero,3,
                backupSemantics|openReparsePoint,IntPtr.Zero));
        }
        internal static BasicInfo Basic(SafeFileHandle file)
        {
            BasicInfo result;
            if(!GetFileInformationByHandleEx(file,0,out result,Marshal.SizeOf(typeof(BasicInfo))))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return result;
        }
        internal static string FinalName(SafeFileHandle file)
        {
            var buffer=new StringBuilder(1024);
            uint count=GetFinalPathNameByHandleW(file,buffer,(uint)buffer.Capacity,0);
            if(count==0 || count>=buffer.Capacity)throw new IOException("无法确认实际目录，请换一个路径。");
            return buffer.ToString();
        }
        internal static void CheckName(string name)
        {
            if(String.IsNullOrEmpty(name) || name.Length>255 || name.EndsWith(".") || name.EndsWith(" ") ||
                name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                throw new IOException("文件名含无效字符。");
            string stem=name.Split('.')[0].TrimEnd().ToUpperInvariant();
            if(stem=="NUL" || stem=="CON" || stem=="PRN" || stem=="AUX" || stem=="CONIN$" || stem=="CONOUT$" ||
                (stem.Length==4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && "0123456789¹²³".Contains(stem.Substring(3))))
                throw new IOException("不能使用系统保留的设备名。");
        }
        internal static string PathOf(string value)
        {
            string path=LocalFiles.LocalPath(value);
            CheckName(Path.GetFileName(path));
            return path;
        }
        internal static ParcelVersion Inspect(string path)
        {
            using(var file=LocalFiles.OpenFile(path,LocalFiles.ReadAttributes,FileShare.Read))
                return ParcelVersion.Read(file);
        }
        internal static void Vacant(string target)
        {
            if(target.Length>=260)throw new PathTooLongException("目标路径过长，请换一个更短的目录。");
            if(File.Exists(target) || Directory.Exists(target))throw new IOException("目标已存在，未覆盖。");
        }
        // FILE_RENAME_INFO has zero flags. The actual filesystem operation,
        // rather than the advisory existence check, enforces no replacement.
        static void Rename(SafeFileHandle file,string target)
        {
            byte[] name=Encoding.Unicode.GetBytes(target);
            int lengthAt=Marshal.OffsetOf(typeof(RenameInfo),"Length").ToInt32();
            int nameAt=Marshal.OffsetOf(typeof(RenameInfo),"Name").ToInt32();
            byte[] data=new byte[Marshal.SizeOf(typeof(RenameInfo))+name.Length];
            Buffer.BlockCopy(BitConverter.GetBytes(name.Length),0,data,lengthAt,4);
            Buffer.BlockCopy(name,0,data,nameAt,name.Length);
            if(!SetFileInformationByHandle(file,3,data,data.Length))throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        internal static ParcelVersion Move(string source,string target,ParcelVersion version,bool createCategory)
        {
            if(!String.Equals(Path.GetPathRoot(source),Path.GetPathRoot(target),StringComparison.OrdinalIgnoreCase))
                throw new IOException("仅支持同盘移动，跨盘请用复制。");
            using(var from=new ParcelDirectory(Path.GetDirectoryName(source)))
            using(var file=LocalFiles.OpenFile(source,LocalFiles.ReadAttributes|LocalFiles.RenameAccess,FileShare.Read))
            {
                version.Verify(file);
                var parent=Path.GetDirectoryName(target);
                // Category names are fixed, one level below the locked source directory.
                if(createCategory)
                {
                    if(!String.Equals(Path.GetDirectoryName(parent),from.Folder,StringComparison.OrdinalIgnoreCase))
                        throw new IOException("分类目录与预览不一致。");
                    if(!Directory.Exists(parent))Directory.CreateDirectory(parent);
                }
                using(var to=new ParcelDirectory(parent))
                {
                    Vacant(target);
                    Rename(file,target);
                    return ParcelVersion.Read(file);
                }
            }
        }
        internal static void Copy(string source,string target,ParcelVersion version,ParcelWork work)
        {
            using(var from=new ParcelDirectory(Path.GetDirectoryName(source)))
            using(var file=LocalFiles.OpenFile(source,LocalFiles.ReadAttributes,FileShare.Read))
            using(var to=new ParcelDirectory(Path.GetDirectoryName(target)))
            {
                version.Verify(file);
                Vacant(target);
                // Native copying retains Windows file streams. PROGRESS_CANCEL
                // removes an incomplete destination, COPY_FILE_FAIL_IF_EXISTS=1.
                CopyProgress callback=delegate {return work.Token.IsCancellationRequested?1U:0U;};
                if(!CopyFileExW(source,target,callback,IntPtr.Zero,IntPtr.Zero,1))
                {
                    int error=Marshal.GetLastWin32Error();
                    work.Token.ThrowIfCancellationRequested();
                    throw new Win32Exception(error);
                }
            }
        }
        internal static string ArchiveName(string title)
        {
            CheckName(title);
            return title+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)+"-"+
                Guid.NewGuid().ToString("N").Substring(0,6)+".zip";
        }
        internal static string Archive(string directory,string name,ParcelWork work,Action<ZipArchive> fill)
        {
            return WriteNew(directory,name,work.Token,stream=>{
                using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true,Encoding.UTF8))fill(zip);
            });
        }
        // Publish only the completed file. Both commit and cleanup act on our
        // exclusive handle, never a path that another process might replace.
        internal static string WriteNew(string directory,string name,CancellationToken token,Action<Stream> writeContent)
        {
            token.ThrowIfCancellationRequested();
            CheckName(name);
            using(var folder=new ParcelDirectory(directory))
            {
                string target=Path.Combine(folder.Folder,name);
                string temp=Path.Combine(folder.Folder,".zero-"+Guid.NewGuid().ToString("N")+".part");
                Vacant(target);
                if(temp.Length>=260)throw new PathTooLongException("输出目录路径过长。");
                const uint write=0x40000000,createNew=1;
                using(var handle=Checked(CreateFileW(temp,write|LocalFiles.ReadData|LocalFiles.RenameAccess,FileShare.None,IntPtr.Zero,
                    createNew,0,IntPtr.Zero)))
                using(var stream=new FileStream(handle,FileAccess.ReadWrite,65536))
                {
                    try
                    {
                        writeContent(stream);
                        stream.Flush(true);
                        token.ThrowIfCancellationRequested();
                        Rename(handle,target);
                    }
                    catch
                    {
                        if(!SetFileInformationByHandle(handle,4,BitConverter.GetBytes(1),4))
                            throw new IOException("写入中断，未能清理临时文件 "+temp);
                        throw;
                    }
                }
                return target;
            }
        }
        internal static void Entry(ZipArchive zip,string relative,string path,ParcelVersion version,ParcelWork work)
        {
            foreach(var part in relative.Split('/'))CheckName(part);
            using(var folder=new ParcelDirectory(Path.GetDirectoryName(path)))
            using(var file=LocalFiles.OpenFile(path,LocalFiles.ReadData,FileShare.Read))
            {
                version.Verify(file);
                using(var input=new FileStream(file,FileAccess.Read,65536))
                {
                    var entry=zip.CreateEntry(relative,CompressionLevel.Optimal);
                    var modified=DateTime.FromFileTime(version.Stamp.Modified);
                    if(modified.Year>=1980 && modified.Year<=2107)entry.LastWriteTime=modified;
                    using(var output=entry.Open())
                    {
                        long total=0;
                        int count;
                        while((count=input.Read(work.Buffer,0,work.Buffer.Length))!=0)
                        {
                            work.Token.ThrowIfCancellationRequested();
                            output.Write(work.Buffer,0,count);
                            total+=count;
                            work.Report("正在压缩   "+Ui.Bytes(total)+" / "+Ui.Bytes(version.Stamp.Size)+"   ·   "+Path.GetFileName(path));
                        }
                        if(total!=version.Stamp.Size)throw new IOException("文件大小变化，已取消压缩。");
                    }
                }
            }
        }
    }
}
