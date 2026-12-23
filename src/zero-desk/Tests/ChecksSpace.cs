using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Controls;

namespace Zero
{
    internal static partial class Tests
    {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool CreateHardLinkW(string path, string existing, IntPtr security);

        static void RunSpace(Desk desk)
        {
            var page = desk.Pages.OfType<SpacePage>().Single();
            desk.ShowPage(desk.Pages.IndexOf(page));
            Snap(desk,"space-start");
            var none = CancellationToken.None;
            var stopped = new CancellationToken(true);
            Check(LocalFiles.Skip(FileAttributes.ReparsePoint) && LocalFiles.Skip(FileAttributes.Offline)
                && LocalFiles.Skip((FileAttributes)0x400000) && !LocalFiles.Skip(FileAttributes.Archive),"skip reparse, offline and cloud recall files");
            RequireFailure(() => LocalFiles.LocalPath(@"\\server\never-contact"),"reject UNC before enumeration");
            RequireFailure(() => LocalFiles.LocalPath(@"A:\bad.txt:stream"),"reject alternate stream");
            RequireFailure(() => Inventory.Scan("",stopped,null),"early scan cancellation");
            string temp = Fixture(), nested = Path.Combine(temp,"测试 目录");
            Directory.CreateDirectory(nested);
            string a = Path.Combine(temp,"one.bin"), b = Path.Combine(nested,"two.bin"), c = Path.Combine(nested,"other.bin");
            string small = Path.Combine(nested,"notes.txt"), link = Path.Combine(temp,"also-one.bin");
            byte[] data = new byte[1024*1024];
            data[4097] = 99;
            File.WriteAllBytes(a,data);
            File.WriteAllBytes(b,data);
            data[data.Length-1] = 1;
            File.WriteAllBytes(c,data);
            File.WriteAllBytes(small,new byte[]{3,2,1});
            var scan = Inventory.Scan(temp,none,null);
            Check(scan.Root.Total == 3*data.Length+3 && scan.Root.Count == 4 && scan.Folders.Count == 2 &&
                scan.Root.Children[0].Total == 2*data.Length+3, "logical lengths and nested aggregation");
            Check(scan.Files.Last().Size == 3 && scan.Root.DirectCount == 1, "largest files sorted, direct counts preserved");
            Check(Inventory.Scan(temp,none,null,3).Limited, "explicit result cap");
            var matches = scan.Duplicates(none,null);
            Check(matches.Groups.Count == 1 && matches.Extra == data.Length && matches.Checked == 3 &&
                matches.Groups.Single().Select(f=>f.Name).OrderBy(n=>n).SequenceEqual(new[]{"one.bin","two.bin"}),
                "full digest distinguishes same length, different final byte");
            RequireFailure(()=>scan.Duplicates(stopped,null),"comparison cancellation");
            File.AppendAllText(b,"changed");
            var stale = scan.Duplicates(none,null);
            Check(stale.Skipped == 1 && stale.Groups.Count == 0,"file changed since inventory is omitted");
            if (CreateHardLinkW(link,a,IntPtr.Zero))
            {
                var hard = Inventory.Scan(temp,none,null).Duplicates(none,null);
                Check(hard.Skipped == 2 && hard.Groups.Count == 0,"multiple names for the same file are not duplicate candidates");
                File.Delete(link);
            }
            else Console.WriteLine("  SKIP hard-link fixture unsupported");
            foreach (string name in new[]{a,b,c,small}) File.Delete(name);
            Directory.Delete(nested);
            Directory.Delete(temp);
            var fixture = new Inventory(@"D:\创作素材");
            string[] labels = {"视频工程","原始照片","设计源文件","配乐与音效","参考资料","已导出","其他"};
            int[] lengths = { 15360, 9800, 6530, 2870, 1950, 1450, 720 };
            for(int i=0;i<labels.Length;i++)
            {
                var folder = new Folder(Path.Combine(fixture.Root.Path,labels[i]),fixture.Root);
                fixture.Folders.Add(folder);
                int pieces = 19 + 8*i;
                for(int j=0;j<pieces;j++)
                    fixture.AddFile(folder,Path.Combine(folder.Path,"示例-" + j + ".dat"),
                        1048576L*lengths[i]/pieces,0);
            }
            fixture.AddFile(fixture.Root,@"D:\创作素材\素材清单.txt",69234,0);
            fixture.Summarize();
            page.Present(fixture);
            Snap(desk,"space");
            var table = page.Get<DataGrid>("Table");
            Check(table.Items.Count == 8,"folders and direct files represented");
            desk.Appearance(true,false);
            Dispatch();
            var firstCell=table.Columns[0].GetCellContent(table.Items[0]) as TextBlock;
            var secondCell=table.Columns[0].GetCellContent(table.Items[1]) as TextBlock;
            Check(firstCell!=null && firstCell.Foreground==Glass.Brush("Violet") &&
                secondCell!=null && secondCell.Foreground==Glass.Brush("Success"),"visible result cells use the new dark palette");
            desk.Appearance(false,false);
            Dispatch();
            Check(firstCell.Foreground.ToString()==Ui.Paint("#6441BA").ToString(),"return to light cell colors");
            Click((Button)page.Get<Grid>("Segments").Children[0]);
            Check(table.Items.Count==1 && page.Get<Button>("Up").IsEnabled,"click size band enters same directory as table");
            Click(page.Get<Button>("Up"));
            table.SelectedIndex = 0;
            Click(page.Get<Button>("Enter"));
            Check(table.Items.Count == 1,"drill down without another scan");
            Click(page.Get<Button>("Largest"));
            Check(table.Items.Count == 19,"scope large files to current folder");
            Click(page.Get<Button>("Up"));
            Check(table.Items.Count == 8,"navigate to parent");
            page.PresentDuplicates(matches);
            Check(table.Items.Count == 2,"show each duplicate candidate in the comparison group");
        }
    }
}
