using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;

namespace Zhulu.Presentation
{
    public sealed class SlotStore
    {
        private static readonly char[] InvalidKeyChars = Path.GetInvalidFileNameChars();
        private static readonly string[] ReadOrder = { "", ".bak", ".tmp" };
        private readonly object _gate = new object();
        private readonly string _folder;
        public SlotStore(string folder) { _folder=folder; }
        private string PathFor(string key)
        {
            if (string.IsNullOrWhiteSpace(key) ||
                key.IndexOfAny(new[]{'.','/','\\',':'})>=0 ||
                key.IndexOfAny(InvalidKeyChars)>=0)
                throw new ArgumentException("无效存档位");
            return Path.Combine(_folder,key+".zl");
        }

        private static string Sum(byte[] data)
        {
            using(var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(data));
        }

        private static bool TryLoad(string file,out string title,out string payload)
        {
            title=""; payload=null;
            if(!File.Exists(file)) return false;
            try
            {
                byte[] bytes=File.ReadAllBytes(file);
                int nl=Array.IndexOf(bytes,(byte)10);
                if(nl<49) return false;
                string header=Encoding.UTF8.GetString(bytes,0,nl);
                int start=nl+1;
                byte[] data=new byte[bytes.Length-start];
                Buffer.BlockCopy(bytes,start,data,0,data.Length);
                string prefix="ZL1 "+Sum(data)+" ";
                if(!header.StartsWith(prefix,StringComparison.Ordinal)) return false;
                title=header.Length>prefix.Length ? header.Substring(prefix.Length) : "";
                payload=Encoding.UTF8.GetString(data);
                return true;
            }
            catch(IOException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
        }

        public void WriteAsync(string key,string title,string payload)
        {
            PathFor(key);
            string safeTitle=title ?? "";
            string safePayload=payload ?? "";
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try { Write(key,safeTitle,safePayload); }
                catch(Exception) { }
            });
        }

        public void Write(string key,string title,string payload)
        {
            title=title ?? "";
            payload=payload ?? "";
            string file=PathFor(key);
            string tmp=file+".tmp";
            string bak=file+".bak";
            byte[] data=Encoding.UTF8.GetBytes(payload);
            byte[] header=Encoding.UTF8.GetBytes("ZL1 "+Sum(data)+" "+title.Replace('\n',' ').Replace('\r',' ')+"\n");
            lock(_gate)
            {
                Directory.CreateDirectory(_folder);
                using(var stream=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None))
                {
                    stream.Write(header,0,header.Length);
                    stream.Write(data,0,data.Length);
                    stream.Flush(true);
                }
                if(File.Exists(file))
                {
                    try { File.Replace(tmp,file,bak,true); }
                    catch(Exception ex) when (ex is PlatformNotSupportedException || ex is IOException)
                    {
                        File.Copy(file,bak,true);
                        File.Delete(file);
                        File.Move(tmp,file);
                    }
                }
                else
                {
                    File.Move(tmp,file);
                }
            }
        }

        public string Title(string key)
        {
            string basePath=PathFor(key);
            lock(_gate)
            {
                foreach(var ext in ReadOrder)
                    if(TryLoad(basePath+ext,out string title,out _)) return title;
            }
            return "";
        }

        public string Read(string key)
        {
            string basePath=PathFor(key);
            lock(_gate)
            {
                foreach(var ext in ReadOrder)
                    if(TryLoad(basePath+ext,out _,out string payload)) return payload;
            }
            throw new InvalidDataException("存档缺失或校验失败，试试其他自动档");
        }
    }
}
