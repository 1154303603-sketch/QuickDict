using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace QuickDict {
    sealed class UpdateFile {
        public string path {get;set;}
        public long start {get;set;}
        public long packed {get;set;}
        public long size {get;set;}
        public string hash {get;set;}
    }
    sealed class UpdatePackage {
        public string kind {get;set;}
        public string version {get;set;}
        public string hash {get;set;}
        public long length {get;set;}
        public UpdateFile[] files {get;set;}
        public ComponentAsset asset {get;set;}
        internal const string FallbackRepo="miyabizzz/QuickDict";
        internal string Repository=FallbackRepo;
        internal string URL {get{return "https://github.com/"+Repository+"/releases/download/v"+version+"/QuickDict-"+version+"-Windows-x64.zip";}}
        internal static string Digest(string file) {
            using(var sha=SHA256.Create())
            using(var input=File.OpenRead(file)) return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
        }
        internal static bool ValidPath(string path) {
            return !String.IsNullOrEmpty(path) && path.Split('/').All(p=>p.Length>0 &&
                p.TrimEnd(' ','.')==p && p.IndexOfAny(Path.GetInvalidFileNameChars())<0 &&
                !Regex.IsMatch(p,@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)",RegexOptions.IgnoreCase)) &&
                (path=="QuickDict.exe" || path=="README.md" || path=="translate.py" || path=="speak.py" ||
                 Regex.IsMatch(path,@"^(assets|voice|translation|ocr|hy)/"));
        }
        internal static UpdatePackage Parse(byte[] data,byte[] signature,string wanted,string kind=null,bool receipt=false) {
            using(var rsa=new RSACryptoServiceProvider()) {
                rsa.PersistKeyInCsp=false;
                rsa.ImportCspBlob(Convert.FromBase64String(UpdateKey.Public));
                if(!rsa.VerifyData(data,"SHA256",signature)) throw new InvalidDataException("更新签名无效");
            }
            var m=new JavaScriptSerializer().Deserialize<UpdatePackage>(Encoding.UTF8.GetString(data));
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(m==null || (m.kind!=kind && !(receipt && kind=="base" && m.kind==null))) throw new InvalidDataException("包类型不匹配");
            if((kind=="hy")!=(m.asset!=null) || (m.asset!=null && (!m.asset.Allowed() || m.files.Any(f=>f.path==m.asset.Relative))))
                throw new InvalidDataException("组件资源清单无效");
            if(wanted==null) wanted=m.version;
            ReleaseNumber.Parse(wanted);
            if(m==null || m.version!=wanted || m.files==null || m.length<=0) throw new InvalidDataException("版本清单不匹配");
            foreach(var f in m.files)
                if(!ValidPath(f.path) || (kind==null && (f.path.StartsWith("hy/") || f.path.StartsWith("ocr/"))) || !names.Add(f.path) || f.size<0 || f.start<0 ||
                    f.packed<=0 || f.start>m.length-f.packed || !Regex.IsMatch(f.hash,@"^[a-f0-9]{64}$"))
                    throw new InvalidDataException("无效的更新文件条目");
            if(kind!=null && (m.files.Length==0 || m.files.Any(f=>!Packs.Owns(kind,f.path)))) throw new InvalidDataException("包内文件不属于此组件");
            if((kind==null || kind=="base") && !names.Contains("QuickDict.exe")) throw new InvalidDataException("更新缺少主程序");
            return m;
        }
        internal List<UpdateFile> Changes(string root) {
            return files.Where(f=>{
                var path=Path.Combine(root,f.path);
                var info=new FileInfo(path);
                return !info.Exists || info.Length!=f.size || Digest(path)!=f.hash;
            }).ToList();
        }
        static void Copy(Stream input,string path,long count,Action<int> progress) {
            byte[] buffer=new byte[65536];
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using(var output=File.Create(path)) {
                while(count>0) {
                    int n=input.Read(buffer,0,(int)Math.Min(buffer.Length,count));
                    if(n==0) throw new EndOfStreamException("更新下载中断");
                    output.Write(buffer,0,n);count-=n;
                    if(progress!=null) progress(n);
                }
            }
        }
        internal static void Extract(Stream input,UpdateFile file,string stage) {
            var path=Path.Combine(stage,file.path);
            using(var z=new DeflateStream(input,CompressionMode.Decompress,true))
                Copy(z,path,file.size,null);
            if(Digest(path)!=file.hash) throw new InvalidDataException("校验失败："+file.path);
        }
        // ZIP entries are independently deflated. Offsets and hashes come only from signed metadata.
        internal void Fetch(HttpClient http,List<UpdateFile> changes,string stage,Action<long,long> report,System.Threading.CancellationToken ct=default(System.Threading.CancellationToken)) {
            bool full=changes.Count>24;
            long total=full?length:changes.Sum(f=>f.packed),done=0;
            Action<int> tick=n=>{ct.ThrowIfCancellationRequested();done+=n;report(done,total);ct.ThrowIfCancellationRequested();};
            foreach(var file in changes) {
                ct.ThrowIfCancellationRequested();
                using(var req=new HttpRequestMessage(HttpMethod.Get,URL)) {
                    if(!full) req.Headers.Range=new RangeHeaderValue(file.start,file.start+file.packed-1);
                    using(var res=http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct).GetAwaiter().GetResult()) {
                        res.EnsureSuccessStatusCode();
                        using(var input=res.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                        using(ct.Register(input.Dispose)) {
                            ct.ThrowIfCancellationRequested();
                            if(input.CanTimeout) input.ReadTimeout=60000;
                            string tmp=Path.Combine(stage,"download.tmp");
                            if(res.StatusCode==HttpStatusCode.OK) {
                                total=length;done=0;
                                Copy(input,tmp,length,tick);
                                ct.ThrowIfCancellationRequested();
                                if(Digest(tmp)!=hash) throw new InvalidDataException("完整包校验失败");
                                using(var zip=File.OpenRead(tmp))
                                    foreach(var f in changes) {ct.ThrowIfCancellationRequested();zip.Position=f.start;Extract(zip,f,stage);}
                                File.Delete(tmp);return;
                            }
                            var r=res.Content.Headers.ContentRange;
                            if(res.StatusCode!=HttpStatusCode.PartialContent || r==null || r.From!=file.start ||
                                r.To!=file.start+file.packed-1 || r.Length!=length)
                                throw new InvalidDataException("下载范围与版本清单不符");
                            Copy(input,tmp,file.packed,tick);
                            using(var part=File.OpenRead(tmp)) Extract(part,file,stage);
                            File.Delete(tmp);
                        }
                    }
                }
            }
        }
    }
}
