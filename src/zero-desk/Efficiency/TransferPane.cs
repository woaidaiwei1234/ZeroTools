using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace Zero
{
    internal sealed class TransferPane : EfficiencyPane
    {
        readonly DispatcherTimer poll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
        readonly ComboBox network;
        TransferSession session;
        TransferShare share;
        TransferItem offer;
        bool writing,disposed;
        internal override bool Busy {get{return writing;}}
        internal bool Active {get{return session!=null && session.Active;}}
        internal TransferSession Current {get{return session;}}
        internal TransferPane(Desk owner):base(owner,"Transfer")
        {
            View.DataContext=this;
            network=Part<ComboBox>("Network");
            network.SelectionChanged+=delegate {UpdateStart();};
            Click("Refresh",delegate {
                Try(delegate {
                    var addresses=TransferSession.Interfaces().ToList();
                    network.ItemsSource=addresses;
                    network.SelectedIndex=addresses.Count==1?0:-1;
                    Text("NetworkHint").Text=addresses.Count==0?"未找到在线的私网网卡":"请选择与手机同网的地址";
                    Btn("Refresh").Content="刷新地址";
                    UpdateStart();
                    Status(addresses.Count==0?"没有可用的私网 IPv4。请检查 Wi-Fi 或网线。":"请选用连接到可信局域网的地址。",addresses.Count==0);
                });
            });
            Field("Folder").TextChanged+=delegate {UpdateStart();};
            Click("Browse",delegate {
                using(var dialog=new Forms.FolderBrowserDialog{Description="选择接收目录",ShowNewFolderButton=true})
                    if(dialog.ShowDialog()==Forms.DialogResult.OK)Field("Folder").Text=dialog.SelectedPath;
            });
            Click("Share",delegate {
                var picker=new OpenFileDialog{Title="明确选择一个要分享的文件",Multiselect=false,DereferenceLinks=false,RestoreDirectory=true};
                if(picker.ShowDialog(Owner)==true)ChooseShared(picker.FileName);
            });
            Click("Unshare",()=>SetShare(null));
            Click("Begin",delegate {
                var choice=network.SelectedItem as LanAddress;
                if(!Owner.Testing && choice!=null)Try(()=>Begin(choice.Address,Field("Folder").Text,share));
            });
            Click("Stop",()=>Stop("已停止互传，临时链接已失效。"));
            Click("Accept",Accept);
            Click("Decline",delegate {
                if(!Active || offer==null || writing)return;
                Try(delegate {session.Reject(offer);Update();Status("已拒收，临时数据已清除。");});
            });
            poll.Tick+=delegate {Update();};
            Field("Link").GotKeyboardFocus+=delegate {Field("Link").SelectAll();};
            UpdateStart();
        }
        void Try(Action action)
        {
            try {action();}
            catch(Exception ex)
            {
                if(!Ui.FileError(ex) && !(ex is SocketException) && !(ex is NetworkInformationException) &&
                    !(ex is InvalidOperationException))throw;
                Status("未能完成。"+Ui.Line(ex.Message),true);
            }
        }
        void SetShare(TransferShare chosen)
        {
            share=chosen;
            Text("Shared").Text=chosen==null?"当前不分享任何文件":chosen.Name+"  ·  "+Ui.Bytes(chosen.Size);
            Text("Shared").ToolTip=chosen==null?null:chosen.FullPath;
            Show("Unshare",chosen!=null);
        }
        internal void ChooseShared(string path)
        {
            SetShare(null);
            Try(delegate {
                SetShare(TransferShare.Select(path));
                Status("开始互传后，只有这个文件可供手机下载。");
            });
        }
        void UpdateStart()
        {
            bool selected=network.SelectedItem is LanAddress;
            bool folder=!String.IsNullOrWhiteSpace(Field("Folder").Text);
            Show("NetworkHint",!selected);Show("FolderHint",!folder);
            Field("Folder").ToolTip=Field("Folder").Text;
            Btn("Begin").IsEnabled=!disposed && !writing && selected && folder && session==null;
        }
#if TEST
        internal void TestLoopback(string folder,TransferShare chosen)
        {
            if(!Owner.Testing)throw new InvalidOperationException();
            Begin(IPAddress.Loopback,folder,chosen);
        }
#endif
        void Begin(IPAddress address,string folder,TransferShare chosen)
        {
            if(session!=null || disposed || writing)return;
            var local=TransferSession.Start(address,folder,chosen,TimeSpan.FromMinutes(10));
            try
            {
                Part<Image>("Code").Source=QrCodec.Encode(local.Url);
                Field("Link").Text=local.Url;
                Text("ScanLabel").Text=address.Equals(IPAddress.Loopback)?"本机回环测试":"用手机浏览器扫码";
                Text("ReceivingFolder").Text=local.Folder;
                Text("ReceivingFolder").ToolTip=local.Folder;
                Text("SharingFile").Text=chosen==null?"未分享文件":chosen.Name+"  ·  "+Ui.Bytes(chosen.Size);
                Text("SharingFile").ToolTip=chosen==null?null:chosen.FullPath;
                session=local;
                SetRunning(true);
                Update();poll.Start();
                Status("仅本次会话有效。手机无法连接时，请核对两端网络和防火墙。");
            }
            catch {local.Dispose();session=null;SetRunning(false);throw;}
        }
        void SetRunning(bool on)
        {
            Owner.Part<Button>("LanActive").Visibility=on?Visibility.Visible:Visibility.Collapsed;
            Owner.UpdateActivity();
            Show("Setup",!on);Show("Intro",!on);Show("Begin",!on);
            Show("Receiving",on);Show("Scan",on);Show("Stop",on);
            Text("Heading").Text=on?"局域网互传已开启":"与手机互传文件";
            Text("Timer").Text="";
            if(!on)
            {
                Part<Image>("Code").Source=null;
                Field("Link").Clear();
                Field("FileName").Clear();
                Text("SharingFile").Text="";Text("SharingFile").ToolTip=null;
                Btn("Accept").IsEnabled=false;Show("Offer",false);
                offer=null;
                SetShare(null);
                UpdateStart();
            }
        }
        void Update()
        {
            if(session==null || disposed)return;
            if(!session.Active){Stop("会话已结束，临时链接失效，未确认的文件已清除。");return;}
            string trouble=session.TakeError();
            if(trouble!=null)Status(trouble,true);
            var time=session.Expires-DateTime.UtcNow;
            Text("Timer").Text="剩余  "+(time<TimeSpan.Zero?TimeSpan.Zero:time).ToString(@"mm\:ss");
            var next=session.Pending;
            if(next!=offer)
            {
                offer=next;
                Field("FileName").Text=offer==null?"":offer.Name;
                Field("FileName").ToolTip=offer==null?null:offer.Name;
            }
            bool ready=offer!=null;
            Show("Offer",ready);
            Btn("Accept").IsEnabled=Btn("Decline").IsEnabled=Field("FileName").IsEnabled=ready && !writing;
            Text("ReceiveTitle").Text=writing?"正在保存…":ready?"收到一个文件  ·  "+Ui.Bytes(offer.Size):
                session.Receiving?"正在接收…":"等待手机发送文件";
            Text("ReceiveInfo").Text=ready?"请核对来源和文件名，重名可修改。保存后不会自动打开。":"手机上传后，在这里确认保存。";
        }
        async void Accept()
        {
            if(!Active || offer==null || writing)return;
            var item=offer;
            var local=session;
            string name=Field("FileName").Text;
            writing=true;
            Update();
            try
            {
                await Task.Run(()=>local.Accept(item,name));
                if(!disposed)Status("已保存到所选目录   ·   "+name);
            }
            catch(Exception ex)
            {
                if(!Ui.FileError(ex) && !(ex is OperationCanceledException) && !(ex is InvalidOperationException))throw;
                if(!disposed && session==local)Status("未保存。"+Ui.Line(ex.Message),true);
            }
            finally
            {
                writing=false;
                if(!disposed){Update();UpdateStart();}
            }
        }
        void Stop(string reason)
        {
            poll.Stop();
            if(session!=null)session.Dispose();
            session=null;
            SetRunning(false);
            Status(reason);
        }
        public override void Dispose()
        {
            if(disposed)return;
            disposed=true;Stop("已停止。");
        }
    }
}
