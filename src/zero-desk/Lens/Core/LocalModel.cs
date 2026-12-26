using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace ZeroLens
{
    internal static class Asset
    {
        internal static Stream Open(string id){
            var stream=typeof(Asset).Assembly.GetManifestResourceStream(id);
            if(stream==null)throw new InvalidDataException("缺少资源 "+id);
            return stream;
        }
        internal static string Text(string id){
            using(var s=Open(id))using(var r=new StreamReader(s,Encoding.UTF8))return r.ReadToEnd();
        }
    }

    // All model requests use one ephemeral, authenticated loopback endpoint owned by this process.
    internal sealed class LocalModel : IDisposable
    {
        internal const string ModelName="Qwen3.6-35B-A3B-UD-IQ4_XS.gguf";
        internal const string ServerName="llama-server.exe";
        // Local GGUF and llama.cpp paths come from the portable folder or the local override.
        internal readonly string Data,Server;
        readonly object mutex=new object();
        readonly CancellationTokenSource ending=new CancellationTokenSource();
        volatile string status="未加载";
        volatile bool ready;
        string token,origin;
        Process server;
        Task start;
        internal string Status {get{return status;}}
        internal bool Ready {get{return ready;}}
        internal bool Broken { get {return start!=null && (start.IsFaulted || start.IsCanceled || (start.IsCompleted && !ready));} }
        internal bool Available {get{return File.Exists(Data)&&File.Exists(Server);}}
        internal LocalModel(){
            var paths=LensPaths.Current.Value;
            Data=paths.Model;Server=paths.Server;
            if(!Available)status="找不到本机模型或引擎";
        }
        internal Task Start(){
            lock(mutex){
                if(start!=null)return start;
                return start=Task.Run((Action)Load);
            }
        }
        static string Key(){
            var b=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(b);
            return Convert.ToBase64String(b);
        }
        void OnServerExit(object sender,EventArgs args){
            ready=false;
            if(!ending.IsCancellationRequested && status!="模型启动失败")status="模型进程已退出";
        }
        void Load(){
            try{
                if(!Available)throw new FileNotFoundException("找不到模型或引擎");
                if(new FileInfo(Data).Length!=17730509792L){status="模型文件大小异常";throw new InvalidDataException();}
                status="正在加载 35B";
                token=Key();
                var socket=new TcpListener(IPAddress.Loopback,0);
                socket.Start();int port=((IPEndPoint)socket.LocalEndpoint).Port;socket.Stop();
                origin="http://127.0.0.1:"+port;
                string args="--model \""+Data+"\" --alias zerolens --host 127.0.0.1 --port "+port+
                    " --offline --ctx-size 4096 --n-gpu-layers all --n-cpu-moe 30 --threads 7 --threads-batch 8"+
                    " --batch-size 512 --ubatch-size 256 --flash-attn on --cache-type-k q8_0 --cache-type-v q8_0"+
                    " --parallel 1 --load-mode auto --fit off --no-webui --no-slots --jinja --reasoning off --cache-ram 96";
                var info=new ProcessStartInfo(Server,args){
                    WorkingDirectory=Path.GetDirectoryName(Server),RedirectStandardError=true,RedirectStandardOutput=true
                };
                // Do not inherit another project's server settings or API credentials.
                foreach(string k in info.EnvironmentVariables.Keys.Cast<string>().ToArray())
                    if(k.StartsWith("LLAMA_ARG_",StringComparison.OrdinalIgnoreCase))info.EnvironmentVariables.Remove(k);
                info.EnvironmentVariables["LLAMA_API_KEY"]=token;
                lock(mutex){
                    ending.Token.ThrowIfCancellationRequested();
                    server=Children.Start(info);
                    server.EnableRaisingEvents=true;server.Exited+=OnServerExit;
                    server.OutputDataReceived+=(s,e)=>{};server.ErrorDataReceived+=(s,e)=>{};
                    server.BeginOutputReadLine();server.BeginErrorReadLine();
                }
                var sw=Stopwatch.StartNew();
                while(sw.Elapsed.TotalSeconds<110){
                    ending.Token.ThrowIfCancellationRequested();
                    if(server.HasExited)throw new IOException("模型进程启动失败");
                    try{
                        var req=Request("/health","GET",1400);
                        using(var res=(HttpWebResponse)req.GetResponse()){
                            if(res.StatusCode==HttpStatusCode.OK){
                                status="正在预热 35B";
                                Send(new[]{"Find next","New project"},(idx,text)=>{},ending.Token);
                                ending.Token.ThrowIfCancellationRequested();
                                status="本地就绪";ready=true;return;
                            }
                        }
                    }catch(WebException e){if(e.Response!=null)e.Response.Close();}
                    if(ending.Token.WaitHandle.WaitOne(220))throw new OperationCanceledException();
                }
                status="模型启动超时";throw new TimeoutException();
            }catch(Exception){
                lock(mutex){
                    if(!ending.IsCancellationRequested && status.StartsWith("正在"))status="模型启动失败";
                    if(server!=null){server.Exited-=OnServerExit;Children.Finish(server);server=null;}
                }
                throw;
            }
        }
        HttpWebRequest Request(string path,string method,int timeout){
            var r=(HttpWebRequest)WebRequest.Create(origin+path);
            r.Method=method;r.Proxy=null;r.AllowAutoRedirect=false;r.KeepAlive=false;
            r.Headers["Authorization"]="Bearer "+token;
            r.Timeout=timeout;r.ReadWriteTimeout=timeout;r.ServicePoint.Expect100Continue=false;
            return r;
        }
        internal static bool DecodeLine(string raw,IList<string> inputs,out int index,out string text){
            index=-1;text=null;
            Match m=Regex.Match(raw.Trim(),@"^(\d{1,2})\s*[|｜]\s*(.+)$");
            int n;
            if(!m.Success||!Int32.TryParse(m.Groups[1].Value,out n)||n<1||n>inputs.Count)return false;
            var s=m.Groups[2].Value.Trim().Trim('“','”','"','\u3000');
            if(s.Length<1 || s.Length>Math.Min(180,inputs[n-1].Length*2+6)||s.Contains("|")||s.Contains("<")||
                !Regex.IsMatch(s,@"[\u3400-\u9fff]")||Regex.IsMatch(s,@"[\r\n\t]"))return false;
            const string tokens=@"\{[^{}]+\}|%[dsf]|0[xX][0-9A-Fa-f]+|\d+(?:\.\d+)*";
            var original=Regex.Matches(inputs[n-1],tokens).Cast<Match>().Select(x=>x.Value).OrderBy(x=>x,StringComparer.Ordinal);
            var translated=Regex.Matches(s,tokens).Cast<Match>().Select(x=>x.Value).OrderBy(x=>x,StringComparer.Ordinal);
            if(!original.SequenceEqual(translated))return false;
            index=n-1;text=s;return true;
        }
        internal void Send(IList<string> rows,Action<int,string> submit,CancellationToken cancel){
            cancel.ThrowIfCancellationRequested();ending.Token.ThrowIfCancellationRequested();
            var json=new JavaScriptSerializer();
            var data=new {
                model="zerolens",temperature=0,seed=7,stream=true,max_tokens=Math.Min(768,80*rows.Count+32),
                chat_template_kwargs=new{enable_thinking=false},
                messages=new[]{new {role="system",content=Asset.Text("prompt").Trim()},
                    new {role="user",content=String.Join("\n",rows.Select((s,i)=>(i+1).ToString()+"|"+s))}}
            };
            var bytes=Encoding.UTF8.GetBytes(json.Serialize(data));
            var req=Request("/v1/chat/completions","POST",45000);
            req.ContentType="application/json";req.ContentLength=bytes.Length;
            var delivered=new HashSet<int>();
            Action<string> take=delegate(string line){
                int idx;string text;
                if(DecodeLine(line,rows,out idx,out text)&&delivered.Add(idx))submit(idx,text);
            };
            using(ending.Token.Register(req.Abort))
            using(cancel.Register(req.Abort)){
                using(var s=req.GetRequestStream())s.Write(bytes,0,bytes.Length);
                using(var response=req.GetResponse())
                using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)){
                    string line,body="";
                    while((line=reader.ReadLine())!=null){
                        if(!line.StartsWith("data:",StringComparison.Ordinal))continue;
                        var part=line.Substring(5).Trim();if(part=="[DONE]")break;
                        var item=json.Deserialize<Dictionary<string,object>>(part);
                        object choices;
                        if(!item.TryGetValue("choices",out choices))continue;
                        var first=(choices as System.Collections.IList);
                        if(first==null||first.Count==0)continue;
                        var obj=(Dictionary<string,object>)first[0];
                        var delta=(Dictionary<string,object>)obj["delta"];
                        object content;
                        if(!delta.TryGetValue("content",out content)||content==null)continue;
                        body+=content.ToString();
                        if(body.Length>4096)break;
                        int newline;
                        while((newline=body.IndexOf('\n'))>=0){
                            take(body.Substring(0,newline));body=body.Substring(newline+1);
                        }
                    }
                    if(body.Length>0)take(body);
                    if(delivered.Count==0)throw new InvalidDataException("没有获得可用译文");
                }
            }
        }
        public void Dispose(){
            lock(mutex){
                if(!ending.IsCancellationRequested)ending.Cancel();
                ready=false;status="已卸载";
                if(server!=null){server.Exited-=OnServerExit;Children.Finish(server);server=null;}
            }
        }
    }
}
