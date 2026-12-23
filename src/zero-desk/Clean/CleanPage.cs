using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Zero
{
    internal sealed class CleanPage : ToolPage
    {
        readonly DispatcherTimer wait = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(165) };
        readonly TextBox source, target;
        bool needsCopy;
        static readonly string[] checks = {"Trim","Compact","Join","Empty","Unique","Ignore"};
        const string Demo = "清晨的列车穿过\r\n刚刚醒来的城市。\r\n\r\n  1. 买一束白色的花\r\n  2. 把周末的照片整理\r\n成一本小相册\r\n\r\nA   quiet desk\r\nhelps me think.";
        public override string ExitNotice { get { return needsCopy && source.Text.Length>0 && source.Text!=Demo ?
            "文本整理中的原文和未复制结果会清空。" : ""; } }
        public override string Help
        {
            get { return "粘贴或输入待处理的文字。工具不会持续读取剪贴板，只有主动粘贴、剪切或复制时才使用它。原文和结果都不写入磁盘。"
                + "\n\n基础整理会去掉行首尾空白并合并连续空格。拼接断行按空行和常见列表符号分段，中文直接相接，英文单词之间补空格。OCR、诗歌、代码与表格请先核对结果。"
                + "\n\n名单去重默认保留每个非空行第一次出现的位置。可单独设置是否忽略大小写。按首尾空白、空格、拼段、删空行、去重的顺序处理。"
                + "\n\n每次最多处理 25 万个 UTF-16 单元。字符数按 Unicode 码点估算，不含换行。输出使用 Windows 换行。"; }
        }
        public CleanPage() : base("Clean","文本整理","处理复制来的断行和空格，或去掉名单里的重复行。",
            "M3,4 L21,4 M3,10 L17,10 M3,16 L11,16 M14,18 L17,21 23,14")
        {
            source=Field("Input"); target=Field("Output");
            source.TextChanged += delegate {
                needsCopy=true;
                Btn("Copy").IsEnabled=false;
                Btn("Clear").IsEnabled=source.Text.Length>0;
                Text("InputHint").Visibility=source.Text.Length==0 ? Visibility.Visible : Visibility.Collapsed;
                wait.Stop(); wait.Start();
            };
            wait.Tick += delegate { Apply(); };
            Btn("Basic").Click += delegate { Preset("Basic"); };
            Btn("Pdf").Click += delegate { Preset("Pdf"); };
            Btn("List").Click += delegate { Preset("List"); };
            foreach (string option in checks)
                Get<CheckBox>(option).Click += delegate { Ui.SelectTab(null,Btn("Basic"),Btn("Pdf"),Btn("List")); Apply(); };
            Btn("Example").Click += delegate {
                if (source.Text.Length>0 && source.Text!=Demo &&
                    !Ui.Confirm(View,"查看示例","示例将替换当前原文，确定继续吗？")) return;
                source.Text=Demo; Preset("Pdf");
            };
            Btn("Clear").Click += delegate { source.Clear(); Apply(); source.Focus(); };
            Btn("Paste").Click += delegate {
                try
                {
                    if (!Clipboard.ContainsText()) { Note("Note","剪贴板里没有纯文本。",true); return; }
                    var text=Clipboard.GetText();
                    if (!CanPaste(text)) return;
                    int first=source.SelectionStart;
                    source.SelectedText=text;
                    source.Select(Math.Min(source.Text.Length,first+text.Length),0);
                    source.Focus();
                    Apply();
                }
                catch (Exception e) { Note("Note","粘贴失败，请稍后重试。 " + Ui.Line(e.Message),true); }
            };
            DataObject.AddPastingHandler(source,delegate(object sender, DataObjectPastingEventArgs e) {
                if (!e.DataObject.GetDataPresent(DataFormats.UnicodeText) ||
                    !CanPaste(e.DataObject.GetData(DataFormats.UnicodeText) as string)) e.CancelCommand();
            });
            Btn("Copy").Click += delegate {
                if (target.Text.Length==0 || wait.IsEnabled) return;
                try
                {
                    Clipboard.SetText(target.Text);
                    needsCopy=false;
                    Note("Note","整理结果已复制，原文仍保留在左侧。",false);
                }
                catch (Exception) { Note("Note","剪贴板正忙。可选中右侧文字，按 Ctrl+C 再试。",true); }
            };
            Preset("Basic");
        }
        bool CanPaste(string text)
        {
            if (text!=null && source.Text.Length-source.SelectionLength+text.Length<=TextTools.MaxLength) return true;
            Note("Note","文本过长或格式不可用。请分段粘贴，每次最多 25 万个文本单元。",true);
            return false;
        }
        void Preset(string mode)
        {
            Ui.SelectTab(Btn(mode),Btn("Basic"),Btn("Pdf"),Btn("List"));
            foreach (string option in checks) Get<CheckBox>(option).IsChecked=false;
            Get<CheckBox>("Trim").IsChecked=true;
            Get<CheckBox>("Compact").IsChecked=mode!="List";
            Get<CheckBox>("Join").IsChecked=mode=="Pdf";
            Get<CheckBox>("Empty").IsChecked=Get<CheckBox>("Unique").IsChecked=mode=="List";
            Apply();
        }
        bool On(string key) { return Get<CheckBox>(key).IsChecked==true; }
        internal void Apply()
        {
            wait.Stop();
            Get<CheckBox>("Ignore").IsEnabled=On("Unique");
            Btn("Clear").IsEnabled=source.Text.Length>0;
            Text("Before").Text=TextTools.Stats(source.Text);
            try
            {
                var rules = new TextRules { Trim=On("Trim"),Compact=On("Compact"),Join=On("Join"),
                    RemoveEmpty=On("Empty"),Unique=On("Unique"),IgnoreCase=On("Ignore") };
                var output=TextTools.Clean(source.Text,rules);
                if (target.Text!=output.Value) needsCopy=true;
                target.Text=output.Value;
                Note("Note", source.Text.Length==0 ? "只在本页处理。不会持续读取剪贴板，关闭后不保存文字。" :
                    String.Format("拼接 {0} 处断行   ·   移除 {1} 个空行   ·   去掉 {2} 个重复行",output.Joined,output.EmptyRemoved,output.DuplicateCount),false);
            }
            catch (ArgumentException e) { target.Clear(); Note("Note",e.Message,true); }
            Btn("Copy").IsEnabled=target.Text.Length>0;
            Text("After").Text=TextTools.Stats(target.Text);
            Text("OutputHint").Visibility=target.Text.Length>0 ? Visibility.Collapsed : Visibility.Visible;
        }
        public override void Dispose() { wait.Stop(); }
    }
}
