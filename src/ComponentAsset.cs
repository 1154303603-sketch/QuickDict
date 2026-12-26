using System;
using System.IO;
using System.Net.Http;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace QuickDict {
    // Only an explicitly downloaded, signed component can supply a large sidecar.
    sealed class ComponentAsset {
        public string FileName {get;set;}
        public string Url {get;set;}
        public string Hash {get;set;}
        public long Length {get;set;}
        internal string Relative {get{return "hy/model.gguf";}}
        internal bool Allowed(){
            Uri uri;
            return !String.IsNullOrEmpty(FileName) && FileName.IndexOf('/')<0 && UpdatePackage.ValidPath("hy/"+FileName) &&
                Length>0 && Length<2147483648L && Hash!=null && System.Text.RegularExpressions.Regex.IsMatch(Hash,"^[a-f0-9]{64}$") &&
                Uri.TryCreate(Url,UriKind.Absolute,out uri) && uri.Scheme=="https" && uri.Host=="huggingface.co";
        }
        internal bool Present(string root) {
            try{return new FileInfo(Path.Combine(root,Relative)).Length==Length;}catch(IOException){return false;}
        }
        internal bool Valid(string root,CancellationToken token) {
            token.ThrowIfCancellationRequested();
            UpdateInstall.CheckParents(root,Relative);
            return Present(root) && UpdatePackage.Digest(Path.Combine(root,Relative))==Hash;
        }
        internal async Task Fetch(string dir,CancellationToken ct,Action<string,double> report){
            report("下载离线模型",0);
            using(var h=new HttpClient(new HttpClientHandler{SslProtocols=System.Security.Authentication.SslProtocols.Tls12}){Timeout=TimeSpan.FromSeconds(60)})
            using(var res=await h.GetAsync(Url,HttpCompletionOption.ResponseHeadersRead,ct)){
                if(!res.IsSuccessStatusCode) throw new IOException("无法下载离线模型，请将模型文件与组件包 放在一起导入");
                using(var input=await res.Content.ReadAsStreamAsync())
                using(var stop=ct.Register(input.Dispose))
                using(var output=File.Create(Path.Combine(dir,FileName))){
                    var buf=new byte[131072];long done=0;int n;
                    while((n=await input.ReadAsync(buf,0,buf.Length,ct))!=0){
                        if((done+=n)>Length)throw new InvalidDataException("离线模型大小不符");
                        output.Write(buf,0,n);
                        if(done%1048576<n) report("下载离线模型",done/(double)Length);
                    }
                    if(done!=Length)throw new InvalidDataException("离线模型下载不完整");
                }
            }
        }
        internal void Stage(string root,string folder,string stage,List<UpdateFile> changes,CancellationToken ct){
            if(Valid(root,ct))return;
            var file=Path.Combine(folder,FileName);
            if(!File.Exists(file) || new FileInfo(file).Length!=Length)
                throw new InvalidDataException("请将 "+FileName+" 与 hy.qdpkg 放在同一目录");
            var dst=Path.Combine(stage,"new",Relative);
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(file,dst);
            if(UpdatePackage.Digest(dst)!=Hash)throw new InvalidDataException("离线模型校验失败");
            changes.Add(new UpdateFile{path=Relative,hash=Hash,size=Length});
        }
        internal void Export(string root,string folder,CancellationToken ct){
            if(!Valid(root,ct))throw new InvalidDataException("请先修复离线模型");
            File.Copy(Path.Combine(root,Relative),Path.Combine(folder,FileName));
        }
    }
}
