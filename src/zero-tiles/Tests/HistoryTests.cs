using System;
using System.Collections.Generic;
using System.Linq;

namespace Zero.Tiles
{
    internal static partial class Verify
    {
        sealed class Fake:IWorkspace
        {
            public readonly Dictionary<Key,State> Records=new Dictionary<Key,State>();
            public readonly List<Key> Ids=new List<Key>();
            public int Moves,Restores;
            public int Refuse=-1,Clamp=-1;
            public bool OtherMonitor;
            public Action AfterFirst;
            public readonly Screen Primary=new Screen {
                Device="primary",Number=1,Primary=true,Full=new Box(0,0,1920,1080),Work=new Box(0,0,1920,1040) };
            public Fake()
            {
                for(int i=1;i<=4;i++)
                {
                    Key key=new Key { Handle=new IntPtr(i),Thread=(uint)i,Process=2,Class="Test",Started=5 };
                    Ids.Add(key);
                    var frame=new Box(i*100,96,640,500);
                    Records[key]=new State { Key=key, Outer=frame, Visible=frame, Zoomed=i==1 };
                }
            }
            public List<Screen> Screens()
            {
                var current=new List<Screen> { Primary };
                if(OtherMonitor) current.Add(new Screen { Device="external",Number=2,Work=new Box(-1200,0,1200,870) });
                return current;
            }
            public State Read(Key key)
            {
                State result;
                return Records.TryGetValue(key,out result) ? result : null;
            }
            public bool Place(State before,Box target)
            {
                ++Moves;
                if(Refuse==Moves) return false;
                if(Clamp==Moves) target.Right+=66;
                Records[before.Key]=new State { Key=before.Key, Outer=target, Visible=target };
                if(Moves==1 && AfterFirst!=null) AfterFirst();
                return true;
            }
            public bool Restore(State prior)
            {
                ++Restores;
                Records[prior.Key]=prior;
                return true;
            }
            public void UserMove(Key key)
            {
                var frame=new Box(21,125,773,411);
                Records[key]=new State { Key=key,Outer=frame,Visible=frame };
            }
        }
        static Outcome Run(History history,Fake f)
        {
            return history.Arrange(f,f.Primary,f.Ids,Pattern.Quad,14,50);
        }
        static void HistoryChecks()
        {
            var f=new Fake();
            var h=new History();
            var before=f.Records.Values.ToList();
            Require(!h.Undo(f).All,"empty history");
            Require(!h.Arrange(f,f.Primary,new[]{f.Ids[0],f.Ids[0]},Pattern.Across,10,50).All && f.Moves==0,"duplicate handles");
            Require(!h.Arrange(f,f.Primary,new Key[1],Pattern.Center,5,60).All && f.Moves==0,"reject demo key");
            Screen changed=new Screen { Device=f.Primary.Device, Work=new Box(0,0,1900,1080) };
            Require(!h.Arrange(f,changed,f.Ids,Pattern.Quad,12,50).All && f.Moves==0,"stale monitor");
            f.Records.Remove(f.Ids[3]);
            Require(!Run(h,f).All && f.Moves==0 && h.Count==0,"preflight catches missing window");
            f=new Fake();
            Require(Run(h,f).Matched==4 && h.Count==1,"four panes applied");
            Require(Run(h,f).Matched==4 && h.Count==1,"no-op does not consume history");
            f.OtherMonitor=true;
            Require(!h.Undo(f).All && h.Count==1 && f.Restores==0,"changed monitor preserves history");
            f.OtherMonitor=false;
            Require(h.Undo(f).Matched==4 && before.All(s=>s.Matches(f.Read(s.Key))),"restore each state");
            f=new Fake { Refuse=2,Clamp=3 };
            var status=Run(h,f);
            Require(!status.All && status.Matched==2 && status.Adjusted==1 && status.Skipped==1,"minimum size and denied move");
            Require(status.Observed.Count==4 && status.Observed[f.Ids[2]].Visible.Equals(f.Read(f.Ids[2]).Visible),"report measured sizes to the list");
            Require(h.Undo(f).Matched==3 && f.Restores==3,"only observed changes have undo records");
            f=new Fake();
            Run(h,f);
            f.UserMove(f.Ids[2]);
            var manual=f.Read(f.Ids[2]);
            f.Records.Remove(f.Ids[1]);
            var undo=h.Undo(f);
            Require(undo.Skipped==2 && undo.Matched==2 && f.Read(f.Ids[2])==manual,"leave moved and closed windows alone");
            f=new Fake();
            f.AfterFirst=()=>f.UserMove(f.Ids[2]);
            Require(Run(h,f).Skipped==1 && f.Moves==3,"recheck after preflight");
            Require(h.Undo(f).Matched==3,"only restore untouched placements");
            f=new Fake();
            f.AfterFirst=()=>f.OtherMonitor=true;
            Require(Run(h,f).Skipped==3 && f.Moves==1,"stop on display change mid-operation");
            f.OtherMonitor=false;
            Require(h.Undo(f).Matched==1,"undo after returning to original topology");
            f=new Fake();
            for(int i=0;i<14;i++) h.Arrange(f,f.Primary,f.Ids,Pattern.Quad,i,54);
            Require(h.Count==12,"bounded history");
            for(int i=0;i<12;i++) Require(h.Undo(f).Matched==4,"replay history "+i);
            Require(h.Count==0,"consume records");
            f=new Fake();
            Run(h,f);
            var prior=f.Read(f.Ids[0]);
            var shifted=prior.Outer;
            ++shifted.Left; ++shifted.Right;
            f.Records[f.Ids[0]]=new State { Key=prior.Key,Outer=shifted,Visible=shifted };
            Require(h.Undo(f).Skipped==1 && f.Read(f.Ids[0]).Outer.Equals(shifted),"preserve a one pixel manual adjustment");
        }
    }
}
