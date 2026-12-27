using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Zero
{
    internal sealed class ParcelFile
    {
        internal string Source;
        internal ParcelVersion Version;
        internal bool Moved;
        public string Name { get { return Path.GetFileName(Source); } }
        public string Folder { get { return Path.GetDirectoryName(Source); } }
        public string Location { get { return Path.GetFileName(Folder)==""?Folder:Path.GetFileName(Folder); } }
        public string Size { get { return Ui.Bytes(Version.Stamp.Size); } }
        public string State { get; private set; }
        public string Note { get; private set; }
        public bool Failed { get; private set; }
        public string Color { get { return Failed?"#AB394E":State=="待处理"?"#6A718D":"#117762"; } }
        internal ParcelFile Clone(){return (ParcelFile)MemberwiseClone();}
        internal void Result(string state,string detail,bool failed=false)
        {
            State=state;Note=Ui.Line(detail);Failed=failed;
        }
    }

    internal sealed class ParcelPane : ParcelWorker
    {
        const int Limit=5000;
        readonly DataGrid table;
        List<ParcelFile> files=new List<ParcelFile>();

        internal ParcelPane(Desk owner) : base(owner,"Parcel")
        {
            table=Part<DataGrid>("Table");
            Ui.Column(table,"文件名","Name",-2.1);
            Ui.Column(table,"来源目录","Location",-1.3,"Folder");
            Ui.Column(table,"大小","Size",101);
            Ui.Column(table,"处理结果","State",-1.7,"Note","Color");
            table.SelectionChanged+=delegate {Btn("Remove").IsEnabled=table.SelectedItems.Count!=0;};
            Click("Add",()=>{
                var picker=new OpenFileDialog{Title="添加本机文件",Multiselect=true,DereferenceLinks=false,
                    CheckFileExists=true,RestoreDirectory=true};
                if(picker.ShowDialog(Owner)==true)AddFiles(picker.FileNames);
            });
            DropFiles(Part<Border>("DropArea"),AddFiles);
            DirectoryField("Destination","Browse","选择接收文件或 ZIP 的目录",true);
            Field("Destination").TextChanged+=delegate {
                if(ResetResults())Status("已更改输出目录，清单里的原文件不会自动转移。");
                Actions();
            };
            Click("Remove",()=>{
                var selected=new HashSet<ParcelFile>(table.SelectedItems.Cast<ParcelFile>());
                files.RemoveAll(selected.Contains);
                Refresh();Status("已从清单移除 "+selected.Count+" 项，原文件保持不变。");
            });
            Click("Clear",()=>{files.Clear();Refresh();Status("已清空中转清单，磁盘文件保持不变。");});
            Click("CopyFiles",()=>Send(false,false));
            Click("MoveFiles",()=>Send(true,false));
            Click("Zip",()=>Send(false,true));
            Refresh();
            Status("清单只在本次运行中保存，移除记录不会删除原文件。");
        }
        bool ResetResults()
        {
            bool changed=false;
            foreach(var row in files)
            {
                if(row.Moved || row.State=="待处理")continue;
                row.Result("待处理",row.Source);changed=true;
            }
            if(changed)table.Items.Refresh();
            return changed;
        }
        void Actions()
        {
            bool ready=files.Any(f=>!f.Moved) && !String.IsNullOrWhiteSpace(Field("Destination").Text);
            Btn("CopyFiles").IsEnabled=Btn("MoveFiles").IsEnabled=Btn("Zip").IsEnabled=ready;
            Btn("Clear").IsEnabled=files.Count!=0;
            Btn("Remove").IsEnabled=table.SelectedItems.Count!=0;
        }
        void Refresh()
        {
            table.ItemsSource=null;
            table.ItemsSource=files;
            Show("Empty",files.Count==0);
            Text("Count").Text="中转清单   ·   "+files.Count.ToString("N0")+" 项";
            Text("Size").Text=files.Count==0?"":Ui.Bytes(files.Sum(f=>f.Version.Stamp.Size));
            Actions();
        }
        internal void AddFiles(string[] paths)
        {
            if(Busy || paths.Length==0)return;
            var known=new HashSet<string>(files.Select(f=>f.Source),StringComparer.OrdinalIgnoreCase);
            int duplicates=0,skipped=0;
            string issue="";
            Run("正在核对本机文件…",work=>{
                var added=new List<ParcelFile>();
                foreach(var item in paths)
                {
                    work.Token.ThrowIfCancellationRequested();
                    if(known.Count>=Limit)
                    {
                        skipped+=paths.Length-added.Count-skipped-duplicates;issue="每次最多保留 "+Limit+" 项。";break;
                    }
                    try
                    {
                        string full=ParcelFiles.PathOf(item);
                        if(known.Contains(full)){duplicates++;continue;}
                        using(var folder=new ParcelDirectory(Path.GetDirectoryName(full)))
                        {
                            var row=new ParcelFile{Source=full,Version=ParcelFiles.Inspect(full)};
                            row.Result("待处理",full);
                            added.Add(row);known.Add(full);
                        }
                    }
                    catch(Exception ex)
                    {
                        if(!Ui.FileError(ex))throw;
                        skipped++;
                        if(issue.Length==0)issue=Ui.Line(ex.Message);
                    }
                    work.Report("正在核对   ·   "+known.Count+" 项");
                }
                return added;
            },added=>{
                files.AddRange(added);Refresh();
                Status("已添加 "+added.Count+" 项"+(duplicates==0?"":"，忽略重复 "+duplicates+" 项")+
                    (skipped==0?"。可继续拖入文件。":"，跳过 "+skipped+" 项   ·   "+issue),skipped>0);
            });
        }
        void Send(bool move,bool zip)
        {
            if(Busy)return;
            string directory=Field("Destination").Text.Trim();
            var rows=files.Select(f=>f.Clone()).ToList();
            var pending=rows.Where(f=>!f.Moved).ToList();
            if(pending.Count==0 || directory.Length==0)return;
            if(move && !Confirm("确认同盘移动","将清单里的 "+pending.Count+" 个文件移动到\n"+directory+
                "\n\n成功项将离开原目录。重名和跨盘项目会跳过，跨盘请使用「复制」。"))return;
            ResetResults();
            string verb=zip?"打包":move?"移动":"复制";
            Run("正在"+verb+"…",work=>{
                using(var destination=new ParcelDirectory(directory))
                {
                    if(zip)return Pack(pending,destination.Folder,work);
                    for(int i=0;i<pending.Count;i++)
                    {
                        var row=pending[i];
                        try
                        {
                            work.Token.ThrowIfCancellationRequested();
                            var target=Path.Combine(destination.Folder,row.Name);
                            work.Report("正在"+verb+"   "+(i+1)+" / "+pending.Count+"   ·   "+row.Name);
                            if(move){ParcelFiles.Move(row.Source,target,row.Version,false);row.Moved=true;}
                            else ParcelFiles.Copy(row.Source,target,row.Version,work);
                            row.Result("已"+verb,target);
                        }
                        catch(OperationCanceledException){row.Result("已取消","此项未完成。",true);}
                        catch(Exception error)
                        {
                            if(!Ui.FileError(error))throw;
                            row.Result(Ui.Line(error.Message),error.Message,true);
                        }
                    }
                    return "";
                }
            },archive=>{
                files=rows;Refresh();
                int failures=pending.Count(f=>f.Failed);
                Status(verb+"成功 "+(pending.Count-failures)+" 项"+(failures==0?"":"，未完成 "+failures+" 项，悬停查看原因")+
                    (archive.Length==0?"。":"   ·   "+archive),failures>0);
            });
        }
        static string Pack(List<ParcelFile> rows,string directory,ParcelWork work)
        {
            var ready=new List<ParcelFile>();
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var row in rows)
            {
                work.Token.ThrowIfCancellationRequested();
                try
                {
                    using(var folder=new ParcelDirectory(row.Folder))
                    using(var file=LocalFiles.OpenFile(row.Source,LocalFiles.ReadData,FileShare.Read))
                        row.Version.Verify(file);
                    if(!names.Add(row.Name))throw new IOException("压缩包内重名，已跳过。");
                    ready.Add(row);
                }
                catch(Exception error)
                {
                    if(!Ui.FileError(error))throw;
                    row.Result(Ui.Line(error.Message),error.Message,true);
                }
            }
            if(ready.Count==0)return "";
            try
            {
                var path=ParcelFiles.Archive(directory,ParcelFiles.ArchiveName("文件中转"),work,zip=>{
                    foreach(var row in ready)
                    {
                        work.Token.ThrowIfCancellationRequested();
                        ParcelFiles.Entry(zip,row.Name,row.Source,row.Version,work);
                    }
                });
                foreach(var row in ready)row.Result("已打包",path);
                return path;
            }
            catch(Exception error)
            {
                if(!Ui.FileError(error))throw;
                foreach(var row in ready)row.Result("打包中止",error.Message,true);
                return "";
            }
        }
    }
}
