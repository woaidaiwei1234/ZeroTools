using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Zero
{
    internal sealed class SpaceRow
    {
        public string Title { get; set; }
        public string Info { get; set; }
        public string Path { get; set; }
        public string Tone { get; set; }
        public string Portion { get; set; }
        public long Bytes { get; set; }
        public string Size { get { return Ui.Bytes(Bytes); } }
        public Folder Folder;
        public bool Direct;
    }

    internal sealed class SpacePage : ToolPage
    {
        enum Mode { Folders, Largest, Matches }
        readonly DataGrid table;
        readonly DispatcherTimer filterDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(190) };
        Inventory map;
        MatchSet matches;
        Folder current;
        CancellationTokenSource job;
        string status;
        bool disposed, direct;
        Mode mode;
        const int MaxRows = 1000;
        static readonly string[] palette = { "#7858D5", "#47AF9D", "#799AEB", "#E8A356", "#BD8BD9", "#7C84B2" };
        static readonly string[] labelColors = { "#6441BA", "#117663", "#3F62BB", "#975416", "#8F4DA5", "#525A90" };
        public override string ExitNotice { get { return job == null ? "" : "进行中的空间分析将停止。"; } }
        public override string Help
        {
            get { return "选择本机文件夹后开始分析。点击彩色占用条或双击目录逐层查看，双击文件只会在资源管理器中定位。大文件按当前目录及下层排列。"
                + "\n\n大小为文件逻辑长度，可能包含多个硬链接入口。未读到的内容不计入，跳过访问受限、离线、云占位和子链接。最多纳入 18 万项，超过时明确提示。"
                + "\n\n查找重复会读取整个分析范围内相同大小且至少 1 MiB 的普通文件，按 SHA-256 摘要分组。跳过多硬链接和发生变化的候选。结果只用于人工复核，不会删除文件。"
                + "\n\n显示前 1,000 项，可用名称或路径筛选。目录内容改变后请重新分析。"; }
        }
        public SpacePage() : base("Space","空间地图","从文件夹占用找到大文件，按需比对重复内容。",
            "M2,6 Q2,4 4,4 L9,4 12,7 20,7 Q22,7 22,9 L22,18 Q22,20 20,20 L4,20 Q2,20 2,18 Z M2,10 L22,10")
        {
            table = Get<DataGrid>("Table");
            Ui.Column(table,"名称","Title",-1.17,"Path","Tone");
            Ui.Column(table,"内容","Info",-1,"Path");
            Ui.Column(table,"逻辑大小","Size",116);
            Ui.Column(table,"占比","Portion",92);
            table.SelectionChanged += delegate { Selection(); };
            table.MouseDoubleClick += delegate(object s, MouseButtonEventArgs e) {
                var source = e.OriginalSource as DependencyObject;
                if (source != null && ItemsControl.ContainerFromElement(table,source) is DataGridRow) Enter();
            };
            table.PreviewKeyDown += delegate(object s, KeyEventArgs e) {
                if (e.Key == Key.Enter) { Enter(); e.Handled = true; }
            };
            Btn("Enter").Click += delegate { Enter(); };
            Btn("Open").Click += delegate {
                var selected = table.SelectedItem as SpaceRow;
                if (selected != null && !selected.Direct) Ui.OpenExplorer(View,selected.Path);
            };
            Btn("Browse").Click += delegate { Browse(false); };
            Btn("StartPick").Click += delegate { Browse(true); };
            Field("Root").TextChanged += delegate {
                Text("Watermark").Visibility = Field("Root").Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            Field("Root").KeyDown += delegate(object s, KeyEventArgs e) {
                if (e.Key == Key.Enter && job == null) { Run(false); e.Handled = true; }
            };
            Btn("Scan").Click += delegate {
                if (job != null) { job.Cancel(); Note("Status","正在停止…",false); Btn("Scan").IsEnabled=false; }
                else Run(false);
            };
            Btn("Folders").Click += delegate { ShowMode(Mode.Folders,false); };
            Btn("Largest").Click += delegate { ShowMode(Mode.Largest,false); };
            Btn("Up").Click += delegate {
                if (direct) { ShowMode(Mode.Folders,false); return; }
                if (current.Parent != null) current = current.Parent;
                ShowMode(Mode.Folders,false);
            };
            Btn("Matches").Click += delegate {
                if (matches != null) { ShowMode(Mode.Matches,false); return; }
                if (map != null && Ui.Confirm(View,"按内容查找重复文件",
                    "将读取本次分析中大小相同且至少 1 MiB 的普通文件，计算 SHA-256 摘要。\n\n" + map.Root.Path +
                    "\n\n会占用一段时间和磁盘带宽。不会删除或上传文件，可随时取消。继续吗？")) Run(true);
            };
            Field("Filter").TextChanged += delegate { filterDelay.Stop(); filterDelay.Start(); };
            filterDelay.Tick += delegate { filterDelay.Stop(); if (map != null) Rows(); };
            View.PreviewDragOver += delegate(object s, DragEventArgs e) {
                e.Effects = job == null && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            View.PreviewDrop += delegate(object s, DragEventArgs e) {
                e.Handled = true;
                if (job != null) return;
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths == null || paths.Length != 1) { Note("Status","每次请拖入一个文件夹。",true); return; }
                Field("Root").Text = paths[0];
                Run(false);
            };
        }
        internal void SuggestRoot(string root)
        {
            if (job != null || disposed) return;
            Field("Root").Text = root;
            Field("Root").CaretIndex=root.Length;
            Note("Status",map==null ? "已填入磁盘路径。选择「开始分析」后才会扫描。"
                : "上次结果仍保留。选择「开始分析」后才会更新。",false);
        }
        void Browse(bool start)
        {
            using (var picker = new Forms.FolderBrowserDialog {
                Description = "选择要分析的本机文件夹", ShowNewFolderButton = false })
            {
                if (picker.ShowDialog() != Forms.DialogResult.OK) return;
                Field("Root").Text = picker.SelectedPath;
                if (start) Run(false);
            }
        }
        void Busy(bool value)
        {
            Field("Root").IsEnabled = Btn("Browse").IsEnabled = Btn("StartPick").IsEnabled = !value;
            Get<Grid>("Results").IsEnabled = !value;
            Btn("Scan").IsEnabled = true;
            Btn("Scan").Content = value ? "取消" : "开始分析";
        }
        async void Run(bool compare)
        {
            if (job != null || disposed) return;
            var local = new CancellationTokenSource();
            job = local;
            Busy(true);
            string path = Field("Root").Text.Trim().Trim('"');
            Note("Status",compare ? "正在筛选相同大小的候选…" : "正在列出文件…",false);
            var progress = new Progress<string>(s => {
                if (job == local && !local.IsCancellationRequested) Note("Status",s,false);
            });
            try
            {
                if (compare)
                {
                    var found = await Task.Run(() => map.Duplicates(local.Token,progress));
                    if (disposed || local.IsCancellationRequested) throw new OperationCanceledException();
                    PresentDuplicates(found);
                }
                else
                {
                    var scanned = await Task.Run(() => Inventory.Scan(path,local.Token,progress));
                    if (disposed || local.IsCancellationRequested) throw new OperationCanceledException();
                    Present(scanned);
                }
            }
            catch (OperationCanceledException) { if (!disposed) Note("Status","已取消。原有分析结果保持不变。",false); }
            catch (Exception ex) { if (!disposed) Note("Status","未完成。"+Ui.Line(ex.Message),true); }
            finally { job = null; local.Dispose(); if (!disposed) Busy(false); }
        }
        internal void Present(Inventory value)
        {
            map = value; current = map.Root; matches = null;
            Field("Root").Text = map.Root.Path;
            Get<StackPanel>("Intro").Visibility = Visibility.Collapsed;
            Get<Grid>("Results").Visibility = Visibility.Visible;
            status = (map.Limited ? "已到 18 万项上限，只显示部分结果。 " : "") +
                "全范围 " + map.Files.Count.ToString("N0") + " 个文件，跳过 " + map.Skipped.ToString("N0") +
                " 项。统计逻辑大小，双击目录可进入下层。";
            ShowMode(Mode.Folders,false);
        }
        internal void PresentDuplicates(MatchSet value)
        {
            matches = value;
            ShowMode(Mode.Matches,false);
        }
        void ShowMode(Mode next, bool onlyDirect)
        {
            if (map == null) return;
            mode = next; direct = onlyDirect;
            if (mode == Mode.Matches) current = map.Root;
            Field("Filter").Clear();
            filterDelay.Stop();
            Ui.SelectTab(Btn(mode.ToString()), Btn("Folders"),Btn("Largest"),Btn("Matches"));
            Btn("Up").IsEnabled = direct || current.Parent != null;
            Btn("Matches").Content = matches == null ? "查找重复" : "重复候选";
            table.Columns[1].Header = mode == Mode.Folders ? "包含文件" : "所在目录";
            table.Columns[3].Header = mode == Mode.Matches ? "分组" : "占比";
            Text("Size").Text = Ui.Bytes(direct ? current.Direct : current.Total);
            SetText("Subdir", current.Path + (direct ? "   ·   仅本层" : ""));
            Text("Counts").Text = mode == Mode.Matches ? "共 " + matches.Groups.Count + " 组候选，除每组首份外共 " + Ui.Bytes(matches.Extra) :
                (direct ? current.DirectCount : current.Count).ToString("N0") + " 个文件" + (direct ? "" : "   ·   " + current.Children.Count.ToString("N0") + " 个子目录");
            if (mode == Mode.Matches)
                Note("Status", (map.Limited ? "部分结果。 " : "") + "比对 " + matches.Checked.ToString("N0") + " 个文件，另跳过 " +
                    matches.Skipped.ToString("N0") + " 个候选。分组依据相同长度与 SHA-256，仅供核对。",map.Limited);
            else Note("Status",status,map.Limited);
            Segments();
            Rows();
        }
        IEnumerable<SpaceRow> Contents()
        {
            var children = current.Children;
            int i = 0;
            bool pending = current.DirectCount > 0;
            while (i < children.Count || pending)
            {
                if (pending && (i >= children.Count || current.Direct >= children[i].Total))
                {
                    pending = false;
                    yield return new SpaceRow { Title="本层文件", Path=current.Path, Bytes=current.Direct,
                        Info=current.DirectCount.ToString("N0")+" 个文件", Direct=true };
                }
                else
                {
                    var child = children[i++];
                    yield return new SpaceRow { Title=child.Name, Path=child.Path, Bytes=child.Total,
                        Info=child.Count.ToString("N0")+" 个文件", Folder=child };
                }
            }
        }
        void Segments()
        {
            var grid = Get<Grid>("Segments");
            grid.Children.Clear(); grid.ColumnDefinitions.Clear();
            if (current.Total == 0) return;
            long total = direct ? current.Direct : current.Total;
            long rest = total;
            int i = 0;
            foreach (var row in Contents().Where(r => !direct || r.Direct).Take(palette.Length))
            {
                if (row.Bytes == 0) continue;
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)row.Bytes / total,GridUnitType.Star) });
                string tip=row.Title+"   "+Ui.Bytes(row.Bytes)+"   ·   "+Ui.Pct(100.0*row.Bytes/total);
                var part = new Button { Background = Ui.Paint(palette[i]), MinHeight=0,
                    Height=16, Padding=new Thickness(0), BorderThickness=new Thickness(1),
                    Margin=new Thickness(0,0,1,0), ToolTip=tip+"   ·   进入查看" };
                AutomationProperties.SetName(part,"进入 "+tip);
                part.Click+=delegate {
                    if (job!=null) return;
                    if (row.Direct) ShowMode(Mode.Largest,true);
                    else { current=row.Folder; ShowMode(Mode.Folders,false); }
                };
                Grid.SetColumn(part,i++);
                grid.Children.Add(part);
                rest -= row.Bytes;
            }
            if (rest > 0) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)rest/total,GridUnitType.Star) });
        }
        IEnumerable<SpaceRow> Entries(string filter)
        {
            int index = 0;
            if (mode == Mode.Folders)
            {
                foreach (var r in Contents())
                {
                    r.Tone = index < labelColors.Length ? labelColors[index] : "#272B45";
                    index++;
                    if (r.Title.IndexOf(filter,StringComparison.OrdinalIgnoreCase) >= 0) yield return r;
                }
                yield break;
            }
            if (mode == Mode.Matches)
            {
                foreach (var group in matches.Groups)
                {
                    index++;
                    if (!group.Any(f => f.Path.IndexOf(filter,StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    foreach (var file in group)
                        yield return new SpaceRow { Title=file.Name, Path=file.Path, Bytes=file.Size, Info=file.Folder.Path,
                            Portion="第 "+index+" 组", Tone=labelColors[(index-1) % labelColors.Length] };
                }
                yield break;
            }
            var prefix = current.Path.TrimEnd('\\') + "\\";
            foreach (var file in map.Files)
            {
                if (direct ? file.Folder != current : !file.Path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) continue;
                if (file.Path.IndexOf(filter,StringComparison.OrdinalIgnoreCase) < 0) continue;
                yield return new SpaceRow { Title=file.Name, Path=file.Path, Bytes=file.Size,
                    Info=file.Folder.Path,Tone="#272B45" };
            }
        }
        void Rows()
        {
            var list = Entries(Field("Filter").Text.Trim()).Take(MaxRows + 1).ToList();
            bool clipped = list.Count > MaxRows;
            if (clipped) list.RemoveAt(MaxRows);
            long total = direct ? current.Direct : current.Total;
            foreach (var row in list)
                if (mode != Mode.Matches) row.Portion = Ui.Pct(total == 0 ? 0 : 100.0*row.Bytes/total);
            table.ItemsSource = list;
            Text("Empty").Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Text("Empty").Text = Field("Filter").Text.Length > 0 ? "没有匹配项" :
                mode == Mode.Matches ? "没有找到符合条件的重复候选" : "没有可显示的项目";
            table.Tag = clipped ? "仅显示前 1,000 项，请筛选。" : "共显示 " + list.Count.ToString("N0") + " 项";
            Selection();
        }
        void Selection()
        {
            var row = table.SelectedItem as SpaceRow;
            Btn("Enter").IsEnabled = row != null && (row.Direct || row.Folder != null);
            Btn("Open").IsEnabled = row != null && !row.Direct;
            SetText("Detail",row == null ? (string)table.Tag : row.Path);
        }
        void Enter()
        {
            var item = table.SelectedItem as SpaceRow;
            if (item == null || job != null) return;
            if (item.Direct) ShowMode(Mode.Largest,true);
            else if (item.Folder != null) { current = item.Folder; ShowMode(Mode.Folders,false); }
            else Ui.OpenExplorer(View,item.Path);
        }
        public override void Dispose()
        {
            disposed = true; filterDelay.Stop();
            if (job != null) job.Cancel();
        }
    }
}
