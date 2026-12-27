using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Zero
{
    internal sealed class ParcelWork
    {
        internal readonly CancellationToken Token;
        readonly IProgress<string> progress;
        readonly Stopwatch watch=Stopwatch.StartNew();
        byte[] buffer;
        internal byte[] Buffer { get { return buffer??(buffer=new byte[131072]); } }
        internal ParcelWork(CancellationToken token,IProgress<string> report){Token=token;progress=report;}
        internal void Report(string message)
        {
            if(watch.ElapsedMilliseconds<150)return;
            progress.Report(message);watch.Restart();
        }
    }

    internal abstract class ParcelWorker : EfficiencyPane
    {
        CancellationTokenSource job;
        bool disposed;
        internal Func<string,string,bool> Confirm;
        internal override bool Busy { get { return job!=null; } }

        protected ParcelWorker(Desk owner,string resource) : base(owner,resource)
        {
            View.DataContext=this;
            Confirm=(title,message)=>Ui.Confirm(View,title,message);
            Click("Stop",()=>{
                if(job==null)return;
                job.Cancel();
                Btn("Stop").IsEnabled=false;
                Status("正在停止，已完成的项目会保留。");
            });
        }
        protected async void Run<T>(string label,Func<ParcelWork,T> task,Action<T> complete)
        {
            if(Busy || disposed)return;
            var mine=job=new CancellationTokenSource();
            var inputs=Part<FrameworkElement>("Inputs");
            inputs.IsEnabled=false;
            Btn("Stop").IsEnabled=true;
            Show("Stop",true);
            Status(label);
            var progress=new Progress<string>(message=>{
                if(!disposed && job==mine && !mine.IsCancellationRequested)Status(message);
            });
            try
            {
                var work=new ParcelWork(mine.Token,progress);
                T result=await Task.Run(()=>task(work),mine.Token);
                if(!disposed)complete(result);
            }
            catch(OperationCanceledException){if(!disposed)Status("已取消，未生成新的结果。");}
            catch(Exception ex){if(!disposed)Status("未完成   ·   "+Ui.Line(ex.Message),true);}
            finally
            {
                job=null;mine.Dispose();
                if(!disposed){inputs.IsEnabled=true;Show("Stop",false);}
            }
        }
        protected void DirectoryField(string name,string browse,string prompt,bool create)
        {
            var field=Field(name);
            PathHint(field,prompt);
            Click(browse,()=>{
                using(var dialog=new Forms.FolderBrowserDialog{Description=prompt,ShowNewFolderButton=create})
                {
                    if(dialog.ShowDialog()==Forms.DialogResult.OK)field.Text=dialog.SelectedPath;
                }
            });
            DropFiles(field,files=>{
                if(files.Length==1)field.Text=files[0];
                else Status("请一次拖入一个本机目录。",true);
            });
        }
        // Keep the drive and the most specific complete components. Never use
        // this caption for IO or change a path while the user is editing it.
        protected static string Caption(string path)
        {
            if(path.Length<=56 || path[1]!=':' || path[2]!='\\')return path;
            int cut=path.LastIndexOf('\\',path.Length-2);
            if(cut<=2)return path;
            for(int i=1;i<4;i++)
            {
                int parent=path.LastIndexOf('\\',cut-1);
                if(parent<=2 || path.Length-parent>42)break;
                cut=parent;
            }
            return path.Length-cut>42?path:path.Substring(0,3)+"…"+path.Substring(cut);
        }
        protected static void PathHint(TextBox field,string hint)
        {
            field.SetResourceReference(FrameworkElement.StyleProperty,"PathBox");
            Action reveal=delegate {
                field.ToolTip=field.Text.Length==0?hint:field.Text;
                string compact=Caption(field.Text);
                field.Tag=compact==field.Text?null:compact;
                if(field.IsKeyboardFocusWithin)return;
                field.CaretIndex=field.Text.Length;
                field.ScrollToHorizontalOffset(field.ExtentWidth);
            };
            field.LostKeyboardFocus+=delegate {reveal();};
            field.TextChanged+=delegate {field.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,reveal);};
            field.SizeChanged+=delegate {reveal();};
            reveal();
        }
        protected void DropFiles(FrameworkElement target,Action<string[]> accept)
        {
            target.AllowDrop=true;
            target.PreviewDragOver+=(s,e)=>{
                if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
                e.Handled=true;
                e.Effects=Busy?DragDropEffects.None:DragDropEffects.Copy;
            };
            target.PreviewDrop+=(s,e)=>{
                if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
                e.Handled=true;
                e.Effects=DragDropEffects.None;
                if(Busy)return;
                try
                {
                    var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                    if(paths==null || paths.Length==0)return;
                    accept(paths);
                    // Never let the drag source interpret queueing as a move.
                    e.Effects=DragDropEffects.Copy;
                }
                catch(Exception ex){Status("拖入失败   ·   "+Ui.Line(ex.Message),true);}
            };
        }
        public override void Dispose()
        {
            disposed=true;
            if(job!=null)job.Cancel();
            base.Dispose();
        }
    }
}
