using System;
using System.Collections.Generic;
using System.Linq;

namespace Zero.Tiles
{
    internal static partial class Verify
    {
        static int checks;
        internal static void Require(bool condition,string description)
        {
            if (!condition) throw new Exception("FAIL "+description);
            ++checks;
        }
        internal static void Throws(Action op,string description)
        {
            try { op(); }
            catch(ArgumentException) { Require(true,description); return; }
            throw new Exception("FAIL "+description);
        }
        static void ShapeChecks()
        {
            var monitors=new[]{
                new Box(0,0,1920,1040),new Box(-2561,-261,2561,1401),
                new Box(88,-2160,3800,2160),new Box(-1079,60,1079,1877),
                new Box(0,43,1365,725),new Box(3841,-800,5119,1429)
            };
            int layouts=0,rejected=0;
            foreach (var work in monitors)
            for (int n=1;n<=4;n++)
            foreach (var pattern in Layout.Options(n))
            foreach (int gap in new[]{0,1,7,8,16,31,32})
            foreach (int ratio in new[]{35,39,50,53,67,71,80})
            {
                Box[] boxes;
                try { boxes=Layout.Make(work,n,pattern,gap,ratio); }
                catch(ArgumentException) { ++rejected; continue; }
                if(boxes.Length!=n) throw new Exception("missing layout cell");
                for(int i=0;i<n;i++)
                {
                    var b=boxes[i];
                    if(!work.Contains(b) || b.Left-work.Left<gap || b.Top-work.Top<gap ||
                        work.Right-b.Right<gap || work.Bottom-b.Bottom<gap || b.Width<250 || b.Height<140)
                        throw new Exception("area constraints");
                    for(int j=0;j<i;j++)
                    {
                        var a=boxes[j];
                        if (a.Intersects(b) || Math.Max(Math.Max(a.Left-b.Right,b.Left-a.Right),
                            Math.Max(a.Top-b.Bottom,b.Top-a.Bottom))<gap) throw new Exception("spacing");
                    }
                }
                if(gap==0 && (n>1 || pattern==Pattern.Fill) &&
                    boxes.Sum(b=>b.Width*b.Height)!=work.Width*work.Height) throw new Exception("pixel coverage");
                ++layouts;
            }
            Console.WriteLine("Geometry: "+layouts+" layouts; "+rejected+" too small");
            Require(layouts+rejected==3528 && layouts>3000 && rejected>0,"geometry matrix");
            var sample=monitors[1];
            var two=Layout.Make(sample,2,Pattern.Across,0,50);
            Require(two[1].Left==two[0].Right && two[0].Left==sample.Left &&
                two[1].Right==sample.Right && Math.Abs(two[1].Width-two[0].Width)<=1,"negative monitor and odd pixel");
            var right=Layout.Make(sample,3,Pattern.LeadRight,10,65);
            Require(right[0].Right==sample.Right-10 && right[0].Width>right[1].Width &&
                right[2].Top==right[1].Bottom+10,"right primary with exact gap");
            var centered=Layout.Make(sample,1,Pattern.Center,12,70)[0];
            Require(Math.Abs((centered.Left+centered.Right)-(sample.Left+sample.Right))<=1,"center origin");
            Throws(()=>Layout.Make(sample,3,Pattern.Fill,4,50),"invalid layout for count");
            Throws(()=>Layout.Make(sample,5,Pattern.Quad,0,50),"count");
            Throws(()=>Layout.Make(sample,1,Pattern.Fill,35,50),"gap");
            Throws(()=>Layout.Make(sample,2,Pattern.Across,4,34),"ratio");
            Throws(()=>Layout.Make(new Box(0,0,450,280),2,Pattern.Across,1,50),"undersized layout");
        }
#if GEOMETRY
        static int Main()
        {
            try { ShapeChecks(); Console.WriteLine("PASS "+checks); return 0; }
            catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
#endif
    }
}
