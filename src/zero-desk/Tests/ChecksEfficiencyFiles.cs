using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Zero
{
    internal static partial class Tests
    {
        static void PumpUntil(Func<bool> done,string reason,int seconds=10)
        {
            var watch=Stopwatch.StartNew();
            while(!done())
            {
                Dispatch();
                if(watch.Elapsed.TotalSeconds>seconds)throw new Exception("Timed out: "+reason);
                Thread.Sleep(10);
            }
            Dispatch();
        }
        static void SubmitAndWait(Grid view)
        {
            var run=Control<Button>(view,"Run");
            Click(run);
            PumpUntil(()=>Control<FrameworkElement>(view,"Inputs").IsEnabled,"local file operation");
        }
        static void CheckEfficiencyFiles(Desk desk)
        {
            var hash=Workspace(desk,"SHA256");
            string fixture=Fixture();
            string left=Path.Combine(fixture,"左边"),right=Path.Combine(fixture,"右边");
            string first=Path.Combine(left,"文档","data.txt"),second=Path.Combine(right,"文档","data.txt");
            string locked=Path.Combine(left,"hold.txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(first)); Directory.CreateDirectory(Path.GetDirectoryName(second));
                Directory.CreateDirectory(Path.Combine(left,"空文件夹"));
                File.WriteAllBytes(first,new byte[]{97,98,99});
                File.WriteAllBytes(second,new byte[]{97,98,100});
                File.SetLastWriteTimeUtc(second,File.GetLastWriteTimeUtc(first));
                File.WriteAllText(locked,"held");
                File.WriteAllText(Path.Combine(right,"hold.txt"),"held");
                File.WriteAllText(Path.Combine(left,"Alpha.txt"),"same");
                File.WriteAllText(Path.Combine(right,"alpha.txt"),"same");
                File.WriteAllText(Path.Combine(left,"old.txt"),"earlier");
                File.WriteAllText(Path.Combine(right,"new.txt"),"added");
                CheckTextFiles(fixture);
                var path=Control<TextBox>(hash,"Path");
                var expected=Control<TextBox>(hash,"Expected");
                var actual=Control<TextBox>(hash,"Actual");
                var verdict=Control<TextBlock>(hash,"Verdict");
                var algo=Control<ComboBox>(hash,"Algorithm");
                path.Text=first;
                Check(actual.Text=="" && !Control<Button>(hash,"Copy").IsEnabled,"path input alone performs no hash read");
                expected.Text="BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD";
                SubmitAndWait(hash);
                Check(actual.Text=="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad" &&
                    verdict.Foreground==Glass.Brush("Success"),"SHA-256 known answer and mixed-case expected match");
                string digest=actual.Text;
                expected.Text=new string('f',64);
                Check(verdict.Foreground==Glass.Brush("Danger") && actual.Text==digest,"mismatch updates without reading file again");
                expected.Text="ZZZ";
                Check(verdict.Text.Contains("格式") && verdict.Foreground==Glass.Brush("Danger"),"distinguish invalid digest format from mismatch");
                expected.Clear();
                string[] values={
                    "ddaf35a193617abacc417349ae20413112e6fa4e89a97ea20a9eeee64b55d39a2192992a274fc1a836ba3c23a3feebbd454d4423643ce80e2a9ac94fa54ca49f",
                    "a9993e364706816aba3e25717850c26c9cd0d89d","900150983cd24fb0d6963f7d28e17f72"};
                for(int i=0;i<values.Length;i++)
                {
                    algo.SelectedIndex=i+1;
                    Check(actual.Text=="" && !Control<Button>(hash,"Copy").IsEnabled,"clear stale digest on algorithm change "+i);
                    SubmitAndWait(hash);
                    Check(actual.Text==values[i],"stream digest known vector "+i);
                }
                path.Text=@"\\server\no-network";
                Check(actual.Text=="","clear stale digest on path change");
                SubmitAndWait(hash);
                Check(actual.Text=="" && Control<TextBlock>(hash,"Status").Foreground==Glass.Brush("Danger"),"reject UNC before opening");
                path.Text=first;
                algo.SelectedIndex=1;
                SubmitAndWait(hash);
                expected.Text=values[0];
                Capture(desk,"efficiency-hash",1220,800);
                Capture(desk,"efficiency-hash-compact",870,548);
                Check(path.ExtentWidth-path.ViewportWidth-path.HorizontalOffset<2,"end of hash path stays visible on resize");
                Check(actual.ActualWidth>600 && actual.ActualHeight>=54,"long SHA-512 wraps in compact view");
                using(File.Open(first,FileMode.Open,FileAccess.ReadWrite,FileShare.None))SubmitAndWait(hash);
                Check(actual.Text=="" && !Control<Button>(hash,"Copy").IsEnabled && verdict.Foreground!=Glass.Brush("Success"),
                    "a failed recheck never leaves a successful old digest on screen");
                var folders=Workspace(desk,"双目录对比");
                var a=Control<TextBox>(folders,"LeftPath"); var b=Control<TextBox>(folders,"RightPath");
                var table=Control<DataGrid>(folders,"Table");
                var scope=Control<ComboBox>(folders,"Scope");
                a.Text=left;b.Text=right;
                Check(table.Items.Count==0,"directory fields have no automatic scan");
                using(File.Open(locked,FileMode.Open,FileAccess.ReadWrite,FileShare.None))SubmitAndWait(folders);
                Check(a.HorizontalOffset>0 && b.HorizontalOffset>0,"long paths expose the distinct folder names, not only their common prefix");
                Check(table.Items.Count==5,"changes include unique empty directory, two unique files, changed and unreadable");
                scope.SelectedIndex=1;
                Check(table.Items.Count==6,"case-insensitive paths and no redundant common folder rows");
                var summary=String.Join("\n",table.Items.Cast<object>().Select(o=>o.ToString()));
                Check(summary.Contains("内容不同\t文档\\data.txt") && summary.Contains("未核对\thold.txt") &&
                    summary.Contains("仅左侧\t空文件夹") && summary.Contains("仅右侧\tnew.txt") &&
                    summary.Contains("相同\tAlpha.txt"),"same length and timestamp still verified, blocked file is unknown");
                var search=Control<TextBox>(folders,"NameFilter");
                search.Text="DATA";
                Check(table.Items.Count==1,"filter results by relative path");
                search.Clear();scope.SelectedIndex=0;
                Capture(desk,"efficiency-folders-compact",870,548);
                Check(table.ActualHeight>=150 && table.Columns[1].ActualWidth>180,"folder rows fit minimum size");
                Click(Control<Button>(folders,"Swap"));
                Check(a.Text==right && b.Text==left && table.Items.Count==0,"switch sides invalidates results");
                SubmitAndWait(folders);
                Check(table.Items.Count==4,"released lock is verified equal on next run");
                string priorCaption=Control<TextBlock>(folders,"Count").Text;
                var copyList=Control<Button>(folders,"Copy");
                var inspectPair=Control<Button>(folders,"Inspect");
                table.SelectedItem=table.Items.Cast<object>().First(o=>o.ToString().Contains("data.txt"));
                Check(copyList.IsEnabled && inspectPair.IsEnabled,"fresh folder results support copying and inspection");
                Click(Control<Button>(folders,"Run"));
                Check(!copyList.IsEnabled && !inspectPair.IsEnabled && Control<TextBlock>(folders,"Count").Text.Contains("上次结果"),
                    "starting a recheck marks the retained folder list and pauses actions");
                Click(Control<Button>(folders,"Run"));
                PumpUntil(()=>Control<FrameworkElement>(folders,"Inputs").IsEnabled,"cancel directory comparison");
                Check(Control<TextBlock>(folders,"Status").Text.Contains("取消") && table.Items.Count==4,"cancel does not present partial equality or lose prior results");
                Check(!copyList.IsEnabled && !inspectPair.IsEnabled && Control<TextBlock>(folders,"Count").Text.Contains("上次结果"),
                    "cancelled recheck does not expose prior rows as current");
                string away=Path.Combine(fixture,"temporarily-unavailable");
                Directory.Move(right,away);
                try
                {
                    SubmitAndWait(folders);
                    search.Text="data";
                    Check(table.Items.Count==1 && Control<TextBlock>(folders,"Count").Text.Contains("上次结果") &&
                        Control<TextBlock>(folders,"Status").Text.Contains("未完成") && !copyList.IsEnabled &&
                        table.ClipboardCopyMode==DataGridClipboardCopyMode.None,
                        "failed recheck retains a visibly previous snapshot even when filtered");
                    search.Clear();
                    Capture(desk,"efficiency-folders-previous-compact",870,548);
                }
                finally { Directory.Move(away,right); }
                SubmitAndWait(folders);
                Check(copyList.IsEnabled && Control<TextBlock>(folders,"Count").Text==priorCaption &&
                    table.ClipboardCopyMode!=DataGridClipboardCopyMode.None,"successful recheck restores a fresh list and keyboard copying");
                Check(File.ReadAllText(first)=="abc" && File.ReadAllText(second)=="abd" && File.ReadAllText(locked)=="held","file tools never change fixture data");
                var inspect=Control<Button>(folders,"Inspect");
                table.SelectedItem=table.Items.Cast<object>().First(o=>o.ToString().Contains("仅左侧"));
                Check(!inspect.IsEnabled,"one-sided items cannot open a text pair");
                table.SelectedItem=table.Items.Cast<object>().First(o=>o.ToString().Contains("data.txt"));
                Check(inspect.IsEnabled && table.IsVisible,"selecting a row does not open any files");
                Click(inspect);Dispatch();
                var pair=desk.Current.Get<ContentControl>("Workbench").Content as Grid;
                Check(Control<TextBox>(pair,"LeftText").Text=="abd" && Control<TextBox>(pair,"RightText").Text=="abc" &&
                    Control<DataGrid>(pair,"Table").Items.Count==1,"explicit text comparison follows the displayed left/right order");
                Check(Control<TextBox>(pair,"LeftText").SelectedText=="abd" && Control<TextBox>(pair,"RightText").SelectedText=="abc",
                    "initial folder difference selects corresponding source lines after the view loads");
                Click(Control<Button>(pair,"Clear"));
                Workspace(desk,"双目录对比");
                Check(table.Items.Count==4 && table.SelectedItem!=null,"back to the same folder comparison and selected file");
                CheckDiff(desk);
            }
            finally
            {
                if(Path.GetFullPath(fixture).StartsWith(output+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(fixture).StartsWith("generated-"))Directory.Delete(fixture,true);
            }
        }
        static void CheckTextFiles(string root)
        {
            string file=Path.Combine(root,"带空格 的样本.txt");
            const string text="预览工具箱\r\nZeroTools\n文件测试";
            foreach(var enc in new Encoding[]{new UTF8Encoding(false),new UTF8Encoding(true),Encoding.Unicode,Encoding.BigEndianUnicode,Encoding.GetEncoding(54936)})
            {
                File.WriteAllText(file,text,enc);
                Check(FileChecks.ReadText("\""+file+"\"")==text,"plain text import preserves newlines and encoding "+enc.WebName+" BOM "+enc.GetPreamble().Length);
            }
            File.WriteAllBytes(file,new byte[]{97,0,98});
            RequireFailure(()=>FileChecks.ReadText(file),"text input rejects embedded NUL bytes");
            File.WriteAllText(file,new string('x',250001));
            RequireFailure(()=>FileChecks.ReadText(file),"text input refuses to truncate oversized content");
            File.WriteAllBytes(file,new byte[1000005]);
            RequireFailure(()=>FileChecks.ReadText(file),"reject oversized files before decoding");
            RequireFailure(()=>FileChecks.ReadText(@"\\server\fake\test.txt"),"text comparison rejects network paths");
        }
        static void CheckLineAlignment()
        {
            // Cross-check short, repetitive inputs against a separate LCS oracle.
            var random=new Random(268);
            for(int n=0;n<240;n++)
            {
                var a=Enumerable.Range(0,random.Next(14)).Select(i=>random.Next(4).ToString()).ToArray();
                var b=Enumerable.Range(0,random.Next(14)).Select(i=>random.Next(4).ToString()).ToArray();
                var length=new int[a.Length+1,b.Length+1];
                for(int x=1;x<=a.Length;x++)for(int y=1;y<=b.Length;y++)
                    length[x,y]=a[x-1]==b[y-1]?length[x-1,y-1]+1:Math.Max(length[x-1,y],length[x,y-1]);
                var rows=LineDiff.Compare(String.Join("\n",a),String.Join("\n",b),false,false);
                if(!rows.Where(r=>r.A>=0).Select(r=>r.Left).SequenceEqual(a) ||
                    !rows.Where(r=>r.B>=0).Select(r=>r.Right).SequenceEqual(b) ||
                    rows.Count(r=>r.State=="相同")!=length[a.Length,b.Length] ||
                    rows.Any(r=>r.State=="相同" && r.Left!=r.Right))
                    throw new Exception("alignment mismatch at sample "+n);
            }
            Check(true,"240 seeded comparisons preserve both originals and an optimal set of equal lines");
            var mixed=LineDiff.Compare("a\r\nb\rc\u2028d","a\nb\nc\nd",false,false);
            Check(mixed.Count==4 && mixed.All(r=>r.State=="相同"),"normalize line separators for comparison");
            Check(LineDiff.Compare("one\n","one",false,false).Last().State=="删除","a final empty line remains a difference");
            RequireFailure(()=>LineDiff.Compare(new string('\n',20001),"a",false,false),"bounded line count for diff");
            RequireFailure(()=>LineDiff.Compare(new string('x',250001),"b",false,false),"large diff input fails clearly");
        }
        static void CheckDiff(Desk desk)
        {
            CheckLineAlignment();
            var diff=Workspace(desk,"文本差异");
            var left=Control<TextBox>(diff,"LeftText");var right=Control<TextBox>(diff,"RightText");
            var table=Control<DataGrid>(diff,"Table");
            foreach(var separator in new[]{"\r\n","\n","\r","\u2028","\u2029"})
            {
                left.Text="start"+separator+"old-value"+separator+"end";
                right.Text="start"+separator+"new-value"+separator+"end";
                Click(Control<Button>(diff,"Compare"));Dispatch();
                Check(left.SelectedText=="old-value" && right.SelectedText=="new-value",
                    "selected diff content excludes separator U+"+((int)separator[0]).ToString("X4")+" length "+separator.Length);
            }
            left.Text="same\r\nbefore";right.Text="same\r\nafter";
            Click(Control<Button>(diff,"Compare"));
            table.SelectedIndex=-1;
            Click(Control<Button>(diff,"Previous"));
            Check(table.SelectedIndex==1 && left.SelectedText=="before" && right.SelectedText=="after",
                "previous with no selection starts at the last change without a negative index");
            left.Select(0,0);right.Select(0,0);
            Click(Control<Button>(diff,"Next"));
            Check(table.SelectedIndex==1 && left.SelectedText=="before" && right.SelectedText=="after",
                "wrapping to a single difference restores both source highlights");
            left.Text="one\r\ntwo\r\nthree\r\nfour\r\nfive";
            right.Text="zeroth\r\none\r\ntwo!\r\nthree\r\nfive";
            Click(Control<Button>(diff,"Compare"));
            Check(table.Items.Count==6,"insertions do not shift subsequent text comparison");
            var rows=table.Items.Cast<object>().Select(o=>o.ToString()).ToArray();
            Check(rows[0].Contains("新增") && rows[2].Contains("修改") && rows[4].Contains("删除") &&
                rows[5].Contains("five"),"line-aligned change types and last common line");
            Click(Control<Button>(diff,"Next"));
            Check(table.SelectedIndex==2,"jump to next actual difference");
            Check(left.SelectedText=="two" && right.SelectedText=="two!","next difference highlights both original lines");
            var atChange=table.SelectedItem;
            var only=Control<CheckBox>(diff,"Differences");
            only.IsChecked=true;
            Check(table.SelectedIndex==1 && Object.ReferenceEquals(table.SelectedItem,atChange) &&
                left.SelectedText=="two" && right.SelectedText=="two!","showing differences keeps the selected change");
            only.IsChecked=false;
            Check(table.SelectedIndex==2 && Object.ReferenceEquals(table.SelectedItem,atChange),
                "restoring all rows returns to the same change");
            Click(Control<Button>(diff,"Previous"));
            Check(table.SelectedIndex==0,"jump back to previous change");
            Control<CheckBox>(diff,"Differences").IsChecked=true;
            Check(table.Items.Count==3,"filter unchanged rows");
            Capture(desk,"efficiency-diff-compact",870,548);
            Check(left.ActualHeight>70 && table.ActualHeight>=115,"diff editors and result table fit compact window");
            left.Text=" abc ";
            right.Text="ABC";
            Check(table.Items.Count==0 && !Control<Button>(diff,"Copy").IsEnabled,"edits invalidate stale results");
            Control<CheckBox>(diff,"Trim").IsChecked=true;
            Control<CheckBox>(diff,"IgnoreCase").IsChecked=true;
            Click(Control<Button>(diff,"Compare"));
            Check(table.Items.Count==0 && Control<TextBlock>(diff,"Summary").Text.Contains("相同"),"ignore case and edge whitespace together");
            right.Clear();
            Click(Control<Button>(diff,"Compare"));
            Check(table.Items.Count==1 && table.Items[0].ToString().Contains("删除"),"empty side represents deletion");
            left.Clear();Control<CheckBox>(diff,"Differences").IsChecked=false;
            Click(Control<Button>(diff,"Example"));
            Check(table.Items.Count>=4,"demo uses real text comparison");
            Snap(desk,"efficiency-diff");
        }
    }
}
