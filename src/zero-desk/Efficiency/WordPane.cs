using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Threading;

namespace Zero
{
    internal sealed class WordPane : EfficiencyPane
    {
        readonly DispatcherTimer debounce=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(180) };
        readonly TextBox input,output;
        string mode,result;
        internal WordPane(Desk owner) : base(owner,"Words")
        {
            input=Field("Input");output=Field("Output");
            input.TextChanged+=delegate { Schedule(); };
            debounce.Tick+=delegate { Refresh(); };
            Part<ComboBox>("Order").SelectionChanged+=delegate { Refresh(); };
            foreach(var name in new[]{"Unique","IgnoreCase","SkipBlank","Trim","Compact","RemoveEmpty","UniqueLinks"})
            {
                var toggle=Part<CheckBox>(name);
                toggle.Checked+=delegate { Refresh(); };
                toggle.Unchecked+=delegate { Refresh(); };
            }
            Click("Copy",()=>Copy(result));
            Click("Clear",()=>{ input.Clear();input.Focus(); });
            Click("UseOutput",()=>{
                input.SelectAll();
                input.SelectedText=result;
                input.Focus();
                input.CaretIndex=0;
                input.ScrollToHome();
            });
            Click("Example",()=>{
                if(input.Text.Length!=0)return;
                input.Text=mode=="links"?"项目主页 https://example.org/zero\r\n使用手册（https://example.org/docs?page=1）。\r\n备用入口 www.example.net\r\n项目主页 https://example.org/zero":
                    mode=="stats"?"零的工具箱 🐉\r\n\r\nA little time saved, every day.\r\n在本机整理文字、对照文件，也可以从屏幕提取英文。":
                    mode=="space"?"  春日的  旅行清单  \r\n \r\n相机\t\t电池\r\n  地图　 和   车票\r\n":
                    "青提\r\n草莓\r\n青提\r\n蓝莓\r\n\r\nPeach\r\npeach\r\n草莓\r\n樱桃";
                input.Focus();
            });
        }
        internal override void Enter(string id)
        {
            mode=id;
            Show("SortOptions",mode=="sort");Show("SpaceOptions",mode=="space");
            Show("LinkOptions",mode=="links");Show("StatsOptions",mode=="stats");
            Show("UseOutput",mode!="stats");
            Show("Output",mode!="stats");Show("Metrics",mode=="stats");
            Text("ResultTitle").Text=mode=="stats"?"字数统计":mode=="links"?"提取结果":"实时预览";
            Refresh();
        }
        void UpdateInput(bool empty)
        {
            Show("Placeholder",empty);
            Btn("Example").IsEnabled=empty;
            Btn("Clear").IsEnabled=!empty;
        }
        void Schedule()
        {
            debounce.Stop();
            int length=input.Text.Length;
            if(length<6000 || length>TextTools.MaxLength){Refresh();return;}
            // The preview is deferred, but the editor must protect pasted text
            // immediately, including before the next dispatcher tick.
            UpdateInput(false);
            Btn("UseOutput").IsEnabled=Btn("Copy").IsEnabled=false;
            Text("OriginalCount").Text="正在统计…";
            Text("ResultCount").Text="";
            Status("正在更新预览…");
            debounce.Start();
        }
        string Metrics(TextTools.Counts count)
        {
            var names=new[]{"Characters","NonSpace","Han","English","Lines","Bytes"};
            var labels=new[]{"字符数","不含空白","汉字","英文单词","行数","UTF-8 字节"};
            int[] values={count.Characters,count.NonSpace,count.Han,count.English,count.Lines,count.Bytes};
            var lines=new string[names.Length];
            for(int i=0;i<values.Length;i++)
            {
                var value=Text(names[i]);
                value.Text=values[i].ToString("N0");
                AutomationProperties.SetName(value,labels[i]+" "+value.Text);
                lines[i]=labels[i]+"  "+values[i];
            }
            return String.Join("\r\n",lines);
        }
        static string Describe(TextTools.Counts count)
        {
            return count.Lines.ToString("N0")+" 行   ·   "+count.Characters.ToString("N0")+" 个字符";
        }
        void Refresh()
        {
            debounce.Stop();
            string source=input.Text;
            bool empty=source.Length==0;
            UpdateInput(empty);
            if(source.Length>TextTools.MaxLength)
            {
                result="";output.Clear();
                Metrics(new TextTools.Counts());
                Btn("UseOutput").IsEnabled=Btn("Copy").IsEnabled=false;
                Text("OriginalCount").Text="原文已保留";
                Text("ResultCount").Text="超出预览上限";
                Status("请分段处理，每次最多 25 万个 UTF-16 文本单元。",true);
                return;
            }
            var count=TextTools.Count(source);
            Text("OriginalCount").Text=Describe(count);
            string summary="用作原文后可按 Ctrl + Z 撤销。";
            try
            {
                switch(mode)
                {
                    case "sort":
                        result=TextTools.Sort(source,IsOn("Unique"),IsOn("IgnoreCase"),IsOn("SkipBlank"),Part<ComboBox>("Order").SelectedIndex);
                        break;
                    case "space":
                        result=TextTools.Clean(source,IsOn("Trim"),IsOn("Compact"),IsOn("RemoveEmpty"));
                        break;
                    case "links":
                        result=TextTools.Links(source,IsOn("UniqueLinks"));
                        if(!empty && result.Length==0)summary="没有找到网页链接，请检查地址是否包含协议或 www. 前缀。";
                        break;
                    default:
                        result=Metrics(count);
                        summary="英文词内的撇号不分词。复制结果包含全部六项统计。";
                        break;
                }
                Status(summary);
            }
            catch(RegexMatchTimeoutException)
            {
                result="";
                Status("识别链接超时，请分段处理。",true);
            }
            output.Text=mode=="stats"?"":result;
            var size=TextTools.Count(output.Text);
            Text("ResultCount").Text=mode=="stats"?"":mode=="links"?size.Lines.ToString("N0")+" 条链接":Describe(size);
            Btn("Copy").IsEnabled=!empty && result.Length>0;
            Btn("UseOutput").IsEnabled=result.Length>0 && source!=result && result.Length<=TextTools.MaxLength;
        }
        public override void Dispose(){debounce.Stop();}
    }
}
