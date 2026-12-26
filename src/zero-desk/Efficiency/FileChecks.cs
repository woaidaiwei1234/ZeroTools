using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace Zero
{
    internal static class FileChecks
    {
        internal static string CleanPath(string value)
        {
            value=(value??"").Trim();
            return value.Length>=2 && value[0]=='"' && value[value.Length-1]=='"'?value.Substring(1,value.Length-2):value;
        }
        internal static string FilePath(string value)
        {
            string full=LocalFiles.LocalPath(CleanPath(value));
            string name=Path.GetFileName(full);
            if(name.Length==0)throw new IOException("请选择本机普通文件。");
            return Path.Combine(LocalFiles.DirectoryPath(Path.GetDirectoryName(full)),name);
        }
        internal static string ReadText(string path)
        {
            string full=FilePath(path);
            using(var handle=LocalFiles.OpenFile(full,LocalFiles.ReadData,FileShare.Read))
            {
                var stamp=LocalFiles.Info(handle);
                if(stamp.Size>4L*TextTools.MaxLength+4)throw new IOException("文件太大，请分段粘贴文字。");
                using(var stream=new FileStream(handle,FileAccess.Read))
                using(var data=new MemoryStream((int)stamp.Size))
                {
                    stream.CopyTo(data);
                    var text=ConvertEngine.DecodeText(data.ToArray());
                    if(text.IndexOf('\0')>=0)throw new IOException("这似乎是二进制文件，请选择纯文本。");
                    if(text.Length>TextTools.MaxLength)throw new IOException("文本太长，请分段粘贴。");
                    return text;
                }
            }
        }
        static HashAlgorithm Algorithm(int index)
        {
            switch(index)
            {
                case 0:return SHA256.Create();
                case 1:return SHA512.Create();
                case 2:return SHA1.Create();
                case 3:return MD5.Create();
                default:throw new ArgumentException("请选择一种校验算法。");
            }
        }
        internal static string Digest(string path,int algorithm,CancellationToken cancel,Action<long,long> progress,
            byte[] buffer=null,FileInfo expected=null)
        {
            cancel.ThrowIfCancellationRequested();
            string full=FilePath(path);
            if(expected!=null && !String.Equals(expected.FullName,full,StringComparison.OrdinalIgnoreCase))
                throw new IOException("目录映射已变化。");
            using(var handle=LocalFiles.OpenFile(full,LocalFiles.ReadData,FileShare.Read))
            {
                var stamp=LocalFiles.Info(handle);
                if(expected!=null && (expected.Length!=stamp.Size || expected.LastWriteTimeUtc.ToFileTimeUtc()!=stamp.Modified))
                    throw new IOException("文件在枚举后发生变化。");
                using(var stream=new FileStream(handle,FileAccess.Read,65536,false))
                using(var hash=Algorithm(algorithm))
                {
                    if(buffer==null)buffer=new byte[256*1024];
                    int read;
                    long done=0;
                    while((read=stream.Read(buffer,0,buffer.Length))>0)
                    {
                        cancel.ThrowIfCancellationRequested();
                        hash.TransformBlock(buffer,0,read,buffer,0);
                        done+=read;
                        if(progress!=null)progress(done,stamp.Size);
                    }
                    hash.TransformFinalBlock(buffer,0,0);
                    cancel.ThrowIfCancellationRequested();
                    var after=LocalFiles.Info(handle);
                    if(done!=stamp.Size || after.Size!=stamp.Size || after.Modified!=stamp.Modified)
                        throw new IOException("文件在读取时发生变化，请重新核对。");
                    return BitConverter.ToString(hash.Hash).Replace("-","").ToLowerInvariant();
                }
            }
        }
    }

    internal sealed class FolderResult
    {
        internal string LeftFile,RightFile;
        public string Name {get;set;}
        public string State {get;set;}
        public string Left {get;set;}
        public string Right {get;set;}
        public string Note {get;set;}
        public string Color
        {
            get
            {
                switch(State)
                {
                    case "相同":return "#117762";
                    case "仅左侧":return "#6441BA";
                    case "仅右侧":return "#3F62BB";
                    case "未核对":return "#975416";
                    default:return "#AE3749";
                }
            }
        }
        public override string ToString(){return String.Join("\t",State,Name,Left,Right,Note);}
    }

    // An unreadable subtree is unknown on both sides. Never call its readable
    // counterpart "unique", or claim equality based on length and timestamp.
    internal sealed class FolderCheck
    {
        sealed class Entry
        {
            internal FileInfo File;
            internal string Issue;
            internal string Size {get{return Issue!=null?"—":File==null?"文件夹":Ui.Bytes(File.Length);}}
        }
        const int Limit=80000;
        readonly CancellationToken cancel;
        readonly IProgress<string> progress;
        readonly Stopwatch timer=Stopwatch.StartNew();
        readonly byte[] buffer=new byte[256*1024];
        internal FolderCheck(CancellationToken token,IProgress<string> updates)
        {
            cancel=token;progress=updates;
        }
        void Report(Func<string> text)
        {
            if(progress!=null && timer.ElapsedMilliseconds>180)
            {
                progress.Report(text());timer.Restart();
            }
        }
        Dictionary<string,Entry> Walk(string root,string label)
        {
            var pending=new Queue<string>();
            var map=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
            pending.Enqueue("");
            while(pending.Count!=0)
            {
                cancel.ThrowIfCancellationRequested();
                string parent=pending.Dequeue();
                var folder=Path.Combine(root,parent);
                try
                {
                    if(LocalFiles.Skip(File.GetAttributes(folder)))throw new IOException("已跳过链接或云端目录。");
                    foreach(var item in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                    {
                        cancel.ThrowIfCancellationRequested();
                        if(map.Count>=Limit)throw new InvalidOperationException("单侧超过 8 万项，请选择更小的子目录。");
                        string name=Path.Combine(parent,item.Name);
                        if(map.ContainsKey(name))throw new InvalidOperationException("存在仅大小写不同的同名项，无法按 Windows 路径匹配。");
                        var entry=new Entry();
                        map.Add(name,entry);
                        try
                        {
                            if(LocalFiles.Skip(item.Attributes))entry.Issue="跳过链接、离线或云端占位项";
                            else if(item is DirectoryInfo)pending.Enqueue(name);
                            else entry.File=(FileInfo)item;
                        }
                        catch(Exception e)
                        {
                            if(!Ui.FileError(e))throw;
                            entry.Issue=Ui.Line(e.Message);
                        }
                        Report(()=>label+"   ·   已列出 "+map.Count.ToString("N0")+" 项");
                    }
                }
                catch(Exception e)
                {
                    if(!Ui.FileError(e) || parent.Length==0)throw;
                    map[parent].Issue=Ui.Line(e.Message);
                }
            }
            return map;
        }
        static string Issue(Dictionary<string,Entry> map,string name)
        {
            for(string path=name;!String.IsNullOrEmpty(path);path=Path.GetDirectoryName(path))
            {
                Entry entry;
                if(map.TryGetValue(path,out entry) && entry.Issue!=null)return entry.Issue;
            }
            return null;
        }
        internal List<FolderResult> Compare(string first,string second)
        {
            cancel.ThrowIfCancellationRequested();
            string a=LocalFiles.DirectoryPath(FileChecks.CleanPath(first));
            string b=LocalFiles.DirectoryPath(FileChecks.CleanPath(second));
            if(String.Equals(a,b,StringComparison.OrdinalIgnoreCase))throw new IOException("两边是同一目录，请换一个文件夹。");
            var left=Walk(a,"正在读取左侧目录");
            var right=Walk(b,"正在读取右侧目录");
            var names=left.Keys.Union(right.Keys,StringComparer.OrdinalIgnoreCase).OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToArray();
            var rows=new List<FolderResult>();
            int index=0;
            foreach(var name in names)
            {
                cancel.ThrowIfCancellationRequested();
                index++;
                Func<string> status=()=>"正在比对   ·   "+index.ToString("N0")+" / "+names.Length.ToString("N0")+" 项";
                Report(status);
                Entry l,r;
                left.TryGetValue(name,out l);right.TryGetValue(name,out r);
                var row=new FolderResult{Name=name,Left=l==null?"—":l.Size,Right=r==null?"—":r.Size};
                string issue=Issue(left,name)??Issue(right,name);
                if(issue!=null){row.State="未核对";row.Note=issue;}
                else if(l==null || r==null)
                {
                    row.State=l==null?"仅右侧":"仅左侧";
                    row.Note=(l??r).File==null?"独有文件夹":"独有文件";
                }
                else if(l.File==null && r.File==null)continue;
                else if(l.File==null || r.File==null){row.State="类型不同";row.Note="文件与文件夹同名";}
                else if(l.File.Length!=r.File.Length){row.State="内容不同";row.Note="大小不同";}
                else
                {
                    try
                    {
                        Action<long,long> notify=(done,size)=>Report(()=>status()+"   ·   "+Ui.Bytes(done)+" / "+Ui.Bytes(size));
                        var x=FileChecks.Digest(l.File.FullName,0,cancel,notify,buffer,l.File);
                        var y=FileChecks.Digest(r.File.FullName,0,cancel,notify,buffer,r.File);
                        row.State=x==y?"相同":"内容不同";
                        row.Note=x==y?"SHA-256 一致":"SHA-256 不同";
                    }
                    catch(Exception e)
                    {
                        if(!Ui.FileError(e))throw;
                        row.State="未核对";row.Note=Ui.Line(e.Message);
                    }
                }
                if(row.State=="内容不同" || row.State=="相同")
                {
                    row.LeftFile=l.File.FullName;
                    row.RightFile=r.File.FullName;
                }
                rows.Add(row);
            }
            cancel.ThrowIfCancellationRequested();
            return rows;
        }
    }
}
