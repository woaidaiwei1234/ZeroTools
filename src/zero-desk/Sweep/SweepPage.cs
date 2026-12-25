using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Zero
{
    internal sealed class SweepPage : ToolPage
    {
        static readonly string[] Palette = new[] { "#6C60EE", "#36B89D", "#4F95F4", "#F2A541", "#D47CE3", "#7E8FA8" };
        readonly DataGrid table, filesTable;
        List<SweepCategory> categories = new List<SweepCategory>();
        CancellationTokenSource job;
        bool isExample = true, writing, disposed;

        public override bool Writing { get { return writing; } }
        public override string Help
        {
            get
            {
                return "借鉴 Roomy 与 Win Cleaner（MIT）分类规则设计的 C 盘安全清理工具。"
                    + "\n\n1. 先只读扫描、看彩色占比与大文件明细、再确认清理，绝不自动删文件。"
                    + "\n2. 浏览器清理严格限定在 Cache / Code Cache / GPUCache 等缓存目录，不触碰书签、密码、Cookie 与扩展数据。"
                    + "\n3. 默认勾选「跳过 24 小时内新文件」和「优先移入回收站」（回收站自身除外），避免误伤刚解压的安装包或正在构建的临时文件。"
                    + "\n4. 顶部彩条点击即可定位对应分类；如需排查聊天记录或超大视频，可点击「空间地图查大文件」直接分析 C 盘。";
            }
        }

        public SweepPage() : base("Sweep", "C盘清理", "分类扫描系统临时文件、浏览器与应用缓存，先看明细再安全释放空间。",
            "M4,20 L10,14 M12,4 L20,12 L13,19 Q11,21 9,19 L5,15 Q3,13 5,11 Z M9,9 L15,15")
        {
            table = Get<DataGrid>("Table");
            filesTable = Get<DataGrid>("FilesTable");

            var checkCol = new DataGridCheckBoxColumn {
                Header = "选",
                Binding = new Binding("Selected") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                Width = new DataGridLength(42)
            };
            table.Columns.Add(checkCol);
            Ui.Column(table, "清理分类", "Name", -1.45, "Description");
            Ui.Column(table, "级别", "Safety", 68, null, "Tone");
            Ui.Column(table, "项数", "CountText", 70);
            Ui.Column(table, "体积", "SizeText", 82);
            Ui.Column(table, "状态", "State", -0.65, "State", "Tone");

            Ui.Column(filesTable, "文件", "Name", -1.25, "FullPath");
            Ui.Column(filesTable, "大小", "SizeText", 84);

            Btn("Scan").Click += delegate { RunScan(); };
            Btn("SelectSafe").Click += delegate { ChooseSafeOnly(); };
            Btn("Clean").Click += delegate { RunClean(); };
#if SUITE
            Btn("OpenSpace").Visibility = Visibility.Visible;
            Btn("OpenSpace").Click += delegate {
                var space = Owner.Pages.OfType<SpacePage>().FirstOrDefault();
                if (space != null)
                {
                    Owner.ShowPage(Owner.Pages.IndexOf(space));
                    space.SuggestRoot(Path.GetPathRoot(Environment.SystemDirectory));
                }
            };
#endif
            Btn("Cancel").Click += delegate {
                if (job == null) return;
                job.Cancel();
                Btn("Cancel").IsEnabled = false;
                Note("Status", "正在停止当前任务…", false);
            };
            Btn("RevealFile").Click += delegate { RevealSelectedFile(); };
            filesTable.MouseDoubleClick += delegate { RevealSelectedFile(); };
            table.SelectionChanged += delegate { RefreshSelection(); };
            table.CurrentCellChanged += delegate { RefreshMetrics(); };
            filesTable.SelectionChanged += delegate { UpdateFileButton(); };

            ShowExamples();
        }

        void RevealSelectedFile()
        {
            var f = filesTable.SelectedItem as SweepFile;
            if (f != null && !isExample && File.Exists(f.FullPath)) Ui.OpenExplorer(View, f.FullPath);
        }

        internal void ShowExamples()
        {
            isExample = true;
            categories = SweepEngine.ExampleCategories();
            table.ItemsSource = categories;
            table.SelectedIndex = 0;
            Text("CategoryHeading").Text = "清理分类（示例预览）";
            Text("FreeMetric").Text = "68 GiB";
            SetText("DriveInfoText", "示例数据 · 点击「扫描 C 盘可清理项」检查本机实际缓存");
            RefreshMetrics();
            RefreshSelection();
            Note("Status", "示例模式不会扫描或清理磁盘。点击左上角开始扫描本机 C 盘。", false);
        }

        internal void PresentScan(List<SweepCategory> list, long capacity, long free, bool example)
        {
            isExample = example;
            categories = list;
            table.ItemsSource = categories;
            table.SelectedIndex = categories.Count > 0 ? 0 : -1;
            Text("CategoryHeading").Text = example ? "清理分类（示例预览）" : "C 盘清理分类（按体积排序）";
            Text("FreeMetric").Text = free > 0 ? Ui.Bytes(free) : "—";
            SetText("DriveInfoText", capacity > 0
                ? "系统盘总量 " + Ui.Bytes(capacity) + "   ·   当前剩余 " + Ui.Bytes(free)
                : "系统盘扫描结果");
            RefreshMetrics();
            RefreshSelection();
        }

        void ChooseSafeOnly()
        {
            foreach (var c in categories) c.Selected = c.Safety == "安全" && c.TotalBytes > 0;
            table.Items.Refresh();
            RefreshMetrics();
        }

        void DrawSegments()
        {
            var bar = Get<Grid>("Segments");
            bar.Children.Clear();
            bar.ColumnDefinitions.Clear();
            long total = categories.Sum(c => c.TotalBytes);
            if (total <= 0) return;
            var nonEmpty = categories.Where(c => c.TotalBytes > 0).OrderByDescending(c => c.TotalBytes).ToList();
            for (int i = 0; i < nonEmpty.Count; i++)
            {
                var cat = nonEmpty[i];
                double weight = Math.Max(0.015, (double)cat.TotalBytes / total);
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
                var seg = new Border {
                    Background = Ui.Paint(Palette[i % Palette.Length]),
                    CornerRadius = new CornerRadius(i == 0 ? 5 : 2, i == nonEmpty.Count - 1 ? 5 : 2, i == nonEmpty.Count - 1 ? 5 : 2, i == 0 ? 5 : 2),
                    Margin = new Thickness(i == 0 ? 0 : 1.5, 0, 0, 0),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = cat.Name + "  ·  " + Ui.Bytes(cat.TotalBytes) + "（" + Ui.Pct(100.0 * cat.TotalBytes / total) + "）"
                };
                seg.MouseLeftButtonDown += delegate { table.SelectedItem = cat; table.ScrollIntoView(cat); };
                Grid.SetColumn(seg, i);
                bar.Children.Add(seg);
            }
        }

        void RefreshMetrics()
        {
            long total = categories.Sum(c => c.TotalBytes);
            long selected = categories.Where(c => c.Selected).Sum(c => c.TotalBytes);
            Text("FoundMetric").Text = Ui.Bytes(total);
            Text("SelectedMetric").Text = Ui.Bytes(selected);
            Btn("Clean").IsEnabled = !isExample && job == null && categories.Any(c => c.Selected && (c.FileCount > 0 || c.TotalBytes > 0));
            DrawSegments();
        }

        void RefreshSelection()
        {
            RefreshMetrics();
            var cat = table.SelectedItem as SweepCategory;
            if (cat == null)
            {
                Text("PreviewTitle").Text = "分类明细预览";
                Text("PreviewDesc").Text = "选中左侧任一分类查看说明与较大文件。";
                filesTable.ItemsSource = null;
                Text("PreviewCount").Text = "";
                UpdateFileButton();
                return;
            }
            Text("PreviewTitle").Text = cat.Name;
            Text("PreviewDesc").Text = cat.Description + (cat.SkippedCount > 0 ? "（跳过 " + cat.SkippedCount + " 项）" : "");
            filesTable.ItemsSource = cat.PreviewFiles;
            Text("PreviewCount").Text = cat.IsRecycleBin
                ? "回收站由系统托管，共 " + cat.FileCount + " 项"
                : (cat.PreviewFiles.Count == 0 ? "暂无可列出的文件" : "显示前 " + cat.PreviewFiles.Count + " 个较大文件（双击可定位）");
            UpdateFileButton();
        }

        void UpdateFileButton()
        {
            var f = filesTable.SelectedItem as SweepFile;
            Btn("RevealFile").IsEnabled = !isExample && job == null && f != null && File.Exists(f.FullPath);
        }

        CancellationTokenSource Begin(string text, bool isWrite)
        {
            job = new CancellationTokenSource();
            writing = isWrite;
            Btn("Cancel").Visibility = Visibility.Visible;
            Btn("Cancel").IsEnabled = true;
            Btn("Scan").IsEnabled = Btn("SelectSafe").IsEnabled = Btn("Clean").IsEnabled = false;
            Get<CheckBox>("RecycleMode").IsEnabled = Get<CheckBox>("SkipRecent").IsEnabled = false;
            Note("Status", text, false);
            return job;
        }

        void End()
        {
            if (job != null) job.Dispose();
            job = null;
            writing = false;
            if (disposed) return;
            Btn("Cancel").Visibility = Visibility.Collapsed;
            Btn("Scan").IsEnabled = Btn("SelectSafe").IsEnabled = true;
            Get<CheckBox>("RecycleMode").IsEnabled = Get<CheckBox>("SkipRecent").IsEnabled = true;
            RefreshMetrics();
            UpdateFileButton();
        }

        async void RunScan()
        {
            if (job != null || disposed) return;
            bool skipRecent = Get<CheckBox>("SkipRecent").IsChecked == true;
            var local = Begin("正在只读扫描 C 盘可清理分类…", false);
            var progress = new Progress<string>(s => { if (local == job && !local.IsCancellationRequested) Note("Status", s, false); });
            try
            {
                var rules = SweepEngine.DefaultCategories();
                long cap = 0, free = 0;
                await Task.Run(() => {
                    SweepEngine.ReadSystemDrive(out cap, out free);
                    SweepEngine.Scan(rules, local.Token, progress, skipRecent);
                });
                local.Token.ThrowIfCancellationRequested();
                if (!disposed)
                {
                    var ordered = rules.OrderByDescending(c => c.TotalBytes).ThenBy(c => c.Name, StringComparer.Ordinal).ToList();
                    foreach (var c in ordered) if (c.TotalBytes == 0 && c.FileCount == 0) c.Selected = false;
                    PresentScan(ordered, cap, free, false);
                    Note("Status", "扫描完成，共发现 " + Ui.Bytes(ordered.Sum(c => c.TotalBytes)) + " 可清理空间。请确认勾选后再清理。", false);
                }
            }
            catch (OperationCanceledException) { if (!disposed) Note("Status", "已停止扫描。", false); }
            catch (Exception ex) { if (!disposed) Note("Status", "扫描失败：" + Ui.Line(ex.Message), true); }
            finally { End(); }
        }

        async void RunClean()
        {
            if (isExample || job != null || disposed) return;
            var picked = categories.Where(c => c.Selected && (c.FileCount > 0 || c.TotalBytes > 0)).ToList();
            if (picked.Count == 0) return;
            bool recycle = Get<CheckBox>("RecycleMode").IsChecked == true;
            bool skipRecent = Get<CheckBox>("SkipRecent").IsChecked == true;
            string modeText = recycle ? "普通缓存文件将优先移入回收站（C 盘回收站项除外）。" : "将直接删除所选缓存文件以立即释放空间（不可恢复）。";
            if (!Ui.Confirm(View, "确认清理 C 盘", "即将清理 " + picked.Count + " 个分类，预计涉及 "
                + picked.Sum(c => c.FileCount).ToString("N0") + " 项、约 " + Ui.Bytes(picked.Sum(c => c.TotalBytes))
                + "。\n\n" + modeText + (skipRecent ? "\n已启用 24 小时新文件保护。" : "") + "\n正在使用的文件会自动跳过，是否继续？")) return;

            var local = Begin("正在安全清理…", true);
            var progress = new Progress<string>(s => { if (local == job && !local.IsCancellationRequested) Note("Status", s, false); });
            try
            {
                var summary = await Task.Run(() => SweepEngine.Clean(categories, recycle, local.Token, progress, skipRecent));
                if (disposed) return;
                table.Items.Refresh();
                Text("FreeMetric").Text = summary.DriveFreeAfter > 0 ? Ui.Bytes(summary.DriveFreeAfter) : Text("FreeMetric").Text;
                if (summary.DriveCapacity > 0)
                    SetText("DriveInfoText", "系统盘总量 " + Ui.Bytes(summary.DriveCapacity) + "   ·   当前剩余 " + Ui.Bytes(summary.DriveFreeAfter));
                RefreshSelection();
                long delta = Math.Max(0, summary.DriveFreeAfter - summary.DriveFreeBefore);
                string deltaText = delta > 0 ? "（C 盘可用空间净增 " + Ui.Bytes(delta) + "）" : "";
                Note("Status", (summary.Cancelled ? "已停止。" : "") + "清理完成 " + summary.RemovedFiles.ToString("N0") + " 项，处理 "
                    + Ui.Bytes(summary.ReclaimedBytes) + deltaText + (summary.SkippedFiles > 0 ? "，跳过 " + summary.SkippedFiles + " 项。" : "。"),
                    summary.SkippedFiles > 0);
            }
            catch (Exception ex) { if (!disposed) Note("Status", "清理中断：" + Ui.Line(ex.Message), true); }
            finally { End(); }
        }

        public override void Dispose() { disposed = true; if (job != null) job.Cancel(); }
    }
}
