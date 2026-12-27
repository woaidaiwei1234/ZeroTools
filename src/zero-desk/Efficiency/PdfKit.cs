extern alias Pdf;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Pdf::PdfSharp;
using Pdf::PdfSharp.Drawing;
using Pdf::PdfSharp.Pdf;
using Pdf::PdfSharp.Pdf.IO;

namespace Zero
{
    internal enum PdfTask { Merge,Split,Extract,Images }

    internal sealed class PdfInput
    {
        public string Path {get;private set;}
        public string Name {get{return System.IO.Path.GetFileName(Path);}}
        public string Detail {get;private set;}
        public string Size {get{return Ui.Bytes(Original.Size);}}
        internal readonly Stamp Original;
        internal readonly int Pages,Pixels;
        internal PdfInput(string path,Stamp original,int pages,int width=0,int height=0)
        {
            Path=path; Original=original; Pages=pages; Pixels=width*height;
            Detail=Pixels==0?pages+" 页":width+" × "+height;
        }
    }

    internal static class PdfKit
    {
        internal const int MaxItems=100;
        const int MaxPages=1000;
        static void Read(string file,Stamp? expected,Action<FileStream,Stamp> consume)
        {
            string path=FileChecks.FilePath(file);
            using(var handle=LocalFiles.OpenFile(path,LocalFiles.ReadData,FileShare.Read))
            {
                var stamp=LocalFiles.Info(handle);
                if(expected.HasValue && !stamp.SameFile(expected.Value))
                    throw new IOException("文件已变化，请移除后重新添加「"+Path.GetFileName(path)+"」。");
                if(stamp.Size>128L*1024*1024)throw new IOException("单个文件不能超过 128 MiB。");
                using(var stream=new FileStream(handle,FileAccess.Read))consume(stream,stamp);
            }
        }
        static PdfDocument Open(FileStream stream)
        {
            PdfDocument document;
            try
            {
                document=PdfReader.Open(stream,PdfDocumentOpenMode.Import,args=>args.Abort=true);
            }
            catch(PdfReaderException e){throw new IOException("PDF 已损坏、受保护或格式不支持。",e);}
            if(document==null)throw new IOException("此 PDF 有密码保护，请选择未受保护的文件。");
            try
            {
                // Import mode can report IsEncrypted=false after opening a
                // permissions-only PDF. Its security dictionary still names the
                // handler; reject these files even when no password was requested.
                var security=document.SecuritySettings;
                if(security.IsEncrypted || document.SecurityHandler.Elements.ContainsKey("/Filter") ||
                    !security.PermitExtractContent || !security.PermitAssembleDocument)
                    throw new IOException("不支持受保护的 PDF，请选择未加密的文件。");
                if(document.PageCount<1 || document.PageCount>MaxPages)
                    throw new IOException("单个 PDF 的页数需在 1 至 "+MaxPages+" 之间。");
                return document;
            }
            catch { document.Dispose();throw; }
        }
        internal static PdfInput Inspect(string file,bool image)
        {
            string path=FileChecks.FilePath(file);
            if(!image && !String.Equals(Path.GetExtension(path),".pdf",StringComparison.OrdinalIgnoreCase))
                throw new IOException("请选择 PDF 文件。");
            PdfInput result=null;
            Read(path,null,(stream,stamp)=>{
                if(image)
                {
                    var picture=ScreenImages.Read(path);
                    result=new PdfInput(path,stamp,1,picture.PixelWidth,picture.PixelHeight);
                }
                else using(var document=Open(stream))result=new PdfInput(path,stamp,document.PageCount);
            });
            return result;
        }
        internal static void Validate(IList<PdfInput> inputs,bool images)
        {
            if(inputs.Count>MaxItems || inputs.Sum(f=>f.Original.Size)>256L*1024*1024 ||
                inputs.Sum(f=>f.Pages)>MaxPages || inputs.Sum(f=>(long)f.Pixels)>80000000)
                throw new IOException("请分批添加。每批上限为 100 个文件、256 MiB、1000 页或 8000 万像素。");
            if(inputs.Any(f=>(f.Pixels>0)!=images))
                throw new IOException(images?"请选择本机图片。":"请选择 PDF 文件。");
        }
        internal static int[] Pages(string expression,int total)
        {
            if(String.IsNullOrWhiteSpace(expression) || expression.Length>5000)
                throw new ArgumentException("请输入要提取的页码，例如 1-3, 5。");
            var pages=new List<int>();
            var seen=new HashSet<int>();
            foreach(string item in expression.Replace('，',',').Split(','))
            {
                string[] pair=item.Split('-');
                int first,last;
                if(pair.Length>2 ||
                    !Int32.TryParse(pair[0].Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out first) ||
                    !Int32.TryParse(pair[pair.Length-1].Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out last) ||
                    first<1 || first>last || last>total)
                    throw new ArgumentException("请输入 1 至 "+total+" 之间的页码或递增区间，例如 1-3, 5。");
                for(int page=first;page<=last;page++)
                {
                    if(!seen.Add(page))throw new ArgumentException("第 "+page+" 页重复，请只填写一次。");
                    pages.Add(page-1);
                }
            }
            return pages.ToArray();
        }
        static void AddPicture(PdfDocument destination,string path)
        {
            var source=ScreenImages.Read(path);
            using(var data=new MemoryStream())
            {
                StudioFiles.Png(source,data);
                data.Position=0;
                using(var image=XImage.FromStream(data))
                {
                    var page=destination.AddPage();
                    page.Size=PageSize.A4;
                    if(source.PixelWidth>source.PixelHeight)page.Orientation=PageOrientation.Landscape;
                    double w=page.Width.Point,h=page.Height.Point;
                    double scale=Math.Min((w-36)/source.PixelWidth,(h-36)/source.PixelHeight);
                    double iw=source.PixelWidth*scale,ih=source.PixelHeight*scale;
                    using(var graphics=XGraphics.FromPdfPage(page))
                        graphics.DrawImage(image,(w-iw)/2,(h-ih)/2,iw,ih);
                }
            }
        }
        static void Save(PdfDocument document,string file,CancellationToken token)
        {
            StudioFiles.WriteNew(file,".pdf",token,stream=>document.Save(stream,false));
        }
        static int Split(PdfInput input,string folder,CancellationToken token)
        {
            string root=LocalFiles.DirectoryPath(folder);
            string stem=Path.GetFileNameWithoutExtension(input.Path);
            var paths=Enumerable.Range(1,input.Pages).Select(n=>StudioFiles.Target(
                Path.Combine(root,stem+" - "+n.ToString("D4",CultureInfo.InvariantCulture)+".pdf"),".pdf")).ToArray();
            int written=0;
            try
            {
                Read(input.Path,input.Original,(stream,stamp)=>{
                    using(var document=Open(stream))
                        foreach(string path in paths)
                        {
                            token.ThrowIfCancellationRequested();
                            using(var page=new PdfDocument())
                            {
                                page.AddPage(document.Pages[written]);
                                Save(page,path,token);
                                written++;
                            }
                        }
                });
            }
            catch(Exception error)
            {
                if(written==0)throw;
                throw new IOException("已保留前 "+written+" 页，剩余页未导出。"+
                    (error is OperationCanceledException?"操作已取消。":Ui.Line(error.Message)),error);
            }
            return written;
        }
        internal static int Export(IList<PdfInput> inputs,PdfTask task,string ranges,string target,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Validate(inputs,task==PdfTask.Images);
            if(inputs.Count==0 || (task==PdfTask.Merge && inputs.Count<2))
                throw new ArgumentException(task==PdfTask.Merge?"合并需要至少两份 PDF。":"请先添加文件。");
            if((task==PdfTask.Split || task==PdfTask.Extract) && inputs.Count!=1)
                throw new ArgumentException("请选中一份要操作的 PDF。");
            if(task==PdfTask.Split)return Split(inputs[0],target,token);
            string output=StudioFiles.Target(target,".pdf");
            var selection=task==PdfTask.Extract?Pages(ranges,inputs[0].Pages):null;
            using(var result=new PdfDocument())
            {
                foreach(var file in inputs)
                {
                    token.ThrowIfCancellationRequested();
                    Read(file.Path,file.Original,(stream,stamp)=>{
                        if(task==PdfTask.Images){AddPicture(result,file.Path);return;}
                        using(var source=Open(stream))
                            foreach(int index in selection??Enumerable.Range(0,source.PageCount))
                            {
                                token.ThrowIfCancellationRequested();
                                result.AddPage(source.Pages[index]);
                            }
                    });
                }
                int pages=result.PageCount;
                Save(result,output,token);
                return pages;
            }
        }
    }
}
