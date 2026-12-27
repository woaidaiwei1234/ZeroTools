using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Web.Script.Serialization;

namespace Zero
{
    internal sealed partial class TransferSession
    {
        sealed class HttpProblem : Exception
        {
            internal readonly int Status;
            internal HttpProblem(int status){Status=status;}
        }
        sealed class Request
        {
            internal string Method,Path;
            internal readonly Dictionary<string,string> Headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            internal string Header(string name)
            {
                string value;
                return Headers.TryGetValue(name,out value)?value:null;
            }
        }
        // One bounded request per connection. No chunked requests, URL routing,
        // cookies, cross-origin reads, filesystem paths or directory listings.
        static Request Parse(Stream input)
        {
            var text=new StringBuilder();
            while(true)
            {
                int c=input.ReadByte();
                if(c<0)throw new EndOfStreamException();
                if((c<32 && c!='\n' && c!='\r' && c!='\t') || c>126 || text.Length>=12288)throw new HttpProblem(400);
                text.Append((char)c);
                int length=text.Length;
                if(c=='\n' && length>=4 && text[length-2]=='\r' && text[length-3]=='\n' && text[length-4]=='\r')break;
            }
            string[] lines=text.ToString().Split(new[]{"\r\n"},StringSplitOptions.None);
            var first=lines[0].Split(' ');
            if(first.Length!=3 || first[2]!="HTTP/1.1" || !first[1].StartsWith("/",StringComparison.Ordinal))
                throw new HttpProblem(400);
            var request=new Request{Method=first[0],Path=first[1]};
            for(int i=1;i<lines.Length-2;i++)
            {
                string line=lines[i];
                int at=line.IndexOf(':');
                if(at<=0 || line.IndexOfAny(new[]{'\r','\n'})>=0)throw new HttpProblem(400);
                string key=line.Substring(0,at);
                if(key.Trim()!=key || request.Headers.ContainsKey(key))throw new HttpProblem(400);
                request.Headers.Add(key,line.Substring(at+1).Trim());
            }
            if(request.Header("Transfer-Encoding")!=null || request.Header("Content-Encoding")!=null)throw new HttpProblem(400);
            return request;
        }
        static string Page()
        {
            using(var stream=typeof(TransferSession).Assembly.GetManifestResourceStream("TransferMobile"))
            using(var reader=new StreamReader(stream,Encoding.UTF8))return reader.ReadToEnd();
        }
        static string Reason(int status)
        {
            switch(status)
            {
                case 200:return "OK";
                case 202:return "Accepted";
                case 400:return "Bad Request";
                case 403:return "Forbidden";
                case 404:return "Not Found";
                case 409:return "Conflict";
                case 413:return "Content Too Large";
                case 507:return "Insufficient Storage";
                default:return "Transfer Error";
            }
        }
        static void SendHeader(Stream output,int status,string type,long length)
        {
            var head="HTTP/1.1 "+status+" "+Reason(status)+"\r\nConnection: close\r\nContent-Type: "+type+
                "\r\nContent-Length: "+length.ToString(CultureInfo.InvariantCulture)+
                "\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer"+
                "\r\nCache-Control: no-store\r\nContent-Security-Policy: default-src 'none'; connect-src 'self'; "+
                "script-src 'unsafe-inline'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'\r\n\r\n";
            byte[] bytes=Encoding.ASCII.GetBytes(head);
            output.Write(bytes,0,bytes.Length);
        }
        static void TextReply(Stream output,int status,string body,string type="text/plain")
        {
            byte[] bytes=Encoding.UTF8.GetBytes(body);
            SendHeader(output,status,type+"; charset=utf-8",bytes.Length);
            output.Write(bytes,0,bytes.Length);
        }
        void SendFile(Stream output,ref bool started)
        {
            if(share==null)throw new HttpProblem(404);
            using(var parent=new ParcelDirectory(Path.GetDirectoryName(share.FullPath)))
            using(var file=LocalFiles.OpenFile(share.FullPath,LocalFiles.ReadData,FileShare.Read))
            {
                share.Version.Verify(file);
                Reserve(share.Size);
                using(var source=new FileStream(file,FileAccess.Read,65536))
                {
                    started=true;
                    SendHeader(output,200,"application/octet-stream",share.Size);
                    CopyExactly(source,output,share.Size);
                }
            }
        }
        void Respond(Stream input,Stream output,ref bool started)
        {
            var request=Parse(input);
            if(!Active)throw new OperationCanceledException();
            string origin=request.Header("Origin");
            if(request.Header("Host")!=authority || (origin!=null && origin!=Origin))throw new HttpProblem(403);
            if(request.Method=="GET" && request.Path=="/")
            {
                started=true;
                TextReply(output,200,Page(),"text/html");
                return;
            }
            if(request.Header("X-Zero-Key")!=secret)throw new HttpProblem(403);
            if(request.Method=="GET" && request.Path=="/item")
            {
                var value=new {name=share==null?"":share.Name,bytes=share==null?0:share.Size,limit=Limit};
                started=true;
                TextReply(output,200,new JavaScriptSerializer().Serialize(value),"application/json");
                return;
            }
            if(request.Method=="GET" && request.Path=="/download")
            {
                SendFile(output,ref started);return;
            }
            if(request.Method!="POST" || request.Path!="/upload")throw new HttpProblem(404);
            long size;
            if(!Int64.TryParse(request.Header("Content-Length"),NumberStyles.None,CultureInfo.InvariantCulture,out size))
                throw new HttpProblem(400);
            if(size>Limit)throw new HttpProblem(413);
            string encoded=request.Header("X-Zero-File"),name;
            if(String.IsNullOrEmpty(encoded) || encoded.Length>2100)throw new HttpProblem(400);
            try {name=SafeName(Uri.UnescapeDataString(encoded));}
            catch(Exception ex)
            {
                if(!Ui.FileError(ex) && !(ex is UriFormatException))throw;
                throw new HttpProblem(400);
            }
            try {Receive(input,name,size);}
            catch(Exception ex)
            {
                if(!Ui.FileError(ex) || ex is EndOfStreamException || ex.InnerException is SocketException)throw;
                System.Threading.Interlocked.Exchange(ref lastError,"未收到完整文件，请检查接收目录权限和可用空间。");
                throw new HttpProblem(507);
            }
            started=true;
            TextReply(output,202,"Pending");
        }
        static bool Disconnected(Exception ex)
        {
            return Ui.FileError(ex) || ex is SocketException || ex is OperationCanceledException ||
                ex is ObjectDisposedException || ex is InvalidOperationException;
        }
        void Serve(object state)
        {
            var client=(TcpClient)state;
            try
            {
                NetworkStream connection;
                lock(gate)
                {
                    if(!Active)return;
                    client.ReceiveTimeout=15000;
                    client.SendTimeout=15000;
                    connection=client.GetStream();
                }
                using(var stream=connection)
                using(var input=new BufferedStream(stream,16384))
                {
                    bool started=false;
                    try {Respond(input,stream,ref started);return;}
                    catch(HttpProblem problem){TextReply(stream,problem.Status,Reason(problem.Status));}
                    catch(Exception ex)
                    {
                        if(!Disconnected(ex))throw;
                        if(started)return;
                        if(active && !(ex is EndOfStreamException))TextReply(stream,409,Reason(409));
                    }
                    // A phone may already have sent bytes after a rejected header.
                    // Closing a socket with unread data can reset the HTTP response.
                    // Half-close the reply first, then discard a bounded tail.
                    var socket=client.Client;
                    if(socket==null || !active)return;
                    socket.Shutdown(SocketShutdown.Send);
                    socket.ReceiveTimeout=250;
                    var tail=new byte[8192];
                    var deadline=System.Diagnostics.Stopwatch.StartNew();
                    for(int i=0;i<32 && deadline.ElapsedMilliseconds<350 && active;i++)
                        if(input.Read(tail,0,tail.Length)==0)break;
                }
            }
            catch(Exception ex){if(!Disconnected(ex))throw;}
            finally
            {
                lock(gate)clients.Remove(client);
                client.Close();
            }
        }
    }
}
