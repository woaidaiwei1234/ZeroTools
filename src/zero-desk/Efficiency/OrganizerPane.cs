using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Controls;

namespace Zero
{
    internal sealed class OrganizerRow
    {
        public string Source { get; internal set; }
        public string Destination { get; internal set; }
        public string Name { get { return Path.GetFileName(Source); } }
        public string Target { get {return Path.GetFileName(Path.GetDirectoryName(Destination))+"\\"+Name;} }
        public string State { get; internal set; }
        public string Color { get {return Failed?"#AB394E":Ready?"#6441BA":"#117762";} }
        internal ParcelVersion Version;
        internal bool Ready,Failed,Moved;
        internal OrganizerRow Clone(){return (OrganizerRow)MemberwiseClone();}
        internal void Reject(string message)
        {
            Ready=false;Failed=true;State=Ui.Line(message);
        }
    }

    internal static class OrganizerFiles
    {
        static readonly HashSet<string> Excluded=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
            ".crdownload",".part",".partial",".download",".opdownload",".tmp",".temp",".filepart",".aria2",
            ".td",".xltd",".!ut",".!bt",".!qb",".bc!",".!xl",".!sync",".downloading",".partdownload",
            ".lnk",".url",".website",".appref-ms",".pif",".scf",".library-ms",".search-ms",".webloc"};
        static readonly Dictionary<string,string> Groups=MakeGroups();
        static Dictionary<string,string> MakeGroups()
        {
            var groups=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            Action<string,string> add=(title,extensions)=>{
                foreach(var ext in extensions.Split(' '))groups.Add("."+ext,title);
            };
            add("图片","jpg jpeg png gif bmp tif tiff webp heic heif svg avif ico jxl psd dng raw");
            add("文档","doc docx docm xls xlsx xlsm ppt pptx pptm pdf txt md rtf csv tsv epub mobi azw3 odt ods odp pages numbers key wps et dps");
            add("音频","mp3 wav ogg flac aac m4a ape opus wma mid aiff");
            add("视频","mp4 mkv avi rm rmvb webm mpeg mpg mov wmv m4v flv ts m2ts");
            add("压缩包","zip 7z rar gz bz2 tar tgz xz zst cab iso");
            add("安装包","exe msi msix appx appxbundle msixbundle apk dmg deb rpm");
            add("字体","ttf otf woff woff2 ttc");
            return groups;
        }
        static bool Unfinished(string path)
        {
            return File.Exists(path+".aria2") || File.Exists(path+".td.cfg") || File.Exists(path+".xltd.cfg");
        }
        static bool Exclude(string path)
        {
            string name=Path.GetFileName(path);
            if(name.StartsWith(".") || name.StartsWith("~") || name.EndsWith(".td.cfg",StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".xltd.cfg",StringComparison.OrdinalIgnoreCase) || Excluded.Contains(Path.GetExtension(name)))return true;
            var attr=File.GetAttributes(path);
            return LocalFiles.Skip(attr) || (attr&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.Directory|
                FileAttributes.Temporary))!=0 || Unfinished(path);
        }
        internal static List<OrganizerRow> Preview(string path,ParcelWork work,out int skipped)
        {
            var result=new List<OrganizerRow>();
            skipped=0;
            using(var folder=new ParcelDirectory(path,false))
            {
                foreach(string file in Directory.EnumerateFileSystemEntries(folder.Folder))
                {
                    work.Token.ThrowIfCancellationRequested();
                    if(skipped+result.Count>=20000 || result.Count>=5000)
                        throw new IOException("此目录项目过多，请缩小范围后再试。每次最多预览 5,000 个文件。");
                    ParcelVersion version;
                    try
                    {
                        if(Exclude(file)){skipped++;continue;}
                        ParcelFiles.CheckName(Path.GetFileName(file));
                        version=ParcelFiles.Inspect(file);
                    }
                    catch(Exception ex)
                    {
                        if(!Ui.FileError(ex))throw;
                        skipped++;continue;
                    }
                    string group;
                    if(!Groups.TryGetValue(Path.GetExtension(file),out group))group="其他";
                    string parent=Path.Combine(folder.Folder,group);
                    var row=new OrganizerRow{Source=file,Destination=Path.Combine(parent,Path.GetFileName(file)),
                        Version=version,Ready=true,State="待整理"};
                    try
                    {
                        if(File.Exists(parent))throw new IOException("分类目录与文件重名。");
                        if(Directory.Exists(parent))using(var child=new ParcelDirectory(parent)){}
                        ParcelFiles.Vacant(row.Destination);
                    }
                    catch(Exception ex)
                    {
                        if(!Ui.FileError(ex))throw;
                        row.Reject(ex.Message);
                    }
                    result.Add(row);
                    work.Report("正在预览   ·   "+result.Count+" 项");
                }
            }
            return result.OrderBy(r=>r.Target,StringComparer.OrdinalIgnoreCase).ToList();
        }
        internal static List<OrganizerRow> Apply(List<OrganizerRow> items,bool undo,ParcelWork work)
        {
            var rows=items.Select(r=>r.Clone()).ToList();
            for(int i=0;i<rows.Count;++i)
            {
                var row=rows[i];
                if(undo?!row.Moved:!row.Ready)continue;
                row.Ready=false;
                if(work.Token.IsCancellationRequested){row.Reject("已取消");continue;}
                work.Report((undo?"正在撤销":"正在整理")+"   "+(i+1)+" / "+rows.Count+"   ·   "+row.Name);
                try
                {
                    if(!undo)
                    {
                        using(var parent=new ParcelDirectory(Path.GetDirectoryName(row.Source)))
                            if(Unfinished(row.Source))throw new IOException("发现尚未完成的下载。");
                    }
                    row.Version=ParcelFiles.Move(undo?row.Destination:row.Source,undo?row.Source:row.Destination,row.Version,!undo);
                    row.Moved=!undo;row.Failed=false;row.State=undo?"已撤销":"已整理";
                }
                catch(Exception e)
                {
                    if(!Ui.FileError(e))throw;
                    row.Reject(e.Message);
                }
            }
            return rows;
        }
    }

    internal sealed class OrganizerPane : ParcelWorker
    {
        readonly DataGrid table;
        readonly List<List<OrganizerRow>> history=new List<List<OrganizerRow>>();
        List<OrganizerRow> preview;
        internal OrganizerPane(Desk owner) : base(owner,"Organizer")
        {
            table=Part<DataGrid>("Table");
            Ui.Column(table,"原文件","Name",-1.3,"Source");
            Ui.Column(table,"目标位置","Target",-1.65,"Destination");
            Ui.Column(table,"状态","State",-1.3,"State","Color");
            table.SelectionChanged+=delegate {Selection();};
            DirectoryField("Directory","Browse","选择要整理的本机下载目录",false);
            Field("Directory").TextChanged+=delegate {Reset();};
            Click("Preview",Preview);
            Click("MoveFiles",()=>Apply(false));
            Click("Undo",()=>Apply(true));
            Click("Forget",()=>{
                if(history.Count==0 || !Confirm("放弃本批撤销","只清除这一批未能撤销的记录，磁盘文件保持不变。要继续吗？"))return;
                history.RemoveAt(history.Count-1);
                Reset();Status("已放弃这一批撤销。");
            });
            Reset();
        }
        void Reset()
        {
            preview=null;
            Btn("Preview").IsEnabled=!String.IsNullOrWhiteSpace(Field("Directory").Text);
            Bind(null,"整理预览");
            Status("按扩展名分类，跳过子目录、链接和未下载完成的文件。");
        }
        void Bind(List<OrganizerRow> rows,string heading)
        {
            table.ItemsSource=rows;
            bool empty=rows==null || rows.Count==0;
            Show("Empty",empty);
            Show("Details",!empty);
            Text("Empty").Text=rows==null?"选择目录并预览，确认后才会移动文件":"没有可整理的普通文件";
            Text("Count").Text=heading+(empty?"":"   ·   "+rows.Count+" 项");
            if(!empty)table.SelectedIndex=0;
            Selection();
            Btn("MoveFiles").IsEnabled=preview!=null && preview.Any(row=>row.Ready);
            Btn("Undo").IsEnabled=history.Count!=0;
            var recent=history.LastOrDefault();
            Btn("Undo").ToolTip=recent==null?"本次运行内保留最近 10 批整理记录":
                "撤销 "+recent.Count+" 项   ·   "+Path.GetDirectoryName(recent[0].Source);
            Show("Forget",recent!=null && recent.Any(r=>r.Failed));
        }
        void Selection()
        {
            var row=table.SelectedItem as OrganizerRow;
            var from=Text("From");var to=Text("To");
            from.Text=row==null?"":Caption(row.Source);from.ToolTip=row==null?null:row.Source;
            to.Text=row==null?"":Caption(row.Destination);to.ToolTip=row==null?null:row.Destination;
        }
        void Preview()
        {
            string source=Field("Directory").Text.Trim();
            int skipped=0;
            Reset();
            Run("正在读取所选目录…",work=>OrganizerFiles.Preview(source,work,out skipped),rows=>{
                preview=rows;
                Bind(rows,"整理预览");
                int ready=rows.Count(r=>r.Ready);
                Status("可整理 "+ready+" 项，冲突 "+(rows.Count-ready)+" 项，跳过 "+skipped+" 项。确认前不会移动。",ready<rows.Count);
            });
        }
        void Apply(bool undo)
        {
            if(Busy)return;
            var rows=undo?history.LastOrDefault():preview;
            if(rows==null || rows.Count==0)return;
            string folder=Path.GetDirectoryName(rows[0].Source);
            int count=undo?rows.Count:rows.Count(r=>r.Ready);
            if(count==0)return;
            if(!Confirm(undo?"确认撤销整理":"确认整理下载",undo?
                "把上批整理的 "+count+" 个文件移回\n"+folder+"\n\n已有同名文件或目标发生变化时跳过，分类目录会保留。":
                "把以下目录中的 "+count+" 个文件移入预览所示的分类子目录\n"+folder+
                "\n\n重名或已变化的项目会跳过。仅在本次运行中可撤销最近 10 批。"))return;
            Run(undo?"正在撤销…":"正在整理…",work=>OrganizerFiles.Apply(rows,undo,work),result=>{
                preview=null;
                var moved=result.Where(row=>row.Moved).ToList();
                if(undo)history.RemoveAt(history.Count-1);
                if(moved.Count>0)history.Add(moved);
                if(history.Count>10)history.RemoveAt(0);
                Bind(result,undo?"撤销结果":"整理结果");
                int failed=result.Count(row=>row.Failed);
                Status((undo?"已撤销 ":"已整理 ")+(result.Count-failed)+" 项"+(failed==0?"。":
                    "，跳过 "+failed+" 项，悬停查看原因。"+(undo?"可解决冲突后重试撤销。":"")),failed>0);
            });
        }
    }
}
