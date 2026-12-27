using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using System.Windows;
using System.Windows.Controls;

namespace Zero
{
    internal static partial class Tests
    {
        [DllImport("kernel32.dll",EntryPoint="CreateFileW",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle OpenParcelJunction(string path,uint access,uint share,IntPtr security,
            uint creation,uint flags,IntPtr template);
        [DllImport("kernel32.dll",EntryPoint="DeviceIoControl",SetLastError=true)]
        static extern bool SetParcelJunction(SafeFileHandle directory,uint control,byte[] data,int length,IntPtr output,
            int capacity,out int written,IntPtr overlapped);

        // NTFS mount point confined to the generated fixture. Unlike symbolic
        // links, directory junctions do not require Developer Mode or elevation.
        static void ParcelJunction(string path,string target)
        {
            byte[] real=Encoding.Unicode.GetBytes(@"\??\"+target),friendly=Encoding.Unicode.GetBytes(target);
            byte[] packet=new byte[20+real.Length+friendly.Length];
            Buffer.BlockCopy(BitConverter.GetBytes(0xA0000003U),0,packet,0,4);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)(packet.Length-8)),0,packet,4,2);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)real.Length),0,packet,10,2);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)(real.Length+2)),0,packet,12,2);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)friendly.Length),0,packet,14,2);
            Buffer.BlockCopy(real,0,packet,16,real.Length);
            Buffer.BlockCopy(friendly,0,packet,18+real.Length,friendly.Length);
            Directory.CreateDirectory(path);
            using(var directory=OpenParcelJunction(path,0x40000000,0,IntPtr.Zero,3,0x02200000,IntPtr.Zero))
            {
                int written;
                if(directory.IsInvalid || !SetParcelJunction(directory,0x900A4,packet,packet.Length,IntPtr.Zero,0,out written,IntPtr.Zero))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        static string ParcelSample(string directory,string name,string text)
        {
            Directory.CreateDirectory(directory);
            var path=Path.Combine(directory,name);
            File.WriteAllText(path,text);
            return path;
        }
        static string ParcelEntry(ZipArchiveEntry entry)
        {
            using(var reader=new StreamReader(entry.Open()))return reader.ReadToEnd();
        }
        static void ParcelDone(EfficiencyPane pane)
        {
            PumpUntil(()=>!pane.Busy,"file operation");
        }
        static void ParcelClick(EfficiencyPane pane,string name)
        {
            Click(Control<Button>(pane.View,name));
            ParcelDone(pane);
        }
        static void CheckParcelTransactions(string root)
        {
            var workdir=Path.Combine(root,"临时压缩");
            Directory.CreateDirectory(workdir);
            string source=ParcelSample(root,"瞬时文件.txt","before");
            var version=ParcelFiles.Inspect(source);
            var time=File.GetLastWriteTimeUtc(source);
            Thread.Sleep(20);
            File.WriteAllText(source,"update");
            File.SetLastWriteTimeUtc(source,time);
            RequireFailure(()=>ParcelFiles.Move(source,Path.Combine(workdir,"替换.txt"),version,false),
                "source changes are caught even when file size and last-write time are restored");
            Check(File.ReadAllText(source)=="update" && !Directory.EnumerateFiles(workdir).Any(),"changed file stays at its original path");
            using(var cts=new CancellationTokenSource())
            {
                var job=new ParcelWork(cts.Token,new Progress<string>());
                string competing=Path.Combine(workdir,"同名.zip");
                RequireFailure(()=>ParcelFiles.Archive(workdir,"同名.zip",job,zip=>{
                    zip.CreateEntry("data.bin");
                    File.WriteAllText(competing,"keep this");
                }),"no replacement even when a ZIP name is taken immediately before publication");
                Check(File.ReadAllText(competing)=="keep this" && Directory.EnumerateFiles(workdir).Count()==1,
                    "late ZIP collision preserves the other file and cleans the private temporary file");
                RequireFailure(()=>ParcelFiles.Archive(workdir,"取消.zip",job,zip=>{
                    zip.CreateEntry("取消.txt");
                    cts.Cancel();
                }),"cancellation prevents ZIP publication");
                Check(Directory.EnumerateFiles(workdir).Count()==1,"cancellation leaves no partial archive");
            }
        }
        internal static void CheckParcel(Desk desk,string folder)
        {
            Check(desk.Pages.OfType<EfficiencyPage>().Single().DataRoot==folder,"game settings use the isolated test root");
            string root=Path.Combine(folder,"演示文件");
            CheckParcelTransactions(root);
            string first=Path.Combine(root,"摄影"),second=Path.Combine(root,"文稿");
            string output=Path.Combine(root,"交付");
            Directory.CreateDirectory(output);
            var one=ParcelSample(first,"雪原.jpg","snow");
            var two=ParcelSample(second,"行程表.txt","春游");
            var extra=ParcelSample(second,"雪原.jpg","other");
            var changed=ParcelSample(second,"预算.csv","10");
            var parcel=Workspace(desk,"文件中转站");
            var queue=(ParcelPane)parcel.DataContext;
            var files=Control<DataGrid>(parcel,"Table");
            Check(files.Items.Count==0 && !queue.Busy,"parcel opens without enumerating personal files");
            Capture(desk,"parcel-open",870,548);
            queue.AddFiles(new[]{one,two,one});
            ParcelDone(queue);
            queue.AddFiles(new[]{two,extra,changed});
            ParcelDone(queue);
            Check(files.Items.Count==4,"parcel deduplicates across drops without conflating equal names");
            var longInput=@"D:\资料\"+new string('A',110)+@"\摄影\春游\交付";
            var dest=Control<TextBox>(parcel,"Destination");
            dest.Text=longInput;Dispatch();
            Check(dest.Text==longInput && (string)dest.Tag==@"D:\…\摄影\春游\交付" && (string)dest.ToolTip==longInput,
                "long path captions preserve the drive, useful ending and real editable string");
            var host=(ScrollViewer)dest.Template.FindName("PART_ContentHost",dest);
            var caption=(TextBlock)dest.Template.FindName("ShortPath",dest);
            Check(caption.IsVisible && caption.Text==(string)dest.Tag && host.Opacity==0,
                "unfocused path shows the compact caption");
            dest.Focus();Dispatch();
            Check(!caption.IsVisible && host.Opacity==1 && dest.Text==longInput,
                "focusing the path field restores the complete unmodified string");
            Control<Button>(parcel,"Zip").Focus();Dispatch();
            dest.Text=output;
            Capture(desk,"parcel-compact",870,548);
            Check(files.ActualHeight>=135 && Control<Button>(parcel,"Zip").ActualWidth>=70,"compact parcel controls remain reachable");
            var collision=ParcelSample(output,"雪原.jpg","original");
            File.Move(changed,changed+".old");
            File.WriteAllText(changed,"20");
            File.SetLastWriteTimeUtc(changed,File.GetLastWriteTimeUtc(changed+".old"));
            Click(Control<Button>(parcel,"CopyFiles"));
            Check(queue.Busy,"parcel copy is asynchronous and guards app exit");
            ParcelDone(queue);
            Check(File.ReadAllText(collision)=="original" && File.ReadAllText(Path.Combine(output,"行程表.txt"))=="春游" &&
                !File.Exists(Path.Combine(output,"预算.csv")),"parcel reports independent conflicts and refuses a swapped file");
            Check(files.Items.Cast<ParcelFile>().Count(row=>row.Failed)==3,"parcel keeps a per-file report");
            ParcelClick(queue,"Zip");
            using(var zip=new ZipArchive(File.OpenRead(Directory.GetFiles(output,"*.zip").Single()),ZipArchiveMode.Read))
                Check(zip.Entries.Count==2 && ParcelEntry(zip.GetEntry("行程表.txt"))=="春游" && ParcelEntry(zip.GetEntry("雪原.jpg"))=="snow",
                    "parcel ZIP contains safe flat names, one occurrence per name, no rejected data");
            Control<TextBox>(parcel,"Destination").Text=Path.Combine(output,"尚未创建");
            Check(files.Items.Cast<ParcelFile>().All(row=>row.State=="待处理"),"a new output directory never displays earlier transfer successes");
            ParcelClick(queue,"CopyFiles");
            Check(!Directory.Exists(Path.Combine(output,"尚未创建")) && Control<TextBlock>(parcel,"Status").Foreground==Glass.Brush("Danger"),
                "a missing destination reports an error without silently creating a new directory");
            files.SelectedIndex=0;
            ParcelClick(queue,"Remove");
            Check(files.Items.Count==3 && File.Exists(one),"removing a parcel row leaves its source untouched");
            ParcelClick(queue,"Clear");
            queue.AddFiles(new[]{extra,two});
            ParcelDone(queue);
            var destination=Path.Combine(root,"移入");
            Directory.CreateDirectory(destination);
            Control<TextBox>(parcel,"Destination").Text=destination;
            bool asked=false;
            queue.Confirm=(title,question)=>{asked=question.Contains(destination);return false;};
            ParcelClick(queue,"MoveFiles");
            Check(asked && File.Exists(extra) && !Directory.EnumerateFiles(destination).Any(),"parcel move describes the target and requires explicit consent");
            queue.Confirm=(title,question)=>true;
            string late=ParcelSample(destination,"雪原.jpg","existing");
            ParcelClick(queue,"MoveFiles");
            Check(File.ReadAllText(late)=="existing" && File.Exists(extra) && !File.Exists(two) &&
                File.ReadAllText(Path.Combine(destination,"行程表.txt"))=="春游","parcel moves by identity without overwriting another file");
            ParcelClick(queue,"Clear");
            Check(files.Items.Count==0 && File.Exists(extra),"clearing a parcel only discards in-memory records");

            var incoming=Path.Combine(root,"下载");
            var photo=ParcelSample(incoming,"山间.PNG","hills");
            var doc=ParcelSample(incoming,"笔记.pdf","memo");
            var song=ParcelSample(incoming,"散步.mp3","walk");
            var book=ParcelSample(incoming,"清单.xlsx","list");
            var later=ParcelSample(incoming,"模型.zip","active download");
            ParcelSample(incoming,"游戏.zip.crdownload","partial");
            ParcelSample(incoming,"电影.mkv.part","partial");
            ParcelSample(incoming,"未完成.iso","preallocated");
            ParcelSample(incoming,"未完成.iso.aria2","sidecar");
            ParcelSample(incoming,"网站.url","link");
            ParcelSample(incoming,"快捷方式.lnk","link");
            ParcelSample(Path.Combine(incoming,"子目录"),"保留.txt","nested");
            string hard=Path.Combine(incoming,"另一个名字.pdf");
            bool hardLinked=CreateHardLinkW(hard,one,IntPtr.Zero);
            var organize=Workspace(desk,"下载整理");
            var organizer=(OrganizerPane)organize.DataContext;
            var table=Control<DataGrid>(organize,"Table");
            var source=Control<TextBox>(organize,"Directory");
            source.Text=incoming;
            Check(table.Items.Count==0 && !Control<Button>(organize,"MoveFiles").IsEnabled,"download folder selection alone does not scan or move");
            ParcelClick(organizer,"Preview");
            Check(table.Items.Count==5 && !Directory.Exists(Path.Combine(incoming,"图片")) &&
                table.Items.Cast<OrganizerRow>().Any(r=>r.Source==photo && r.Destination==Path.Combine(incoming,"图片","山间.PNG")),
                "download preview shows both paths and skips partial files, sidecars, links and subfolders");
            Capture(desk,"parcel-organize",1220,800);
            desk.Appearance(true,false);
            Capture(desk,"parcel-organize-night",870,548);
            desk.Appearance(false,false);
            var toLabel=Control<TextBlock>(organize,"To");
            var currentRow=(OrganizerRow)table.SelectedItem;
            Check(toLabel.Text.EndsWith(currentRow.Target) && (string)toLabel.ToolTip==currentRow.Destination,
                "the preview exposes the changed destination and retains the exact path on hover");
            Check(table.ActualHeight>=140 && Control<Button>(organize,"Undo").ActualWidth>=72,"compact download preview and undo remain visible");
            organizer.Confirm=(title,question)=>false;
            ParcelClick(organizer,"MoveFiles");
            Check(File.Exists(photo) && File.Exists(doc),"cancelled organization leaves source files intact");
            organizer.Confirm=(title,question)=>true;
            File.AppendAllText(doc," updated");
            File.WriteAllText(later+".aria2","progress");
            string newTarget=ParcelSample(Path.Combine(incoming,"音频"),"散步.mp3","elsewhere");
            ParcelClick(organizer,"MoveFiles");
            string relocated=Path.Combine(incoming,"图片","山间.PNG");
            string movedBook=Path.Combine(incoming,"文档","清单.xlsx");
            Check(File.ReadAllText(relocated)=="hills" && File.ReadAllText(movedBook)=="list" &&
                File.ReadAllText(doc)=="memo updated" && File.Exists(song) && File.ReadAllText(newTarget)=="elsewhere" &&
                File.Exists(later) && (!hardLinked || File.Exists(hard)),"download move revalidates sources and protects late arrivals independently");
            File.WriteAllText(photo,"replacement");
            File.AppendAllText(movedBook," revised");
            ParcelClick(organizer,"Undo");
            Check(File.ReadAllText(photo)=="replacement" && File.ReadAllText(relocated)=="hills" && !File.Exists(book) &&
                File.ReadAllText(movedBook)=="list revised","undo never replaces a new source or reclaims a modified destination");
            File.Move(photo,photo+".keep");
            ParcelClick(organizer,"Undo");
            Check(File.ReadAllText(photo)=="hills" && !File.Exists(relocated) && File.Exists(movedBook),
                "failed undo items remain retryable and only completed moves are restored");
            ParcelClick(organizer,"Preview");
            source.Text=second;
            Check(table.Items.Count==0 && !Control<Button>(organize,"MoveFiles").IsEnabled,"editing the folder invalidates a previous download preview");
            var external=Path.Combine(root,"外部");
            Directory.CreateDirectory(external);
            var link=Path.Combine(second,"图片");
            ParcelClick(organizer,"Preview");
            ParcelJunction(link,external);
            try
            {
                ParcelClick(organizer,"MoveFiles");
                Check(File.Exists(extra) && !Directory.EnumerateFileSystemEntries(external).Any(),
                    "organizer refuses a category junction introduced after preview");
                ParcelClick(organizer,"Preview");
                Check(table.Items.Cast<OrganizerRow>().Any(r=>r.Source==extra && r.Failed),"preview also rejects a pre-existing category junction");
            }
            finally { Directory.Delete(link); }

            var game=Workspace(desk,"游戏助手");
            var helper=(GamePane)game.DataContext;
            Check(helper.ProfileRoot==folder,"game workspace instance is bound to the isolated profile folder");
            var executable=ParcelSample(Path.Combine(root,"星谷"),"星谷.exe","inert test file");
            var saves=Path.Combine(root,"存档");
            var data=ParcelSample(Path.Combine(saves,"第 1 周目"),"云 & 雪.sav","save data");
            ParcelSample(saves,"选项.ini","settings");
            Directory.CreateDirectory(Path.Combine(saves,"自动存档"));
            var backup=Path.Combine(root,"手动备份");
            Directory.CreateDirectory(backup);
            Check(!helper.Monitoring && !Directory.EnumerateFiles(backup).Any(),"game helper does not start sampling or backing up on entry");
            Control<TextBox>(game,"GameName").Text="星谷物语";
            Control<TextBox>(game,"Executable").Text=executable;
            Control<TextBox>(game,"Saves").Text=saves;
            Control<TextBox>(game,"Destination").Text=backup;
            ParcelClick(helper,"Save");
            Check(File.Exists(Path.Combine(folder,"games.json")) && !Directory.EnumerateFiles(backup).Any(),"game profiles persist without invoking backup");
            Capture(desk,"parcel-game",870,548);
            desk.Appearance(true,false);
            Capture(desk,"parcel-game-night",1220,800);
            desk.Appearance(false,false);
            using(var reload=new GamePane(desk,folder))
            {
                reload.Enter("game");
                Check(Control<TextBox>(reload.View,"GameName").Text=="星谷物语" &&
                    Control<TextBox>(reload.View,"Saves").Text==saves,"game profile paths survive reload");
            }
            ProcessStartInfo plan=null;
            helper.StartGame=info=>plan=info;
            ParcelClick(helper,"Launch");
            Check(plan!=null && !plan.UseShellExecute && plan.FileName==executable && plan.Arguments=="" &&
                plan.WorkingDirectory==Path.GetDirectoryName(executable),"launch uses the selected local executable directly without shell or arguments");
            Click(Control<Button>(game,"Backup"));
            Check(helper.Busy,"game backup is asynchronous and protects app exit");
            ParcelDone(helper);
            ParcelClick(helper,"Backup");
            var archives=Directory.GetFiles(backup,"*.zip");
            Check(archives.Length==2 && archives.All(p=>Path.GetFileName(p).StartsWith("星谷物语-")) && File.ReadAllText(data)=="save data",
                "each manual backup has its own name and leaves the original save intact");
            using(var zip=new ZipArchive(File.OpenRead(archives[0]),ZipArchiveMode.Read))
                Check(zip.Entries.Count==3 && zip.GetEntry("自动存档/")!=null && ParcelEntry(zip.GetEntry("第 1 周目/云 & 雪.sav"))=="save data" &&
                    ParcelEntry(zip.GetEntry("选项.ini"))=="settings","save backup contains only the chosen relative tree and exact contents");
            using(File.Open(data,FileMode.Open,FileAccess.ReadWrite,FileShare.None))ParcelClick(helper,"Backup");
            Check(Directory.EnumerateFiles(backup).Count()==2,"unreadable save aborts the entire backup including its temporary file");
            var linked=Path.Combine(saves,"外部存档");
            ParcelJunction(linked,external);
            try
            {
                ParcelSample(external,"禁止复制.sav","not part of saves");
                ParcelClick(helper,"Backup");
                Check(Directory.EnumerateFiles(backup).Count()==2,"save directory link cannot leak outside data into an archive");
            }
            finally { Directory.Delete(linked); }
            Control<TextBox>(game,"Destination").Text=Path.GetDirectoryName(data);
            ParcelClick(helper,"Save");
            if(Control<Button>(game,"Backup").IsEnabled)ParcelClick(helper,"Backup");
            Check(!Directory.EnumerateFiles(saves,"*.zip",SearchOption.AllDirectories).Any(),"backup output cannot be nested in the save tree");
            ParcelClick(helper,"Monitor");
            Check(helper.Monitoring,"metrics window starts only on explicit request");
            var overlay=Application.Current.Windows.OfType<GameMeter>().Single();
            var panel=(FrameworkElement)overlay.Content;
            var state=desk.WindowState;
            desk.WindowState=WindowState.Minimized;
            try
            {
                Dispatch();
                PumpUntil(()=>Control<TextBlock>(panel,"Cpu").Text.EndsWith("%"),"system CPU meter");
                Check(desk.WindowState==WindowState.Minimized && overlay.IsVisible && overlay.WindowState==WindowState.Normal &&
                    helper.Monitoring && Control<TextBlock>(panel,"Ram").Text.EndsWith("%"),
                    "system meter remains visible and receives live samples while the test toolbox is minimized");
            }
            finally {desk.WindowState=state;Dispatch();}
            Click(Control<Button>(panel,"CloseMeter"));
            Check(!helper.Monitoring && !Application.Current.Windows.OfType<GameMeter>().Any(),"metrics window closes via its own button and stops sampling");
            ParcelClick(helper,"Monitor");
            ParcelClick(helper,"Monitor");
            Check(!helper.Monitoring,"metrics window can be stopped from the game page");
            using(var disposable=new GamePane(desk,folder))
            {
                disposable.Enter("game");
                ParcelClick(disposable,"Monitor");
                disposable.Dispose();
                Check(!disposable.Monitoring,"disposing a game pane stops its sampler and closes the overlay");
            }
            Control<TextBox>(game,"Destination").Text=backup;
            using(var stale=new GamePane(desk,folder))
            {
                Control<TextBox>(game,"GameName").Text="星谷 · 冬";
                ParcelClick(helper,"Save");
                Control<TextBox>(stale.View,"GameName").Text="过期名称";
                ParcelClick(stale,"Save");
                var saved=new DeskFile<GameBook>(folder,"games.json").Load();
                Check(saved.Games.Single().Name=="星谷 · 冬" && Control<TextBlock>(stale.View,"Status").Foreground==Glass.Brush("Danger"),
                    "a stale game profile cannot overwrite a newer edit");
            }
            helper.Confirm=(title,question)=>true;
            ParcelClick(helper,"Remove");
            Check(new DeskFile<GameBook>(folder,"games.json").Load().Games.Count==0 && File.Exists(executable) &&
                File.ReadAllText(data)=="save data" && Directory.GetFiles(backup,"*.zip").Length==2,
                "removing a game profile leaves program, saves and backups intact");
        }
    }
}
