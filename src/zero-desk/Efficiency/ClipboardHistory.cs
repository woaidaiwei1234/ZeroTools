using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace Zero
{
    internal sealed class ClipEntry
    {
        public bool Pinned { get; set; }
        public string Content { get; private set; }
        public string[] Paths { get; private set; }
        public BitmapSource Image { get; private set; }
        public string Kind { get {return Image!=null?"图片":Paths!=null?"文件":"文字";} }
        public string Details { get { return (Pinned?"已置顶    ":"")+Kind+"    "+stamp; } }
        readonly string stamp=DateTime.Now.ToString("HH:mm:ss");
        public string Title
        {
            get
            {
                if(Image!=null)return "图片  "+Image.PixelWidth+" × "+Image.PixelHeight;
                string title=Content.Length>128?Content.Substring(0,128):Content;
                return title.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
            }
        }
        internal long Cost
        {
            get
            {
                if(Image!=null)return Image.PixelWidth*(long)Image.PixelHeight*4+512;
                return (Paths==null?2L:4L)*Content.Length+(Paths==null?0:Paths.Length*32)+256;
            }
        }
        internal static ClipEntry Plain(string text)
        {
            if(String.IsNullOrEmpty(text) || text.Length>1024*1024)throw new IOException("文字为空或超过 100 万字符，未记录。");
            return new ClipEntry{Content=text};
        }
        internal static ClipEntry Picture(BitmapSource image)
        {
            if(image==null || image.PixelWidth*(long)image.PixelHeight>ClipboardSession.MaxPixels)
                throw new IOException("图片超过 1600 万像素，未记录。");
            return new ClipEntry{Image=image,Content="图片 "+image.PixelWidth+" × "+image.PixelHeight};
        }
        internal static ClipEntry Files(string[] files)
        {
            if(files==null || files.Length<1 || files.Length>256 || files.Any(String.IsNullOrEmpty) ||
                files.Sum(x=>(long)x.Length)>512*1024)throw new IOException("文件列表过长或为空，未记录。");
            return new ClipEntry{Paths=files,Content=String.Join("\r\n",files)};
        }
        public override string ToString(){return Title+"  "+Details;}
    }

    internal sealed class ClipHistory
    {
        readonly int count;
        readonly long budget;
        readonly List<ClipEntry> items=new List<ClipEntry>();
        internal ClipHistory(int limit=60,long bytes=96*1024*1024){count=limit;budget=bytes;}
        internal IEnumerable<ClipEntry> Entries { get { return items.OrderByDescending(x=>x.Pinned); } }
        internal long Used { get { return items.Sum(x=>x.Cost); } }
        internal void Insert(ClipEntry entry)
        {
            if(entry==null || entry.Cost>budget)throw new IOException("记录太大，未加入历史。");
            var prior=items.FirstOrDefault(x=>x.Image==null && x.Kind==entry.Kind && x.Content==entry.Content);
            if(prior!=null)
            {
                entry.Pinned=prior.Pinned;
                items.Remove(prior);
            }
            var pins=items.Where(x=>x.Pinned).ToList();
            if(pins.Count>=count || pins.Sum(x=>x.Cost)+entry.Cost>budget)
                throw new IOException("置顶内容已占满历史，请先取消部分置顶或移除旧记录。");
            while(items.Count>=count || Used+entry.Cost>budget)items.Remove(items.Last(x=>!x.Pinned));
            items.Insert(0,entry);
        }
        internal void Forget(ClipEntry entry){items.Remove(entry);}
        internal void Clear(){items.Clear();}
    }
}
