using System;
using System.Linq;
using System.Runtime.InteropServices;

namespace Zero.Tiles
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Box
    {
        public int Left,Top,Right,Bottom;
        public int Width { get { return Right-Left; } }
        public int Height { get { return Bottom-Top; } }
        public Box(int x,int y,int w,int h)
        {
            Left=x; Top=y; Right=checked(x+w); Bottom=checked(y+h);
        }
        public bool Contains(Box b)
        {
            return Left<=b.Left && Top<=b.Top && Right>=b.Right && Bottom>=b.Bottom;
        }
        public bool Intersects(Box b)
        {
            return Left<b.Right && Right>b.Left && Top<b.Bottom && Bottom>b.Top;
        }
        public bool Near(Box b,int tolerance)
        {
            return Math.Abs(Left-b.Left)<=tolerance && Math.Abs(Right-b.Right)<=tolerance &&
                Math.Abs(Top-b.Top)<=tolerance && Math.Abs(Bottom-b.Bottom)<=tolerance;
        }
        public override string ToString() { return Width+" × "+Height; }
    }

    internal enum Pattern { Center, Fill, Left, Right, Across, Down, LeadLeft, LeadRight, LeadTop, Thirds, Quad, Sidebar }

    internal static class Layout
    {
        public const int MaxCount=4;
        public static Pattern[] Options(int count)
        {
            switch (count)
            {
                case 0: return new Pattern[0];
                case 1: return new[]{Pattern.Center,Pattern.Fill,Pattern.Left,Pattern.Right};
                case 2: return new[]{Pattern.Across,Pattern.Down};
                case 3: return new[]{Pattern.LeadLeft,Pattern.LeadRight,Pattern.LeadTop,Pattern.Thirds};
                case 4: return new[]{Pattern.Quad,Pattern.Sidebar};
                default: throw new ArgumentOutOfRangeException("count");
            }
        }
        public static string Label(Pattern kind)
        {
            switch(kind)
            {
                case Pattern.Center: return "居中";
                case Pattern.Fill: return "铺满";
                case Pattern.Left: return "靠左";
                case Pattern.Right: return "靠右";
                case Pattern.Across: return "左右并排";
                case Pattern.Down: return "上下分屏";
                case Pattern.LeadLeft: return "左侧主窗";
                case Pattern.LeadRight: return "右侧主窗";
                case Pattern.LeadTop: return "顶部主窗";
                case Pattern.Thirds: return "三列";
                case Pattern.Quad: return "四宫格";
                case Pattern.Sidebar: return "一大三小";
                default: throw new ArgumentOutOfRangeException("kind");
            }
        }
        public static bool Adjustable(Pattern kind)
        {
            return kind!=Pattern.Fill && kind!=Pattern.Thirds;
        }
        // Use integer edges. Allocate the remainder among the final panes
        // instead of multiplying a rounded size, even on negative coordinates.
        static Box[] Cut(Box area,bool vertical,int n,int gap,int percent)
        {
            int length=(vertical ? area.Width : area.Height)-(n-1)*gap;
            int start=0;
            var result=new Box[n];
            for (int i=0;i<n;i++)
            {
                int stop=i==n-1 ? length : n==2 ? (length*percent+50)/100 : length*(i+1)/n;
                int pos=start+i*gap;
                result[i]=vertical ? new Box(area.Left+pos,area.Top,stop-start,area.Height)
                                   : new Box(area.Left,area.Top+pos,area.Width,stop-start);
                start=stop;
            }
            return result;
        }

        public static Box[] Make(Box work,int count,Pattern kind,int gap,int share)
        {
            if (!Options(count).Contains(kind) || work.Width<1 || work.Height<1 || work.Width>100000 ||
                work.Height>100000 || gap<0 || gap>32 || share<35 || share>80)
                throw new ArgumentException("屏幕或布局参数不可用。");
            var a=new Box(work.Left+gap,work.Top+gap,work.Width-2*gap,work.Height-2*gap);
            Box[] result;
            if (kind==Pattern.Center)
            {
                int w=a.Width*share/100,h=a.Height*share/100;
                result=new[]{new Box(a.Left+(a.Width-w)/2,a.Top+(a.Height-h)/2,w,h)};
            }
            else if (kind==Pattern.Fill) result=new[]{a};
            else if (kind==Pattern.Thirds) result=Cut(a,true,3,gap,50);
            else
            {
                bool columns=kind!=Pattern.Down && kind!=Pattern.LeadTop;
                bool fromEnd=kind==Pattern.LeadRight || kind==Pattern.Right;
                var parts=Cut(a,columns,2,gap,fromEnd?100-share:share);
                if (fromEnd) Array.Reverse(parts);
                if (count==1) result=new[]{parts[0]};
                else if (count==2) result=parts;
                else if (kind==Pattern.Quad)
                {
                    var l=Cut(parts[0],false,2,gap,50);
                    var r=Cut(parts[1],false,2,gap,50);
                    result=new[]{l[0],r[0],l[1],r[1]};
                }
                else result=new[]{parts[0]}.Concat(Cut(parts[1],!columns,count-1,gap,50)).ToArray();
            }
            if (result.Any(b=>b.Width<250 || b.Height<140 || !work.Contains(b)))
                throw new ArgumentException("有区域小于 250 × 140 像素。请调比例、减小间距或换布局。");
            return result;
        }
    }
}
