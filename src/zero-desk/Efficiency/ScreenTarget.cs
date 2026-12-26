using System.Drawing;
using System.Windows.Forms;

namespace Zero
{
    // A release can fix a target without authorising the final pixel read.
    // Keep this state independent of the desktop so both modes can be tested
    // without opening a selector or touching any real screen content.
    internal sealed class ScreenTarget
    {
        readonly Rectangle desktop;
        readonly bool picking,waitForEnter;
        Point anchor;
        internal Point Pointer { get; private set; }
        internal Rectangle Area { get; private set; }
        internal bool Dragging { get; private set; }
        internal bool Holding { get; private set; }

        internal ScreenTarget(Rectangle limits,bool pixel,bool wait)
        {
            desktop=limits;picking=pixel;waitForEnter=wait;
        }
        internal void Begin(Point position)
        {
            if(Holding)return;
            anchor=Pointer=position;
            Dragging=true;Area=Rectangle.Empty;
        }
        internal void Move(Point position)
        {
            if(Holding)return;
            Pointer=position;
            if(Dragging && !picking)Area=ScreenSelector.SelectedArea(anchor,Pointer,desktop);
        }
        internal void Nudge(Keys key)
        {
            if(!picking)return;
            Pointer=ScreenSelector.Nudge(Pointer,key,desktop);
            if(Holding)Area=Pixel();
        }
        Rectangle Pixel(){return new Rectangle(Pointer,new Size(1,1));}
        DialogResult Resolve()
        {
            if(Area.Width<=0 || Area.Height<=0 || !desktop.Contains(Area))return DialogResult.Cancel;
            if(!waitForEnter)return DialogResult.OK;
            Holding=true;
            return DialogResult.None;
        }
        internal DialogResult Release(Point position)
        {
            if(!Dragging)return DialogResult.None;
            Move(position);Dragging=false;
            if(picking)Area=Pixel();
            return Resolve();
        }
        internal DialogResult Confirm()
        {
            if(Holding)return DialogResult.OK;
            if(!picking || Dragging)return DialogResult.None;
            Area=Pixel();
            return Resolve();
        }
    }
}
