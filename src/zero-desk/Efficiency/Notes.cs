using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace Zero
{
    internal sealed class DeskNote
    {
        public string Id { get; set; }
        public string Body { get; set; }
        public long DueUtc { get; set; }
        public bool Notified { get; set; }
        public bool Done { get; set; }
        [ScriptIgnore] public string Title { get { return Body.Split('\r','\n')[0]; } }
        [ScriptIgnore] public string LocalTime
        {
            get {return DueUtc==0?"":new DateTime(DueUtc,DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);}
        }
        [ScriptIgnore] public string State
        {
            get { return Done?"已完成":DueUtc==0?"待办":(Notified?"已提醒":DueUtc<=DateTime.UtcNow.Ticks?"已到期":"提醒")+"  ·  "+LocalTime; }
        }
        internal DeskNote Copy(){return (DeskNote)MemberwiseClone();}
        public override string ToString(){return Title+"  "+State;}
    }

    internal sealed class Notebook
    {
        public List<DeskNote> Items { get; set; }
        public Notebook(){Items=new List<DeskNote>();}
    }

    internal sealed class NoteLibrary
    {
        readonly DeskFile<Notebook> file;
        List<DeskNote> items;
        internal IEnumerable<DeskNote> Items { get { return items??Enumerable.Empty<DeskNote>(); } }
        internal NoteLibrary(string root){file=new DeskFile<Notebook>(root,"notes.json");}
        internal void Load()
        {
            items=null;
            var next=file.Load();
            var identifiers=new HashSet<string>();
            if(next.Items==null || next.Items.Count>1000 || next.Items.Any(n=>
                n==null || String.IsNullOrEmpty(n.Id) || n.Id.Length!=32 || !identifiers.Add(n.Id) ||
                String.IsNullOrWhiteSpace(n.Body) || n.Body.Length>4096 || n.DueUtc<0 || n.DueUtc>DateTime.MaxValue.Ticks))
                throw new IOException("便签数据不完整，已保留原文件。");
            items=next.Items;
        }
        static DeskNote Find(List<DeskNote> list,string id)
        {
            var item=list.FirstOrDefault(n=>n.Id==id);
            if(item==null)throw new IOException("便签已更改，请重新载入。");
            return item;
        }
        List<DeskNote> Clone()
        {
            if(items==null)throw new IOException("请重新载入便签。");
            return items.Select(n=>n.Copy()).ToList();
        }
        void Commit(List<DeskNote> next)
        {
            if(next.Count>1000)throw new IOException("已达到 1000 条便签上限，请先整理。");
            file.Save(new Notebook{Items=next});
            items=next;
        }
        internal static long When(int kind,string text,DateTime now)
        {
            if(kind==0)return 0;
            if(kind==1)
            {
                int minutes;
                if(!Int32.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out minutes) || minutes<1 || minutes>525600)
                    throw new ArgumentException("请输入 1 至 525600 之间的整数分钟。");
                return now.AddMinutes(minutes).Ticks;
            }
            DateTime local;
            if(!DateTime.TryParseExact(text.Trim(),new[]{"yyyy-MM-dd HH:mm","yyyy-M-d H:mm","yyyy/MM/dd HH:mm"},
                CultureInfo.InvariantCulture,DateTimeStyles.AllowWhiteSpaces,out local) || TimeZoneInfo.Local.IsInvalidTime(local) ||
                TimeZoneInfo.Local.IsAmbiguousTime(local))throw new ArgumentException("请填写有效的本地时间，如 "+now.AddHours(1).ToLocalTime().ToString("yyyy-MM-dd HH:mm")+"。");
            DateTime target=local.ToUniversalTime();
            if(target<=now)throw new ArgumentException("提醒时间需要晚于现在。");
            return target.Ticks;
        }
        internal string Save(string id,string text,long due)
        {
            string body=(text??"").Trim();
            if(body.Length<1 || body.Length>4096)throw new ArgumentException("请输入便签内容，最多 4096 字。");
            if(due<0 || due>DateTime.MaxValue.Ticks)throw new ArgumentException("提醒时间无效。");
            var next=Clone();
            var note=id==null?new DeskNote{Id=Guid.NewGuid().ToString("N")}:Find(next,id);
            next.Remove(note);
            note.Body=body;
            if(note.DueUtc!=due)note.Notified=false;
            note.DueUtc=due;
            next.Insert(0,note);
            Commit(next);
            return note.Id;
        }
        internal void Complete(string id,bool value)
        {
            var next=Clone();
            var note=Find(next,id);
            note.Done=value;
            Commit(next);
        }
        internal void Remove(string id)
        {
            var next=Clone();
            next.Remove(Find(next,id));
            Commit(next);
        }
        internal List<DeskNote> TakeDue(DateTime now)
        {
            var due=Items.Where(n=>!n.Done && !n.Notified && n.DueUtc>0 && n.DueUtc<=now.Ticks).ToList();
            if(due.Count==0)return due;
            var next=Clone();
            foreach(var item in due)Find(next,item.Id).Notified=true;
            Commit(next);
            return due;
        }
    }
}
