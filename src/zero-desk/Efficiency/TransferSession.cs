using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;

namespace Zero
{
    internal sealed class LanAddress
    {
        internal IPAddress Address;
        internal string Adapter;
        public override string ToString(){return Address+"  ·  "+Adapter;}
    }
    internal sealed class TransferShare
    {
        internal readonly string FullPath,Name;
        internal readonly ParcelVersion Version;
        internal long Size { get {return Version.Stamp.Size;} }
        TransferShare(string path,ParcelVersion version)
        {
            FullPath=path;Name=Path.GetFileName(path);Version=version;
        }
        internal static TransferShare Select(string path)
        {
            string file=ParcelFiles.PathOf(path);
            using(var directory=new ParcelDirectory(Path.GetDirectoryName(file)))
            {
                var share=new TransferShare(file,ParcelFiles.Inspect(file));
                if(share.Size>TransferSession.Limit)throw new IOException("单个分享文件不能超过 128 MiB。");
                return share;
            }
        }
    }
    internal sealed class TransferItem : IDisposable
    {
        internal readonly string Name;
        internal readonly long Size;
        internal readonly FileStream Content;
        internal TransferItem(string directory,string name,long size)
        {
            Name=name;Size=size;
            string temporary=Path.Combine(directory,".zero-receive-"+Guid.NewGuid().ToString("N")+".part");
            Content=new FileStream(temporary,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose);
        }
        public void Dispose(){Content.Dispose();}
    }

    // One short-lived private IPv4 listener. Only one explicitly chosen file
    // is downloadable. Exactly one incoming offer can await a local decision.
    internal sealed partial class TransferSession : IDisposable
    {
        internal const long Limit=128L*1024*1024;
        const long Budget=4*Limit;
        readonly object gate=new object();
        readonly HashSet<TcpClient> clients=new HashSet<TcpClient>();
        readonly ParcelDirectory directory;
        readonly TcpListener listener;
        readonly CancellationTokenSource stopping=new CancellationTokenSource();
        readonly System.Threading.Timer expiry;
        readonly string secret,authority;
        readonly TransferShare share;
        readonly bool loopback;
        internal readonly string Origin;
        internal readonly DateTime Expires;
        TransferItem pending;
        string lastError;
        long total;
        bool receiving,saving;
        volatile bool active;
        internal bool Active
        {
            get
            {
                if(active && DateTime.UtcNow>=Expires)Dispose();
                return active;
            }
        }
        internal string TakeError(){return Interlocked.Exchange(ref lastError,null);}
        internal string Url {get{return Origin+"/#"+secret;}}
        internal TransferItem Pending {get{lock(gate)return pending;}}
        internal bool Receiving {get{lock(gate)return receiving;}}
        internal string Folder {get{return directory.Folder;}}
        internal static bool IsPrivate(IPAddress address)
        {
            if(address==null || address.AddressFamily!=AddressFamily.InterNetwork)return false;
            var ip=address.GetAddressBytes();
            return ip[0]==10 || (ip[0]==172 && ip[1]>=16 && ip[1]<=31) || (ip[0]==192 && ip[1]==168);
        }
        internal static IEnumerable<LanAddress> Interfaces()
        {
            return NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up &&
                n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
                .SelectMany(n=>n.GetIPProperties().UnicastAddresses.Where(a=>IsPrivate(a.Address))
                    .Select(a=>new LanAddress{Address=a.Address,Adapter=n.Name})).ToArray();
        }
        internal static string SafeName(string name)
        {
            ParcelFiles.CheckName(name);
            string ext=Path.GetExtension(name);
            if(name.Length>170 || name!=name.Trim() || name[0]=='.' ||
                name.Any(c=>Char.IsControl(c) || Char.GetUnicodeCategory(c)==UnicodeCategory.Format || c=='\u2028' || c=='\u2029') ||
                String.Equals(name,"desktop.ini",StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name,"autorun.inf",StringComparison.OrdinalIgnoreCase) ||
                new[]{".lnk",".pif",".scf",".url",".website",".search-ms",".library-ms",".settingcontent-ms"}
                    .Contains(ext,StringComparer.OrdinalIgnoreCase))
                throw new IOException("请使用普通文件名。不能接收快捷方式、隐藏文件或系统配置。");
            return name;
        }
        internal static TransferSession Start(IPAddress address,string folder,TransferShare selected,TimeSpan duration)
        {
            if(address==null || (!IPAddress.Loopback.Equals(address) && (!IsPrivate(address) || !Interfaces().Any(a=>a.Address.Equals(address)))))
                throw new IOException("请选择当前网卡的私有 IPv4 地址。");
            if(duration<=TimeSpan.Zero || duration>TimeSpan.FromMinutes(10))throw new ArgumentException("会话最长 10 分钟。");
            return new TransferSession(address,folder,selected,duration);
        }
        TransferSession(IPAddress address,string folder,TransferShare selected,TimeSpan duration)
        {
            var bytes=new byte[24];
            using(var random=RandomNumberGenerator.Create())random.GetBytes(bytes);
            secret=Convert.ToBase64String(bytes).Replace('+','-').Replace('/','_');
            share=selected;
            loopback=address.Equals(IPAddress.Loopback);
            directory=new ParcelDirectory(folder,false);
            try
            {
                if(share!=null)
                {
                    using(var source=new ParcelDirectory(Path.GetDirectoryName(share.FullPath)))
                    using(var handle=LocalFiles.OpenFile(share.FullPath,LocalFiles.ReadAttributes,FileShare.Read))
                        share.Version.Verify(handle);
                }
                if(directory.Folder.Length>194)throw new IOException("接收目录路径过长，请选择较短的目录。");
                listener=new TcpListener(address,0){ExclusiveAddressUse=true};
                listener.Start(6);
                authority=listener.LocalEndpoint.ToString();
                Origin="http://"+authority;
                Expires=DateTime.UtcNow.Add(duration);
                active=true;
                expiry=new System.Threading.Timer(state=>Dispose(),null,duration,Timeout.InfiniteTimeSpan);
                var thread=new Thread(AcceptClients) {Name="ZeroTools local transfer",IsBackground=true};
                thread.Start();
            }
            catch
            {
                if(expiry!=null)expiry.Dispose();
                if(listener!=null)listener.Stop();
                directory.Dispose();
                throw;
            }
        }
        void AcceptClients()
        {
            try
            {
                while(Active)
                {
                    var client=listener.AcceptTcpClient();
                    var address=((IPEndPoint)client.Client.RemoteEndPoint).Address;
                    lock(gate)
                    {
                        if(!Active || clients.Count>=4 || !(loopback?address.Equals(IPAddress.Loopback):IsPrivate(address)))
                        {client.Close();continue;}
                        clients.Add(client);
                    }
                    ThreadPool.QueueUserWorkItem(Serve,client);
                }
            }
            catch(Exception ex)
            {
                if(!(ex is SocketException) && !(ex is ObjectDisposedException) && !(ex is InvalidOperationException))throw;
                Dispose();
            }
        }
        void Reserve(long bytes)
        {
            lock(gate)
            {
                if(!Active)throw new OperationCanceledException();
                if(bytes<0 || bytes>Limit || total+bytes>Budget)throw new HttpProblem(413);
                total+=bytes;
            }
        }
        void Receive(Stream input,string name,long length)
        {
            TransferItem offer=null;
            lock(gate)
            {
                if(receiving || pending!=null || saving)throw new HttpProblem(409);
                Reserve(length);
                receiving=true;
            }
            try
            {
                lock(gate)
                {
                    if(!Active)throw new OperationCanceledException();
                    offer=new TransferItem(directory.Folder,name,length);
                }
                CopyExactly(input,offer.Content,length);
                offer.Content.Flush(true);
                lock(gate)
                {
                    if(!Active)throw new OperationCanceledException();
                    pending=offer;offer=null;
                }
            }
            finally
            {
                if(offer!=null)offer.Dispose();
                lock(gate)receiving=false;
            }
        }
        void CopyExactly(Stream from,Stream to,long size)
        {
            var block=new byte[65536];
            while(size>0)
            {
                if(!Active)throw new OperationCanceledException();
                int count=from.Read(block,0,(int)Math.Min(size,block.Length));
                if(count==0)throw new EndOfStreamException("传输提前中断。");
                to.Write(block,0,count);size-=count;
            }
        }
        void VerifyPending(TransferItem item)
        {
            if(!Active || item==null || pending!=item || saving)throw new IOException("接收已结束或内容已变化，请重新检查。");
        }
        internal void Accept(TransferItem item,string name)
        {
            SafeName(name);
            lock(gate){VerifyPending(item);saving=true;}
            bool committed=false;
            try
            {
                ParcelFiles.WriteNew(directory.Folder,name,stopping.Token,output=>{
                    item.Content.Position=0;
                    CopyExactly(item.Content,output,item.Size);
                });
                committed=true;
            }
            finally
            {
                lock(gate)
                {
                    saving=false;
                    if(committed || !active){pending=null;item.Dispose();}
                }
            }
        }
        internal void Reject(TransferItem item)
        {
            lock(gate){VerifyPending(item);pending=null;item.Dispose();}
        }
        public void Dispose()
        {
            lock(gate)
            {
                if(!active)return;
                active=false;
                expiry.Dispose();
                stopping.Cancel();
                listener.Stop();
                foreach(var client in clients)client.Close();
                if(pending!=null && !saving){pending.Dispose();pending=null;}
                directory.Dispose();
            }
        }
    }
}
