using System;
using System.Collections.Generic;
using System.Linq;

namespace Zero
{
    internal sealed class DiffRow
    {
        internal readonly int A,B;
        public string LeftNumber {get{return A<0?"":(A+1).ToString();}}
        public string RightNumber {get{return B<0?"":(B+1).ToString();}}
        public string Left {get;private set;}
        public string Right {get;private set;}
        public string State {get;private set;}
        public string Color {get{return A<0?"#117762":B<0?"#AE3749":State=="相同"?"#6A718D":"#6441BA";}}
        internal DiffRow(string[] a,string[] b,int i,int j,bool equal)
        {
            A=i; B=j; Left=i<0?"":a[i];Right=j<0?"":b[j];
            State=equal?"相同":i<0?"新增":j<0?"删除":"修改";
        }
        public override string ToString()
        {
            return String.Join("\t",State,LeftNumber,Left,RightNumber,Right);
        }
    }

    internal static class LineDiff
    {
        // Bounded Myers shortest edit path. A diagonal consumes an unchanged
        // line. Reconstruct only its anchors, pairing adjacent edits for display.
        static List<Tuple<int,int>> Anchors(int[] a,int[] b)
        {
            var trace=new List<int[]>();
            int[] previous=null;
            for(int d=0;d<=Math.Min(2048,a.Length+b.Length);d++)
            {
                var layer=new int[d+1];
                for(int k=0;k<=d;k++)
                {
                    int x=d==0?0:k==0?previous[0]:k==d?previous[k-1]+1:Math.Max(previous[k-1]+1,previous[k]);
                    int y=x-(2*k-d);
                    while(x<a.Length && y<b.Length && a[x]==b[y]){x++;y++;}
                    layer[k]=x;
                    if(x>=a.Length && y>=b.Length)return Backtrack(trace,x,y);
                }
                trace.Add(layer);
                previous=layer;
            }
            throw new InvalidOperationException("两侧差异过多，请分段对照。最多支持 2,048 次行插入或删除。");
        }
        static List<Tuple<int,int>> Backtrack(List<int[]> trace,int x,int y)
        {
            var matches=new List<Tuple<int,int>>();
            for(int d=trace.Count;d>0;d--)
            {
                int k=(x-y+d)/2;
                var prev=trace[d-1];
                int before=k==0 || k<d && prev[k]>prev[k-1]?k:k-1;
                int px=prev[before],py=px-(2*before-(d-1));
                while(x>px && y>py)matches.Add(Tuple.Create(--x,--y));
                x=px;y=py;
            }
            while(x>0 && y>0)matches.Add(Tuple.Create(--x,--y));
            matches.Reverse();
            return matches;
        }
        internal static List<DiffRow> Compare(string left,string right,bool trim,bool ignoreCase)
        {
            string[] a=TextTools.Lines(left),b=TextTools.Lines(right);
            if(Math.Max(a.Length,b.Length)>20000)throw new ArgumentException("一侧超过 2 万行，请分段对照。");
            var map=new Dictionary<string,int>(ignoreCase?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal);
            Func<string,int> key=line=>{
                string normal=trim?line.Trim():line;
                int value;
                if(!map.TryGetValue(normal,out value))map.Add(normal,value=map.Count);
                return value;
            };
            var x=a.Select(key).ToArray();var y=b.Select(key).ToArray();
            var anchors=x.Intersect(y).Any()?Anchors(x,y):new List<Tuple<int,int>>();
            anchors.Add(Tuple.Create(a.Length,b.Length));
            var rows=new List<DiffRow>();
            int i=0,j=0;
            foreach(var anchor in anchors)
            {
                while(i<anchor.Item1 || j<anchor.Item2)
                    rows.Add(new DiffRow(a,b,i<anchor.Item1?i++:-1,j<anchor.Item2?j++:-1,false));
                if(i<a.Length && j<b.Length)rows.Add(new DiffRow(a,b,i++,j++,true));
            }
            return rows;
        }
    }
}
