using System;
using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Zero
{
    internal interface IClipboardSession
    {
        void Start(Action<ClipEntry> receive,Action<string> warn);
        void Stop();
        void DiscardPending();
        void Copy(ClipEntry item);
    }

    // Read only explicitly supported native formats. Never deserialize a clipboard object.
    internal sealed class ClipboardSession : IClipboardSession
    {
        const int Updated=0x031D;
        const uint Unicode=13,Drop=15,Bitmap=8,BitmapV5=17;
        internal const int MaxPixels=16000000;
        readonly Desk owner;
        readonly DispatcherTimer retry=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(60)};
        HwndSource source;
        IntPtr window;
        uint exclude,include,lastSeen;
        Action<ClipEntry> receive;
        Action<string> warn;
        int attempts;
        bool decoding;
        long generation;
        [DllImport("user32.dll",SetLastError=true)]static extern bool AddClipboardFormatListener(IntPtr window);
        [DllImport("user32.dll",SetLastError=true)]static extern bool RemoveClipboardFormatListener(IntPtr window);
        [DllImport("user32.dll")]static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")]static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")]static extern bool CloseClipboard();
        [DllImport("user32.dll")]static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll")]static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint RegisterClipboardFormatW(string format);
        [DllImport("kernel32.dll")]static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")]static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")]static extern UIntPtr GlobalSize(IntPtr memory);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern uint DragQueryFileW(IntPtr drop,uint index,StringBuilder file,uint length);

        internal ClipboardSession(Desk desk){owner=desk;retry.Tick+=delegate {ReadUpdate();};}
        public void Start(Action<ClipEntry> next,Action<string> error)
        {
            if(source!=null)return;
            if(owner.Testing)throw new IOException("测试环境禁止读取实际剪贴板。");
            window=new WindowInteropHelper(owner).Handle;
            var target=HwndSource.FromHwnd(window);
            exclude=RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");
            include=RegisterClipboardFormatW("CanIncludeInClipboardHistory");
            if(target==null || include==0 || exclude==0)throw new IOException("无法准备剪贴板隐私标记，未开启。");
            lastSeen=GetClipboardSequenceNumber();
            target.AddHook(Observe);
            if(!AddClipboardFormatListener(window))
            {
                target.RemoveHook(Observe);
                throw new IOException("无法开启剪贴板监听，请稍后重试。");
            }
            source=target;receive=next;warn=error;
        }
        public void Stop()
        {
            DiscardPending();
            if(source==null)return;
            RemoveClipboardFormatListener(window);
            if(!source.IsDisposed)source.RemoveHook(Observe);
            source=null;receive=null;warn=null;window=IntPtr.Zero;
        }
        public void DiscardPending()
        {
            retry.Stop();
            generation++;
            if(source!=null)lastSeen=GetClipboardSequenceNumber();
        }
        IntPtr Observe(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled)
        {
            if(message==Updated && source!=null)
            {
                attempts=0;
                retry.Stop();retry.Start();
            }
            return IntPtr.Zero;
        }
        internal static bool Allowed(bool excluded,byte[] marker)
        {
            return !excluded && (marker==null || (marker.Length>=4 && BitConverter.ToUInt32(marker,0)==1));
        }
        void ReadUpdate()
        {
            retry.Stop();
            if(source==null || decoding || GetClipboardSequenceNumber()==lastSeen)return;
            if(!OpenClipboard(window))
            {
                if(++attempts<5)retry.Start();
                else warn("剪贴板正忙，本次内容未记录。");
                return;
            }
            ClipEntry item=null;
            byte[] image=null;
            long current=generation;
            try
            {
                lastSeen=GetClipboardSequenceNumber();
                if(IsClipboardFormatAvailable(exclude))return;
                if(IsClipboardFormatAvailable(include) && !Allowed(false,Bytes(include,256)))return;
                if(IsClipboardFormatAvailable(Drop))item=ReadPaths();
                else if(IsClipboardFormatAvailable(Unicode))
                {
                    byte[] data=Bytes(Unicode,2*1024*1024+64);
                    int end=0;
                    while(end+1<data.Length && (data[end]!=0 || data[end+1]!=0))end+=2;
                    if(end>0)item=ClipEntry.Plain(Encoding.Unicode.GetString(data,0,end));
                }
                else if(IsClipboardFormatAvailable(BitmapV5) || IsClipboardFormatAvailable(Bitmap))
                {
                    if(IsClipboardFormatAvailable(BitmapV5))
                    {
                        try {image=Bytes(BitmapV5,MaxPixels*4+1024);}
                        catch(IOException){if(!IsClipboardFormatAvailable(Bitmap))throw;}
                    }
                    if(image==null || image.Length<124 || BitConverter.ToInt32(image,0)!=124)
                        image=Bytes(Bitmap,MaxPixels*4+1024);
                }
            }
            catch(Exception ex)
            {
                if(!Ui.FileError(ex) && !(ex is ExternalException) && !(ex is OverflowException) && !(ex is InvalidOperationException))throw;
                if(warn!=null)warn("未能读取这次复制的内容，可能超过限制或格式不支持。");
            }
            finally {CloseClipboard();}
            if(receive==null || generation!=current)return;
            if(image!=null)Decode(image,current);
            else if(item!=null)receive(item);
        }
        async void Decode(byte[] image,long epoch)
        {
            // At most one raw image in flight, and never hold the Windows clipboard
            // while converting pixels. A cleared or stopped session drops late results.
            decoding=true;
            try
            {
                var item=await Task.Run(()=>ClipEntry.Picture(Dib(image)));
                if(generation==epoch && receive!=null)receive(item);
            }
            catch(Exception ex)
            {
                if(!Ui.FileError(ex) && !(ex is ExternalException) && !(ex is InvalidOperationException))throw;
                if(generation==epoch && warn!=null)warn("图片格式不受支持或超过 1600 万像素，未加入记录。");
            }
            finally
            {
                decoding=false;
                if(source!=null && GetClipboardSequenceNumber()!=lastSeen)retry.Start();
            }
        }
        static byte[] Bytes(uint format,int limit)
        {
            var h=GetClipboardData(format);
            ulong length=h==IntPtr.Zero?0:GlobalSize(h).ToUInt64();
            if(length==0 || length>(ulong)limit)throw new IOException("剪贴板内容过大或不可读。");
            IntPtr pointer=GlobalLock(h);
            if(pointer==IntPtr.Zero)throw new IOException("剪贴板被占用。");
            try
            {
                var data=new byte[(int)length];
                Marshal.Copy(pointer,data,0,data.Length);
                return data;
            }
            finally {GlobalUnlock(h);}
        }
        static ClipEntry ReadPaths()
        {
            IntPtr drop=GetClipboardData(Drop);
            if(drop==IntPtr.Zero)throw new IOException("无法读取文件路径。");
            uint count=DragQueryFileW(drop,UInt32.MaxValue,null,0);
            if(count==0 || count>256)throw new IOException("文件列表已超出上限。");
            int total=0;
            var paths=new string[count];
            for(uint i=0;i<count;i++)
            {
                uint length=DragQueryFileW(drop,i,null,0);
                if(length==0 || length>32767 || (total+=(int)length)>512*1024)throw new IOException("文件路径列表过长。");
                var name=new StringBuilder((int)length+1);
                if(DragQueryFileW(drop,i,name,length+1)!=length)throw new IOException("无法读取文件路径。");
                paths[i]=name.ToString();
            }
            return ClipEntry.Files(paths);
        }
        internal static BitmapSource Dib(byte[] data)
        {
            const string bad="仅支持普通 24 位或 32 位剪贴板图片。";
            if(data==null || data.Length<40)throw new IOException(bad);
            int offset=BitConverter.ToInt32(data,0),w=BitConverter.ToInt32(data,4),signed=BitConverter.ToInt32(data,8);
            int depth=BitConverter.ToUInt16(data,14),encoding=BitConverter.ToInt32(data,16);
            if((offset!=40 && offset!=52 && offset!=56 && offset!=108 && offset!=124) || offset>data.Length ||
               w<=0 || signed==0 || w>32768 || signed< -32768 || signed>32768 ||
               BitConverter.ToUInt16(data,12)!=1 || (depth!=24 && depth!=32) ||
               BitConverter.ToInt32(data,32)!=0 || (encoding!=0 && encoding!=3))
                throw new IOException(bad);
            bool alpha=false;
            if(encoding==3)
            {
                if(data.Length<52 || depth!=32 || BitConverter.ToUInt32(data,40)!=0x00FF0000 ||
                   BitConverter.ToUInt32(data,44)!=0x0000FF00 || BitConverter.ToUInt32(data,48)!=0x000000FF)
                    throw new IOException(bad);
                alpha=offset>=56 && BitConverter.ToUInt32(data,52)==0xFF000000;
                if(offset==40)offset+=12;
            }
            int height=Math.Abs(signed),stride=((w*depth+31)/32)*4;
            if((long)w*height>MaxPixels || offset+(long)height*stride>data.Length)throw new IOException(bad);
            // The array is our private copy. Reuse it rather than allocating a
            // second full bitmap when normalizing the row order.
            Buffer.BlockCopy(data,offset,data,0,height*stride);
            if(signed>0)
            {
                var row=new byte[stride];
                for(int y=0;y<height/2;y++)
                {
                    int opposite=(height-1-y)*stride;
                    Buffer.BlockCopy(data,y*stride,row,0,stride);
                    Buffer.BlockCopy(data,opposite,data,y*stride,stride);
                    Buffer.BlockCopy(row,0,data,opposite,stride);
                }
            }
            var format=depth==24?PixelFormats.Bgr24:alpha?PixelFormats.Bgra32:PixelFormats.Bgr32;
            var picture=BitmapSource.Create(w,height,96,96,format,null,data,stride);
            picture.Freeze();
            return picture;
        }
        public void Copy(ClipEntry item)
        {
            if(owner.Testing || source==null)throw new IOException("剪贴板记录尚未开启。");
            if(item.Image!=null)Clipboard.SetImage(item.Image);
            else if(item.Paths!=null)
            {
                var files=new StringCollection();
                files.AddRange(item.Paths);
                Clipboard.SetFileDropList(files);
            }
            else Clipboard.SetText(item.Content);
            lastSeen=GetClipboardSequenceNumber();
        }
    }
}
