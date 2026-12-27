using System;
using System.IO;
using System.Threading;
using System.Windows.Media.Imaging;

namespace Zero
{
    internal static class StudioFiles
    {
        internal const string PictureFilter="图片|*.png;*.jpg;*.jpeg;*.bmp;*.tiff;*.tif;*.gif";

        internal static string Target(string file,string extension)
        {
            string path=FileChecks.FilePath(file);
            if(!String.Equals(Path.GetExtension(path),extension,StringComparison.OrdinalIgnoreCase))
                throw new IOException("请使用 "+extension+" 扩展名。");
            if(File.Exists(path) || Directory.Exists(path))
                throw new IOException("已存在「"+Path.GetFileName(path)+"」，请选择新名称。");
            return path;
        }
        // A completed file becomes visible only after the encoder closes. A late
        // collision fails the move, even if the name was free during preview.
        internal static void WriteNew(string file,string extension,CancellationToken token,Action<Stream> write)
        {
            token.ThrowIfCancellationRequested();
            string target=Target(file,extension);
            ParcelFiles.WriteNew(Path.GetDirectoryName(target),Path.GetFileName(target),token,write);
        }
        internal static void Png(BitmapSource image,Stream destination)
        {
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            encoder.Save(destination);
        }
        internal static void SavePng(BitmapSource image,string file)
        {
            WriteNew(file,".png",CancellationToken.None,stream=>Png(image,stream));
        }
    }
}
