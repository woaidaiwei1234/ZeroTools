using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Windows.Threading;
using System.Collections.Generic;
using ZeroLens;

namespace Zero
{
    internal static partial class Tests
    {
        static void RunLensCore()
        {
            string temp=Fixture();
            try
            {
                var local=LensPaths.Read(temp);
                Check(local.Data==Path.Combine(temp,"LensData") && !Directory.Exists(local.Data),"default paths are portable, opening the page writes nothing");
                Check(!local.Available && local.Model.StartsWith(temp,StringComparison.OrdinalIgnoreCase),"no external model or remote fallback in a fresh install");
                File.WriteAllText(Path.Combine(temp,"ZeroLens.local.ini"),"model=https://not-a-model\r\nserver=\\\\server\\share\\llama-server.exe\r\ndata=..\\outside\r\n");
                var unsafePaths=LensPaths.Read(temp);
                Check(unsafePaths.Model==local.Model && unsafePaths.Server==local.Server && unsafePaths.Data==local.Data,"paths reject URLs, network shares and traversal");
                var home=Path.Combine(temp,"本机 工具");
                var model=Path.Combine(home,LocalModel.ModelName);
                var server=Path.Combine(home,LocalModel.ServerName);
                File.WriteAllText(Path.Combine(temp,"ZeroLens.local.ini"),"model="+model+"\nserver="+server+"\ndata="+home+"\n");
                var paths=LensPaths.Read(temp);
                Check(paths.Model==model && paths.Server==server && paths.Data==home,"support local, non-ASCII paths without bundling a model");
                Check(!Directory.Exists(home),"loading paths never creates a user data directory");
                LensRuntime.PrepareOcr(home);
                var library=Path.Combine(home,"tesseract50.dll");
                Check(File.Exists(library) && File.Exists(Path.Combine(home,"tessdata","eng.traineddata")) && File.Exists(Path.Combine(home,"Apache-2.0.txt")),"portable offline English OCR payload and licences");
                var stamp=File.GetLastWriteTimeUtc(library);
                LensRuntime.PrepareOcr(home);
                Check(File.GetLastWriteTimeUtc(library)==stamp,"do not rewrite verified OCR files at startup");
                File.WriteAllText(library,"different");
                bool refused=false;
                try { LensRuntime.PrepareOcr(home); } catch(InvalidDataException){refused=true;}
                Check(refused && File.ReadAllText(library)=="different","unknown DLLs are neither overwritten nor loaded");
                using(var t=new Translator(Dispatcher.CurrentDispatcher,new Glossary(Path.Combine(temp,"test.tsv"))))
                {
                    t.Begin(true);
                    var lines=new List<Box>{Box.Make("Open","text",new Rectangle(1,2,144,24),100)};
                    int pending;
                    Check(t.Match(lines,true,out pending).Single().To=="打开" && !t.Started,"dictionary hit never starts Qwen");
                    t.Personal.Save("Open","打开项目","example");
                    t.Scope="example";
                    Check(t.Match(lines,true,out pending).Single().To=="打开项目","per-process terminology wins");
                    t.Scope="other";
                    Check(t.Match(lines,true,out pending).Single().To=="打开","application scope stays isolated");
                    t.Begin(false);
                    Check(!t.Started && !t.ModelReady && t.Review.Count==0,"model toggle resets temporary text");
                }
                int id;string value;
                Check(!LocalModel.DecodeLine("1|保留 5 天",new[]{"Keep 15 days"},out id,out value),"reject changed numerals");
                Check(!LocalModel.DecodeLine("1|标题",new[]{"Title {0}"},out id,out value),"protect string placeholders");
                var key=@"Local\ZeroTools.test."+Guid.NewGuid().ToString("N");
                using(var first=new LensLease(key))
                using(var second=new LensLease(key))
                {
                    Check(first.TryTake() && first.TryTake() && !second.TryTake(),"only one translator owns shortcuts and inference");
                    first.Release();Check(second.TryTake(),"translator lease hands off after leaving the page");
                }
                var protectedFrame=new Frame{NeedOcr=true};
                protectedFrame.Items.Add(Box.Make("Secret","text",new Rectangle(10,10,100,20),100));
                protectedFrame.Protect();
                Check(protectedFrame.Protected && !protectedFrame.NeedOcr && protectedFrame.Items.Count==0,"password screens discard readable text and image work");
            }
            finally
            {
                if(Path.GetFullPath(temp).StartsWith(output+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) && Path.GetFileName(temp).StartsWith("generated-"))Directory.Delete(temp,true);
            }
        }
    }
}
