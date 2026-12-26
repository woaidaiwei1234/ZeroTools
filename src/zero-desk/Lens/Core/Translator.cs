using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace ZeroLens
{
    internal sealed class Lexicon
    {
        readonly Dictionary<string,string> terms=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> keep=new HashSet<string>(new []{"ST-LINK","Git Gui","Git","Windows","USB","CPU","GPU","IDE","RAM","ROM","GUI","RGB","API","UTF-8","ASCII","HTTP","TCP","UDP","HDMI","Qwen","ZeroLens","JPEG","PNG","PDF","HTML","JSON","CSV","MHz","GB","GB/s","OK!"},StringComparer.OrdinalIgnoreCase);
        internal int Count{get{return terms.Count;}}
        internal Lexicon(){Load(Asset.Text("terms"));}
        void Load(string text){
            foreach(var line in text.Split('\n')){
                var columns=line.TrimEnd('\r').Split('\t');
                if(columns.Length==2 && !columns[0].StartsWith("#") && columns[0].Trim().Length>0 &&
                    columns[1].Trim().Length>0 && columns[1].Length<150)terms[columns[0].Trim()]=columns[1].Trim();
            }
        }
        internal bool Preserve(string text){
            return keep.Contains(text)||Regex.IsMatch(text,@"^[A-Z]{1,8}[-_.]?\d{2,}[A-Z]*$|^F[0-9]{1,2}$|^[a-zA-Z]\d{1,2}(\.\d{1,4})+$");
        }
        static readonly Regex Counter=new Regex(@"^(\d{1,5}) (file|folder|item|result|match|error|warning|row|column)(?:s|es)?( selected| found)?$",RegexOptions.IgnoreCase|RegexOptions.Compiled|RegexOptions.CultureInvariant);
        static readonly Regex Position=new Regex(@"^(Step|Page) (\d{1,5}) of (\d{1,5})$",RegexOptions.IgnoreCase|RegexOptions.Compiled|RegexOptions.CultureInvariant);
        static readonly Regex Progress=new Regex(@"^(Saving|Loading|Copying|Moving|Extracting|Compressing|Downloading|Uploading|Installing|Processing|Scanning|Exporting|Importing|Updating)\s+(\d{1,2}|100)%$",RegexOptions.IgnoreCase|RegexOptions.Compiled|RegexOptions.CultureInvariant);
        static readonly Dictionary<string,string> Units=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {"file"," 个文件"},{"folder"," 个文件夹"},{"item"," 项"},{"result"," 个结果"},{"match"," 个匹配项"},
            {"error"," 个错误"},{"warning"," 条警告"},{"row"," 行"},{"column"," 列"}
        };
        internal string Get(string s){
            var term=Glossary.Resolve(s,Find);
            if(term!=null)return term;
            if(s.StartsWith("About ",StringComparison.Ordinal) && Regex.IsMatch(s,@"^About [A-Z][a-zA-Z0-9_.+\-]*(?: [A-Z0-9][a-zA-Z0-9_.+\-]*){0,3}$"))
                return "关于 "+s.Substring(6);
            if(!s.Any(Char.IsDigit))return null;
            var m=Counter.Match(s);
            if(m.Success){
                string part=m.Groups[3].Value.ToLowerInvariant();
                return (part==" selected"?"已选择 ":part==" found"?"找到 ":"")+m.Groups[1].Value+Units[m.Groups[2].Value];
            }
            m=Position.Match(s);
            if(m.Success){
                string unit=m.Groups[1].Value.Equals("Step",StringComparison.OrdinalIgnoreCase)?" 步":" 页";
                return "第 "+m.Groups[2].Value+unit+"，共 "+m.Groups[3].Value+unit;
            }
            m=Progress.Match(s);
            if(m.Success){
                var prefix=Find(m.Groups[1].Value);
                if(prefix!=null)return prefix+" "+m.Groups[2].Value+"%";
            }
            return null;
        }
        string Find(string text){string word;return terms.TryGetValue(text,out word)?word:null;}
    }

    // Called on the UI dispatcher. Running batches never hold up UI Automation or drawing.
    internal sealed class Translator : IDisposable
    {
        readonly Dispatcher ui;
        readonly Lexicon dictionary=new Lexicon();
        internal readonly Glossary Personal;
        internal string Scope="";
        internal List<Mark> Review {get;private set;}
        internal readonly Dictionary<string,string> Session=new Dictionary<string,string>(StringComparer.Ordinal);
        readonly Dictionary<string,int> misses=new Dictionary<string,int>();
        internal Action Changed=delegate{};
        LocalModel engine;
        CancellationTokenSource token;
        int cycle;
        bool busy,started;
        string lastError="";
        internal int TotalTerms {get{return dictionary.Count;}}
        internal bool Busy {get{return busy;}}
        internal bool ModelReady {get{return engine!=null&&engine.Ready;}}
        internal bool ModelFailed {get{return engine!=null&&engine.Broken;}}
        internal string Status {get{return engine==null?"待启动":!started && engine.Available?"词典已匹配 · 模型待命":engine.Status;}}
        internal bool Started {get{return started;}}
        internal string LastError {get{return lastError;}}
        internal Translator(Dispatcher owner):this(owner,new Glossary(LensPaths.Current.Value.Glossary)){}
        internal Translator(Dispatcher owner,Glossary glossary){
            ui=owner;Personal=glossary;Review=new List<Mark>();
        }
        internal void Begin(bool ai){
            Reset();
            if(ai)engine=new LocalModel();
        }
        void Prepare(){
            if(engine==null||started)return;
            started=true;
            var e=engine;
            e.Start().ContinueWith(t=>{
                if(t.IsFaulted){var ignored=t.Exception;GC.KeepAlive(ignored);}
                Post(()=>{if(engine==e)Changed();});
            });
        }
        void Post(Action a){if(!ui.HasShutdownStarted)ui.BeginInvoke(DispatcherPriority.Background,a);}
        internal void NewTarget(){
            cycle++;
            if(token!=null)token.Cancel();
            token=new CancellationTokenSource();
            Session.Clear();Review.Clear();misses.Clear();busy=false;lastError="";
        }
        internal void Reset(){
            NewTarget();
            started=false;
            if(engine!=null){engine.Dispose();engine=null;}
        }
        internal List<Mark> Match(List<Box> candidates,bool request,out int waiting){
            var labels=new List<Mark>();
            Review=new List<Mark>();
            var pending=new List<string>();
            foreach(var box in candidates.OrderByDescending(a=>a.Popup?3:a.Menu?2:1)){
                string text=box.Text;
                string value=Personal.Find(text,Scope);
                string origin="术语";
                if(value==null){value=dictionary.Get(text);origin="词典";}
                if(value==null && Session.TryGetValue(text,out value))origin="35B";
                if(value==null){
                    if(dictionary.Preserve(text))continue;
                    bool retry=!misses.ContainsKey(text)||misses[text]<2;
                    if(retry&&!pending.Contains(text))pending.Add(text);
                    origin=engine!=null&&!ModelFailed&&retry?"待翻译":"未翻译";
                }
                var mark=new Mark{From=box,To=value,Source=value==text?"保留原文":origin};
                Review.Add(mark);
                if(value!=null && value!=text)labels.Add(mark);
            }
            waiting=pending.Count;
            if(request && pending.Count>0)Prepare();
            if(request && !busy && pending.Count>0 && ModelReady){
                var batch=pending.Take(6).ToArray();
                int current=cycle;
                var cancel=token.Token;
                LocalModel server=engine;
                busy=true;
                Task.Run(()=>{
                    bool error=false;
                    try{
                        server.Send(batch,(i,text)=>{
                            if(cancel.IsCancellationRequested)return;
                            Post(()=>{
                                if(current!=cycle)return;
                                if(Session.Count>=1600)Session.Clear();
                                Session[batch[i]]=text;
                                Changed();
                            });
                        },cancel);
                    }catch(Exception){error=true;}
                    Post(()=>{
                        if(current!=cycle)return;
                        busy=false;
                        lastError=error?"个别译文未返回，可以手动刷新":"";
                        foreach(var key in batch)if(!Session.ContainsKey(key))
                            misses[key]=misses.ContainsKey(key)?misses[key]+1:1;
                        Changed();
                    });
                });
            }
            return labels;
        }
        internal void Retry(){misses.Clear();lastError="";}
        public void Dispose(){Reset();}
    }
}
