using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Zero
{
    internal sealed class ClipboardPane : EfficiencyPane
    {
        readonly ClipHistory history=new ClipHistory();
        readonly IClipboardSession session;
        readonly ListBox rows;
        bool listening;
        ClipEntry Current { get { return rows.SelectedItem as ClipEntry; } }

        internal ClipboardPane(Desk owner):this(owner,new ClipboardSession(owner)){}
        internal ClipboardPane(Desk owner,IClipboardSession clipboard):base(owner,"ClipboardHistory")
        {
            session=clipboard;rows=Part<ListBox>("Rows");
            rows.SelectionChanged+=delegate {Preview();};
            Field("Find").TextChanged+=delegate {Refresh(Current);};
            Click("Listen",Toggle);
            Click("Clear",delegate {
                if(Ui.Confirm(View,"清空历史","确定清空本次记录和置顶项吗？不会清除系统剪贴板。"))
                {Clear();Status("已清空本次历史，监听仍在继续。");}
            });
            Click("Pin",delegate {
                var item=Current;
                if(item!=null){item.Pinned=!item.Pinned;Refresh(item);}
            });
            Click("Forget",delegate {
                history.Forget(Current);Refresh(null);Status("已从本次记录移除，系统剪贴板未改变。");
            });
            Click("Copy",()=>CopyItem(false));
            Click("CopyPaths",()=>CopyItem(true));
            State();
        }
        void Toggle()
        {
            if(listening){Stop();return;}
            try
            {
                session.Start(Receive,message=>Status(message,true));
                listening=true;
                State();
            }
            catch(Exception ex)
            {
                if(!Ui.FileError(ex) && !(ex is InvalidOperationException))throw;
                Status(Ui.Line(ex.Message),true);
            }
        }
        void State()
        {
            Owner.Part<Button>("ClipActive").Visibility=listening?Visibility.Visible:Visibility.Collapsed;
            Owner.UpdateActivity();
            Btn("Listen").Content=listening?"关闭并清空":"开启记录";
            Text("Heading").Text=listening?"正在记录新复制的内容":"剪贴板历史已关闭";
            Field("Find").IsEnabled=listening;
            Refresh(null);
            Status(listening?"最多保留 60 条、96 MiB。跳过应用标为私密的内容。":"默认关闭。开启后只收集新复制的内容。");
        }
        void Stop()
        {
            if(!listening)return;
            listening=false;
            session.Stop();
            Clear();
            State();
        }
        void Receive(ClipEntry item)
        {
            if(!listening)return;
            try
            {
                history.Insert(item);
                Refresh(Current??item);
                Status("已记录新的"+item.Kind+"。关闭记录或退出后清空。");
            }
            catch(Exception ex){if(!Ui.FileError(ex))throw;Status(Ui.Line(ex.Message),true);}
        }
        internal void Clear()
        {
            if(listening)session.DiscardPending();
            history.Clear();
            Field("Find").Clear();
            Refresh(null);
        }
        void Refresh(ClipEntry select)
        {
            string query=Field("Find").Text.Trim();
            Show("FindHint",Field("Find").Text=="");
            var items=history.Entries.Where(x=>query=="" || x.Kind.Contains(query) ||
                x.Content.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
            rows.ItemsSource=items;
            rows.SelectedItem=items.Contains(select)?select:items.FirstOrDefault();
            Show("Empty",items.Length==0);
            Text("Empty").Text=query!=""?"没有匹配的记录":listening?"等待下一次复制":"暂无记录";
            Btn("Clear").IsEnabled=history.Entries.Any();
            Text("Count").Text=history.Entries.Count()+" / 60 条  ·  "+(history.Used/1048576.0).ToString("0.0")+" MiB";
            Preview();
        }
        void Preview()
        {
            var item=Current;
            bool selected=item!=null;
            Show("Kind",selected);Show("Actions",selected);
            Show("Picture",selected && item.Image!=null);
            Show("Value",selected && item.Image==null);
            Show("Hint",!selected);
            Text("Hint").Text=listening?"复制文字、图片或文件后，可在这里查看、置顶或再次复制。":
                "开启后会记录新复制的文字、图片和文件路径。不会读取之前的内容，也不会写入磁盘。";
            Text("Kind").Text=selected?item.Kind+"预览":"";
            string text=selected && item.Image==null?item.Content:"";
            if(text.Length>8192)
            {
                text=text.Substring(0,Char.IsHighSurrogate(text[8191])?8191:8192)+"…";
                Text("Kind").Text+="  ·  已折叠，复制保留全文";
            }
            Field("Value").Text=text;
            Part<Image>("Picture").Source=selected?item.Image:null;
            Btn("Pin").Content=selected && item.Pinned?"取消置顶":"置顶";
            Btn("Copy").Content=selected && item.Paths!=null?"复制文件":"复制回来";
            Show("CopyPaths",selected && item.Paths!=null);
        }
        void CopyItem(bool pathsOnly)
        {
            var item=Current;
            if(!listening || item==null)return;
            try
            {
                session.Copy(pathsOnly?ClipEntry.Plain(item.Content):item);
                Status("已复制到系统剪贴板。");
            }
            catch(Exception ex)
            {
                if(!(ex is ExternalException) && !Ui.FileError(ex) && !(ex is InvalidOperationException))throw;
                Status("未能复制，请检查内容或稍后再试。",true);
            }
        }
        public override void Dispose(){Stop();}
    }
}
