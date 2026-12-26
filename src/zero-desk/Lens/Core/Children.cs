using System;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace ZeroLens
{
    // Tie only our own workers to the app. If a target hangs in PrintWindow or UIA,
    // replace the worker without blocking the desktop thread.
    internal static class Children
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Limits {
            public long PerProcess,PerJob; public uint Flags; public UIntPtr Min,Max; public uint Count;
            public UIntPtr Affinity; public uint Priority,Schedule;
            public ulong Read,Write,Other,ReadBytes,WriteBytes,OtherBytes;
            public UIntPtr PerProcessMem,JobMem,PeakProcess,PeakJob;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr attr,string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job,int type,ref Limits limits,int bytes);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        static readonly object mutex=new object();
        static IntPtr job;
        static bool closing;
        internal static Process Start(ProcessStartInfo psi,bool visible=false){
            lock(mutex){
                if(closing)throw new ObjectDisposedException("ZeroLens");
                if(job==IntPtr.Zero){
                    job=CreateJobObject(IntPtr.Zero,null);
                    var limits=new Limits{Flags=0x2000}; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                    if(job==IntPtr.Zero||!SetInformationJobObject(job,9,ref limits,Marshal.SizeOf(typeof(Limits))))
                        throw new InvalidOperationException("无法创建子进程组");
                }
                psi.CreateNoWindow=!visible;psi.UseShellExecute=false;psi.WindowStyle=visible?ProcessWindowStyle.Normal:ProcessWindowStyle.Hidden;
                var process=Process.Start(psi);
                if(process==null)throw new InvalidOperationException("启动子进程失败");
                if(!AssignProcessToJobObject(job,process.Handle)){
                    Finish(process);throw new InvalidOperationException("无法管理子进程");
                }
                return process;
            }
        }
        internal static void Finish(Process p){
            if(p==null)return;
            try{if(!p.HasExited)p.Kill();}catch(Exception){}
            try{p.Dispose();}catch(Exception){}
        }
        internal static void Close(){
            lock(mutex){
                closing=true;
                if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}
            }
        }
    }
    internal class Probe : IDisposable
    {
        readonly bool ocr;
        Process process;
        readonly object gate=new object();
        bool disposed;
        static readonly UTF8Encoding utf8=new UTF8Encoding(false);
        internal static string Exe {get{return typeof(Probe).Assembly.Location;}}
        internal Probe(bool optical){ocr=optical;}
        internal Frame Fetch(ReadRequest request){
            Process p;
            lock(gate){
                if(disposed)return null;
                if(process==null || process.HasExited){
                    Children.Finish(process);
                    process=Children.Start(new ProcessStartInfo(Exe,ocr?"--optical":"--controls"){
                        WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory,
                        RedirectStandardOutput=true, RedirectStandardInput=true,RedirectStandardError=true,
                        StandardOutputEncoding=utf8
                    });
                    process.ErrorDataReceived+=(s,e)=>{};
                    process.BeginErrorReadLine();
                }
                p=process;
            }
            var json=new JavaScriptSerializer();
            string input=json.Serialize(request);
            var result=Task.Run(()=>{
                byte[] bytes=utf8.GetBytes(input+"\n");
                p.StandardInput.BaseStream.Write(bytes,0,bytes.Length);
                p.StandardInput.BaseStream.Flush();
                return p.StandardOutput.ReadLine();
            });
            try{
                if(!result.Wait(ocr?8000:3200) || result.Result==null)throw new IOException("超时");
                return json.Deserialize<Frame>(result.Result);
            }catch(Exception){
                lock(gate){if(p==process){process=null;Children.Finish(p);}}
                return new Frame{Note=ocr?"画面读取超时，正在重试":"控件读取超时，正在重试"};
            }
        }
        public void Dispose(){
            lock(gate){disposed=true; Children.Finish(process);process=null;}
        }
        internal static void Serve(bool optical){
            using(var input=new StreamReader(Console.OpenStandardInput(),utf8))
            using(var output=new StreamWriter(Console.OpenStandardOutput(),utf8){AutoFlush=true}){
                var json=new JavaScriptSerializer(); Optical reader=null;
                string line;
                try{
                    while((line=input.ReadLine())!=null){
                        var frame=new Frame();
                        try{
                            var q=json.Deserialize<ReadRequest>(line);
                            var h=new IntPtr(q.Handle);
                            var target=new Target{Window=h,Pid=q.Pid};
                            uint flag;
                            if(!target.Foreground || Win.IsHungAppWindow(h)){
                                frame.Note="等待目标窗口";
                            }else if(Win.GetWindowDisplayAffinity(h,out flag)&& flag!=0){
                                frame.Window=Win.Bounds(h);frame.Protect();frame.Note="受保护的窗口，已暂停汉化";
                            }else if(optical){
                                if(reader==null)reader=new Optical();
                                frame=reader.Capture(h,q);
                            }else frame=Reader.Read(h,q.Pid);
                        }catch(DllNotFoundException){frame.Note="缺少英文识别组件或 VC++ 运行库";}
                        catch(InvalidDataException ex){frame.Note=optical?ex.Message:"控件读取失败";}
                        catch(UnauthorizedAccessException){frame.Note="无法写入英文识别目录，请使用可写的本地目录";}
                        catch(IOException){frame.Note="英文识别文件无法读取或写入";}
                        catch(Exception){frame.Note=optical?"画面识别暂不可用":"没有读到可翻译控件";}
                        output.WriteLine(json.Serialize(frame));
                    }
                }finally{if(reader!=null)reader.Dispose();}
            }
        }
    }
}
