using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Zero
{
    internal sealed class StartupPage : ToolPage
    {
        readonly DataGrid table;
        List<StartupEntry> items = new List<StartupEntry>();
        CancellationTokenSource job;
        int stateFilter; // 0 = all, 1 = enabled, 2 = disabled
        bool loadedReal, disposed;

        public override string Help
        {
            get
            {
                return "借鉴 Dism++ 与 Sysinternals Autoruns 思路的轻量级开机启动项管理。"
                    + "\n\n1. 点击「读取开机启动项」只读扫描 HKCU / HKLM（64 位与 32 位）Run 键，以及用户和公共启动文件夹。"
                    + "\n2. 启用与禁用直接写入 Windows 官方 StartupApproved 注册表标记，与系统任务管理器完全同步，随时可以一键恢复。"
                    + "\n3. 当前用户启动项可直接切换；系统级（HKLM）启动项如需更改，请以管理员身份运行 ZeroTools。";
            }
        }

        public StartupPage() : base("Startup", "启动管理", "查看并一键启停开机自启程序，揪出拖慢开机的后台项。",
            "M12,3 V12 M7.5,5.8 A7.5,7.5 0 1 0 16.5,5.8")
        {
            table = Get<DataGrid>("Table");
            Ui.Column(table, "启动项名称", "Name", -1.0, "CommandHint");
            Ui.Column(table, "状态", "StateText", 82, null, "Tone");
            Ui.Column(table, "来源位置", "Scope", 136);
            Ui.Column(table, "启动命令 / 路径", "CommandHint", -1.45, "CommandHint");

            Btn("Load").Click += delegate { LoadEntries(); };
            Btn("ShowAll").Click += delegate { stateFilter = 0; Render(); };
            Btn("ShowOn").Click += delegate { stateFilter = 1; Render(); };
            Btn("ShowOff").Click += delegate { stateFilter = 2; Render(); };
            Field("Filter").TextChanged += delegate { Render(); };
            table.SelectionChanged += delegate { UpdateButtons(); };
            table.MouseDoubleClick += delegate { RevealSelected(); };
            Btn("OpenFile").Click += delegate { RevealSelected(); };
            Btn("Toggle").Click += delegate { ToggleSelected(); };

            ShowExamples();
        }

        internal void ShowExamples()
        {
            loadedReal = false;
            items = StartupCatalog.Examples();
            Btn("Load").Content = "读取开机启动项";
            Render();
            SetText("Summary", "示例模式（4 个虚构启动项）· 点「读取开机启动项」查看本机自启软件");
            Note("Status", "示例模式不读取本机注册表。点击左上角开始读取。", false);
        }

        void Render()
        {
            Ui.SelectTab(
                stateFilter == 0 ? Btn("ShowAll") : stateFilter == 1 ? Btn("ShowOn") : Btn("ShowOff"),
                Btn("ShowAll"), Btn("ShowOn"), Btn("ShowOff"));
            string q = Field("Filter").Text.Trim();
            IEnumerable<StartupEntry> view = items;
            if (stateFilter == 1) view = view.Where(i => i.Enabled);
            else if (stateFilter == 2) view = view.Where(i => !i.Enabled);
            if (q.Length > 0)
            {
                view = view.Where(i =>
                    (i.Name != null && i.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (i.CommandHint != null && i.CommandHint.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0));
            }
            var list = view.ToList();
            table.ItemsSource = list;
            if (loadedReal)
                SetText("Summary", "共 " + items.Count + " 项   ·   已启用 " + items.Count(i => i.Enabled) + " 项，已禁用 " + items.Count(i => !i.Enabled) + " 项");
            UpdateButtons();
        }

        void UpdateButtons()
        {
            var entry = table.SelectedItem as StartupEntry;
            bool real = entry != null && !entry.IsExample && job == null;
            Btn("Toggle").IsEnabled = real;
            Btn("Toggle").Content = entry != null && !entry.Enabled ? "重新启用" : "禁用所选项";
            Btn("OpenFile").IsEnabled = real && !String.IsNullOrEmpty(entry.TargetPath) && File.Exists(entry.TargetPath);
            if (entry == null) Text("Detail").Text = "选中任意启动项查看完整命令，双击可定位对应文件。";
            else SetText("Detail", entry.Scope + "   ·   " + entry.CommandHint);
        }

        void RevealSelected()
        {
            var entry = table.SelectedItem as StartupEntry;
            if (entry != null && !entry.IsExample && !String.IsNullOrEmpty(entry.TargetPath) && File.Exists(entry.TargetPath))
                Ui.OpenExplorer(View, entry.TargetPath);
        }

        async void LoadEntries()
        {
            if (job != null || disposed) return;
            job = new CancellationTokenSource();
            var local = job;
            Btn("Load").IsEnabled = false;
            Note("Status", "正在读取本机开机启动项…", false);
            try
            {
                var found = await Task.Run(() => StartupCatalog.LoadAll(local.Token));
                local.Token.ThrowIfCancellationRequested();
                if (!disposed)
                {
                    loadedReal = true;
                    items = found;
                    Btn("Load").Content = "刷新启动项";
                    Render();
                    Note("Status", "已读取 " + items.Count + " 个开机启动项。禁用操作可随时一键恢复。", false);
                }
            }
            catch (Exception ex) { if (!disposed) Note("Status", "读取失败：" + Ui.Line(ex.Message), true); }
            finally
            {
                local.Dispose();
                if (job == local) job = null;
                if (!disposed) { Btn("Load").IsEnabled = true; UpdateButtons(); }
            }
        }

        void ToggleSelected()
        {
            var entry = table.SelectedItem as StartupEntry;
            if (entry == null || entry.IsExample || job != null) return;
            bool next = !entry.Enabled;
            string verb = next ? "启用" : "禁用";
            if (!Ui.Confirm(View, verb + "开机启动项", "确认" + verb + "「" + entry.Name + "」的开机自启动吗？\n\n位置："
                + entry.Scope + "\n此操作通过 Windows 原生 StartupApproved 标记生效，可随时恢复。")) return;
            try
            {
                StartupCatalog.SetEnabled(entry, next);
                table.Items.Refresh();
                Render();
                Note("Status", "已" + verb + "「" + entry.Name + "」，下次开机生效。", false);
            }
            catch (Exception ex)
            {
                Note("Status", verb + "失败：" + Ui.Line(ex.Message), true);
                Ui.ShowInfo(View, "无法更改启动项", ex.Message);
            }
        }

        public override void Dispose() { disposed = true; if (job != null) job.Cancel(); }
    }
}
