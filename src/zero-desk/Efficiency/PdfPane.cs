using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace Zero
{
    internal sealed class PdfPane : StudioWorkspace
    {
        readonly ObservableCollection<PdfInput> documents=new ObservableCollection<PdfInput>();
        readonly ObservableCollection<PdfInput> pictures=new ObservableCollection<PdfInput>();
        readonly DataGrid table;
        readonly Button[] modes;
        PdfTask mode;
        bool Pictures {get{return mode==PdfTask.Images;}}
        bool Single {get{return mode==PdfTask.Split || mode==PdfTask.Extract;}}
        ObservableCollection<PdfInput> Queue {get{return Pictures?pictures:documents;}}

        internal PdfPane(Desk owner):base(owner,"Pdf")
        {
            table=Part<DataGrid>("Table");
            Ui.Column(table,"文件名","Name",-1,"Path");
            Ui.Column(table,"页数","Detail",112);
            Ui.Column(table,"大小","Size",98);
            modes=new[]{Btn("Merge"),Btn("Split"),Btn("Extract"),Btn("Images")};
            for(int i=0;i<modes.Length;i++)
            {
                var choice=(PdfTask)i;
                modes[i].Click+=delegate { Select(choice); };
            }
            table.SelectionChanged+=delegate { Refresh(); };
            Field("Pages").TextChanged+=delegate { Refresh(); };
            Click("Up",()=>Move(-1));
            Click("Down",()=>Move(1));
            Click("Clear",()=>{
                Queue.Clear();Refresh();
                Status("已清空当前列表，原件仍在原位置。");
            });
            Click("Remove",()=>{
                int index=table.SelectedIndex;
                if(index<0)return;
                Queue.RemoveAt(index);
                table.SelectedIndex=Math.Min(index,Queue.Count-1);
                Refresh();Status("已从列表移除，原文件未改动。");
            });
            Click("Add",Choose);
            Click("Export",ChooseTarget);
            Click("Stop",Stop);
            Drop(Part<Border>("DropZone"),Add,true);
            Select(PdfTask.Merge);
        }
        void Select(PdfTask next)
        {
            mode=next;
            Ui.SelectTab(modes[(int)mode],modes);
            if(table.ItemsSource!=Queue)table.ItemsSource=Queue;
            if(table.SelectedIndex<0 && Queue.Count>0)table.SelectedIndex=0;
            table.Columns[1].Header=Pictures?"尺寸":"页数";
            Btn("Add").Content=Pictures?"添加图片":"添加 PDF";
            Text("DropHint").Text=Pictures?"拖入本机图片":"拖入本机 PDF";
            Text("DropNote").Text=Pictures?"每张图片生成一页":"也可以点击上方添加文件";
            Text("Action").Text=mode==PdfTask.Split?"按页拆分":mode==PdfTask.Extract?"按页码提取":Pictures?"图片转 PDF":"合并为一份 PDF";
            Text("Help").Text=mode==PdfTask.Split?"选中左侧一份 PDF。每页单独保存，文件名按原页码编号。":
                mode==PdfTask.Extract?"选中一份 PDF，按输入顺序提取页面。":
                Pictures?"每张图片占一页 A4 纸，按图片方向横排或竖排，保持原始比例。":
                "添加两份或更多 PDF。选中条目后用上移、下移调整合并顺序。";
            Btn("Export").Content=mode==PdfTask.Split?"选择目录并拆分":mode==PdfTask.Extract?"提取并另存":Pictures?"生成 PDF":"合并并另存";
            Show("Range",mode==PdfTask.Extract);
            Refresh();
            Status(Pictures?"仅读取所选本机图片的第一帧。原图不会修改。":
                "仅处理未加密的本机 PDF。原件不会修改，书签、签名和交互表单可能无法保留。");
        }
        void Refresh()
        {
            var selected=table.SelectedItem as PdfInput;
            int count=Queue.Count;
            Text("Count").Text=count+(Pictures?" 张图片":" 份 PDF")+"   ·   "+Queue.Sum(f=>f.Pages)+" 页";
            Show("Empty",count==0);
            Btn("Clear").IsEnabled=count>0;
            Btn("Remove").IsEnabled=selected!=null;
            Btn("Up").IsEnabled=table.SelectedIndex>0;
            Btn("Down").IsEnabled=selected!=null && table.SelectedIndex<count-1;
            Btn("Add").IsEnabled=count<PdfKit.MaxItems;
            bool enabled=Single?selected!=null:count>=(Pictures?1:2);
            var summary=Text("Summary");
            summary.Text=Single?(selected==null?"请在左侧选择 PDF":selected.Name+"   ·   "+selected.Pages+" 页"):
                count==0?"等待添加文件":"将生成 "+Queue.Sum(f=>f.Pages)+" 页";
            if(mode==PdfTask.Extract && selected!=null)
            {
                try
                {
                    int pages=PdfKit.Pages(Field("Pages").Text,selected.Pages).Length;
                    summary.Text="共 "+selected.Pages+" 页   ·   将提取 "+pages+" 页";
                }
                catch(ArgumentException e){summary.Text=e.Message;enabled=false;}
            }
            summary.ToolTip=summary.Text;
            summary.SetResourceReference(TextBlock.ForegroundProperty,
                mode==PdfTask.Extract && selected!=null && !enabled && Field("Pages").Text.Length>0?"Danger":"Quiet");
            Btn("Export").IsEnabled=enabled;
        }
        void Move(int distance)
        {
            int index=table.SelectedIndex;
            if(index<0 || index+distance<0 || index+distance>=Queue.Count)return;
            Queue.Move(index,index+distance);
            table.SelectedIndex=index+distance;
            table.ScrollIntoView(table.SelectedItem);
            Refresh();
            Status("已更新顺序，导出时从上到下排列。");
        }
        void Choose()
        {
            var dialog=new OpenFileDialog {
                Title=Pictures?"选择本机图片":"选择本机 PDF",Filter=Pictures?StudioFiles.PictureFilter:"PDF 文件|*.pdf",
                Multiselect=true,CheckFileExists=true,DereferenceLinks=false,RestoreDirectory=true
            };
            if(dialog.ShowDialog(Owner)==true)Add(dialog.FileNames);
        }
        internal void Add(string[] files)
        {
            if(files.Length>PdfKit.MaxItems){Status("每批最多添加 100 个文件。",true);return;}
            bool images=Pictures;
            var current=Queue.ToArray();
            Run("正在本机检查所选文件…",token=>{
                var paths=new HashSet<string>(current.Select(f=>f.Path),StringComparer.OrdinalIgnoreCase);
                var additions=new List<PdfInput>();
                foreach(string file in files)
                {
                    token.ThrowIfCancellationRequested();
                    string full=FileChecks.FilePath(file);
                    if(!paths.Add(full))continue;
                    try {additions.Add(PdfKit.Inspect(full,images));}
                    catch(Exception e){throw new IOException("本批未添加。"+Path.GetFileName(full)+"   ·   "+Ui.Line(e.Message),e);}
                    PdfKit.Validate(current.Concat(additions).ToArray(),images);
                }
                token.ThrowIfCancellationRequested();
                return additions;
            },additions=>{
                foreach(var item in additions)Queue.Add(item);
                if(additions.Count>0)table.SelectedItem=additions[0];
                if(table.SelectedItem!=null)table.ScrollIntoView(table.SelectedItem);
                Refresh();
                int skipped=files.Length-additions.Count;
                Status("已添加 "+additions.Count+" 个文件。"+(skipped>0?"已跳过 "+skipped+" 个重复项。":""));
            });
        }
        void ChooseTarget()
        {
            if(mode==PdfTask.Split)
            {
                using(var dialog=new Forms.FolderBrowserDialog {Description="选择保存拆分页的本机目录，遇到重名不会覆盖",ShowNewFolderButton=true})
                    if(dialog.ShowDialog()==Forms.DialogResult.OK)Export(dialog.SelectedPath);
                return;
            }
            var target=new SaveFileDialog {
                Title="另存为新的 PDF 文件",Filter="PDF 文件|*.pdf",DefaultExt=".pdf",AddExtension=true,
                RestoreDirectory=true,DereferenceLinks=false,OverwritePrompt=false,
                FileName=(Pictures?"图片":Single?"提取":"合并")+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".pdf"
            };
            if(target.ShowDialog(Owner)==true)Export(target.FileName);
        }
        internal void Export(string destination)
        {
            var inputs=Single?new[]{(PdfInput)table.SelectedItem}:Queue.ToArray();
            string ranges=Field("Pages").Text;
            PdfTask task=mode;
            Run("正在处理 PDF，共 "+inputs.Length+" 个源文件…",
                token=>PdfKit.Export(inputs,task,ranges,destination,token),
                count=>Status("已导出 "+count+" 页   ·   "+destination));
        }
    }
}
