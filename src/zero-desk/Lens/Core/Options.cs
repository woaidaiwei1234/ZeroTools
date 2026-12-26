using System;
using System.IO;
using System.Text;
using System.Globalization;

namespace ZeroLens
{
    // Local display settings only. Targets, text and permission for dialogs
    // deliberately never enter this file.
    internal static class Options
    {
        internal static bool LoadOptions(this Live live,string path){
            try{
                if(!File.Exists(path))return true;
                if(new FileInfo(path).Length>4096)return false;
                foreach(string row in File.ReadAllLines(path,Encoding.UTF8)){
                    var parts=row.Split('=');
                    int n;
                    if(parts.Length!=2 || !Int32.TryParse(parts[1].Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out n))continue;
                    switch(parts[0].Trim()){
                        case "ocr":if(n<=2)live.OcrMode=n;break;
                        case "look":if(n<=2)live.Look=n;break;
                        case "zoom":if(n>=80 && n<=120 && n%10==0)live.Zoom=n/100f;break;
                        case "model":if(n<=1)live.Ai=n==1;break;
                    }
                }
                return true;
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
        internal static bool SaveOptions(this Live live,string path){
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                string content=String.Format(CultureInfo.InvariantCulture,"ocr={0}\r\nlook={1}\r\nzoom={2}\r\nmodel={3}\r\n",
                    live.OcrMode,live.Look,(int)Math.Round(live.Zoom*100),live.Ai?1:0);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                File.WriteAllText(temp,content,new UTF8Encoding(false));
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
                return true;
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
            finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }
}
