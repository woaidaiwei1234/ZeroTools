using System;
using System.Windows.Interop;

namespace Zero
{
    internal sealed class LaunchShortcut : IDisposable
    {
        const int Id=447;
        readonly HwndSource source;
        readonly Action invoke;
        readonly Func<IntPtr,int,uint,uint,bool> register;
        readonly Func<IntPtr,int,bool> unregister;
        IntPtr handle;
        internal bool Enabled { get { return handle!=IntPtr.Zero; } }

        internal LaunchShortcut(HwndSource source,Action invoke,
            Func<IntPtr,int,uint,uint,bool> register,Func<IntPtr,int,bool> unregister)
        {
            this.source=source;
            this.invoke=invoke;
            this.register=register;
            this.unregister=unregister;
        }
        internal bool Start()
        {
            if(Enabled)return true;
            if(source==null || source.IsDisposed || !register(source.Handle,Id,0x4003,0x20))return false;
            handle=source.Handle;
            source.AddHook(OnHotKey);
            return true;
        }
        IntPtr OnHotKey(IntPtr hwnd,int msg,IntPtr id,IntPtr data,ref bool handled)
        {
            if(msg==0x0312 && hwnd==handle && id==new IntPtr(Id))
            {
                handled=true;
                invoke();
            }
            return IntPtr.Zero;
        }
        internal void Stop()
        {
            if(!Enabled)return;
            unregister(handle,Id);
            handle=IntPtr.Zero;
            if(!source.IsDisposed)source.RemoveHook(OnHotKey);
        }
        public void Dispose(){Stop();}
    }
}
