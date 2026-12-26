using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Zero
{
    // Columns are virtualized; regenerate the small highlight when a cell is recycled.
    internal sealed class DifferenceColumn : DataGridColumn
    {
        readonly bool left;
        internal DifferenceColumn(bool isLeft)
        {
            left=isLeft;Header=left?"左侧原文":"右侧文本";Width=new DataGridLength(1,DataGridLengthUnitType.Star);
        }
        protected override FrameworkElement GenerateElement(DataGridCell cell,object item)
        {
            var label=new TextBlock{TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
            label.DataContextChanged+=(s,e)=>Paint(label,e.NewValue as DiffRow);
            Paint(label,item as DiffRow);
            return label;
        }
        protected override FrameworkElement GenerateEditingElement(DataGridCell cell,object item){return GenerateElement(cell,item);}
        void Paint(TextBlock label,DiffRow row)
        {
            label.Inlines.Clear();
            label.ToolTip=null;
            if(row==null)return;
            string text=left?row.Left:row.Right,other=left?row.Right:row.Left;
            label.ToolTip=text;
            if(row.State=="相同" || text.Length==0){label.Text=text;return;}
            int head=0,tail=0,limit=Math.Min(text.Length,other.Length);
            while(head<limit && text[head]==other[head])head++;
            if(head>0 && Char.IsHighSurrogate(text[head-1]))head--;
            while(tail<limit-head && text[text.Length-1-tail]==other[other.Length-1-tail])tail++;
            if(tail>0 && Char.IsLowSurrogate(text[text.Length-tail]))tail--;
            if(head>0)label.Inlines.Add(new Run(text.Substring(0,head)));
            if(head+tail<text.Length)
            {
                var mark=new Run(text.Substring(head,text.Length-head-tail));
                mark.SetResourceReference(TextElement.BackgroundProperty,left?"WarnBg":"MintFill");
                mark.SetResourceReference(TextElement.ForegroundProperty,left?"Danger":"Success");
                label.Inlines.Add(mark);
            }
            if(tail>0)label.Inlines.Add(new Run(text.Substring(text.Length-tail)));
        }
    }

    internal sealed class DiffPane : FilePane
    {
        readonly TextBox left,right;
        readonly DataGrid table;
        List<DiffRow> rows;
        internal DiffPane(Desk owner) : base(owner,"Difference")
        {
            left=Field("LeftText");right=Field("RightText");table=Part<DataGrid>("Table");
            Ui.Column(table,"状态","State",73,"State","Color");
            Ui.Column(table,"行","LeftNumber",65);
            table.Columns.Add(new DifferenceColumn(true));
            Ui.Column(table,"行","RightNumber",65);
            table.Columns.Add(new DifferenceColumn(false));
            Wire(left,"OpenLeft");Wire(right,"OpenRight");
            foreach(var id in new[]{"Trim","IgnoreCase","Differences"})
            {
                var toggle=Part<CheckBox>(id);
                RoutedEventHandler changed=delegate {
                    if(toggle.Name=="Differences")Filter();
                    else Invalidate();
                };
                toggle.Checked+=changed;toggle.Unchecked+=changed;
            }
            Click("Clear",()=>{left.Clear();right.Clear();left.Focus();});
            Click("Previous",()=>Jump(-1));Click("Next",()=>Jump(1));
            Click("Compare",Compare);
            Click("Copy",()=>Copy(String.Join("\r\n",rows.Where(r=>r.State!="相同"))));
            Click("Example",()=>{
                left.Text="项目清单\r\n01  草稿.md\r\n02  cover-old.png\r\n03  notes.txt\r\n04  readme.md\r\n05  旧版说明";
                right.Text="项目清单\r\n00  参考资料\r\n01  草稿.md\r\n02  cover.png\r\n03  notes.txt\r\n04  readme.md";
                Compare();
            });
            table.SelectionChanged+=delegate { Locate(); };
            // A comparison opened from a folder row can finish before either
            // editor is attached to the visual tree. LineCount is then -1.
            View.Loaded+=delegate { Locate(); };
            Invalidate();
        }
        internal bool LoadPair(FolderResult row)
        {
            if((left.Text.Length!=0 || right.Text.Length!=0) &&
                !Ui.Confirm(Owner,"对照文本","打开“"+row.Name+"”将替换两侧的编辑内容。确定继续吗？"))return false;
            // Load both files before changing either editor. A failed read keeps the prior draft.
            string a=FileChecks.ReadText(row.LeftFile);
            string b=FileChecks.ReadText(row.RightFile);
            left.Text=a;right.Text=b;
            left.ScrollToHome();right.ScrollToHome();
            Compare();
            if(rows!=null)Status("当前对照   ·   "+row.Name+"   ·   读取的是两边文件的最新内容。");
            return true;
        }
        void Locate()
        {
            var row=table.SelectedItem as DiffRow;
            if(row==null || !View.IsLoaded)return;
            SelectLine(left,row.A);SelectLine(right,row.B);
        }
        static void SelectLine(TextBox field,int index)
        {
            if(index<0 || index>=field.LineCount){field.Select(0,0);return;}
            int start=field.GetCharacterIndexFromLineIndex(index);
            if(start<0)return;
            field.Select(start,field.GetLineText(index).TrimEnd('\r','\n','\u2028','\u2029').Length);
            field.ScrollToLine(index);
        }
        void Wire(TextBox field,string name)
        {
            field.TextChanged+=delegate { Invalidate(); };
            Action<string> load=path=>{
                try
                {
                    string text=FileChecks.ReadText(path);
                    if(field.Text.Length!=0 && !Ui.Confirm(View,"载入文本","将替换这一侧的编辑内容。确定继续吗？"))return;
                    field.Text=text;field.ScrollToHome();
                    Status("已载入 "+System.IO.Path.GetFileName(path)+"，点击「开始对照」查看差异。");
                }
                catch(Exception error){Status("未能载入   ·   "+Ui.Line(error.Message),true);}
            };
            Click(name,()=>PickFile(load));
            Drop(field,load);
        }
        void Invalidate()
        {
            rows=null;
            table.ItemsSource=null;
            bool empty=left.Text.Length==0 && right.Text.Length==0;
            Btn("Example").IsEnabled=empty;
            Btn("Compare").IsEnabled=Btn("Clear").IsEnabled=!empty;
            Btn("Next").IsEnabled=Btn("Previous").IsEnabled=Btn("Copy").IsEnabled=false;
            Text("Summary").Text="行差异";
            Show("Empty",true);
            Text("Empty").Text=empty?"可粘贴文字、拖入文本文件或填入示例":"内容或选项已变更，开始对照后显示结果";
            Status("按行对齐，统一换行符。点击结果定位原文，悬停可查看完整内容。");
        }
        void Compare()
        {
            try
            {
                rows=LineDiff.Compare(left.Text,right.Text,IsOn("Trim"),IsOn("IgnoreCase"));
                int added=rows.Count(r=>r.State=="新增"),deleted=rows.Count(r=>r.State=="删除"),changed=rows.Count(r=>r.State=="修改");
                int count=added+deleted+changed;
                Text("Summary").Text=count==0?"两侧相同":"新增 "+added+"    删除 "+deleted+"    修改 "+changed;
                Btn("Next").IsEnabled=Btn("Previous").IsEnabled=Btn("Copy").IsEnabled=count!=0;
                Filter();
                Status(count==0?"在当前选项下，两侧文本相同。":"点击行定位原文。复制差异会包含状态、两边行号和内容。");
            }
            catch(Exception error){Invalidate();Status(Ui.Line(error.Message),true);}
        }
        void Filter()
        {
            if(rows==null)return;
            var selected=table.SelectedItem as DiffRow;
            table.ItemsSource=IsOn("Differences")?rows.Where(r=>r.State!="相同").ToList():rows;
            Show("Empty",table.Items.Count==0);
            Text("Empty").Text="没有差异行";
            if(!Btn("Next").IsEnabled)return;
            // Filtering changes row indexes. Keep the same change when possible.
            if(selected!=null && selected.State!="相同" && table.Items.Contains(selected))Reveal(selected);
            else Jump(1);
        }
        void Reveal(DiffRow row)
        {
            if(table.SelectedItem==row)Locate();
            else table.SelectedItem=row;
            table.ScrollIntoView(row);
        }
        void Jump(int direction)
        {
            int n=table.SelectedIndex;
            int length=table.Items.Count;
            // A cleared selection has index -1. Start just outside the first
            // or last row, so the remainder can never be negative.
            if(n<0)n=direction>0?length-1:0;
            for(int i=0;i<length;i++)
            {
                n=(n+direction+length)%length;
                var row=(DiffRow)table.Items[n];
                if(row.State=="相同")continue;
                Reveal(row);
                break;
            }
        }
    }
}
