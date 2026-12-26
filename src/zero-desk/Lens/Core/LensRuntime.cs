using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace ZeroLens
{
    // Do not embed machine-specific paths or infer a model from another installation.
    // The optional file belongs to this installation and is never packaged.
    internal sealed class LensPaths
    {
        internal string Data {get;private set;}
        internal string Model {get;private set;}
        internal string Server {get;private set;}
        internal string Glossary {get{return Path.Combine(Data,"glossary.tsv");}}
        internal string Options {get{return Path.Combine(Data,"options.ini");}}
        internal string Ocr {get{return Path.Combine(Data,"ocr-5.2.0-en-x64");}}
        internal bool Available {get{return File.Exists(Server)&&File.Exists(Model);}}
        internal static readonly Lazy<LensPaths> Current=new Lazy<LensPaths>(()=>Read(Path.GetDirectoryName(Probe.Exe)));

        static string Local(string value)
        {
            if(value.Length<4 || !Char.IsLetter(value[0]) || value[1]!=':' || value[2]!='\\' ||
                value.IndexOfAny(Path.GetInvalidPathChars())>=0 || value.IndexOf(':',2)>=0)return null;
            try
            {
                var full=Path.GetFullPath(value);
                var type=new DriveInfo(full.Substring(0,3)).DriveType;
                if(type!=DriveType.Fixed && type!=DriveType.Removable && type!=DriveType.Ram)return null;
                return full;
            }
            catch(Exception e)
            {
                if(!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException))throw;
                return null;
            }
        }
        internal static LensPaths Read(string folder)
        {
            var paths=new LensPaths();
            string config=Path.Combine(folder,"ZeroLens.local.ini");
            try
            {
                if(File.Exists(config) && new FileInfo(config).Length<=16384)
                    foreach(var line in File.ReadAllLines(config,Encoding.UTF8))
                    {
                        int split=line.IndexOf('=');
                        if(split<1)continue;
                        string field=line.Substring(0,split).Trim();
                        string value=Local(line.Substring(split+1).Trim());
                        if(value==null)continue;
                        if(field=="data")paths.Data=value;
                        if(field=="model"&&String.Equals(Path.GetFileName(value),LocalModel.ModelName,StringComparison.OrdinalIgnoreCase))paths.Model=value;
                        if(field=="server"&&String.Equals(Path.GetFileName(value),LocalModel.ServerName,StringComparison.OrdinalIgnoreCase))paths.Server=value;
                    }
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
            if(paths.Data==null)paths.Data=Path.Combine(folder,"LensData");
            if(paths.Model==null)paths.Model=Path.Combine(paths.Data,"models",LocalModel.ModelName);
            if(paths.Server==null)paths.Server=Path.Combine(paths.Data,"llama.cpp",LocalModel.ServerName);
            return paths;
        }
    }

    // The lifetime of the handle, rather than recursive mutex ownership on the UI
    // thread, is the lease. Closing either process immediately makes the slot free.
    internal sealed class LensLease : IDisposable
    {
        readonly string name;
        Mutex handle;
        internal LensLease(string id=@"Local\ZeroTools.ZeroLens.Desktop.2"){name=id;}
        internal bool Held {get{return handle!=null;}}
        internal static bool ClassicOpen()
        {
            Mutex current;
            try
            {
                if(!Mutex.TryOpenExisting(@"Local\ZeroLens.Desktop.35B.User",out current))return false;
                current.Dispose();return true;
            }
            catch(UnauthorizedAccessException){return true;}
        }
        internal bool TryTake()
        {
            if(Held)return true;
            try
            {
                bool created;
                var next=new Mutex(false,name,out created);
                if(!created){next.Dispose();return false;}
                handle=next;return true;
            }
            catch(UnauthorizedAccessException){return false;}
            catch(WaitHandleCannotBeOpenedException){return false;}
        }
        internal void Release(){if(handle!=null){handle.Dispose();handle=null;}}
        public void Dispose(){Release();}
    }

    internal static class LensRuntime
    {
        internal static bool RunWorker(string[] args)
        {
            if(args.Length!=1)return false;
            if(args[0]=="--sample-window"){Sample.Show();return true;}
            if(args[0]!="--controls" && args[0]!="--optical")return false;
            bool optical=args[0]=="--optical";
            var worker=new Thread(new ThreadStart(()=>Probe.Serve(optical)));
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();worker.Join();return true;
        }
        static readonly Dictionary<string,string> components=new Dictionary<string,string>(StringComparer.Ordinal)
        {
            {"tesseract50.dll","DE4D04EC75095374D98F5DD7A60D14D7E2E0F76589DB693ECCF7AE658BE8CB2B"},
            {"leptonica-1.82.0.dll","DFCB3E6ED0B16BC55BFDBCF53543CFE42A354B87C3E35BD3A95EEBF005D73E76"},
            {"tessdata/eng.traineddata","7D4322BD2A7749724879683FC3912CB542F19906C83BCC1A52132556427170B2"},
            {"Apache-2.0.txt","CFC7749B96F63BD31C3C42B5C471BF756814053E847C10F3EB003417BC523D30"},
            {"Leptonica-LICENSE.txt","4D3065116F182E29760AF0C901D5DBB2E1E16C42765DFC24E69B26805E2ACB1E"}
        };
        static bool Correct(string file,string digest)
        {
            using(var stream=File.OpenRead(file))
            using(var hash=SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","")==digest;
        }
        internal static void PrepareOcr(string directory)
        {
            Directory.CreateDirectory(Path.Combine(directory,"tessdata"));
            using(var archive=new ZipArchive(Asset.Open("EnglishOcr"),ZipArchiveMode.Read))
            {
                foreach(var item in components)
                {
                    string target=Path.Combine(directory,item.Key);
                    if(!File.Exists(target))
                    {
                        string staging=target+"."+Guid.NewGuid().ToString("N")+".tmp";
                        try
                        {
                            var entry=archive.GetEntry(item.Key);
                            if(entry==null || entry.Length>6000000)throw new InvalidDataException("英文识别资源不完整");
                            using(var input=entry.Open())
                            using(var output=new FileStream(staging,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                                input.CopyTo(output);
                            if(!Correct(staging,item.Value))throw new InvalidDataException("英文识别资源校验失败");
                            try{File.Move(staging,target);}
                            catch(IOException){if(!File.Exists(target))throw;}
                        }
                        finally{if(File.Exists(staging))File.Delete(staging);}
                    }
                    if(!Correct(target,item.Value))throw new InvalidDataException("识别组件与随包版本不同，未加载");
                }
            }
        }

        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr LoadLibraryEx(string file,IntPtr zero,uint flags);
        static bool loaded;
        // Called only in the disposable OCR process. Load the verified binaries
        // by full path and exclude the working directory from dependency search.
        internal static string EnglishData()
        {
            string folder=LensPaths.Current.Value.Ocr;
            if(!loaded)
            {
                PrepareOcr(folder);
                foreach(var file in new[]{"leptonica-1.82.0.dll","tesseract50.dll"})
                    if(LoadLibraryEx(Path.Combine(folder,file),IntPtr.Zero,0x900)==IntPtr.Zero)
                        throw new DllNotFoundException(file);
                loaded=true;
            }
            return Path.Combine(folder,"tessdata");
        }
    }
}
