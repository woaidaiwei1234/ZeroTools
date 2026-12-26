using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Security.Cryptography;

namespace ZeroLens
{
    // Sparse OCR can miss a word next to a blinking caret. Only keep an old
    // high-confidence label if every pixel of its region is still identical.
    internal sealed class OcrMemory
    {
        readonly Dictionary<Box,byte[]> regions=new Dictionary<Box,byte[]>();
        string identity;
        static byte[] Region(Box box,byte[] gray,int width,int height,double scale,int dx,int dy,SHA256 hash){
            var b=box.Area;
            int left=Math.Max(0,(int)Math.Floor((b.X-dx)*scale)),top=Math.Max(0,(int)Math.Floor((b.Y-dy)*scale));
            int right=Math.Min(width,(int)Math.Ceiling((b.Right-dx)*scale)),bottom=Math.Min(height,(int)Math.Ceiling((b.Bottom-dy)*scale));
            if(right<=left || bottom<=top)return null;
            int size=right-left;
            var bytes=new byte[size*(bottom-top)];
            for(int y=top;y<bottom;y++)Buffer.BlockCopy(gray,y*width+left,bytes,(y-top)*size,size);
            return hash.ComputeHash(bytes);
        }
        internal List<Box> Reconcile(List<Box> detected,byte[] gray,int width,int height,double scale,int dx,int dy,string key){
            var labels=new List<Box>(detected);
            using(var hash=SHA256.Create()){
                if(identity==key){
                    foreach(var past in regions){
                        if(labels.Any(fresh=>Words.Close(fresh.Area,past.Key.Area)))continue;
                        var current=Region(past.Key,gray,width,height,scale,dx,dy,hash);
                        if(current!=null && current.SequenceEqual(past.Value))Words.Add(labels,past.Key);
                    }
                }
                regions.Clear();identity=key;
                foreach(var item in labels){
                    if(item.Score<85)continue;
                    var stamp=Region(item,gray,width,height,scale,dx,dy,hash);
                    if(stamp!=null)regions[item]=stamp;
                }
            }
            return labels;
        }
        internal void Clear(){identity=null;regions.Clear();}
    }
}
