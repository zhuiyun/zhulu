using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;

namespace Zhulu.Presentation
{
    public sealed class SlotStore
    {
        private readonly string _folder;
        public SlotStore(string folder) { _folder=folder; }
        private string PathFor(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || key.IndexOfAny(new[]{'.','/','\\',':'})>=0)
                throw new ArgumentException("无效存档位");
            return Path.Combine(_folder,key+".zl");
        }

        private static string Sum(byte[] data)
        {
            using(var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(data));
        }

        public void Write(string key,string title,string payload)
        {
            Directory.CreateDirectory(_folder);
            string file=PathFor(key);
            byte[] data=Encoding.UTF8.GetBytes(payload);
            byte[] header=Encoding.UTF8.GetBytes("ZL1 "+Sum(data)+" "+title.Replace('\n',' ').Replace('\r',' ')+"\n");
            using(var stream=new FileStream(file+".tmp",FileMode.Create,FileAccess.Write,FileShare.None))
            {
                stream.Write(header,0,header.Length);
                stream.Write(data,0,data.Length);
                stream.Flush(true);
            }
            if(File.Exists(file))
            {
                if(File.Exists(file+".bak")) File.Delete(file+".bak");
                File.Move(file,file+".bak");
            }
            File.Move(file+".tmp",file);
        }

        public string Title(string key)
        {
            foreach(var ext in new[]{"",".tmp",".bak"})
            {
                string file=PathFor(key)+ext;
                if(!File.Exists(file)) continue;
                try
                {
                    using(var reader=File.OpenText(file))
                    {
                        var header=reader.ReadLine();
                        if(header!=null && header.StartsWith("ZL1 ",StringComparison.Ordinal) && header.Length>49)
                            return header.Substring(49);
                    }
                }
                catch(IOException) {}
            }
            return "";
        }

        public string Read(string key)
        {
            foreach(var ext in new[]{"",".tmp",".bak"})
            {
                string file=PathFor(key)+ext;
                if(!File.Exists(file)) continue;
                try
                {
                    byte[] bytes=File.ReadAllBytes(file);
                    int start=Array.IndexOf(bytes,(byte)10)+1;
                    if(start<50) continue;
                    string header=Encoding.UTF8.GetString(bytes,0,start-1);
                    byte[] data=new byte[bytes.Length-start];
                    Buffer.BlockCopy(bytes,start,data,0,data.Length);
                    if(header.StartsWith("ZL1 "+Sum(data)+" ",StringComparison.Ordinal))
                        return Encoding.UTF8.GetString(data);
                }
                catch(IOException) {}
            }
            throw new InvalidDataException("存档缺失或校验失败，试试其他自动档");
        }
    }
}
