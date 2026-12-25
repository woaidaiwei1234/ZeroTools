using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;

namespace Zero
{
    internal sealed class AppsPage : ToolPage
    {
        readonly DataGrid table, leftoverTable;
        List<AppEntry> allApps = new List<AppEntry>();
        List<LeftoverItem> leftovers = new List<LeftoverItem>();
        CancellationTokenSource job;
        int sortMode; // 0 = name, 1 = size, 2 = date
        bool writing, disposed;

        public override bool Writing { get { return writing; } }
        public override string Help
        {
            get
            {
                return "借鉴 Bulk Crap Uninstaller（Apache-2.0）设计思路的应用卸载与残留核查工具。"
                    + "\n\n1. 点击「读取本机应用」只读枚举 HKLM / HKCU 卸载项，可选包含当前用户的 Microsoft Store 商店应用。"
                    + "\n2. 卸载时优先启动软件自带的官方卸载程序，不在后台静默强删。MSI 安装项自动规范为 /X 卸载参数。"
                    + "\n3. 「扫描残留」按精确同名与原安装目录规则检查 AppData / ProgramData 残留与失效注册表项，内置系统和大厂公共目录保护。"
                    + "\n4. 残留目录统一移入 Windows 回收站，可在回收站中随时还原。";
            }
        }

        public AppsPage() : base("Apps", "应用删除", "查看已装软件、调用官方卸载，并安全核查与回收残留目录。",
            "M5,6 H19 M9,6 V4 H15 V6 M7,6 L8,20 H16 L17,6 M10,10 V16 M14,10 V16")
        {
            table = Get<DataGrid>("Table");
            leftoverTable = Get<DataGrid>("LeftoverTable");

            Ui.Column(table, "应用名称", "Name", -1.45, "InstallLocation");
            Ui.Column(table, "发布商", "PublisherText", -0.85);
            Ui.Column(table, "版本", "VersionText", 86);
            Ui.Column(table, "安装日期", "DateText", 92);
            Ui.Column(table, "估算大小", "SizeText", 90);
            Ui.Column(table, "来源", "SourceLabel", 80, null, "Tone");

            var checkCol = new DataGridCheckBoxColumn {
                Header = "清理",
                Binding = new Binding("Selected") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                Width = new DataGridLength(56)
            };
            leftoverTable.Columns.Add(checkCol);
            Ui.Column(leftoverTable, "路径 / 注册表键", "Path", -1.6, "Path");
            Ui.Column(leftoverTable, "类型", "Kind", 68);
            Ui.Column(leftoverTable, "大小", "SizeText", 88);
            Ui.Column(leftoverTable, "依据", "Reason", -1.1, "Reason");
            Ui.Column(leftoverTable, "级别", "Risk", 72, null, "Tone");
            Ui.Column(leftoverTable, "状态", "Status", 96, "Status", "Tone");

            Btn("Load").Click += delegate { LoadApps(); };
            Btn("TabApps").Click += delegate { ShowTab(true); };
            Btn("TabLeftovers").Click += delegate { ShowTab(false); };
            Btn("BackToApps").Click += delegate { ShowTab(true); };
            Btn("SortName").Click += delegate { sortMode = 0; RenderApps(); };
            Btn("SortSize").Click += delegate { sortMode = 1; RenderApps(); };
            Btn("SortDate").Click += delegate { sortMode = 2; RenderApps(); };
            Btn("ExportList").Click += delegate { ExportAppsCsv(); };
            Field("Filter").TextChanged += delegate { RenderApps(); };
            table.SelectionChanged += delegate { UpdateAppButtons(); };
            table.MouseDoubleClick += delegate {
                var app = table.SelectedItem as AppEntry;
                if (app != null && !app.IsExample && !String.IsNullOrEmpty(app.InstallLocation) && Directory.Exists(app.InstallLocation))
                    Ui.OpenExplorer(View, app.InstallLocation);
            };
            leftoverTable.SelectionChanged += delegate { UpdateLeftoverButtons(); };
            leftoverTable.CurrentCellChanged += delegate { UpdateLeftoverButtons(); };
            Btn("OpenFolder").Click += delegate {
                var app = table.SelectedItem as AppEntry;
                if (app != null && !String.IsNullOrEmpty(app.InstallLocation)) Ui.OpenExplorer(View, app.InstallLocation);
            };
            Btn("Uninstall").Click += delegate { RunUninstall(); };
            Btn("ScanLeftover").Click += delegate { ScanSelectedLeftovers(); };
            Btn("OpenLeftover").Click += delegate {
                var item = leftoverTable.SelectedItem as LeftoverItem;
                if (item != null && item.Kind != "注册表") Ui.OpenExplorer(View, item.Path);
            };
            Btn("CleanLeftovers").Click += delegate { RunCleanLeftovers(); };

            ShowExamples();
        }

        internal void ShowExamples()
        {
            allApps = AppCatalog.Examples();
            RenderApps();
            SetText("Summary", "示例模式（4 个虚构应用）· 点「读取本机应用」扫描已安装软件");
            Note("Status", "示例模式不读取本机注册表。点击「读取本机应用」开始查看。", false);
        }

        void ShowTab(bool apps)
        {
            Ui.SelectTab(apps ? Btn("TabApps") : Btn("TabLeftovers"), Btn("TabApps"), Btn("TabLeftovers"));
            Get<Grid>("AppsPane").Visibility = apps ? Visibility.Visible : Visibility.Collapsed;
            Get<Grid>("LeftoverPane").Visibility = apps ? Visibility.Collapsed : Visibility.Visible;
            UpdateLeftoverButtons();
        }

        internal void PresentApps(List<AppEntry> entries, bool example)
        {
            allApps = entries ?? new List<AppEntry>();
            Btn("Load").Content = example ? "读取本机应用" : "刷新列表";
            RenderApps();
            if (!example)
            {
                long total = allApps.Sum(a => a.EstimatedBytes);
                SetText("Summary", "共 " + allApps.Count + " 个已装应用   ·   已登记估算体积 " + Ui.Bytes(total));
                Note("Status", "读取完成。双击可定位安装目录，卸载后点「扫描残留」核对目录与失效快捷方式。", false);
            }
        }

        void ExportAppsCsv()
        {
            if (allApps.Count == 0) return;
            var dlg = new SaveFileDialog {
                Title = "导出应用清单",
                Filter = "CSV 表格|*.csv",
                FileName = "ZeroApps-" + DateTime.Now.ToString("yyyyMMdd") + ".csv"
            };
            if (dlg.ShowDialog(Owner) != true) return;
            try
            {
                AppCatalog.ExportCsv(allApps, dlg.FileName);
                Note("Status", "已导出 " + allApps.Count + " 条应用记录到 " + dlg.FileName, false);
            }
            catch (Exception ex) { Note("Status", "导出失败：" + Ui.Line(ex.Message), true); }
        }

        void RenderApps()
        {
            Ui.SelectTab(
                sortMode == 1 ? Btn("SortSize") : sortMode == 2 ? Btn("SortDate") : Btn("SortName"),
                Btn("SortName"), Btn("SortSize"), Btn("SortDate"));
            string q = Field("Filter").Text.Trim();
            IEnumerable<AppEntry> rows = allApps;
            if (q.Length > 0)
            {
                rows = rows.Where(a =>
                    (a.Name != null && a.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (a.Publisher != null && a.Publisher.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0));
            }
            var list = sortMode == 1
                ? rows.OrderByDescending(a => a.EstimatedBytes).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList()
                : sortMode == 2
                ? rows.OrderByDescending(a => a.InstallDate ?? "", StringComparer.Ordinal).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList()
                : rows.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
            table.ItemsSource = list;
            UpdateAppButtons();
        }

        void UpdateAppButtons()
        {
            var app = table.SelectedItem as AppEntry;
            bool real = app != null && !app.IsExample && job == null;
            Btn("Uninstall").IsEnabled = real;
            Btn("ScanLeftover").IsEnabled = real;
            Btn("OpenFolder").IsEnabled = real && !String.IsNullOrEmpty(app.InstallLocation) && Directory.Exists(app.InstallLocation);
            if (app == null) Text("SelectedDetail").Text = "选中一款应用可查看安装路径、卸载或扫描残留。";
            else SetText("SelectedDetail", app.Name + "   ·   " + (String.IsNullOrEmpty(app.InstallLocation) ? "未登记安装路径" : app.InstallLocation));
        }

        void UpdateLeftoverButtons()
        {
            var item = leftoverTable.SelectedItem as LeftoverItem;
            Btn("OpenLeftover").IsEnabled = job == null && item != null && item.Kind != "注册表" && (Directory.Exists(item.Path) || File.Exists(item.Path));
            Btn("CleanLeftovers").IsEnabled = job == null && leftovers.Any(i => i.Selected);
        }

        void SetBusy(bool busy, bool isWrite)
        {
            writing = isWrite;
            Btn("Load").IsEnabled = !busy;
            Get<CheckBox>("IncludeStore").IsEnabled = !busy;
            Btn("TabApps").IsEnabled = Btn("TabLeftovers").IsEnabled = !busy;
            UpdateAppButtons();
            UpdateLeftoverButtons();
        }

        async void LoadApps()
        {
            if (job != null || disposed) return;
            bool includeStore = Get<CheckBox>("IncludeStore").IsChecked == true;
            job = new CancellationTokenSource();
            var local = job;
            SetBusy(true, false);
            Note("Status", includeStore ? "正在读取本机注册表与商店应用…" : "正在读取本机注册表卸载列表…", false);
            try
            {
                var found = await Task.Run(() => AppCatalog.LoadInstalled(includeStore, local.Token));
                local.Token.ThrowIfCancellationRequested();
                if (!disposed) PresentApps(found, false);
            }
            catch (Exception ex) { if (!disposed) Note("Status", "读取失败：" + Ui.Line(ex.Message), true); }
            finally
            {
                local.Dispose();
                if (job == local) job = null;
                if (!disposed) SetBusy(false, false);
            }
        }

        async void RunUninstall()
        {
            var app = table.SelectedItem as AppEntry;
            if (app == null || app.IsExample || job != null || disposed) return;
            if (!Ui.Confirm(View, "卸载应用", "即将启动「" + app.Name + "」的官方卸载程序。\n\n"
                + (app.IsStore ? "商店应用将通过 Remove-AppxPackage 移除。" : "请在弹出的官方卸载窗口中完成操作，结束后可扫描残留目录。")
                + "\n\n是否继续？")) return;

            job = new CancellationTokenSource();
            var local = job;
            SetBusy(true, true);
            Note("Status", "已启动卸载程序，等待完成…", false);
            try
            {
                await Task.Run(() => {
                    using (var proc = AppCatalog.LaunchUninstaller(app))
                    {
                        if (proc != null) proc.WaitForExit();
                    }
                });
                if (disposed) return;
                Note("Status", "卸载程序已退出，正在刷新应用列表…", false);
                bool includeStore = Get<CheckBox>("IncludeStore").IsChecked == true;
                var refreshed = await Task.Run(() => AppCatalog.LoadInstalled(includeStore, local.Token));
                if (!disposed)
                {
                    PresentApps(refreshed, false);
                    if (Ui.Confirm(View, "扫描残留", "「" + app.Name + "」卸载程序已退出。是否立即扫描其残留目录？"))
                    {
                        local.Dispose();
                        job = null;
                        SetBusy(false, false);
                        ScanLeftoversFor(app);
                        return;
                    }
                }
            }
            catch (Exception ex) { if (!disposed) Note("Status", "卸载启动失败：" + Ui.Line(ex.Message), true); }
            finally
            {
                if (job == local)
                {
                    local.Dispose();
                    job = null;
                    if (!disposed) SetBusy(false, false);
                }
            }
        }

        void ScanSelectedLeftovers()
        {
            var app = table.SelectedItem as AppEntry;
            if (app != null && !app.IsExample) ScanLeftoversFor(app);
        }

        async void ScanLeftoversFor(AppEntry app)
        {
            if (job != null || disposed) return;
            job = new CancellationTokenSource();
            var local = job;
            SetBusy(true, false);
            Note("Status", "正在按安全白名单规则扫描「" + app.Name + "」的残留项…", false);
            try
            {
                var found = await Task.Run(() => AppCatalog.ScanLeftovers(app, local.Token));
                if (!disposed) PresentLeftovers(app, found);
            }
            catch (Exception ex) { if (!disposed) Note("Status", "残留扫描失败：" + Ui.Line(ex.Message), true); }
            finally
            {
                local.Dispose();
                if (job == local) job = null;
                if (!disposed) SetBusy(false, false);
            }
        }

        internal void PresentLeftovers(AppEntry app, List<LeftoverItem> found)
        {
            leftovers = found ?? new List<LeftoverItem>();
            Text("LeftoverTitle").Text = "残留核查  ·  " + (app == null ? "" : app.Name);
            leftoverTable.ItemsSource = leftovers;
            Get<TextBlock>("NoLeftover").Visibility = leftovers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowTab(false);
            long total = leftovers.Sum(i => i.SizeBytes);
            Note("Status", leftovers.Count == 0
                ? "未发现「" + (app == null ? "" : app.Name) + "」的可安全清理残留。"
                : "发现 " + leftovers.Count + " 项疑似残留，合计 " + Ui.Bytes(total) + "。请核对勾选后再移入回收站。", false);
        }

        async void RunCleanLeftovers()
        {
            var chosen = leftovers.Where(i => i.Selected).ToList();
            if (chosen.Count == 0 || job != null || disposed) return;
            int dirs = chosen.Count(i => i.Kind != "注册表");
            int regs = chosen.Count(i => i.Kind == "注册表");
            if (!Ui.Confirm(View, "确认清理残留", "将处理已勾选的 " + chosen.Count + " 项残留（目录/文件 " + dirs + " 项移入回收站"
                + (regs > 0 ? "，孤儿注册表 " + regs + " 项移除" : "") + "，约 " + Ui.Bytes(chosen.Sum(i => i.SizeBytes))
                + "）。\n\n是否确认继续？")) return;

            job = new CancellationTokenSource();
            var local = job;
            SetBusy(true, true);
            Note("Status", "正在安全清理所选残留…", false);
            try
            {
                var res = await Task.Run(() => AppCatalog.RemoveLeftovers(leftovers, local.Token));
                if (!disposed)
                {
                    leftoverTable.Items.Refresh();
                    Note("Status", "已清理 " + res.Removed + " 项，释放约 " + Ui.Bytes(res.ReclaimedBytes)
                        + (res.Skipped > 0 ? "，跳过 " + res.Skipped + " 项（可能被占用或需要管理员权限）。" : "。"), res.Skipped > 0);
                }
            }
            catch (Exception ex) { if (!disposed) Note("Status", "清理中断：" + Ui.Line(ex.Message), true); }
            finally
            {
                local.Dispose();
                if (job == local) job = null;
                if (!disposed) SetBusy(false, false);
            }
        }

        public override void Dispose() { disposed = true; if (job != null) job.Cancel(); }
    }
}
