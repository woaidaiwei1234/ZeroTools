using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace Zero
{
    internal static partial class Tests
    {
        sealed class WireResult
        {
            internal int Code;
            internal byte[] Bytes;
            internal string Text { get {return Encoding.UTF8.GetString(Bytes);} }
        }
        static WireResult Exchange(TransferSession link,string path,string key=null,byte[] data=null,string name=null,string origin=null)
        {
            var request=(HttpWebRequest)WebRequest.Create(link.Origin+path);
            request.Proxy=null;request.AllowAutoRedirect=false;request.KeepAlive=false;request.Timeout=5000;request.ReadWriteTimeout=5000;
            request.ServicePoint.Expect100Continue=false;
            if(origin!=null)request.Headers["Origin"]=origin;
            if(key!=null)request.Headers["X-Zero-Key"]=key;
            if(data!=null)
            {
                request.Method="POST";
                request.Headers["X-Zero-File"]=Uri.EscapeDataString(name);
                request.ContentLength=data.Length;
                using(var body=request.GetRequestStream())body.Write(data,0,data.Length);
            }
            HttpWebResponse response;
            try{response=(HttpWebResponse)request.GetResponse();}
            catch(WebException error)
            {
                response=error.Response as HttpWebResponse;
                if(response==null)throw;
            }
            using(response)
            using(var body=response.GetResponseStream())
            using(var memory=new MemoryStream())
            {
                body.CopyTo(memory);
                return new WireResult{Code=(int)response.StatusCode,Bytes=memory.ToArray()};
            }
        }
        static string RawHeader(TransferSession link,string parameters)
        {
            return "POST /upload HTTP/1.1\r\nHost: "+new Uri(link.Origin).Authority+
                "\r\nX-Zero-Key: "+new Uri(link.Url).Fragment.Substring(1)+"\r\n"+parameters+"\r\n\r\n";
        }
        static TcpClient SendHeader(TransferSession link,string header)
        {
            var client=new TcpClient();
            client.ReceiveTimeout=3000;
            client.Connect(IPAddress.Loopback,new Uri(link.Origin).Port);
            byte[] raw=Encoding.ASCII.GetBytes(header);
            client.GetStream().Write(raw,0,raw.Length);
            return client;
        }
        static string RawStatus(TransferSession link,string header)
        {
            using(var client=SendHeader(link,header))
            using(var reader=new StreamReader(client.GetStream(),Encoding.ASCII))return reader.ReadLine();
        }
        static bool WaitTransfer(Func<bool> done)
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            do { Dispatch();if(done())return true;Thread.Sleep(25); }while(watch.ElapsedMilliseconds<4500);
            return false;
        }
        static void CheckTransfer(Desk desk,string root)
        {
            string folder=Path.Combine(root,"接收"),share=Path.Combine(root,"分享 + 图 #1 & 文件.txt");
            Directory.CreateDirectory(folder);
            var contents=Encoding.UTF8.GetBytes("本机回环验证 & =%#?\r\n🐉\0测试");
            File.WriteAllBytes(share,contents);
            Check(TransferSession.IsPrivate(IPAddress.Parse("10.88.2.3")) && TransferSession.IsPrivate(IPAddress.Parse("172.31.255.2")) &&
                TransferSession.IsPrivate(IPAddress.Parse("192.168.1.123")) && !TransferSession.IsPrivate(IPAddress.Any) &&
                !TransferSession.IsPrivate(IPAddress.Parse("172.32.1.2")) && !TransferSession.IsPrivate(IPAddress.Parse("203.0.113.4")) &&
                !TransferSession.IsPrivate(IPAddress.IPv6Any),"LAN session accepts only explicit private IPv4 interfaces");
            foreach(string name in new[]{"../x","a\\b","..",".env","safe.txt:hidden","nul.txt","CoM¹.txt","abc.txt.","a\u202exe.txt","desktop.ini","a.lnk"})
                RequireFailure(()=>TransferSession.SafeName(name),"receive rejects invalid file name "+(name.IndexOf('\u202e')>=0?"bidi":name));
            var chosen=TransferShare.Select(share);
            string key,origin;
            using(var link=TransferSession.Start(IPAddress.Loopback,folder,chosen,TimeSpan.FromMinutes(2)))
            {
                origin=link.Origin;
                key=new Uri(link.Url).Fragment.Substring(1);
                var landing=Exchange(link,"/");
                Check(landing.Code==200 && landing.Text.Contains("X-Zero-Key") && landing.Text.Contains("上传") &&
                    !landing.Text.Contains(key) && !landing.Text.Contains("图 #1") && !landing.Text.Contains("https://"),
                    "mobile landing page ships offline and reveals no key, path or shared file name");
                Check(Exchange(link,"/download").Code==403 && Exchange(link,"/item",key+"wrong").Code==403 &&
                    Exchange(link,"/item",key,null,null,"http://example.invalid").Code==403,
                    "random session secret and origin required for data endpoints");
                Check(RawStatus(link,"GET / HTTP/1.1\r\nHost: example.invalid\r\n\r\n").Contains("403"),
                    "requests to a different host do not receive the session page");
                Check(Exchange(link,"/download?file=anything",key).Code==404,"session does not serve user-supplied paths");
                var listing=Exchange(link,"/item",key,null,null,link.Origin);
                Check(listing.Code==200 && listing.Text.Contains("图 #1") && !listing.Text.Contains(root),"only the selected share name is visible to the phone");
                Check(Exchange(link,"/download",key).Bytes.SequenceEqual(contents),"selected file downloads intact");
                File.WriteAllText(share,"changed after selection");
                Check(Exchange(link,"/download",key).Code==409,"changed share is not sent");
                Check(RawStatus(link,RawHeader(link,"Content-Length: 9999999999\r\nX-Zero-File: large.jpg")).Contains("413"),
                    "an oversize upload is refused before allocating or writing");
                Check(RawStatus(link,RawHeader(link,"Content-Length: 4\r\nContent-Length: 8\r\nX-Zero-File: fail.txt")).Contains("400"),
                    "ambiguous upload framing is rejected");
                Check(Exchange(link,"/upload",key,contents,"../escape").Code==400 && !File.Exists(Path.Combine(root,"escape")),
                    "escaped filename cannot leave the receiving folder");
                const string name="旅行 + 影像 & #2 🐉.txt";
                string destination=Path.Combine(folder,name);
                var sent=Exchange(link,"/upload",key,contents,name,link.Origin);
                var item=link.Pending;
                Check(sent.Code==202 && item!=null && item.Name==name && item.Size==contents.Length && !File.Exists(destination),
                    "completed uploads remain private pending explicit confirmation");
                Check(Exchange(link,"/upload",key,contents,"other.txt").Code==409 && link.Pending==item,
                    "a pending file cannot be replaced by another upload");
                File.WriteAllText(destination,"already exists");
                RequireFailure(()=>link.Accept(item,name),"a late conflict does not clobber an existing file");
                Check(File.ReadAllText(destination)=="already exists" && link.Pending==item,"retry retains the pending bytes and existing file");
                link.Accept(item,"收到的 "+name);
                Check(File.ReadAllBytes(Path.Combine(folder,"收到的 "+name)).SequenceEqual(contents) && link.Pending==null,"verified receive can be saved under a new name");
                Exchange(link,"/upload",key,contents,"不要保存.txt");
                link.Reject(link.Pending);
                Check(link.Pending==null && !File.Exists(Path.Combine(folder,"不要保存.txt")) && Directory.GetFiles(folder,"*.part").Length==0,
                    "declining an incoming file erases only the temporary transfer");
                using(var interrupted=SendHeader(link,RawHeader(link,"Content-Length: 2000\r\nX-Zero-File: partial.txt")))
                    Check(WaitTransfer(()=>Directory.GetFiles(folder,"*.part").Any()),"partial uploads stay isolated");
                Check(WaitTransfer(()=>!Directory.GetFiles(folder,"*.part").Any()) && link.Pending==null,"disconnect cleans the incomplete upload");
                Exchange(link,"/upload",key,contents,"stopping.txt");
                link.Dispose();
                Check(!link.Active && !Directory.GetFiles(folder,"*.part").Any() && !File.Exists(Path.Combine(folder,"stopping.txt")),
                    "manual stop drops pending items and releases their handles");
            }
            using(var client=new TcpClient())
            {
                bool refused=false;
                try{client.Connect(IPAddress.Loopback,new Uri(origin).Port);}catch(SocketException){refused=true;}
                Check(refused,"stopped server port refuses a new connection");
            }
            using(var live=TransferSession.Start(IPAddress.Loopback,folder,null,TimeSpan.FromSeconds(1.5)))
            {
                string next=new Uri(live.Url).Fragment.Substring(1);
                Check(key!=next && Exchange(live,"/item",key).Code==403 && Exchange(live,"/download",next).Code==404,
                    "new session invalidates old secret and shares nothing by default");
                using(var hung=SendHeader(live,RawHeader(live,"Content-Length: 2000\r\nX-Zero-File: timeout.txt")))
                    Check(WaitTransfer(()=>!live.Active && !Directory.GetFiles(folder,"*.part").Any()),"expiration cancels a stalled transfer and closes the port");
            }
            var view=Workspace(desk,"局域网互传");
            var pane=(TransferPane)view.DataContext;
            Check(!pane.Active && Control<Image>(view,"Code").Source==null && !Control<Button>(view,"Begin").IsEnabled,
                "the LAN workspace opens idle with no network enumeration");
            Check(Control<TextBlock>(view,"Status").Text.Contains("默认关闭") && !desk.Part<Button>("LanActive").IsVisible,
                "initial sharing state makes opt-in clear and leaves the rail idle");
            Capture(desk,"desktop-transfer-idle",870,548);
            pane.ChooseShared(share);
            Check(Control<TextBlock>(view,"Shared").Text.Contains("分享 +"),"file selection names the only outgoing share");
            pane.ChooseShared(Path.Combine(folder,"missing.txt"));
            Check(!Control<Button>(view,"Unshare").IsVisible && Control<TextBlock>(view,"Shared").Text.Contains("不分享"),
                "a failed change of shared file cannot leave the previous file armed");
            pane.TestLoopback(folder,TransferShare.Select(share));
            var hub=(EfficiencyPage)desk.Current;
            hub.Home();Dispatch();
            var indicator=desk.Part<Button>("LanActive");
            Check(indicator.IsVisible && !desk.Part<Button>("ClipActive").IsVisible,
                "a temporary network session remains visible from the tool catalog");
            using(var simulated=new ClipboardPane(desk,new MockClipboard()))
            {
                Click(Control<Button>(simulated.View,"Listen"));
                desk.SetAwake(true);
                Capture(desk,"desktop-active-sessions",870,548);
                var tip=desk.Part<TextBlock>("SideTip");
                var rail=desk.Part<Border>("Rail");
                Check(tip.IsVisible && desk.Part<Button>("ClipActive").IsVisible && indicator.IsVisible &&
                    indicator.TranslatePoint(new Point(indicator.ActualWidth,0),rail).X<rail.ActualWidth,
                    "clipboard, transfer and awake indicators fit together in the smallest layout");
                desk.SetAwake(false);
            }
            Check(indicator.IsVisible && !desk.Part<Button>("ClipActive").IsVisible,
                "stopping one session leaves the other indicator visible");
            Click(indicator);Dispatch();
            Check(view.IsVisible && pane.Active,"a click on the network indicator returns to the same session");
            string url=Control<TextBox>(view,"Link").Text;
            Check(QrCodec.Decode((System.Windows.Media.Imaging.BitmapSource)Control<Image>(view,"Code").Source)==url,
                "desktop QR round-trips to the correct ephemeral loopback link");
            Check(Exchange(pane.Current,"/upload",new Uri(url).Fragment.Substring(1),contents,"手机照片 #3.jpg").Code==202 &&
                WaitTransfer(()=>Control<Button>(view,"Accept").IsEnabled),"incoming offer reaches the visible desktop approval controls");
            Capture(desk,"desktop-transfer-active",1220,800);
            desk.Appearance(true,false);Capture(desk,"desktop-transfer-night",870,548);desk.Appearance(false,false);
            Click(Control<Button>(view,"Accept"));
            Check(WaitTransfer(()=>!pane.Busy && File.Exists(Path.Combine(folder,"手机照片 #3.jpg"))),"desktop confirmation publishes the file");
            Click(Control<Button>(view,"Stop"));
            Check(!pane.Active && Control<Image>(view,"Code").Source==null && Control<TextBox>(view,"Link").Text=="",
                "stopping clears the link and its QR from the view");
            pane.TestLoopback(folder,null);
            pane.Dispose();
            Check(!pane.Active,"disposing the desktop shuts down its active transfer");
            Check(!indicator.IsVisible && desk.Part<TextBlock>("SideTip").IsVisible,"session end restores the idle rail indicator");
        }
    }
}
