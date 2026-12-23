using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Zero.Tiles
{
    internal sealed class Screen
    {
        public Box Work, Full;
        public string Device;
        public bool Primary;
        public int Number;
        public override string ToString()
        {
            return (Primary ? "主屏 " : "屏幕 ")+Number+"   ·   "+Work;
        }
        public bool Same(Screen other)
        {
            return other!=null && Device==other.Device && Work.Equals(other.Work) &&
                Full.Equals(other.Full) && Primary==other.Primary;
        }
    }
    // Never identify a window by its caption. Handles can be reused after close.
    internal struct Key
    {
        public IntPtr Handle;
        public uint Thread,Process;
        public long Started;
        public string Class;
    }
    internal sealed class Item
    {
        public Key Key;
        public string Title;
        public bool Zoomed;
        public Box Frame;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Placement
    {
        public uint Length,Flags,Show;
        public int MinX, MinY, MaxX, MaxY;
        public Box Normal;
    }
    internal sealed class State
    {
        public Key Key;
        public Placement Original;
        public Box Outer,Visible;
        public bool Zoomed;
        public bool Matches(State other)
        {
            return other!=null && Key.Equals(other.Key) && Zoomed==other.Zoomed &&
                Outer.Equals(other.Outer) && (!Zoomed || Original.Normal.Equals(other.Original.Normal));
        }
    }
    internal sealed class Inventory
    {
        public List<Item> Windows;
        public List<Screen> Screens;
    }
    internal interface IWorkspace
    {
        List<Screen> Screens();
        State Read(Key key);
        bool Place(State before,Box target);
        bool Restore(State before);
    }
    internal sealed class Change
    {
        public State Before,After;
    }
    internal sealed class Batch
    {
        public readonly List<Change> Changes=new List<Change>();
        public List<Screen> Screens;
    }
    internal sealed class Outcome
    {
        public int Matched,Adjusted,Skipped;
        public readonly Dictionary<Key,State> Observed=new Dictionary<Key,State>();
        public string Reason="";
        public bool All { get { return Reason=="" && Adjusted==0 && Skipped==0; } }
        public string Describe(bool reverse)
        {
            if (Reason!="") return Reason;
            return (reverse ? "恢复 " : "按预览排好 ")+Matched+" 个窗口"+
                (Adjusted==0 ? "" : "，"+Adjusted+" 个位置或尺寸有偏差")+
                (Skipped==0 ? "" : "，跳过或未确认 "+Skipped+" 个")+"。";
        }
    }

    internal sealed class History
    {
        const int Limit=12;
        readonly List<Batch> batches=new List<Batch>();
        public int Count { get { return batches.Count; } }
        static bool SameDisplays(List<Screen> a,List<Screen> b)
        {
            return a.Count==b.Count && a.All(screen=>b.Any(screen.Same));
        }
        public Outcome Arrange(IWorkspace desktop,Screen screen,IList<Key> keys,Pattern mode,int gap,int share)
        {
            if (keys.Count==0 || keys.Count>4 || keys.Select(k=>k.Handle).Distinct().Count()!=keys.Count ||
                keys.Any(k=>k.Handle==IntPtr.Zero || k.Process==0 || k.Started<=0))
                return new Outcome { Reason="请选择 1 到 4 个不同的可用窗口。" };
            var target=Layout.Make(screen.Work,keys.Count,mode,gap,share);
            var batch=new Batch{Screens=desktop.Screens()};
            if(!batch.Screens.Any(screen.Same))
                return new Outcome { Reason="屏幕或工作区已改变。请刷新后再试。" };
            // The complete selection must still be usable before the first move.
            var before=keys.Select(desktop.Read).ToList();
            if(before.Any(x=>x==null))
                return new Outcome { Reason="有窗口已关闭、最小化或不可用。请刷新后重选。" };
            var status=new Outcome();
            for(int i=0;i<keys.Count;i++)
            {
                State original=before[i];
                if(!original.Matches(desktop.Read(original.Key)) ||
                    !SameDisplays(batch.Screens,desktop.Screens()))
                {
                    status.Skipped++;
                    continue;
                }
                bool requested=desktop.Place(original,target[i]);
                var actual=desktop.Read(original.Key);
                if(actual!=null) status.Observed[original.Key]=actual;
                if(actual!=null && !actual.Matches(original))
                    batch.Changes.Add(new Change { Before=original, After=actual });
                if(!requested || actual==null) ++status.Skipped;
                else if(actual.Zoomed || !target[i].Near(actual.Visible,3)) ++status.Adjusted;
                else ++status.Matched;
            }
            if(batch.Changes.Count>0)
            {
                batches.Add(batch);
                if (batches.Count>Limit) batches.RemoveAt(0);
            }
            return status;
        }
        public Outcome Undo(IWorkspace desktop)
        {
            if (batches.Count==0) return new Outcome { Reason="本次打开期间还没有可恢复的排布。" };
            var batch=batches.Last();
            if(!SameDisplays(batch.Screens,desktop.Screens()))
                return new Outcome { Reason="屏幕或工作区已变化。保留记录，请先恢复原屏幕配置。" };
            var status=new Outcome();
            for(int i=batch.Changes.Count-1;i>=0;i--)
            {
                Change c=batch.Changes[i];
                // A later move belongs to the user. Do not undo over it.
                if(!c.After.Matches(desktop.Read(c.Before.Key)) ||
                    !SameDisplays(batch.Screens,desktop.Screens()))
                {
                    ++status.Skipped;
                    continue;
                }
                bool requested=desktop.Restore(c.Before);
                var actual=desktop.Read(c.Before.Key);
                if(actual!=null) status.Observed[c.Before.Key]=actual;
                if (!requested || actual==null) ++status.Skipped;
                else if (c.Before.Matches(actual)) ++status.Matched;
                else ++status.Adjusted;
            }
            batches.RemoveAt(batches.Count-1);
            return status;
        }
    }
}
