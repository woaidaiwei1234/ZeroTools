using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using HtmlAgilityPack;

namespace Zero
{
    internal sealed class BookmarkExchange
    {
        // Escaped HTML may be substantially larger than the 4 MiB TSV library.
        internal const int MaxHtml=24*1024*1024;
        const int TagLimit=120000;
        static readonly Encoding Utf8=new UTF8Encoding(false,true);
        internal readonly List<Favorite> Additions=new List<Favorite>();
        internal int Repeated,Skipped,Shortened;

        static string HtmlPath(string path)
        {
            string full=LocalFiles.LocalPath(path);
            string ext=Path.GetExtension(full).ToLowerInvariant();
            if(ext!=".html" && ext!=".htm")throw new IOException("请选择浏览器导出的 HTML 书签文件。");
            return Path.Combine(LocalFiles.DirectoryPath(Path.GetDirectoryName(full)),Path.GetFileName(full));
        }
        internal static BookmarkExchange Read(string path,IEnumerable<Favorite> existing)
        {
            string text;
            using(var handle=LocalFiles.OpenFile(HtmlPath(path),LocalFiles.ReadData,FileShare.Read))
            {
                if(LocalFiles.Info(handle).Size>MaxHtml)throw new IOException("书签文件超过 24 MiB，请分批导入。");
                using(var reader=new StreamReader(new FileStream(handle,FileAccess.Read),Utf8,false))
                    text=reader.ReadToEnd().TrimStart('\uFEFF');
            }
            if(text.IndexOf('\0')>=0 || text.Count(c=>c=='<')>TagLimit)
                throw new IOException("无法识别书签内容，请选择较小的 UTF-8 HTML 文件。");
            var doc=new HtmlDocument{OptionMaxNestedChildNodes=128,OptionReadEncoding=false,OptionUseIdAttribute=false};
            try { doc.LoadHtml(text); }
            catch(Exception ex)
            {
                if(ex is OutOfMemoryException)throw;
                throw new IOException("书签层级过深或格式不正确，请重新导出 HTML。",ex);
            }
            var result=new BookmarkExchange();
            var seen=new HashSet<string>(existing.Select(x=>x.Address),StringComparer.Ordinal);
            // The nearest enclosing DL owns the link. Unclosed DT and P tags are typical
            // of the browser-generated Netscape format, so do not rely on a fixed depth.
            string group="";
            var names=new Dictionary<HtmlNode,string>();
            foreach(var node in doc.DocumentNode.Descendants())
            {
                if(node.Name=="h3")group=Clean(node.InnerText);
                if(node.Name=="dl")
                {
                    names[node]=group;
                    group="";
                }
                if(node.Name!="a")continue;
                group="";
                string url=WebUtility.HtmlDecode(node.GetAttributeValue("href","")).Trim();
                if(!url.StartsWith("https://",StringComparison.OrdinalIgnoreCase) &&
                    !url.StartsWith("http://",StringComparison.OrdinalIgnoreCase))
                { result.Skipped++; continue; }
                try
                {
                    string address=Favorite.WebAddress(url);
                    if(seen.Contains(address)){result.Repeated++;continue;}
                    string title=Clean(node.InnerText);
                    if(title=="")title=new Uri(address).Host;
                    var owner=node.Ancestors("dl").FirstOrDefault();
                    string folder=owner==null?"":names[owner];
                    if(folder=="")folder="导入书签";
                    string note=Clean(node.GetAttributeValue("data-zero-note",""));
                    var item=Favorite.Site(Trim(title,80),address,Trim(folder,32),Trim(note,240));
                    if(title.Length>80 || folder.Length>32 || note.Length>240)result.Shortened++;
                    seen.Add(address);
                    result.Additions.Add(item);
                }
                catch(ArgumentException){result.Skipped++;}
            }
            if(result.Additions.Count+result.Repeated+result.Skipped==0)throw new IOException("没有找到书签，请选择浏览器导出的 HTML 文件。");
            return result;
        }
        static string Clean(string text)
        {
            return new string(WebUtility.HtmlDecode(text).Select(c=>Char.IsControl(c) || c=='\u2028' || c=='\u2029'?' ':c).ToArray()).Trim();
        }
        static string Trim(string text,int length)
        {
            if(text.Length<=length)return text;
            return text.Substring(0,Char.IsHighSurrogate(text[length-1])?length-1:length);
        }
        static string ReviewKey(Favorite item)
        {
            var uri=new Uri(item.Address);
            var keep=uri.Query.TrimStart('?').Split('&').Where(q=>{
                string key=q.Split('=')[0].ToLowerInvariant();
                return key.Length!=0 && !key.StartsWith("utm_",StringComparison.Ordinal) && key!="gclid" && key!="fbclid";
            });
            return uri.GetLeftPart(UriPartial.Path)+"?"+String.Join("&",keep);
        }
        internal static List<Favorite> Similar(IEnumerable<Favorite> items)
        {
            return items.GroupBy(ReviewKey,StringComparer.Ordinal).Where(g=>g.Count()>1).SelectMany(g=>g).ToList();
        }
        internal static void Export(string path,IEnumerable<Favorite> items)
        {
            string file=HtmlPath(path);
            if(File.Exists(file) || Directory.Exists(file))throw new IOException("目标已存在，请换一个新文件名。");
            var html=new StringBuilder();
            html.AppendLine("<!DOCTYPE NETSCAPE-Bookmark-file-1>");
            html.AppendLine("<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">");
            html.AppendLine("<TITLE>ZeroTools · 我的收藏</TITLE>");
            html.AppendLine("<H1>我的收藏</H1>");
            html.AppendLine("<DL><p>");
            foreach(var group in items.GroupBy(x=>x.Category,StringComparer.OrdinalIgnoreCase))
            {
                html.AppendLine("  <DT><H3>"+WebUtility.HtmlEncode(group.Key)+"</H3>");
                html.AppendLine("  <DL><p>");
                foreach(var item in group)
                {
                    if(item.IsPlace || item.Region!="")throw new IOException("只可导出个人网址。");
                    html.Append("    <DT><A HREF=\"").Append(WebUtility.HtmlEncode(item.Address))
                        .Append("\" DATA-ZERO-NOTE=\"").Append(WebUtility.HtmlEncode(item.Note))
                        .Append("\">").Append(WebUtility.HtmlEncode(item.Name)).AppendLine("</A>");
                }
                html.AppendLine("  </DL><p>");
            }
            html.AppendLine("</DL><p>");
            string output=html.ToString();
            if(Utf8.GetByteCount(output)>MaxHtml || output.Count(c=>c=='<')>TagLimit)
                throw new IOException("全部书签过多，请按分类或搜索结果分批导出。");
            // Do not expose a partial file or overwrite any existing destination.
            ParcelFiles.WriteNew(Path.GetDirectoryName(file),Path.GetFileName(file),System.Threading.CancellationToken.None,stream=>{
                using(var writer=new StreamWriter(stream,Utf8,4096,true))writer.Write(output);
            });
        }
    }
}
