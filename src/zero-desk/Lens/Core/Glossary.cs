using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ZeroLens
{
    internal sealed class Term
    {
        internal readonly string English,Chinese,Scope;
        public string Original{get{return English;}}
        public string Translation{get{return English==Chinese?"保留原文":Chinese;}}
        public string AppliesTo{get{return Scope==""?"所有程序":Scope+".exe";}}
        public override string ToString(){return English+" · "+Translation+" · "+AppliesTo;}
        internal Term(string en,string zh,string scope){English=en;Chinese=zh;Scope=scope;}
        internal bool Same(string english,string scope){
            return string.Equals(English,english,StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(Scope,scope,StringComparison.OrdinalIgnoreCase);
        }
        internal static Term Parse(string line){
            if(line.StartsWith("#"))return null;
            var f=line.Split('\t');
            if(f.Length<2||f.Length>3)return null;
            string en=f[0].Trim(),zh=f[1].Trim(),scope=f.Length==3?f[2].Trim():"";
            if(en.Length==0||zh.Length==0||zh.Length>=150||f.Length==3&&scope.Length==0)return null;
            return new Term(en,zh,scope);
        }
    }

    // Two-column UTF-8 files remain compatible. An optional third field scopes
    // a term to the executable name. Only explicit edits get written.
    internal sealed class Glossary
    {
        const int MaxBytes=1024*1024;
        static readonly UTF8Encoding utf8=new UTF8Encoding(false,true);
        readonly string path;
        Dictionary<string,Term> items=Parse("");
        internal string Problem {get;private set;}
        internal IEnumerable<Term> Entries {get{return items.Values;}}
        internal int Count {get{return items.Count;}}
        internal Glossary(string file){path=file;Reload();}
        internal void Reload(){
            try{items=Parse(Read());Problem="";}
            catch(Exception e){
                if(!(e is IOException||e is UnauthorizedAccessException||e is InvalidDataException))throw;
                Problem="术语表读取失败，请检查 UTF-8 编码和文件权限";
            }
        }
        string Read(){
            if(!File.Exists(path))return "";
            var info=new FileInfo(path);
            if(info.Length>MaxBytes)throw new InvalidDataException("术语表超过 1 MB，请先精简。");
            try{return utf8.GetString(File.ReadAllBytes(path)).TrimStart('\ufeff');}
            catch(DecoderFallbackException){throw new InvalidDataException("术语表不是有效的 UTF-8 文件，未改动原文件。");}
        }
        static string Key(string en,string app){return (app??"")+"\t"+en;}
        static Dictionary<string,Term> Parse(string data){
            var map=new Dictionary<string,Term>(StringComparer.OrdinalIgnoreCase);
            foreach(string line in data.Split('\n')){
                var t=Term.Parse(line);
                if(t!=null)map[Key(t.English,t.Scope)]=t;
            }
            return map;
        }
        static string Value(Dictionary<string,Term> map,string en,string scope){
            Term term;
            return map.TryGetValue(Key(en,scope),out term)?term.Chinese:null;
        }
        internal string Exact(string english,string scope){return Value(items,english,scope);}
        internal string Find(string english,string scope){
            if(items.Count==0)return null;
            if(!String.IsNullOrEmpty(scope)){
                var hit=Resolve(english,s=>Exact(s,scope));
                if(hit!=null)return hit;
            }
            return Resolve(english,s=>Exact(s,""));
        }
        internal static string Resolve(string label,Func<string,string> find){
            var hit=find(label);
            if(hit!=null)return String.Equals(label,hit,StringComparison.OrdinalIgnoreCase)?label:hit;
            if(label.IndexOf(':')>=0){
                var blank=Regex.Match(label,@"^(.+?)\s*:\s*([-—–]{3,})$");
                if(blank.Success){
                    var head=blank.Groups[1].Value.Trim();
                    hit=find(head);
                    if(hit!=null)return string.Equals(head,hit,StringComparison.OrdinalIgnoreCase)?label:hit+"："+blank.Groups[2].Value;
                }
            }
            var simple=label.TrimEnd('…','.',':',' ','。');
            if(label==simple)return null;
            hit=find(simple);
            if(hit==null)return null;
            if(String.Equals(simple,hit,StringComparison.OrdinalIgnoreCase))return label;
            return hit+(label.EndsWith(":")?"：":label.EndsWith("...")||label.EndsWith("…")?"…":"");
        }
        static bool Invalid(string field){
            return String.IsNullOrWhiteSpace(field) || field.Length>=150 || field.Any(Char.IsControl);
        }
        internal void Save(string en,string zh,string scope){
            scope=scope??"";
            if(Invalid(en)||en.TrimStart().StartsWith("#")||zh!=null&&Invalid(zh)||
                scope.Length>0&&Invalid(scope))throw new ArgumentException("请填写有效的单行术语，长度不超过 149 个字符。");
            en=en.Trim();scope=scope.Trim();
            if(zh!=null)zh=zh.Trim();
            string data=Read();
            var disk=Parse(data);
            if(Exact(en,scope)!=Value(disk,en,scope))throw new InvalidOperationException("这条术语已被其他程序更改。请重新打开术语表后再编辑。");
            var rows=new List<string>();
            foreach(var row in data.Replace("\r\n","\n").Split('\n')){
                var term=Term.Parse(row);
                if(term==null || !term.Same(en,scope))rows.Add(row);
            }
            while(rows.Count>0&&rows[rows.Count-1].Length==0)rows.RemoveAt(rows.Count-1);
            if(zh!=null)rows.Add(en+"\t"+zh+(scope.Length>0?"\t"+scope:""));
            string output=rows.Count==0?"":String.Join("\r\n",rows)+"\r\n";
            if(utf8.GetByteCount(output)>MaxBytes)throw new InvalidDataException("术语表超过 1 MB，请先精简。");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllText(temp,output,utf8);
                if(File.Exists(path)){
                    if(data!=Read())throw new InvalidOperationException("术语表刚刚发生了变化，请重新打开后再保存。");
                    File.Replace(temp,path,null);
                }else File.Move(temp,path);
                items=Parse(output);Problem="";
            }finally{
                try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
}
