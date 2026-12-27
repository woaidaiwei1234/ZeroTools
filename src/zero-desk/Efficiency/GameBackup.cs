using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Zero
{
    internal sealed class GameBook
    {
        public GameBook(){Games=new List<GameProfile>();}
        public List<GameProfile> Games {get;set;}
    }

    internal sealed class GameProfile
    {
        public GameProfile(){}
        public string Name {get;set;}
        public string Executable {get;set;}
        public string Saves {get;set;}
        public string Destination {get;set;}

        internal void Validate()
        {
            if(String.IsNullOrWhiteSpace(Name) || Name.Length>64 || Name.Any(Char.IsControl) ||
                Executable==null || Saves==null || Destination==null)throw new IOException("请填写有效的游戏名。");
            if(Executable.Length==0 && Saves.Length==0)throw new IOException("请至少填写游戏程序或存档目录。");
            if(Executable.Length!=0)
            {
                Executable=ParcelFiles.PathOf(Executable);
                if(!String.Equals(Path.GetExtension(Executable),".exe",StringComparison.OrdinalIgnoreCase))
                    throw new IOException("游戏程序请选择本机 .exe 文件。");
            }
            if(Saves.Length!=0)Saves=LocalFiles.LocalPath(Saves);
            if(Destination.Length!=0)
            {
                if(Saves.Length==0)throw new IOException("请同时填写存档目录。");
                Destination=LocalFiles.LocalPath(Destination);
                if((Destination.TrimEnd('\\')+"\\").StartsWith(Saves.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))
                    throw new IOException("备份目录不能位于存档目录内，请另选一个目录。");
            }
        }
        internal string ArchiveTitle()
        {
            var invalid=Path.GetInvalidFileNameChars();
            string title=new string(Name.Select(c=>invalid.Contains(c)?'_':c).ToArray()).TrimEnd(' ','.');
            try {ParcelFiles.CheckName(title);return title;}
            catch(IOException){return "游戏存档";}
        }
    }

    internal sealed class GameBackup
    {
        sealed class SaveFile
        {
            internal string Full,Relative;
            internal ParcelVersion Version;
        }

        readonly ParcelWork work;
        readonly Dictionary<string,SaveFile> files=new Dictionary<string,SaveFile>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> emptyFolders=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total;
        int seen,checkedFiles,checkedFolders;

        internal GameBackup(ParcelWork job){work=job;}

        // A changing or unreadable save set should never look like a successful
        // backup. Verify the inventory again before publishing the ZIP.
        void Walk(string folder,string prefix,int depth,bool verify)
        {
            if(depth>64)throw new IOException("存档目录层级过深。");
            bool empty=true;
            foreach(var path in Directory.EnumerateFileSystemEntries(folder))
            {
                empty=false;
                work.Token.ThrowIfCancellationRequested();
                if(++seen>20000)throw new IOException("存档目录超过 20,000 项，请选择更具体的子目录。");
                string name=Path.GetFileName(path),relative=prefix+name;
                ParcelFiles.CheckName(name);
                var attributes=File.GetAttributes(path);
                if(LocalFiles.Skip(attributes))throw new IOException("存档中含链接或云端占位项，未备份   ·   "+relative);
                if((attributes&FileAttributes.Directory)!=0)
                {
                    using(var child=new ParcelDirectory(path,false))Walk(child.Folder,relative+"/",depth+1,verify);
                    continue;
                }
                if(verify)
                {
                    SaveFile saved;
                    if(!files.TryGetValue(relative,out saved) || saved.Relative!=relative)
                        throw new IOException("备份期间存档发生变化，请保存完毕后重试。");
                    using(var file=LocalFiles.OpenFile(path,LocalFiles.ReadAttributes,FileShare.Read))
                        saved.Version.Verify(file);
                    checkedFiles++;
                }
                else
                {
                    if(files.ContainsKey(relative))throw new IOException("存档中有无法区分的同名文件   ·   "+relative);
                    var version=ParcelFiles.Inspect(path);
                    total=checked(total+version.Stamp.Size);
                    if(total>64L*1024*1024*1024)throw new IOException("存档超过 64 GiB，请选择更具体的子目录。");
                    files.Add(relative,new SaveFile{Full=path,Relative=relative,Version=version});
                }
                work.Report((verify?"正在复核存档":"正在检查存档")+"   ·   "+seen+" 项");
            }
            if(!empty || prefix.Length==0)return;
            if(verify)
            {
                if(!emptyFolders.Contains(prefix))throw new IOException("备份时目录发生变化，请稍后重试。");
                checkedFolders++;
            }
            else if(!emptyFolders.Add(prefix))throw new IOException("存档中有无法区分的同名目录。");
        }
        internal string Create(GameProfile game)
        {
            using(var source=new ParcelDirectory(game.Saves,false))
            using(var destination=new ParcelDirectory(game.Destination))
            {
                if(destination.Physical.StartsWith(source.Physical,StringComparison.OrdinalIgnoreCase))
                    throw new IOException("备份目录不能位于存档目录内。");
                Walk(source.Folder,"",0,false);
                if(files.Count==0)throw new IOException("存档目录中没有可备份的文件。");
                return ParcelFiles.Archive(destination.Folder,ParcelFiles.ArchiveName(game.ArchiveTitle()),work,zip=>{
                    int index=0;
                    foreach(var item in files.Values)
                    {
                        work.Token.ThrowIfCancellationRequested();
                        work.Report("正在备份   "+(++index)+" / "+files.Count+"   ·   "+item.Relative);
                        ParcelFiles.Entry(zip,item.Relative,item.Full,item.Version,work);
                    }
                    foreach(string directory in emptyFolders)
                    {
                        work.Token.ThrowIfCancellationRequested();
                        zip.CreateEntry(directory);
                    }
                    seen=0;
                    Walk(source.Folder,"",0,true);
                    if(files.Count!=checkedFiles || emptyFolders.Count!=checkedFolders)
                        throw new IOException("存档文件或目录已减少，未生成备份。");
                });
            }
        }
    }
}
