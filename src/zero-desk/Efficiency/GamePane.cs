using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Zero
{
    internal sealed class GamePane : ParcelWorker
    {
        readonly DeskFile<GameBook> store;
#if TEST
        internal readonly string ProfileRoot;
#endif
        readonly ListBox list;
        List<GameProfile> games=new List<GameProfile>();
        GameProfile selected;
        GameMeter meter;
        bool updating,loaded,dirty;
        string archive;
        internal Action<ProcessStartInfo> StartGame;
        internal bool Monitoring { get {return meter!=null && meter.Running;} }

        internal GamePane(Desk owner,string root) : base(owner,"Game")
        {
#if TEST
            ProfileRoot=root;
#endif
            store=new DeskFile<GameBook>(root,"games.json");
            StartGame=info=>{using(var process=Process.Start(info)){}};
            list=Part<ListBox>("Games");
            list.SelectionChanged+=delegate {
                if(updating || list.SelectedItem==selected)return;
                if(DiscardChanges())Display(list.SelectedItem as GameProfile);
                else {updating=true;list.SelectedItem=selected;updating=false;}
            };
            DirectoryField("Saves","BrowseSaves","选择游戏存档目录",false);
            DirectoryField("Destination","BrowseDestination","选择存档之外的备份目录",true);
            PathHint(Field("Executable"),"选择本机 .exe 文件，不能包含参数");
            DropFiles(Field("Executable"),files=>{
                if(files.Length==1)Field("Executable").Text=files[0];
                else Status("请一次选择一个本机 .exe 文件。",true);
            });
            Click("BrowseExecutable",()=>{
                var picker=new OpenFileDialog{Title="选择游戏程序",Filter="游戏程序 (*.exe)|*.exe",CheckFileExists=true,
                    RestoreDirectory=true,DereferenceLinks=false};
                if(picker.ShowDialog(Owner)==true)
                {
                    Field("Executable").Text=picker.FileName;
                    if(String.IsNullOrWhiteSpace(Field("GameName").Text))Field("GameName").Text=Path.GetFileNameWithoutExtension(picker.FileName);
                }
            });
            foreach(var name in new[]{"GameName","Executable","Saves","Destination"})
                Field(name).TextChanged+=delegate {
                    if(updating)return;
                    dirty=!Same(selected,ReadFields());
                    Actions();
                    Status(dirty?"先保存档案，再启动游戏或备份存档。":"请在游戏保存完毕后手动备份。");
                };
            Click("New",()=>{if(DiscardChanges()){Display(null);Field("GameName").Focus();}});
            Click("Reload",()=>{if(DiscardChanges())Load();});
            Click("Save",Save);
            Click("Remove",Remove);
            Click("Launch",Launch);
            Click("Backup",Backup);
            Click("Monitor",ToggleMeter);
            Click("Reveal",()=>{if(archive!=null)Ui.OpenExplorer(View,archive);});
            Load();
        }
        bool DiscardChanges()
        {
            return !dirty || Confirm("切换游戏档案","当前修改尚未保存，确定放弃修改吗？");
        }
        static bool Same(GameProfile first,GameProfile second)
        {
            if(first==null)return second.Name=="" && second.Executable=="" && second.Saves=="" && second.Destination=="";
            return first.Name==second.Name && first.Executable==second.Executable &&
                first.Saves==second.Saves && first.Destination==second.Destination;
        }
        GameProfile ReadFields()
        {
            return new GameProfile{Name=Field("GameName").Text.Trim(),Executable=Field("Executable").Text.Trim(),
                Saves=Field("Saves").Text.Trim(),Destination=Field("Destination").Text.Trim()};
        }
        void Load()
        {
            try
            {
                var book=store.Load();
                if(book.Games==null || book.Games.Count>256 || book.Games.Any(g=>g==null || String.IsNullOrWhiteSpace(g.Name) ||
                    g.Name.Length>64 || g.Executable==null || g.Saves==null || g.Destination==null))
                    throw new IOException("本机游戏档案格式无效，已保留原文件。");
                games=book.Games;
                loaded=true;
                Display(games.FirstOrDefault());
            }
            catch(Exception ex)
            {
                loaded=false;
                Actions();Status(Ui.Line(ex.Message),true);
            }
        }
        void Display(GameProfile game)
        {
            updating=true;
            selected=game;
            list.ItemsSource=games;
            list.SelectedItem=selected;
            if(game!=null)list.ScrollIntoView(game);
            Field("GameName").Text=game==null?"":game.Name;
            Field("Executable").Text=game==null?"":game.Executable;
            Field("Saves").Text=game==null?"":game.Saves;
            Field("Destination").Text=game==null?"":game.Destination;
            Show("Empty",games.Count==0);
            archive=null;
            dirty=updating=false;
            Actions();
            Status(game==null?"填写游戏名，再指定游戏程序或存档目录。":"备份只读取存档，不会改动原件。");
        }
        void Actions()
        {
            bool saved=loaded && selected!=null && !dirty;
            Btn("Save").IsEnabled=loaded && dirty;
            Btn("Remove").IsEnabled=saved;
            Btn("New").IsEnabled=loaded;
            Btn("Launch").IsEnabled=saved && selected.Executable.Length!=0;
            Btn("Backup").IsEnabled=saved && selected.Saves.Length!=0 && selected.Destination.Length!=0;
            Show("Reveal",saved && archive!=null);
        }
        void Save()
        {
            try
            {
                var game=ReadFields();
                game.Validate();
                if(games.Any(g=>g!=selected && String.Equals(g.Name,game.Name,StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("已有同名档案，请使用不同的游戏名。");
                var next=new List<GameProfile>(games);
                if(selected!=null)next[next.IndexOf(selected)]=game;
                else if(next.Count>=256)throw new IOException("最多保存 256 个游戏档案。");
                else next.Add(game);
                store.Save(new GameBook{Games=next});
                games=next;Display(game);
                Status("已保存档案   ·   "+game.Name);
            }
            catch(Exception ex){Status(Ui.Line(ex.Message),true);}
        }
        void Remove()
        {
            if(selected==null || !Confirm("移除游戏档案","只移除「"+selected.Name+"」的本机记录，保留游戏、存档和已有备份。"))return;
            try
            {
                var next=new List<GameProfile>(games);
                next.Remove(selected);
                store.Save(new GameBook{Games=next});
                games=next;Display(games.FirstOrDefault());Status("已移除档案，游戏和存档文件保持不变。");
            }
            catch(Exception ex){Status(Ui.Line(ex.Message),true);}
        }
        void Launch()
        {
            if(selected==null || dirty)return;
            try
            {
                string path=ParcelFiles.PathOf(selected.Executable);
                if(!String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase))
                    throw new IOException("请先选择本机 .exe 文件。");
                using(var folder=new ParcelDirectory(Path.GetDirectoryName(path)))
                using(var file=LocalFiles.OpenFile(path,LocalFiles.ReadAttributes,FileShare.Read))
                {
                    LocalFiles.Info(file);
                    StartGame(new ProcessStartInfo(path){WorkingDirectory=folder.Folder,UseShellExecute=false});
                }
                Status("已请求启动   ·   "+selected.Name);
            }
            catch(Exception ex){Status("启动失败   ·   "+Ui.Line(ex.Message),true);}
        }
        void Backup()
        {
            if(selected==null || dirty || Busy)return;
            var game=selected;
            archive=null;Show("Reveal",false);
            Run("正在检查存档目录…",work=>new GameBackup(work).Create(game),path=>{
                archive=path;
                Show("Reveal",true);
                Status("已备份   ·   "+Path.GetFileName(path));
                Text("Status").ToolTip=path;
            });
        }
        void ToggleMeter()
        {
            if(meter!=null){meter.Close();return;}
            try
            {
                meter=new GameMeter(Owner,(DataTemplate)View.FindResource("MeterFace"));
                meter.Closed+=delegate {meter=null;Btn("Monitor").Content="开启悬浮窗";};
                meter.Show();
                Btn("Monitor").Content="关闭悬浮窗";
                Status("显示全系统 CPU 和内存占用。可拖动悬浮窗，独占全屏时可能被遮挡。");
            }
            catch(Exception ex)
            {
                if(meter!=null)meter.Close();
                meter=null;Status("无法开启悬浮窗   ·   "+Ui.Line(ex.Message),true);
            }
        }
        public override void Dispose()
        {
            if(meter!=null)meter.Close();
            base.Dispose();
        }
    }
}
