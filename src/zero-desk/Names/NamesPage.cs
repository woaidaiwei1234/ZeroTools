using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Zero
{
    internal sealed class NamesPage : ToolPage
    {
        readonly Stack<List<Change>> undo = new Stack<List<Change>>();
        readonly DataGrid table;
        readonly DispatcherTimer wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(155) };
        List<NamedFile> files;
        List<Change> plan;
        bool number, demo, writing, disposed;
        internal List<Change> PendingUndo { get { return undo.Count==0 ? null : undo.Peek(); } }
        public override bool Writing { get { return writing; } }
        public override string ExitNotice
        {
            get { return undo.Count == 0 ? "" : "改名工具还有 " + undo.Count + " 批可撤销记录，退出后将丢失这些记录。"; }
        }
        public override string Help
        {
            get { return "拖入或选择同一个本机目录中的 1 到 300 个普通文件。未选择时显示模拟名称，无法写入。"
                + "\n\n文字替换区分大小写，不使用正则表达式。按序编号默认按名称自然排序，或按修改时间从早到晚。只保留最后一个扩展名。"
                + "\n\n不会覆盖外部已存在的名称，不支持仅改大小写、硬链接、只读文件或云端占位文件。同批内的链式重排与文件名互换会自动走两阶段安全中转。路径须短于 260 个字符。"
                + "\n\n确认后先重新检查整批文件并锁定来源。发生错误时尽量恢复已改名称。如需撤销，请在关闭前操作，期间不要修改或移动文件。断电、强制退出等情况无法保证整批回退。"; }
        }
        public NamesPage() : base("Names","批量改名","整理一批文件的名称，确认预览后再执行。",
            "M4,4 L12,4 M4,10 L9,10 M4,16 L7,16 M10,20 L11,15 19,7 23,11 15,19 Z M17,9 L21,13")
        {
            table = Get<DataGrid>("Table");
            Ui.Column(table,"原文件名","From",-1);
            Ui.Column(table,"新文件名","To",-1);
            Ui.Column(table,"状态","Status",148,null,"Tone");
            Btn("Pick").Click += delegate {
                var open = new OpenFileDialog { Title = "选择同一目录的文件", Multiselect=true, CheckFileExists=true,
                    DereferenceLinks=false, RestoreDirectory=true, Filter="所有文件|*.*" };
                if (open.ShowDialog(Owner) == true) Load(open.FileNames);
            };
            View.PreviewDragOver += delegate(object s, DragEventArgs e) {
                e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled=true;
            };
            View.PreviewDrop += delegate(object s, DragEventArgs e) {
                e.Handled=true;
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null && paths.Length > 0) Load(paths);
            };
            Btn("Clear").Click += delegate { Examples(); };
            Btn("ClearRule").Click += delegate { ClearInputs(); Preview(); };
            Btn("Replace").Click += delegate { Mode(false); };
            Btn("Sequence").Click += delegate { Mode(true); };
            Btn("Jump").Click += delegate {
                var bad = plan.FirstOrDefault(r => r.Reason.Length != 0);
                if (bad != null) { table.SelectedItem = bad; table.ScrollIntoView(bad); }
            };
            Btn("Apply").Click += delegate { Execute(false); };
            Btn("Undo").Click += delegate { Execute(true); };
            foreach (string id in new[]{"Find","Substitute","Prefix","Suffix","Label","Start","Digits"})
                Field(id).TextChanged += delegate { Defer(); };
            foreach (string id in new[]{"Keep","SortByTime"})
                Get<CheckBox>(id).Click += delegate { Preview(); };
            wait.Tick += delegate { Preview(); };
            Examples();
        }

        void Examples()
        {
            var labels = new[]{"IMG_0081.jpg","IMG_0082.jpg","IMG_0083.jpg","IMG_0084.png","IMG_0085.jpg","IMG_0086.mp4"};
            files = labels.Select(name => new NamedFile { Path = System.IO.Path.Combine(@"D:\示例",name), Example=true }).ToList();
            demo = true;
            Btn("Clear").IsEnabled = false;
            ClearInputs();
            Field("Find").Text="IMG_";
            Field("Substitute").Text="海边散步_";
            Field("Label").Text="旅行_";
            Mode(false);
        }
        void ClearInputs()
        {
            foreach (string id in new[]{"Find","Substitute","Prefix","Suffix","Label"}) Field(id).Clear();
            Field("Start").Text="1"; Field("Digits").Text="3";
            Get<CheckBox>("Keep").IsChecked = Get<CheckBox>("SortByTime").IsChecked = false;
        }
        void Mode(bool sequence)
        {
            number = sequence;
            Get<Grid>("Numbers").Visibility = number ? Visibility.Visible : Visibility.Collapsed;
            Get<Grid>("Words").Visibility = number ? Visibility.Collapsed : Visibility.Visible;
            Ui.SelectTab(Btn(number ? "Sequence" : "Replace"),Btn("Replace"),Btn("Sequence"));
            Preview();
        }
        async void Load(string[] paths)
        {
            if (!View.IsEnabled || writing || disposed) return;
            View.IsEnabled=false;
            wait.Stop();
            try
            {
                List<NamedFile> loaded=await Task.Run(() => Planning.Read(paths));
                if (disposed) return;
                AcceptFiles(loaded);
            }
            catch (Exception e)
            {
                if (!disposed) { Preview(); Ui.ShowInfo(View,"未更换文件",e.Message); }
            }
            finally { View.IsEnabled=true; }
        }
        internal void AcceptFiles(List<NamedFile> selected)
        {
            files=selected;
            ClearInputs();
            demo=false;
            Btn("Clear").IsEnabled=true;
            Mode(false);
        }
        void Defer()
        {
            Btn("Apply").IsEnabled=false;
            Btn("Jump").Visibility=Visibility.Collapsed;
            wait.Stop();
            wait.Start();
        }
        internal void Preview()
        {
            wait.Stop();
            SetText("Folder",demo ? "拖入或选择同一目录的文件，先用下方示例试试规则。" :
                "已选 " + files.Count + " 个文件    ·    " + Path.GetDirectoryName(files[0].Path));
            Text("PreviewTitle").Text=demo ? "示例预览" : "名称预览";
            int start, digits;
            if (!Int32.TryParse(Field("Start").Text, NumberStyles.None, CultureInfo.InvariantCulture, out start)) start=-1;
            if (!Int32.TryParse(Field("Digits").Text, NumberStyles.None, CultureInfo.InvariantCulture, out digits)) digits=-1;
            Btn("Apply").IsEnabled=false;
            Btn("Undo").IsEnabled=undo.Count>0;
            Btn("Jump").Visibility=Visibility.Collapsed;
            Btn("Undo").Content=undo.Count>0 ? "撤销上一批 (" + undo.Count + ")" : "撤销上一批";
            var rules = new Rules {
                Find=Field("Find").Text, Replace=Field("Substitute").Text,
                Prefix=Field("Prefix").Text, Suffix=Field("Suffix").Text,
                Number=number, Start=start, Digits=digits, Label=Field("Label").Text,
                KeepOriginal=Get<CheckBox>("Keep").IsChecked==true, ByTime=Get<CheckBox>("SortByTime").IsChecked==true
            };
            try { plan=Planning.Preview(files,rules); }
            catch (Exception ex)
            {
                table.ItemsSource=null;
                plan=null;
                Text("Count").Text="";
                Note("Status",ex.Message,true);
                return;
            }
            table.ItemsSource=plan;
            int ready=plan.Count(r=>r.Needed && r.Reason=="");
            int issues=plan.Count(r=>r.Reason!="");
            Text("Count").Text=ready+" 项将更改    ·    "+issues+" 项冲突";
            Btn("Jump").Visibility=issues>0 ? Visibility.Visible : Visibility.Collapsed;
            Btn("Apply").IsEnabled=!demo && ready>0 && issues==0 && !writing;
            if (issues>0) Note("Status","请先解决所有冲突。不会跳过错误直接执行。",true);
            else if (demo) Note("Status","当前为示例，无法写入。选择真实文件后会重置规则。",false);
            else Note("Status",ready==0 ? "填写规则后在此核对变化。" : "保留扩展名，不覆盖文件。仅本次打开期间可撤销。",false);
        }
        async void Execute(bool reverse)
        {
            if (writing || disposed) return;
            if (reverse && undo.Count == 0) return;
            if (!reverse)
            {
                Preview();
                if (!Btn("Apply").IsEnabled || plan == null) return;
            }
            var steps=reverse ? PendingUndo : plan.Where(p=>p.Needed).ToList();
            string question = reverse ? "撤销这批改名" : "确认改名";
            string examples=String.Join("\n",steps.Take(4).Select(s=>s.From+"  →  "+s.To));
            string prompt = Path.GetDirectoryName(steps[0].File.Path)+"\n\n"+examples+
                (steps.Count>4 ? "\n…" : "")+"\n\n共 "+steps.Count+" 个文件。"+
                (reverse ? "确定恢复原名吗？" : "改名后仅本次打开期间可撤销。确定执行吗？");
            if (!Ui.Confirm(View,question,prompt)) return;
            writing=true;
            View.IsEnabled=false;
            Note("Status","正在核对整批文件…",false);
            BatchResult result;
            try { result=await Task.Run(()=>RenameBatch.Apply(steps)); }
            finally { View.IsEnabled=true; writing=false; }
            Finish(reverse,steps,result);
        }
        internal void Finish(bool reverse, List<Change> steps, BatchResult result)
        {
            if (reverse)
            {
                undo.Pop();
                var remaining=steps.Except(result.Applied).ToList();
                if (remaining.Count>0) undo.Push(remaining);
            }
            else if (result.Applied.Count>0)
                undo.Push(result.Applied.Select(s=>s.Reverse()).ToList());
            if (result.Applied.Count>0)
            {
                var contents=(reverse ? steps.Select(s=>s.File).ToList() : files);
                var old=result.Applied.ToDictionary(s=>s.File);
                AcceptFiles(contents.Select(f=>old.ContainsKey(f) ? old[f].Reverse().File : f).ToList());
            }
            else Preview();
            if (result.Ok)
                Note("Status",(reverse ? "已恢复 " : "已更改 ")+result.Applied.Count+" 个文件名。",false);
            else
            {
                string caption="操作未全部完成，已回退 "+result.Restored+" 项，仍生效 "+result.Applied.Count+" 项。";
                Note("Status",caption,true);
                if (Owner == null || !Owner.Testing) Ui.ShowInfo(View,caption,result.Error);
            }
        }
        public override void Dispose() { disposed=true; wait.Stop(); }
    }
}
