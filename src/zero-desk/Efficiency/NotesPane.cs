using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Zero
{
    internal sealed class NotesPane : EfficiencyPane
    {
        readonly string profile;
        NoteLibrary notes,schedule;
        readonly List<DeskNote> alerts=new List<DeskNote>();
        readonly ListBox rows;
        readonly ComboBox kind;
        readonly DispatcherTimer clock=new DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};
        readonly Dictionary<string,NoteFloat> pins=new Dictionary<string,NoteFloat>();
        NoteFloat alarm;
        string editing;
        bool changing,available,disposed;
        int filter;
        const string Info="便签保存在本机。提醒仅在工具箱运行时显示，退出会关闭浮窗。";
        internal bool Running { get { return clock.IsEnabled; } }
        internal Window Floating { get { return pins.Values.FirstOrDefault(); } }
        internal int AlertCount {get{return alerts.Count;}}
        internal string AlertId {get{return alerts.Count==0?null:alerts[0].Id;}}
        DeskNote Current { get { return notes.Items.FirstOrDefault(n=>n.Id==editing); } }
        internal bool Dirty
        {
            get
            {
                var note=Current;
                return available && (Field("Body").Text.Trim()!=(note==null?"":note.Body) ||
                    kind.SelectedIndex!=(note!=null && note.DueUtc!=0?2:0) ||
                    (kind.SelectedIndex==2 && note!=null && Field("Timing").Text!=note.LocalTime));
            }
        }

        internal NotesPane(Desk owner,string root) : base(owner,"Notes")
        {
            profile=root;
            schedule=notes=new NoteLibrary(root);
            kind=Part<ComboBox>("Kind");
            rows=Part<ListBox>("Rows");
            Click("New",delegate {if(AllowSwitch()){Select(null);Status(Info);Field("Body").Focus();}});
            Click("Reload",delegate {if(AllowSwitch())Reload();});
            Click("All",()=>Filter(0,true));Click("OpenOnly",()=>Filter(1,true));Click("Completed",()=>Filter(2,true));
            Click("Pin",ToggleFloat);
            Click("Save",Save);
            Click("ToggleDone",()=>ToggleDone(editing));
            Click("Remove",delegate {
                if(Current==null || !Ui.Confirm(View,"删除便签","确定从本机删除“"+ShortTitle(Current)+"”和对应的提醒吗？"))return;
                Change(delegate {notes.Remove(editing);editing=null;},"已删除便签。");
            });
            Field("Find").TextChanged+=delegate {if(!changing)Filter(filter,true);};
            Field("Body").TextChanged+=delegate {Show("BodyHint",Field("Body").Text.Length==0);};
            kind.SelectionChanged+=delegate {if(!changing)Timing(true);};
            rows.SelectionChanged+=delegate {
                var note=rows.SelectedItem as DeskNote;
                if(!changing && note!=null && editing!=note.Id)
                {
                    if(AllowSwitch())Select(note);
                    else {changing=true;rows.SelectedItem=Current;changing=false;}
                }
            };
            rows.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,e)=>{
                var mark=e.OriginalSource as Button;
                if(mark!=null && mark.Tag is string)ToggleDone((string)mark.Tag);
            }));
            clock.Tick+=delegate { CheckDue(DateTime.UtcNow); };
            Reload();
        }
        bool AllowSwitch(){return !Dirty || Ui.Confirm(View,"尚未保存","当前便签有未保存的修改。放弃这些修改吗？");}
        static string ShortTitle(DeskNote note)
        {
            string title=note.Title;
            return title.Length>46?title.Substring(0,46)+"…":title;
        }
        void Reload()
        {
            clock.Stop();
            try
            {
                notes.Load();
                schedule=notes;
                available=true;
                editing=notes.Items.Any(n=>n.Id==editing)?editing:notes.Items.Select(n=>n.Id).FirstOrDefault();
                Status(Info);
            }
            catch(Exception ex)
            {
                if(!Ui.FileError(ex))throw;
                editing=null;
                available=false;
                Status("无法载入便签，已保留原文件。"+Ui.Line(ex.Message),true);
            }
            Part<Grid>("Editor").IsEnabled=Btn("New").IsEnabled=available;
            Filter(filter);
            Select(Current);
            UpdatePins();
            Schedule();
        }
        void Filter(int index,bool align=false)
        {
            filter=index;
            Ui.SelectTab(Btn(index==0?"All":index==1?"OpenOnly":"Completed"),Btn("All"),Btn("OpenOnly"),Btn("Completed"));
            changing=true;
            string search=Field("Find").Text.Trim();
            Show("FindHint",Field("Find").Text.Length==0);
            var result=notes.Items.Where(n=>(index==0 || n.Done==(index==2)) &&
                n.Body.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0).OrderBy(n=>n.Done).ToList();
            rows.ItemsSource=result;
            if(result.Contains(Current))rows.SelectedItem=Current;
            Show("Empty",result.Count==0);
            Text("EmptyLabel").Text=notes.Items.Any()?"没有匹配的便签":"还没有便签";
            Text("Count").Text=result.Count+" / "+notes.Items.Count()+" 条";
            changing=false;
            if(align && !result.Contains(Current))
            {
                if(!Dirty)Select(result.FirstOrDefault());
                else Text("Heading").Text="草稿 · 不在当前结果中";
            }
            else if(align && Dirty)Text("Heading").Text="编辑便签 · 未保存";
        }
        void Select(DeskNote item)
        {
            changing=true;
            editing=item==null?null:item.Id;
            rows.SelectedItem=rows.Items.Contains(item)?item:null;
            if(rows.SelectedItem!=null)rows.ScrollIntoView(item);
            Field("Body").Text=item==null?"":item.Body;
            Show("BodyHint",Field("Body").Text.Length==0);
            kind.SelectedIndex=item!=null && item.DueUtc>0?2:0;
            Field("Timing").Text=item==null?"":item.LocalTime;
            Text("Heading").Text=item==null?"新便签":item.Done?"已完成":"编辑便签";
            Btn("ToggleDone").Content=item!=null && item.Done?"恢复待办":"标为完成";
            Btn("ToggleDone").IsEnabled=Btn("Remove").IsEnabled=Btn("Pin").IsEnabled=item!=null;
            Btn("Pin").Content=item!=null && pins.ContainsKey(item.Id)?"取消钉住":"钉在桌面";
            Timing(false);
            changing=false;
        }
        void Timing(bool reset)
        {
            int selected=kind.SelectedIndex;
            Show("Timing",selected>0);Show("TimeHelp",selected==0);Show("Unit",selected==1);
            if(reset)Field("Timing").Text=selected==0?"":selected==1?"25":DateTime.Now.AddHours(1).ToString("yyyy-MM-dd HH:mm");
            var note=Current;
            Text("TimingHint").Text=note!=null && note.Done?"已完成的便签不会提醒。":
                selected==0?"点击保存后生效。":selected==1?"从保存时开始计时。":
                !reset && note!=null && note.DueUtc>0?note.State:"按本地时间提醒，格式为 yyyy-MM-dd HH:mm。";
        }
        void Save()
        {
            Change(delegate {
                var item=Current;
                string text=Field("Timing").Text;
                long due=kind.SelectedIndex==2 && item!=null && item.DueUtc>0 && text==item.LocalTime?
                    item.DueUtc:NoteLibrary.When(kind.SelectedIndex,text,DateTime.UtcNow);
                editing=notes.Save(editing,Field("Body").Text,due);
                changing=true;Field("Find").Clear();changing=false;
                filter=0;
            },"已保存在本机。退出工具箱后不再提醒。");
        }
        void ToggleDone(string id)
        {
            var item=notes.Items.FirstOrDefault(n=>n.Id==id);
            if(item==null || !AllowSwitch())return;
            Change(delegate {notes.Complete(id,!item.Done);editing=id;},item.Done?"已恢复待办。":"已标记为完成。");
        }
        void Change(Action action,string message)
        {
            try
            {
                action();
                Filter(filter);
                Select(Current);
                UpdatePins();
                Schedule();
                Status(message);
            }
            catch(Exception ex){if(!Ui.FileError(ex))throw;Status(Ui.Line(ex.Message),true);}
        }
        bool Reveal(string id)
        {
            if(disposed)return false;
            var hub=Owner.Pages.OfType<EfficiencyPage>().Single();
            if(Owner.Current.Writing)return false;
            hub.OpenById("notes");
            if(Owner.Current!=hub || !AllowSwitch())return false;
            if(schedule!=notes)Reload();
            var desired=notes.Items.FirstOrDefault(n=>n.Id==id);
            if(desired==null)return false;
            changing=true;Field("Find").Clear();changing=false;
            Filter(0);Select(desired);
            Field("Body").Focus();
            return true;
        }
        void ToggleFloat()
        {
            var item=Current;
            if(item==null)return;
            if(pins.ContainsKey(editing)){pins[editing].Close();return;}
            if(Dirty){Status("请先保存修改，再钉到桌面。",true);return;}
            if(pins.Count>=12){Status("最多同时钉住 12 条便签。",true);return;}
            var window=new NoteFloat(Owner.Testing,pins.Count,false,()=>Reveal(item.Id));
            pins.Add(item.Id,window);
            window.Closed+=delegate {
                pins.Remove(item.Id);
                if(editing==item.Id)Btn("Pin").Content="钉在桌面";
            };
            window.Display(item.State,item.Body);
            window.Show();
            Btn("Pin").Content="取消钉住";
        }
        void UpdatePins()
        {
            foreach(var pair in pins.ToArray())
            {
                var item=notes.Items.FirstOrDefault(n=>n.Id==pair.Key);
                if(item==null)pair.Value.Close();
                else pair.Value.Display(item.State,item.Body);
            }
        }
        void Schedule()
        {
            clock.Interval=TimeSpan.FromSeconds(1);
            clock.IsEnabled=!disposed && available && schedule.Items.Any(n=>!n.Done && !n.Notified && n.DueUtc>0);
            RefreshAlerts();
        }
        void RefreshAlerts()
        {
            if(disposed)return;
            var latest=schedule.Items.ToDictionary(n=>n.Id);
            for(int i=alerts.Count-1;i>=0;i--)
            {
                DeskNote item;
                if(!latest.TryGetValue(alerts[i].Id,out item) || item.Done || !item.Notified || item.DueUtc!=alerts[i].DueUtc)
                    alerts.RemoveAt(i);
                else alerts[i]=item;
            }
            if(alerts.Count==0){if(alarm!=null)alarm.Close();return;}
            if(alarm==null)
            {
                alarm=new NoteFloat(Owner.Testing,0,true,()=>OpenAlert(Reveal));
                alarm.Closed+=delegate {
                    alarm=null;
                    if(!disposed && alerts.Count>0)
                    {
                        alerts.RemoveAt(0);
                        Owner.Dispatcher.BeginInvoke(new Action(RefreshAlerts));
                    }
                };
                alarm.Show();
            }
            alarm.Display("时间到了"+(alerts.Count>1?"  ·  另有 "+(alerts.Count-1)+" 条":""),alerts[0].Body);
        }
        internal void OpenAlert(Func<string,bool> open)
        {
            string id=AlertId;
            if(id==null || !open(id))return;
            alerts.RemoveAll(n=>n.Id==id);
            RefreshAlerts();
        }
        internal void CheckDue(DateTime now)
        {
            if(disposed || !available)return;
            try
            {
                List<DeskNote> batch;
                bool refreshed=false;
                try {batch=schedule.TakeDue(now);}
                catch(System.IO.IOException)
                {
                    // Another window may have already delivered or changed an alarm.
                    // Reload a separate snapshot so we never overwrite an unsaved draft.
                    var latest=new NoteLibrary(profile);
                    latest.Load();
                    batch=latest.TakeDue(now);
                    schedule=latest;
                    refreshed=true;
                    if(!Dirty)
                    {
                        notes=latest;
                        Select(Current);
                    }
                    else Status("其他窗口修改了便签，请先保留草稿，再重新载入。",true);
                }
                if(batch.Count==0 && !refreshed)return;
                alerts.AddRange(batch.OrderBy(n=>n.DueUtc));
                Filter(filter);
                UpdatePins();
                Schedule();
                if(!Dirty)Timing(false);
                if(batch.Count>0)Status("已到提醒时间。");
            }
            catch(Exception ex)
            {
                if(!Ui.FileError(ex))throw;
                clock.Interval=TimeSpan.FromSeconds(8);
                Status("未能核对提醒，8 秒后重试。"+Ui.Line(ex.Message),true);
            }
        }
        public override void Dispose()
        {
            if(disposed)return;
            disposed=true;
            clock.Stop();
            alerts.Clear();
            foreach(var window in pins.Values.ToArray())window.Close();
            if(alarm!=null)alarm.Close();
        }
    }
}
