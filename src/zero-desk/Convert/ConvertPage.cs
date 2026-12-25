using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Zero
{
    internal sealed class ConvertPage : ToolPage
    {
        readonly DataGrid table;
        readonly ComboBox targetBox;
        List<ConvertItem> items = new List<ConvertItem>();
        ConvertKind mode = ConvertKind.Image;
        CancellationTokenSource job;
        string ffmpegPath = "";
        string lastFolder;
        bool writing, disposed;

        public override bool Writing { get { return writing; } }
        public override string Help
        {
            get
            {
                return "离线批量格式转换工具，始终在新建子文件夹中输出副本，不覆盖源文件。"
                    + "\n\n1. 图片格式：零依赖支持 JPG、PNG、BMP、GIF、TIFF、ICO 互转。JPEG 自动铺白底并修正方向，ICO 生成标准 256×256 透明图标。"
                    + "\n2. 文本与数据：自动识别 UTF-8 / UTF-8 BOM / GB18030 / UTF-16，支持编码互转、统一换行符、JSON 格式化/压缩、CSV 与 TSV 互转。"
                    + "\n3. 音视频转换：自动探测本机 PATH 或程序目录下的 ffmpeg.exe，也可手动指定。无需联网，支持 MP4/MKV/WebM/GIF/MP3/WAV/FLAC/M4A。";
            }
        }

        public ConvertPage() : base("Convert", "格式转换", "离线批量转换图片、文本编码数据，以及本机 FFmpeg 音视频。",
            "M4,7 H16 M13,4 L16,7 13,10 M20,17 H8 M11,14 L8,17 11,20")
        {
            table = Get<DataGrid>("Table");
            targetBox = Get<ComboBox>("Target");
            Ui.Column(table, "文件名", "Name", -1.25, "Full");
            Ui.Column(table, "原格式 / 规格", "Detail", 160);
            Ui.Column(table, "原大小", "OriginalSize", 96);
            Ui.Column(table, "输出 / 状态", "State", -1.2, "State", "Tone");

            ffmpegPath = ConvertEngine.DetectFfmpeg();
            Btn("ModeImage").Click += delegate { SwitchMode(ConvertKind.Image); };
            Btn("ModeText").Click += delegate { SwitchMode(ConvertKind.Text); };
            Btn("ModeMedia").Click += delegate { SwitchMode(ConvertKind.Media); };
            Btn("Pick").Click += delegate { PickFiles(); };
            Btn("Clear").Click += delegate { ShowFiles(new List<ConvertItem>()); };
            Btn("Save").Click += delegate { ExportAll(); };
            Btn("Reveal").Click += delegate { if (lastFolder != null) Ui.OpenExplorer(View, lastFolder); };
            Btn("PickFfmpeg").Click += delegate { PickFfmpeg(); };
            Btn("Cancel").Click += delegate {
                if (job == null) return;
                job.Cancel();
                Btn("Cancel").IsEnabled = false;
                Note("Status", "正在停止转换，已完成的文件会保留。", false);
            };
            targetBox.SelectionChanged += delegate { RefreshState(); };
            Get<Slider>("Quality").ValueChanged += delegate { RefreshState(); };
            View.PreviewDragOver += delegate(object s, DragEventArgs e) {
                e.Effects = job == null && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            View.PreviewDrop += delegate(object s, DragEventArgs e) {
                e.Handled = true;
                if (job != null) return;
                string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null) Import(paths);
            };
            SwitchMode(ConvertKind.Image);
        }

        internal void SwitchMode(ConvertKind next)
        {
            if (job != null) return;
            mode = next;
            Ui.SelectTab(
                mode == ConvertKind.Image ? Btn("ModeImage") : mode == ConvertKind.Text ? Btn("ModeText") : Btn("ModeMedia"),
                Btn("ModeImage"), Btn("ModeText"), Btn("ModeMedia"));
            targetBox.ItemsSource = ConvertEngine.TargetsFor(mode);
            targetBox.SelectedIndex = 0;
            Get<StackPanel>("QualityBox").Visibility = mode == ConvertKind.Image ? Visibility.Visible : Visibility.Collapsed;
            Get<StackPanel>("TextHintBox").Visibility = mode == ConvertKind.Text ? Visibility.Visible : Visibility.Collapsed;
            Get<StackPanel>("FfmpegBox").Visibility = mode == ConvertKind.Media ? Visibility.Visible : Visibility.Collapsed;
            UpdateFfmpegLabel();
            ShowFiles(new List<ConvertItem>());
        }

        void UpdateFfmpegLabel()
        {
            if (String.IsNullOrEmpty(ffmpegPath))
                Note("FfmpegState", "未在 PATH 中找到 ffmpeg.exe，请点击右上角手动指定。", true);
            else
                Note("FfmpegState", "已就绪：" + ffmpegPath, false);
        }

        void PickFfmpeg()
        {
            var dialog = new OpenFileDialog {
                CheckFileExists = true,
                DereferenceLinks = false,
                Title = "选择本机 ffmpeg.exe",
                Filter = "FFmpeg 可执行文件|ffmpeg.exe|可执行文件|*.exe"
            };
            if (dialog.ShowDialog(Owner) == true)
            {
                ffmpegPath = dialog.FileName;
                UpdateFfmpegLabel();
                RefreshState();
            }
        }

        void PickFiles()
        {
            string filter = mode == ConvertKind.Image
                ? "图片文件|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.ico"
                : mode == ConvertKind.Text
                ? "文本与数据|*.txt;*.md;*.csv;*.tsv;*.json;*.xml;*.log;*.ini;*.cfg;*.srt;*.vtt;*.html;*.css;*.js;*.yaml;*.yml"
                : "音视频文件|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.flv;*.m4v;*.ts;*.mp3;*.wav;*.flac;*.m4a;*.aac;*.ogg;*.opus;*.wma";
            var dialog = new OpenFileDialog {
                Multiselect = true,
                RestoreDirectory = true,
                CheckFileExists = true,
                DereferenceLinks = false,
                Title = "选择要转换的文件",
                Filter = filter
            };
            if (dialog.ShowDialog(Owner) == true) Import(dialog.FileNames);
        }

        internal void ShowFiles(List<ConvertItem> list)
        {
            lastFolder = null;
            Btn("Reveal").Visibility = Visibility.Collapsed;
            items = list;
            bool any = items.Count > 0;
            Get<Grid>("Workspace").Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            Get<StackPanel>("Empty").Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            Btn("Clear").IsEnabled = any;
            if (!any)
            {
                Text("EmptyTitle").Text = mode == ConvertKind.Image ? "拖入要转换格式的图片"
                    : mode == ConvertKind.Text ? "拖入文本、JSON 或 CSV/TSV 文件"
                    : "拖入视频或音频文件";
                Text("EmptyNote").Text = mode == ConvertKind.Image ? "支持 JPG / PNG / BMP / GIF / TIFF / ICO，转换副本绝不覆盖原图。"
                    : mode == ConvertKind.Text ? "自动探测 UTF-8 / GB18030 / UTF-16，支持编码、换行与数据格式互转。"
                    : "使用本机 FFmpeg 离线转码。支持 MP4 / MKV / WebM / GIF / MP3 / WAV / FLAC / M4A。";
            }
            SetText("Count", any ? items.Count + " 个文件   ·   可用 " + items.Count(i => i.Error == "") + " 个   ·   "
                + Ui.Bytes(items.Where(i => i.Error == "").Sum(i => i.Stamp.Size)) : "");
            table.ItemsSource = items;
            RefreshState();
        }

        void RefreshState()
        {
            var target = targetBox.SelectedItem as ConvertTarget;
            bool isJpg = mode == ConvertKind.Image && target != null && target.Key == "jpg";
            Get<Slider>("Quality").IsEnabled = isJpg;
            Text("QualityLabel").Text = isJpg ? ((int)Get<Slider>("Quality").Value).ToString() : "—";
            int good = items.Count(i => i.Error == "");
            bool engineReady = mode != ConvertKind.Media || (!String.IsNullOrEmpty(ffmpegPath) && File.Exists(ffmpegPath));
            Btn("Save").IsEnabled = job == null && good > 0 && target != null && engineReady;
            foreach (var item in items)
            {
                if (item.Error.Length > 0) item.State = item.Error;
                else if (item.State == null || !item.State.StartsWith("已转换"))
                    item.State = target == null ? "—" : "→  " + target.Label;
            }
            table.Items.Refresh();
            if (mode == ConvertKind.Media && !engineReady)
                Note("Status", "未检测到本机 ffmpeg.exe，请先指定后再执行音视频转换。", true);
            else if (good != items.Count)
                Note("Status", (items.Count - good) + " 个文件不可用，转换时会自动跳过。", true);
            else
                Note("Status", "转换结果统一输出到新建子目录，原文件保持不变。", false);
        }

        CancellationTokenSource Begin(string text, bool isWrite)
        {
            job = new CancellationTokenSource();
            writing = isWrite;
            Btn("Cancel").Visibility = Visibility.Visible;
            Btn("Cancel").IsEnabled = true;
            Get<Grid>("Options").IsEnabled = Get<Grid>("Workspace").IsEnabled = false;
            Btn("Pick").IsEnabled = Btn("Clear").IsEnabled = Btn("Save").IsEnabled = false;
            Btn("ModeImage").IsEnabled = Btn("ModeText").IsEnabled = Btn("ModeMedia").IsEnabled = false;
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
            Get<Grid>("Options").IsEnabled = Get<Grid>("Workspace").IsEnabled = true;
            Btn("Pick").IsEnabled = Btn("ModeImage").IsEnabled = Btn("ModeText").IsEnabled = Btn("ModeMedia").IsEnabled = true;
            Btn("Clear").IsEnabled = items.Count > 0;
            RefreshState();
        }

        async void Import(string[] paths)
        {
            if (job != null || disposed) return;
            var currentMode = mode;
            var local = Begin("正在检查文件格式…", false);
            try
            {
                var found = await Task.Run(() => ConvertEngine.InspectAll(paths, currentMode, local.Token));
                local.Token.ThrowIfCancellationRequested();
                if (!disposed) ShowFiles(found);
            }
            catch (OperationCanceledException) { if (!disposed) Note("Status", "已取消读取。", false); }
            catch (Exception ex) { if (!disposed) Note("Status", Ui.Line(ex.Message), true); }
            finally { End(); }
        }

        async void ExportAll()
        {
            var target = targetBox.SelectedItem as ConvertTarget;
            if (job != null || target == null || disposed) return;
            string folder;
            using (var picker = new Forms.FolderBrowserDialog { Description = "选择存放转换结果的位置", ShowNewFolderButton = false })
            {
                if (picker.ShowDialog() != Forms.DialogResult.OK) return;
                try { folder = ConvertEngine.Destination(picker.SelectedPath); }
                catch (Exception ex) { Ui.ShowInfo(View, "无法使用该目录", ex.Message); return; }
            }
            int validCount = items.Count(i => i.Error == "");
            if (!Ui.Confirm(View, "批量转换格式", "将转换 " + validCount + " 个文件为「" + target.Label + "」，并保存到新目录：\n\n"
                + folder + "\n\n源文件不会被修改，是否继续？")) return;
            int quality = (int)Get<Slider>("Quality").Value;
            string engine = ffmpegPath;
            var local = Begin("正在转换…", true);
            var progress = new Progress<string>(s => { if (local == job && !local.IsCancellationRequested) Note("Status", s, false); });
            try
            {
                var report = await Task.Run(() => ConvertEngine.Export(items, target, quality, engine, folder, local.Token, progress));
                if (disposed) return;
                table.Items.Refresh();
                if (report.Converted > 0)
                {
                    lastFolder = report.Directory;
                    Btn("Reveal").Visibility = Visibility.Visible;
                    Btn("Reveal").ToolTip = lastFolder;
                }
                Note("Status", (report.Cancelled ? "已取消。" : "") + "转换完成 " + report.Converted + " 个，跳过或失败 " + report.Skipped
                    + " 个。" + Ui.Bytes(report.Before) + " → " + Ui.Bytes(report.After), report.Skipped > 0);
            }
            catch (Exception ex) { if (!disposed) Note("Status", "转换停止。" + Ui.Line(ex.Message), true); }
            finally { End(); }
        }

        public override void Dispose() { disposed = true; if (job != null) job.Cancel(); }
    }
}
