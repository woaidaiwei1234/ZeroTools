using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Zero
{
    // Keep the system boundary small. The catalogue and the two local editors
    // do not need a browser, history, geolocation, clipboard or a network client.
    internal sealed class FavoriteContext
    {
        internal readonly string Root;
        readonly Action<string> browse;

        internal FavoriteContext() : this(Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolderOption.DoNotVerify),
            "ZeroTools","Favorites"),Launch) {}

        internal FavoriteContext(string root,Action<string> open)
        {
            Root=root;
            browse=open;
        }
        static void Launch(string url)
        {
            using(Process.Start(new ProcessStartInfo(url) { UseShellExecute=true,Verb="open" })) {}
        }
        internal void Open(string address)
        {
            browse(Favorite.WebAddress(address));
        }
    }

    internal sealed class Favorite
    {
        public string Name { get; private set; }
        public string Address { get; private set; }
        public string Category { get; private set; }
        public string Note { get; private set; }
        public string Coordinates { get; private set; }
        public string Region { get; private set; }
        string directoryText,aliases,homeHost;
        internal bool IsPlace { get { return Category.Length==0; } }

        Favorite() { Region=""; }
        internal static string Field(string raw,int limit,string label,bool required)
        {
            string value=raw??"";
            if(value.Any(Char.IsControl) || value.IndexOfAny(new[]{'\u2028','\u2029'})>=0)
                throw new ArgumentException(label+"需要写在一行内。");
            value=value.Trim();
            if(required && value.Length==0)throw new ArgumentException("请填写"+label+"。");
            if(value.Length>limit)throw new ArgumentException(label+"不能超过 "+limit+" 个字符。");
            return value;
        }
        internal static string WebAddress(string raw)
        {
            string url=Field(raw,4096,"网址",true);
            if(url.IndexOf("://",StringComparison.Ordinal)<0)url="https://"+url;
            Uri uri;
            if(url.IndexOfAny(new[]{'\\','"','<','>'})>=0 ||
                !Uri.TryCreate(url,UriKind.Absolute,out uri) ||
                (uri.Scheme!=Uri.UriSchemeHttps && uri.Scheme!=Uri.UriSchemeHttp) ||
                uri.UserInfo.Length!=0 || uri.HostNameType==UriHostNameType.Basic ||
                (uri.HostNameType==UriHostNameType.Dns && !uri.Host.Contains(".") && !uri.IsLoopback) ||
                uri.AbsoluteUri.Length>4096)
                throw new ArgumentException("请填写有效的 HTTP 或 HTTPS 网址，不要包含账号、密码或文件路径。");
            return uri.AbsoluteUri;
        }
        internal static string CoordinatePair(string raw)
        {
            string value=Field(raw,64,"高德坐标",false);
            if(value=="")return "";
            string position;
            if(!TryCoordinates(value,out position))
                throw new ArgumentException("高德坐标请按“经度,纬度”填写，如 116.407428,39.904178。");
            return position;
        }
        internal static bool TryCoordinates(string value,out string position)
        {
            position=null;
            if(String.IsNullOrWhiteSpace(value) || value.Trim().Length>64)return false;
            string[] parts=value.Replace('，',',').Split(',');
            const NumberStyles style=NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint;
            var culture=CultureInfo.InvariantCulture;
            decimal longitude,latitude;
            if(parts.Length!=2 || !Decimal.TryParse(parts[0].Trim(),style,culture,out longitude) ||
                !Decimal.TryParse(parts[1].Trim(),style,culture,out latitude) ||
                longitude< -180 || longitude>180 || latitude< -90 || latitude>90)return false;
            position=longitude.ToString("0.########",culture)+","+latitude.ToString("0.########",culture);
            return true;
        }
        internal static Favorite Site(string name,string url,string category,string note)
        {
            string group=Field(category,32,"分类",false);
            return new Favorite { Name=Field(name,80,"名称",true),Address=WebAddress(url),
                Category=group==""?"未分类":group,Note=Field(note,240,"备注",false),Coordinates="" };
        }
        internal static Favorite Official(string name,string url,string category,string region,string keywords)
        {
            var entry=Site(name,url,category,"");
            entry.Region=region;
            entry.aliases=" "+Field(keywords,240,"别名",true)+" ";
            var target=new Uri(entry.Address);
            if(target.PathAndQuery=="/")entry.homeHost=target.Host;
            // Index common unspaced forms such as "国外视频" and "国内AI助手".
            string compact=entry.Category.Replace(" ","");
            entry.directoryText=entry.Name+" "+entry.Name.Replace(" ","")+" "+entry.Address+" "+
                entry.Category+" "+region+compact+(region=="国外"?" 海外"+compact+" 国际":"")+entry.aliases;
            return entry;
        }
        internal static Favorite Place(string name,string address,string note,string coordinates)
        {
            return new Favorite { Name=Field(name,80,"名称",true),Address=Field(address,200,"地点或详细地址",true),
                Category="",Note=Field(note,240,"备注",false),Coordinates=CoordinatePair(coordinates) };
        }
        internal bool Matches(string[] words)
        {
            if(words.Length==0)return true;
            string text=directoryText??(Name+" "+Address+" "+Category+" "+Note+" "+Coordinates);
            return words.All(w=>text.IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0);
        }
        // Stable ordering within a rank keeps the curated sequence for broad searches.
        internal int DirectoryRank(string term)
        {
            const StringComparison cmp=StringComparison.OrdinalIgnoreCase;
            if(Name.Equals(term,cmp) || Address.Equals(term,cmp))return 0;
            if(aliases.IndexOf(" "+term+" ",cmp)>=0 || String.Equals(homeHost,term,cmp))return 1;
            if(Name.StartsWith(term,cmp))return 2;
            if(Name.IndexOf(term,cmp)>=0)return 3;
            return 4;
        }
    }

    // One bounded UTF-8 file per library. Values cannot contain tabs/newlines.
    // Never repair a malformed file by silently publishing a partial snapshot.
    internal sealed class FavoriteStore
    {
        const int MaxBytes=4*1024*1024;
        static readonly Encoding Utf8=new UTF8Encoding(false,true);
        readonly bool places;
        readonly string file,header;
        List<Favorite> items=new List<Favorite>();
        string snapshot;
        bool loaded;
        internal IEnumerable<Favorite> Items { get { return loaded?items:Enumerable.Empty<Favorite>(); } }

        internal FavoriteStore(string root,bool places)
        {
            this.places=places;
            file=Path.Combine(root,places?"places.tsv":"sites.tsv");
            header=places?"ZeroTools Places 1":"ZeroTools Sites 1";
        }
        string Read()
        {
            LocalFiles.LocalPath(file);
            try
            {
                LocalFiles.DirectoryPath(Path.GetDirectoryName(file));
                if(LocalFiles.Skip(File.GetAttributes(file)))
                    throw new IOException("收藏文件不是普通本机文件。");
                using(var stream=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
                {
                    if(stream.Length>MaxBytes)throw new IOException("收藏文件超过 4 MiB，已保留原文件。");
                    using(var reader=new StreamReader(stream,Utf8,false))return reader.ReadToEnd();
                }
            }
            catch(FileNotFoundException){ return null; }
            catch(DirectoryNotFoundException){ return null; }
        }
        internal void Load()
        {
            bool valid=loaded;
            loaded=false;
            var next=new List<Favorite>();
            string raw=Read();
            if(valid && raw==snapshot) { loaded=true;return; }
            if(raw!=null)
            {
                using(var reader=new StringReader(raw))
                {
                    if(reader.ReadLine()!=header)throw new IOException("无法识别收藏文件的格式，已保留原文件。");
                    string line;
                    while((line=reader.ReadLine())!=null)
                    {
                        string[] fields=line.Split('\t');
                        if(fields.Length!=4)throw new IOException("收藏文件不完整，已保留原文件。");
                        try
                        {
                            next.Add(places?Favorite.Place(fields[0],fields[1],fields[2],fields[3]):
                                Favorite.Site(fields[0],fields[1],fields[2],fields[3]));
                        }
                        catch(ArgumentException e){ throw new IOException("收藏文件中有无效的记录，已保留原文件。",e); }
                    }
                }
            }
            items=next;
            snapshot=raw;
            loaded=true;
        }
        internal void Save(Favorite previous,Favorite entry)
        {
            if(entry==null || entry.IsPlace!=places)throw new ArgumentException("收藏类型不正确。");
            if(items.Any(x=>x!=previous && x.Address==entry.Address && (!places || x.Name==entry.Name)))
                throw new ArgumentException(places?"已有同名同址的地点。":"这个网址已在「我的收藏」中。");
            var next=new List<Favorite>(items);
            if(previous==null)next.Insert(0,entry);
            else
            {
                int i=next.IndexOf(previous);
                if(i<0)throw Changed();
                next[i]=entry;
            }
            Commit(next);
        }
        internal void Remove(Favorite item)
        {
            var next=new List<Favorite>(items);
            if(!next.Remove(item))throw Changed();
            Commit(next);
        }
        internal void Merge(IEnumerable<Favorite> additions)
        {
            if(places)throw new ArgumentException("只能向个人网址库导入书签。");
            var next=additions.ToList();
            if(next.Count==0)throw new ArgumentException("没有可导入的书签。");
            var seen=new HashSet<string>(items.Select(item=>item.Address),StringComparer.Ordinal);
            foreach(var item in next)
                if(item==null || item.IsPlace || item.Region!="" || !seen.Add(item.Address))
                    throw new ArgumentException("书签无效或已收藏，请重新预览。");
            next.AddRange(items);
            Commit(next);
        }
        internal void RenameGroup(string before,string after)
        {
            if(places)throw new ArgumentException("请选择个人网址分组。");
            string group=Favorite.Field(after,32,"新分类",true);
            if(!items.Any(x=>String.Equals(x.Category,before,StringComparison.OrdinalIgnoreCase)))throw Changed();
            Commit(items.Select(x=>String.Equals(x.Category,before,StringComparison.OrdinalIgnoreCase)?
                Favorite.Site(x.Name,x.Address,group,x.Note):x).ToList());
        }
        static IOException Changed()
        {
            return new IOException("收藏已在其他窗口更改。请退出编辑并重新打开此工具，核对后再保存。");
        }
        internal void CheckFresh()
        {
            if(!loaded || Read()!=snapshot)throw Changed();
        }
        void Commit(List<Favorite> next)
        {
            if(!loaded)throw new IOException("尚未正确读取收藏，未写入文件。");
            var text=new StringBuilder().AppendLine(header);
            foreach(var x in next)
                text.AppendLine(places?String.Join("\t",x.Name,x.Address,x.Note,x.Coordinates):
                    String.Join("\t",x.Name,x.Address,x.Category,x.Note));
            string value=text.ToString();
            if(Utf8.GetByteCount(value)>MaxBytes)throw new IOException("收藏文件超过 4 MiB，未保存本次更改。");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            // Serialize writers across instances and reject stale read-modify-write cycles.
            using(new FileStream(file+".lock",FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose))
            {
                if(Read()!=snapshot)throw Changed();
                string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                bool owned=false;
                try
                {
                    using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    {
                        owned=true;
                        byte[] bytes=Utf8.GetBytes(value);
                        output.Write(bytes,0,bytes.Length);
                        output.Flush(true);
                    }
                    if(snapshot==null)File.Move(temp,file);
                    else File.Replace(temp,file,null);
                    owned=false;
                }
                finally { if(owned)File.Delete(temp); }
            }
            snapshot=value;
            items=next;
        }
    }
}
