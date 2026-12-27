using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Rectangle=System.Drawing.Rectangle;

namespace Zero
{
    // Neither construction nor entering a workspace starts a capture, file read
    // or clipboard operation. Workers receive frozen images and immutable input.
    internal abstract class StudioWorkspace : EfficiencyPane,INotifyPropertyChanged
    {
        CancellationTokenSource job;
        bool disposed;
        internal override bool Busy {get{return job!=null;}}
        public bool Idle {get{return !Busy;}}
        public event PropertyChangedEventHandler PropertyChanged;

        protected StudioWorkspace(Desk owner,string resource):base(owner,resource)
        {
            View.DataContext=this;
        }
        void Changed()
        {
            var handler=PropertyChanged;
            if(handler!=null)handler(this,new PropertyChangedEventArgs("Idle"));
        }
        protected void Stop()
        {
            if(job==null)return;
            job.Cancel();
            Status("正在停止，请稍候…");
        }
        protected async void Run<T>(string notice,Func<CancellationToken,T> work,Action<T> complete)
        {
            if(Busy || disposed)return;
            var current=job=new CancellationTokenSource();
            Changed();Status(notice);
            try
            {
                T result=await Task.Run(()=>work(current.Token),current.Token);
                if(!disposed)complete(result);
            }
            catch(OperationCanceledException){if(!disposed)Status("已取消操作。");}
            catch(Exception e){if(!disposed)Status("操作未完成   ·   "+Ui.Line(e.Message),true);}
            finally
            {
                job=null;current.Dispose();
                if(!disposed)Changed();
            }
        }
        protected void Capture(Rectangle repeat,bool wait,Action<BitmapSource,Rectangle> accept)
        {
            if(Busy || disposed)return;
            BitmapSource image;
            Rectangle area;
            try
            {
                Owner.Hide();
                image=ScreenSelector.Choose(false,wait,repeat,out area);
            }
            catch(Exception e){Status("截取失败   ·   "+Ui.Line(e.Message),true);return;}
            finally { if(!disposed){Owner.Show();Owner.Activate();} }
            if(image==null){Status("已取消框选，保留原内容。");return;}
            accept(image,area);
        }
        protected void ChooseImage(Action<string> open)
        {
            var dialog=new OpenFileDialog {
                Title="选择本机图片",Filter=StudioFiles.PictureFilter,CheckFileExists=true,
                DereferenceLinks=false,RestoreDirectory=true
            };
            if(dialog.ShowDialog(Owner)==true)open(dialog.FileName);
        }
        protected void SaveImage(BitmapSource picture,string prefix)
        {
            if(picture==null)return;
            var dialog=new SaveFileDialog {
                Title="另存为新的 PNG 图片",Filter="PNG 图片|*.png",DefaultExt=".png",AddExtension=true,
                RestoreDirectory=true,DereferenceLinks=false,OverwritePrompt=false,
                FileName=prefix+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".png"
            };
            if(dialog.ShowDialog(Owner)!=true)return;
            string path=dialog.FileName;
            Run("正在保存 PNG…",token=>{StudioFiles.SavePng(picture,path);return path;},file=>Status("已保存   ·   "+file));
        }
        protected void Drop(FrameworkElement target,Action<string[]> accept,bool multiple=false)
        {
            target.AllowDrop=true;
            target.PreviewDragOver+=(sender,e)=>{
                e.Handled=true;
                e.Effects=!Busy && e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
            };
            target.PreviewDrop+=(sender,e)=>{
                e.Handled=true;
                if(Busy)return;
                var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(files==null || files.Length==0)return;
                if(!multiple && files.Length!=1){Status("请一次拖入一张图片。",true);return;}
                accept(files);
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
