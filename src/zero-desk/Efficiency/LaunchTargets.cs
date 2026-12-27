using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Zero
{
    // Only selected filesystem paths and validated HTTP(S) URLs can be saved.
    // Search strings never take part in shell activation.
    internal sealed class LaunchTarget
    {
        public string Kind { get; set; }
        public string Address { get; set; }
        public LaunchTarget() {}

        internal static LaunchTarget Local(string path,bool folder)
        {
            var item=new LaunchTarget {Kind=folder?"folder":"file",Address=LocalFiles.LocalPath(path)};
            item.CheckLocal();
            return item;
        }

        internal static LaunchTarget Web(string url)
        {
            return new LaunchTarget {Kind="site",Address=Favorite.WebAddress(url)};
        }

        // Loading an index must not touch each recorded file or resolve shortcuts.
        // A missing app can still be displayed and removed by its owner.
        internal void Validate()
        {
            if(Kind=="site")
            {
                if(Favorite.WebAddress(Address)!=Address)throw new IOException("工作组中有无效的网址。");
                return;
            }
            if((Kind!="file" && Kind!="folder") || String.IsNullOrEmpty(Address) ||
                Address.Length<3 || !Char.IsLetter(Address[0]) || Address[1]!=':' || Address[2]!='\\' ||
                Address.IndexOfAny(Path.GetInvalidPathChars())>=0 || Address.IndexOfAny(new[]{'*','?'})>=0 ||
                Address.IndexOf(':',2)>=0 || Path.GetFullPath(Address)!=Address)
                throw new IOException("启动记录中有无效的本机路径。");
        }
        internal string Caption
        {
            get
            {
                if(Kind=="site")return new Uri(Address).Host;
                string name=Path.GetFileName(Address.TrimEnd('\\'));
                if(Kind=="file" && Address.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))name=Path.GetFileNameWithoutExtension(name);
                return name.Length==0?Address:name;
            }
        }
        internal bool Same(LaunchTarget item)
        {
            return Kind==item.Kind && String.Equals(Address,item.Address,
                Kind=="site"?StringComparison.Ordinal:StringComparison.OrdinalIgnoreCase);
        }
        void CheckLocal()
        {
            Validate();
            string path=LocalFiles.LocalPath(Address);
            if(Kind=="folder")LocalFiles.DirectoryPath(path);
            else
            {
                LocalFiles.DirectoryPath(Path.GetDirectoryName(path));
                LocalFiles.Inspect(path);
            }
        }
        internal void Open(FavoriteContext context,Action<string> launch)
        {
            if(Kind=="site")
            {
                Validate();
                context.Open(Address);
            }
            else
            {
                CheckLocal();
                launch(Address);
            }
        }
        internal static void ShellOpen(string path)
        {
            using(Process.Start(new ProcessStartInfo {FileName=path,UseShellExecute=true,Verb="open"})) {}
        }
    }

    internal sealed class LaunchList
    {
        public List<LaunchTarget> Items { get; set; }
        public LaunchList(){Items=new List<LaunchTarget>();}

        internal static void Validate(List<LaunchTarget> items,bool localOnly)
        {
            if(items==null)throw new IOException("本机启动记录不完整。");
            foreach(var item in items)
            {
                if(item==null || (localOnly && item.Kind=="site"))throw new IOException("本机启动记录格式错误。");
                item.Validate();
            }
        }
    }

    internal sealed class LaunchGroup
    {
        public string Name { get; set; }
        public List<LaunchTarget> Items { get; set; }
        public LaunchGroup(){Items=new List<LaunchTarget>();}
        public override string ToString(){return Name;}
        internal const int Limit=32;

        internal List<string> Run(FavoriteContext context,Action<string> launch)
        {
            var results=new List<string>();
            foreach(var item in Items)
            {
                try {item.Open(context,launch);results.Add("");}
                catch(Exception ex)
                {
                    if(!Ui.FileError(ex) && !(ex is InvalidOperationException))throw;
                    results.Add(Ui.Line(ex.Message));
                }
            }
            return results;
        }
    }
    internal sealed class LaunchGroups
    {
        public List<LaunchGroup> Groups { get; set; }
        public LaunchGroups(){Groups=new List<LaunchGroup>();}

        internal void Validate()
        {
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(Groups==null)throw new IOException("工作组列表不完整。");
            foreach(var group in Groups)
            {
                if(group==null || group.Name!=Favorite.Field(group.Name,50,"工作组名称",true) ||
                    !names.Add(group.Name) || group.Items==null || group.Items.Count<1 || group.Items.Count>LaunchGroup.Limit)
                    throw new IOException("工作组记录不完整或名称重复。");
                LaunchList.Validate(group.Items,false);
            }
        }
    }

    internal static class LaunchMenu
    {
        // This index is opt-in and lives in memory. Never follow directory links,
        // ask the shell to resolve shortcuts or load icon data while indexing.
        internal static List<LaunchTarget> Find(IEnumerable<string> roots,CancellationToken cancel=default(CancellationToken))
        {
            cancel.ThrowIfCancellationRequested();
            var results=new List<LaunchTarget>();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending=new Queue<string>(roots);
            int remaining=20000;
            while(pending.Count>0 && results.Count<2000 && remaining>0)
            {
                try
                {
                    cancel.ThrowIfCancellationRequested();
                    string dir=LocalFiles.DirectoryPath(pending.Dequeue());
                    if(!seen.Add(dir))continue;
                    foreach(string entry in Directory.EnumerateFileSystemEntries(dir))
                    {
                        cancel.ThrowIfCancellationRequested();
                        if(--remaining<=0 || results.Count>=2000)break;
                        try
                        {
                            var attributes=File.GetAttributes(entry);
                            if(LocalFiles.Skip(attributes))continue;
                            if((attributes&FileAttributes.Directory)!=0)pending.Enqueue(entry);
                            else if(entry.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase) && seen.Add(entry))
                                results.Add(new LaunchTarget {Kind="file",Address=entry});
                        }
                        catch(Exception ex){if(!Ui.FileError(ex))throw;}
                    }
                }
                catch(Exception ex){if(!Ui.FileError(ex))throw;}
            }
            return results.OrderBy(item=>item.Caption,StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }
}
