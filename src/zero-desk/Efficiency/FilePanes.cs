using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace Zero
{
    internal abstract class FilePane : EfficiencyPane
    {
        CancellationTokenSource job;
        bool disposed;
        protected FilePane(Desk owner,string resource) : base(owner,resource) {}
        protected static void ShowFileName(TextBox field)
        {
            Action reveal=delegate {
                if(field.IsKeyboardFocusWithin)return;
                field.ToolTip=field.Text.Length==0?"填写本机路径或拖入此处":field.Text;
                field.CaretIndex=field.Text.Length;
                field.ScrollToHorizontalOffset(field.ExtentWidth);
            };
            field.LostKeyboardFocus+=delegate { reveal(); };
            Action schedule=delegate {
                if(!field.IsKeyboardFocusWithin && field.Text.Length>0)
                    field.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,reveal);
            };
            field.TextChanged+=delegate {
                if(field.Text.Length==0)field.ToolTip="填写本机路径或拖入此处";
                else schedule();
            };
            field.SizeChanged+=delegate { schedule(); };
        }
        protected void PickFile(Action<string> accept)
        {
            var dialog=new OpenFileDialog{ Title="选择本机文件",CheckFileExists=true,RestoreDirectory=true,DereferenceLinks=false };
            if(dialog.ShowDialog(Owner)==true)accept(dialog.FileName);
        }
        protected void PickDirectory(TextBox field)
        {
            using(var dialog=new Forms.FolderBrowserDialog{Description="选择本机文件夹",ShowNewFolderButton=false})
            {
                if(dialog.ShowDialog()==Forms.DialogResult.OK)field.Text=dialog.SelectedPath;
            }
        }
        protected void Drop(FrameworkElement target,Action<string> accept)
        {
            target.AllowDrop=true;
            target.PreviewDragOver+=(s,e)=>{
                if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
                e.Handled=true;e.Effects=job==null?DragDropEffects.Copy:DragDropEffects.None;
            };
            target.PreviewDrop+=(s,e)=>{
                if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
                e.Handled=true;
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(job!=null)return;
                if(paths==null || paths.Length!=1){ Status("请一次拖入一项。",true);return; }
                accept(paths[0]);
            };
        }
        protected async void Run<T>(Func<CancellationToken,IProgress<string>,T> action,Action<T> apply)
        {
            if(job!=null){job.Cancel();Status("正在取消…");return;}
            var mine=job=new CancellationTokenSource();
            var inputs=Part<FrameworkElement>("Inputs");
            var run=Btn("Run");
            var label=run.Content;
            run.Content="取消";inputs.IsEnabled=false;
            Status("正在读取本机文件…");
            var progress=new Progress<string>(message=>{
                if(job==mine && !mine.IsCancellationRequested && !disposed)Status(message);
            });
            try
            {
                var result=await Task.Run(()=>action(mine.Token,progress),mine.Token);
                mine.Token.ThrowIfCancellationRequested();
                if(!disposed)apply(result);
            }
            catch(OperationCanceledException){if(!disposed)Status("操作已取消，未生成新结果。");}
            catch(Exception error){if(!disposed)Status("未完成   ·   "+Ui.Line(error.GetBaseException().Message),true);}
            finally
            {
                if(!disposed){inputs.IsEnabled=true;run.Content=label;}
                job=null;mine.Dispose();
            }
        }
        internal override void Leave(){if(job!=null)job.Cancel();}
        public override void Dispose(){disposed=true;base.Dispose();}
    }

    internal sealed class HashPane : FilePane
    {
        readonly TextBox path,expected,actual;
        readonly ComboBox algorithm;
        internal HashPane(Desk owner) : base(owner,"Checksum")
        {
            path=Field("Path");expected=Field("Expected");actual=Field("Actual");
            ShowFileName(path);
            algorithm=Part<ComboBox>("Algorithm");
            Click("Choose",()=>PickFile(value=>path.Text=value));
            Drop(path,value=>path.Text=value);
            Click("ClearExpected",()=>expected.Clear());
            Click("Copy",()=>Copy(actual.Text));
            path.TextChanged+=delegate { Reset(); };
            algorithm.SelectionChanged+=delegate { Reset(); };
            expected.TextChanged+=delegate { Validate(); };
            Click("Run",()=>{
                actual.Clear();
                Btn("Copy").IsEnabled=false;
                Validate();
                string file=path.Text;
                int mode=algorithm.SelectedIndex;
                Run((cancel,progress)=>{
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    return FileChecks.Digest(file,mode,cancel,(done,size)=>{
                        if(watch.ElapsedMilliseconds<180)return;
                        progress.Report("已读取   "+Ui.Bytes(done)+" / "+Ui.Bytes(size));watch.Restart();
                    });
                },value=>{
                    actual.Text=value;
                    Btn("Copy").IsEnabled=true;
                    Validate();
                    Status("校验值已计算。修改预期值可直接核对，无需再次读取文件。");
                });
            });
            Reset();
        }
        void Reset()
        {
            actual.Clear();Btn("Copy").IsEnabled=false;
            Btn("Run").IsEnabled=!String.IsNullOrWhiteSpace(path.Text);
            Text("Guidance").Text=algorithm.SelectedIndex<2?"输入发布方提供的预期值，可直接核对文件内容。":
                "仅用于核对旧版清单。建议优先使用 SHA-256 或 SHA-512。";
            Validate();
            Status("拖入本机文件或填写路径，点击「计算校验值」后才会读取。");
        }
        void Validate()
        {
            string target=expected.Text.Trim();
            string tone="Quiet",message;
            if(actual.Text.Length==0)message="等待计算";
            else if(target.Length==0)message="已计算，未提供预期值";
            else if(target.Length!=actual.Text.Length || !Regex.IsMatch(target,@"\A[0-9a-fA-F]+\z"))
            {
                message="格式不符，请输入 "+actual.Text.Length+" 位十六进制字符";tone="Danger";
            }
            else if(String.Equals(target,actual.Text,StringComparison.OrdinalIgnoreCase))
            {message="校验通过，两个值一致";tone="Success";}
            else {message="校验不通过，两个值不同";tone="Danger";}
            Show("Guidance",target.Length==0 || algorithm.SelectedIndex>=2);
            Text("Verdict").Text=message;
            Text("Verdict").SetResourceReference(TextBlock.ForegroundProperty,tone);
        }
    }

    internal sealed class FolderPane : FilePane
    {
        readonly TextBox left,right,filter;
        readonly DataGrid table;
        readonly ComboBox scope;
        List<FolderResult> results;
        bool previous;
        internal FolderPane(Desk owner,Action<FolderResult> inspect) : base(owner,"Folders")
        {
            left=Field("LeftPath");right=Field("RightPath");filter=Field("NameFilter");
            ShowFileName(left);ShowFileName(right);
            table=Part<DataGrid>("Table");
            Ui.Column(table,"状态","State",92,"Note","Color");
            Ui.Column(table,"相对路径","Name",-2);
            Ui.Column(table,"左侧","Left",103);
            Ui.Column(table,"右侧","Right",103);
            Ui.Column(table,"核对依据","Note",-1.2);
            var inputs=Part<FrameworkElement>("Inputs");
            table.SelectionChanged+=delegate { UpdateActions(); };
            inputs.IsEnabledChanged+=delegate { UpdateActions(); };
            Click("Inspect",()=>{
                var row=table.SelectedItem as FolderResult;
                if(previous || row==null || !inputs.IsEnabled || row.LeftFile==null || row.RightFile==null)return;
                try { inspect(row); }
                catch(Exception e)
                {
                    if(!Ui.FileError(e))throw;
                    Status("无法作为文本打开   ·   "+Ui.Line(e.Message),true);
                }
            });
            scope=Part<ComboBox>("Scope");
            scope.SelectionChanged+=delegate { Filter(); };
            filter.TextChanged+=delegate { Filter(); };
            left.TextChanged+=delegate { Reset(); };
            right.TextChanged+=delegate { Reset(); };
            Click("ChooseLeft",()=>PickDirectory(left));Click("ChooseRight",()=>PickDirectory(right));
            Drop(left,value=>left.Text=value);Drop(right,value=>right.Text=value);
            Click("Swap",()=>{string temp=left.Text;left.Text=right.Text;right.Text=temp;});
            Click("Copy",()=>Copy(String.Join("\r\n",table.Items.Cast<FolderResult>())));
            Click("Run",()=>{
                string first=left.Text,second=right.Text;
                // Retain the last complete result for reference. A cancelled or
                // failed recheck never turns those rows back into current data.
                if(results!=null && !previous)
                {
                    previous=true;
                    UpdateListState();
                }
                Run((cancel,progress)=>new FolderCheck(cancel,progress).Compare(first,second),rows=>{
                    previous=false;results=rows;
                    Filter();
                    int same=rows.Count(r=>r.State=="相同"),uncertain=rows.Count(r=>r.State=="未核对");
                    Status("差异 "+(rows.Count-same-uncertain).ToString("N0")+" 项    ·    相同 "+same.ToString("N0")+
                        " 项    ·    未核对 "+uncertain.ToString("N0")+" 项"+(uncertain>0?"，详情见核对依据。":"。"),uncertain>0);
                });
            });
            Reset();
        }
        void Reset()
        {
            previous=false;results=null;
            Btn("Run").IsEnabled=!String.IsNullOrWhiteSpace(left.Text) && !String.IsNullOrWhiteSpace(right.Text);
            Status("递归比对相对路径。同大小文件逐一计算 SHA-256，不会同步或修改文件。");
            Filter();
        }
        void Filter()
        {
            int selected=scope.SelectedIndex;
            string query=filter.Text.Trim();
            var rows=results==null?new List<FolderResult>():results.Where(r=>{
                if(r.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0)return false;
                switch(selected)
                {
                    case 0:return r.State!="相同";
                    case 2:return r.State=="仅左侧";
                    case 3:return r.State=="仅右侧";
                    case 4:return r.State=="内容不同" || r.State=="类型不同";
                    case 5:return r.State=="未核对";
                    default:return true;
                }
            }).ToList();
            table.ItemsSource=rows;
            UpdateListState();
        }
        void UpdateActions()
        {
            bool current=!previous && results!=null && Part<FrameworkElement>("Inputs").IsEnabled;
            var row=table.SelectedItem as FolderResult;
            Btn("Inspect").IsEnabled=current && row!=null && row.LeftFile!=null && row.RightFile!=null;
            Btn("Copy").IsEnabled=current && table.Items.Count!=0;
            table.ClipboardCopyMode=current?DataGridClipboardCopyMode.ExcludeHeader:DataGridClipboardCopyMode.None;
        }
        void UpdateListState()
        {
            int count=table.Items.Count;
            var heading=Text("Count");
            heading.Text=results==null?"对比结果":(previous?"上次结果":"对比结果")+"  ·  "+count.ToString("N0")+" 项";
            heading.SetResourceReference(TextBlock.ForegroundProperty,previous?"Violet":"Ink");
            heading.ToolTip=previous?"上次完成的对比。重新对比成功后，可以复制或查看文件。":null;
            Show("Empty",count==0);
            Text("Empty").Text=results==null?"分别选择或拖入两个本机文件夹，开始对比":
                previous?"上次结果中没有符合条件的项目":
                results.Count==0?"两个目录中都没有可比对的文件":
                scope.SelectedIndex==0 && filter.Text.Trim().Length==0?"已核对的文件内容相同":"当前筛选条件下没有结果";
            UpdateActions();
        }
    }
}
