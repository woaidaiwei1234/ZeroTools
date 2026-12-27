using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace Zero
{
    internal sealed class ManagedWindowPane : EfficiencyPane
    {
        readonly Func<List<ManagedWindowTarget>> read;
        readonly ManagedWindowSession session=new ManagedWindowSession();
        readonly DataGrid table;
        readonly Slider slider;
        List<ManagedWindowTarget> windows;
        ManagedWindowTarget Selected {get {return table.SelectedItem as ManagedWindowTarget;}}

        internal ManagedWindowPane(Desk owner) : this(owner,ManagedWindowTarget.Enumerate) {}
        internal ManagedWindowPane(Desk owner,Func<List<ManagedWindowTarget>> read) : base(owner,"ManagedWindow")
        {
            this.read=read;
            table=Part<DataGrid>("Windows");
            slider=Part<Slider>("Opacity");
            Ui.Column(table,"应用","App",-1);
            Ui.Column(table,"窗口标题","Title",-2);
            Ui.Column(table,"状态","PinLabel",100);
            table.SelectionChanged+=delegate {Selection();};
            Field("Query").TextChanged+=delegate {Filter();};
            slider.ValueChanged+=delegate {Percent();};
            Click("Refresh",Refresh);
            Click("Pin",()=>Adjust(x=>session.Pin(x,!x.Pinned),"置顶状态已更新。"));
            Click("Left",()=>Adjust(x=>session.Snap(x,false),"已请求移到左半屏。"));
            Click("Right",()=>Adjust(x=>session.Snap(x,true),"已请求移到右半屏。"));
            Click("Restore",()=>Adjust(session.Restore,"已恢复本次调整前的状态。"));
            Click("Apply",()=>Adjust(x=>session.Fade(x,(int)slider.Value),"已应用不透明度。"));
            Filter();
            Status(Guide);
        }
        const string Guide="只对手动选中的窗口生效。退出工具箱时会尝试恢复本次调整。";
        void Refresh()
        {
            try
            {
                windows=read();
                Filter();
                Status("选择一个窗口再调整。最小化、系统及受保护窗口可能不会列出。");
            }
            catch(Exception ex)
            {
                if(!Ui.FileError(ex) && !(ex is InvalidOperationException))throw;
                windows=null;
                Filter();
                Status("无法刷新窗口。"+Ui.Line(ex.Message),true);
            }
        }
        void Filter()
        {
            string text=Field("Query").Text.Trim();
            Show("Hint",Field("Query").Text.Length==0);
            table.SelectedItem=null;
            table.ItemsSource=windows==null?null:windows.Where(x=>(x.App+" "+x.Title).IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0).ToList();
            int rows=table.Items.Count;
            Show("Windows",rows!=0);Show("Empty",rows==0);
            Text("Count").Text=windows==null?"":rows+" 个窗口";
            Text("EmptyTitle").Text=windows==null?"点击刷新，查看可用窗口":"没有匹配的窗口";
            Text("EmptyHint").Text=windows==null?"只读取当前可见窗口的应用名和标题，不保存列表。":"请检查筛选词，或将目标窗口还原后重新刷新。";
            Selection();
        }
        void Percent(){Text("Percent").Text=Math.Round(slider.Value)+"%";}
        void Selection()
        {
            var target=Selected;
            bool active=target!=null && target.Alive;
            Btn("Pin").IsEnabled=Btn("Left").IsEnabled=Btn("Right").IsEnabled=active;
            Btn("Pin").Content=active && target.Pinned?"取消置顶":"置顶";
            Btn("Restore").IsEnabled=active && session.CanRestore(target);
            int value=active?target.Opacity:100;
            slider.Value=Math.Max(30,value);
            slider.IsEnabled=Btn("Apply").IsEnabled=active && value>=0;
            if(value<0)Text("Percent").Text="—";
            else Percent();
        }
        void Adjust(Action<ManagedWindowTarget> action,string message)
        {
            var target=Selected;
            if(target==null)return;
            try
            {
                action(target);
                Status(message+(session.CanRestore(target)?"  退出时将尝试恢复。":""));
                table.Items.Refresh();
            }
            catch(InvalidOperationException ex){Status(ex.Message,true);}
            Selection();
        }
        internal override void Leave()
        {
            windows=null;
            Field("Query").Clear();
            Filter();
            Status(Guide);
        }
        public override void Dispose(){session.Dispose();base.Dispose();}
    }
}
