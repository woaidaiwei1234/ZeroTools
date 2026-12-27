using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Zero
{
    // The last loaded bytes are the compare-and-swap token. Reads never create a directory.
    internal sealed class DeskFile<T> where T:class,new()
    {
        const int Limit=4*1024*1024;
        static readonly Encoding Utf8=new UTF8Encoding(false,true);
        readonly string root,name;
        string snapshot;
        bool loaded;

        sealed class Record
        {
            public int Version { get; set; }
            public string Kind { get; set; }
            public T Value { get; set; }
        }
        internal DeskFile(string root,string file)
        {
            this.root=LocalFiles.LocalPath(root);
            if(String.IsNullOrWhiteSpace(file) || file.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                Path.GetFileName(file)!=file || !file.EndsWith(".json",StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("需要本机配置文件名。");
            name=file;
        }
        static JavaScriptSerializer Serializer()
        {
            return new JavaScriptSerializer {MaxJsonLength=Limit,RecursionLimit=32};
        }
        string Read()
        {
            try
            {
                string file=Path.Combine(LocalFiles.DirectoryPath(root),name);
                if(LocalFiles.Skip(File.GetAttributes(file)))throw new IOException("请选择普通本机配置文件。");
                using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
                {
                    if(input.Length>Limit)throw new IOException("本机记录超过 4 MiB。请先备份并整理。");
                    using(var reader=new StreamReader(input,Utf8,false))return reader.ReadToEnd();
                }
            }
            catch(FileNotFoundException){return null;}
            catch(DirectoryNotFoundException){return null;}
        }
        internal T Load()
        {
            loaded=false;
            string raw=Read();
            T value;
            if(raw==null)value=new T();
            else
            {
                try
                {
                    var codec=Serializer();
                    var data=codec.DeserializeObject(raw) as IDictionary<string,object>;
                    if(data==null || !Object.Equals(data["Version"],1) || !Object.Equals(data["Kind"],typeof(T).Name))
                        throw new InvalidDataException();
                    var fields=data["Value"] as IDictionary<string,object>;
                    // Constructors initialize empty lists for a new profile. They
                    // must not hide a missing required collection in a saved file.
                    if(fields==null || typeof(T).GetProperties().Where(p=>p.CanRead && p.CanWrite)
                        .Any(p=>!fields.ContainsKey(p.Name)))throw new InvalidDataException();
                    value=codec.ConvertToType<T>(fields);
                    if(value==null)throw new InvalidDataException();
                }
                catch(Exception ex)
                {
                    if(ex is OutOfMemoryException)throw;
                    throw new IOException("本机记录格式无效，已保留原文件。",ex);
                }
            }
            snapshot=raw;loaded=true;
            return value;
        }
        internal void Save(T value)
        {
            if(!loaded || value==null)throw new IOException("请先重新载入本机记录。");
            string next;
            try { next=Serializer().Serialize(new Record{Version=1,Kind=typeof(T).Name,Value=value}); }
            catch(InvalidOperationException error){throw new IOException("无法保存，请检查记录大小。",error);}
            if(Utf8.GetByteCount(next)>Limit)throw new IOException("本机记录不能超过 4 MiB。");
            Directory.CreateDirectory(root);
            string file=Path.Combine(LocalFiles.DirectoryPath(root),name);
            using(new FileStream(file+".lock",FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose))
            {
                if(Read()!=snapshot)throw new IOException("记录已在其他窗口修改，请重新载入后再保存。");
                string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                bool owned=false;
                try
                {
                    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    {
                        owned=true;
                        byte[] bytes=Utf8.GetBytes(next);
                        stream.Write(bytes,0,bytes.Length);
                        stream.Flush(true);
                    }
                    if(snapshot==null)File.Move(temp,file);
                    else File.Replace(temp,file,null);
                    owned=false;
                    snapshot=next;
                }
                finally { if(owned)File.Delete(temp); }
            }
        }
    }
}
