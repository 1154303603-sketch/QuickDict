using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace QuickDict {
    // Inner manifests cover the extracted files. The external manifest covers the final ZIP.
    sealed class Bundle {
        internal UpdatePackage Index;
        internal byte[] Data,Signature;
        internal static Bundle Read(ZipArchive zip,string kind) {
            Func<string,byte[]> read=ext=>{
                var entry=zip.GetEntry("signed/"+kind+"."+ext);
                if(entry==null || entry.Length>2097152) throw new InvalidDataException("缺少有效的内置签名，请选用 1.7.6 或更新的安装包");
                using(var stream=entry.Open()) using(var buffer=new MemoryStream()){
                    stream.CopyTo(buffer);return buffer.ToArray();
                }
            };
            return Verify(kind,read("json"),read("sig"));
        }
        internal static Bundle Verify(string kind,byte[] data,byte[] sig) {
            return new Bundle {Data=data,Signature=sig,Index=UpdatePackage.Parse(data,sig,null,kind)};
        }
        internal List<UpdateFile> Extract(ZipArchive zip,string stage,string root,CancellationToken token,Action<double> progress) {
            var changes=new List<UpdateFile>();
            var entries=zip.Entries.ToDictionary(e=>e.FullName,StringComparer.OrdinalIgnoreCase);
            long total=Index.files.Sum(x=>x.size),done=0;
            var buf=new byte[131072];
            foreach(var f in Index.files) {
                token.ThrowIfCancellationRequested();
                UpdateInstall.CheckParents(root,f.path);
                ZipArchiveEntry item;
                if(!entries.TryGetValue("QuickDict/"+f.path,out item)||item.Length!=f.size)
                    throw new InvalidDataException("文件缺失或大小不符："+f.path);
                var old=Path.Combine(root,f.path);
                if(File.Exists(old) && UpdatePackage.Digest(old)==f.hash){done+=f.size;continue;}
                string path=Path.Combine(stage,"new",f.path);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var input=item.Open())
                using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write)) {
                    long left=f.size;
                    while(left>0) {
                        token.ThrowIfCancellationRequested();
                        int n=input.Read(buf,0,(int)Math.Min(left,buf.Length));
                        if(n==0) throw new EndOfStreamException();
                        output.Write(buf,0,n);left-=n;done+=n;
                        if((done%1048576)<n) progress((double)done/total);
                    }
                }
                if(UpdatePackage.Digest(path)!=f.hash) throw new InvalidDataException("文件校验失败："+f.path);
                changes.Add(f);
            }
            progress(1);return changes;
        }
        internal static string Temp(string root) {
            string stage=Path.Combine(root,".qd-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            return stage;
        }
        internal static void Clean(string stage) {
            if(stage==null)return;
            try{Directory.Delete(stage,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static void AddReceipt(string stage,List<UpdateFile> changes,string kind,byte[] data,byte[] signature) {
            string record="assets/installed/"+kind;
            foreach(var name in new[]{"json","sig"}) {
                string relative=record+"."+name;
                string dest=Path.Combine(stage,"new",relative);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.WriteAllBytes(dest,name=="json"?data:signature);
                changes.Add(new UpdateFile{path=relative,hash=UpdatePackage.Digest(dest)});
            }
        }
        internal void Install(ZipArchive zip,string root,CancellationToken token,Action<double> progress,string folder=null) {
            string stage=Temp(root);
            try {
                var changes=Extract(zip,stage,root,token,progress);
                token.ThrowIfCancellationRequested();
                if(Index.asset!=null) Index.asset.Stage(root,folder,stage,changes,token);
                token.ThrowIfCancellationRequested();
                AddReceipt(stage,changes,Index.kind,Data,Signature);
                UpdateInstall.Replace(root,stage,changes,delegate{});
            } finally {Clean(stage);}
        }
    }

    static class Packs {
        internal static readonly string[] Basic={"runtime","translation","voice"};
        internal static readonly string[] Names={"runtime","translation","voice","ocr","hy"};
        internal static bool Offline {get{return Local || Hy;}}
        internal static bool Hy {get{return Present(Root,"hy");}}
        internal static bool Ocr {get{return Present(Root,"ocr");}}
        internal static string Title(string k){return k=="hy"?"离线翻译 · 混元 1.5":k=="ocr"?"截图识别 · RapidOCR":k=="runtime"?"共享运行库":k=="translation"?"离线翻译 · OPUS-MT":"Edge 在线语音";}
        internal static volatile bool Busy;
        internal static string Root {get{return UpdateInstall.Root;}}
        internal static bool Local {get{return Present(Root,"translation");}}
        internal static bool Voice {get{return Present(Root,"voice");}}
        internal static bool Present(string root,string k) {
            Func<string,bool> has=s=>File.Exists(Path.Combine(root,s));
            if(k=="hy")return has("hy/worker.exe") && has("hy/model.gguf") && has("assets/installed/hy.json") && has("assets/installed/hy.sig");
            if(k=="ocr")return has("ocr/ocr.exe") && has("ocr/onnxruntime.dll") && has("ocr/det.onnx") && has("ocr/rec.onnx") && has("ocr/keys.txt");
            if(k=="runtime") return has("voice/python.exe") && has("voice/python315.dll") && has("voice/python315.zip");
            if((k!="voice" && k!="translation") || !Present(root,"runtime"))return false;
            if(k=="voice")return has("voice/edge_tts/__init__.py") && has("voice/aiohttp/__init__.py");
            return has("translation/ctranslate2/ctranslate2.dll") &&
                has("translation/translate-en_zh-1_9/model/model.bin") && has("translation/translate-zh_en-1_9/model/model.bin");
        }
        internal static bool Owns(string k,string path) {
            if(k=="base")return path=="README.md"||path=="QuickDict.exe"||path=="translate.py"||path=="speak.py"||
                (path.StartsWith("assets/") && !path.StartsWith("assets/installed/"));
            if(k=="translation" || k=="ocr" || k=="hy")return path.StartsWith(k+"/");
            if(!path.StartsWith("voice/"))return false;
            return k=="runtime"?path.LastIndexOf('/')==5:k=="voice" && path.LastIndexOf('/')>5;
        }
        internal static Bundle Receipt(string root,string k) {
            foreach(string sub in new[]{"installed","stock"}) {
                string path=Path.Combine(root,"assets",sub,k);
                if(File.Exists(path+".json")) {
                    var data=File.ReadAllBytes(path+".json");
                    var sig=File.ReadAllBytes(path+".sig");
                    return new Bundle {Data=data,Signature=sig,Index=UpdatePackage.Parse(data,sig,null,k,true)};
                }
            }
            throw new InvalidDataException("缺少组件清单，请重新导入");
        }
        internal static string Identify(ZipArchive zip) {
            var kind=Names.SingleOrDefault(k=>zip.GetEntry("signed/"+k+".json")!=null);
            if(kind==null)throw new InvalidDataException("请选择 QuickDict 组件包");
            return kind;
        }
        internal static void Import(string file,string root,string expected,CancellationToken ct,Action<double> progress) {
            using(var stream=File.OpenRead(file))
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)) {
                string k=Identify(zip);
                if(expected!=null && expected!=k)throw new InvalidDataException("组件类型不符");
                var bundle=Bundle.Read(zip,k);
                if((k=="translation" || k=="voice") && !Present(root,"runtime")) {
                    var runtime=Path.Combine(Path.GetDirectoryName(file),"runtime.qdpkg");
                    if(!File.Exists(runtime))throw new IOException("请先导入共享运行库 runtime.qdpkg，或将它放在同一目录");
                    Import(runtime,root,"runtime",ct,x=>{});
                }
                if(Present(root,k) && ReleaseNumber.IsUpgrade(Receipt(root,k).Index.version,bundle.Index.version))
                    throw new InvalidDataException("不能安装更旧的组件");
                bundle.Install(zip,root,ct,progress,Path.GetDirectoryName(Path.GetFullPath(file)));
            }
        }
        internal static void Export(string root,string folder,string k,CancellationToken ct) {
            var b=Receipt(root,k);
            string target=Path.Combine(folder,k+".qdpkg");
            if(File.Exists(target))throw new IOException("导出目录已有 "+k+".qdpkg，请选择空目录");
            string temp=target+"."+Guid.NewGuid().ToString("N");
            try {
                using(var output=new FileStream(temp,FileMode.CreateNew))
                using(var zip=new ZipArchive(output,ZipArchiveMode.Create)){
                    foreach(var f in b.Index.files) {
                        ct.ThrowIfCancellationRequested();
                        UpdateInstall.CheckParents(root,f.path);
                        string path=Path.Combine(root,f.path);
                        if(UpdatePackage.Digest(path)!=f.hash)throw new InvalidDataException("请先修复"+Title(k));
                        using(var src=File.OpenRead(path))
                        using(var dst=zip.CreateEntry("QuickDict/"+f.path,CompressionLevel.Fastest).Open())src.CopyTo(dst);
                    }
                    foreach(var ext in new[]{"json","sig"})using(var dst=zip.CreateEntry("signed/"+k+"."+ext).Open()){
                        var bytes=ext=="json"?b.Data:b.Signature;dst.Write(bytes,0,bytes.Length);
                    }
                }
                if(b.Index.asset!=null)b.Index.asset.Export(root,folder,ct);
                File.Move(temp,target);
            }finally{if(File.Exists(temp)) File.Delete(temp);}
        }
        internal static void Remove(string root,string k) {
            if(k=="runtime" && (Present(root,"translation")||Present(root,"voice")))
                throw new IOException("仍有组件依赖共享运行库");
            var b=Receipt(root,k);
            string temp=Bundle.Temp(root);
            var undo=new Stack<Action>();
            bool clean=true;
            try {
                var files=b.Index.files.Select(f=>f.path).Concat(new[]{"assets/installed/"+k+".json","assets/installed/"+k+".sig"});
                if(b.Index.asset!=null)files=files.Concat(new[]{b.Index.asset.Relative});
                foreach(var rel in files) {
                    UpdateInstall.CheckParents(root,rel);
                    string path=Path.Combine(root,rel),bak=Path.Combine(temp,rel);
                    if(!File.Exists(path))continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(bak));
                    File.Move(path,bak);undo.Push(()=>File.Move(bak,path));
                }
            }catch{
                clean=false;while(undo.Count>0)undo.Pop()();clean=true;throw;
            }finally{if(clean)Bundle.Clean(temp);}
            if(k=="hy" || k=="ocr"){
                var folder=Path.Combine(root,k);
                try{if(Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder,false);}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        // Sibling packages work completely offline. No remote request until explicitly requested.
        internal static async Task<bool> Acquire(string root,string folder,string k,bool remote,CancellationToken ct,Action<string,double> progress,Action beforeWrite=null) {
            if((k=="translation" || k=="voice") && !Present(root,"runtime"))
                await Acquire(root,folder,"runtime",remote,ct,progress,beforeWrite);
            string local=Path.Combine(folder,"Components",k+".qdpkg");
            string temp=null;
            try {
                if(remote || !File.Exists(local)) {
                    string url="https://github.com/miyabizzz/QuickDict-Components/releases/latest/download/"+k+".qdpkg";
                    // The Framework compiler's defaults can negotiate legacy TLS
                    // until an unrelated feature (e.g. AI) sets a process default.
                    using(var h=new HttpClient(new HttpClientHandler {
                        SslProtocols=System.Security.Authentication.SslProtocols.Tls12
                    }){Timeout=TimeSpan.FromSeconds(35)})
                    {
                        if(Present(root,k)){
                            progress("检查"+Title(k)+"更新",0);
                            var installed=Receipt(root,k).Index.version;
                            var latest=await ComponentIndex.Version(h,url,k,ct);
                            if(!ReleaseNumber.IsUpgrade(latest,installed))return false;
                        }
                        ct.ThrowIfCancellationRequested();
                        temp=Bundle.Temp(Path.GetTempPath());
                        local=Path.Combine(temp,k+".qdpkg");
                        progress("下载"+Title(k),0);
                        using(var response=await h.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,ct)){
                            if(!response.IsSuccessStatusCode)throw new IOException("组件源暂不可用，请导入本地 .qdpkg 文件");
                            long size=response.Content.Headers.ContentLength??0,n=0;
                            var timer=System.Diagnostics.Stopwatch.StartNew();
                            using(var input=await response.Content.ReadAsStreamAsync())
                            using(var cancel=ct.Register(input.Dispose))
                            using(var output=File.Create(local)){
                                var buf=new byte[131072];int count;
                                long tick=0;
                                while((count=await input.ReadAsync(buf,0,buf.Length,ct))>0){
                                    n+=count;if(n>536870912)throw new IOException("组件超出大小限制");
                                    output.Write(buf,0,count);
                                    if(timer.ElapsedMilliseconds-tick>140) {
                                        tick=timer.ElapsedMilliseconds;
                                        progress("下载"+Title(k)+" · "+UpdateService.Size(n*1000/tick)+"/s",size==0?0:n/(double)size);
                                    }
                                }
                            }
                        }
                    }
                }
                ct.ThrowIfCancellationRequested();
                if(k=="hy" && temp!=null){
                    ComponentAsset asset;
                    using(var input=File.OpenRead(local))
                    using(var zip=new ZipArchive(input,ZipArchiveMode.Read))asset=Bundle.Read(zip,k).Index.asset;
                    if(!asset.Valid(root,ct))await asset.Fetch(temp,ct,progress);
                }
                ct.ThrowIfCancellationRequested();
                if(beforeWrite!=null)beforeWrite();
                try{Import(local,root,k,ct,x=>progress("安装"+Title(k),x));}
                finally{if(beforeWrite!=null)Busy=false;}
                return true;
            }finally{Bundle.Clean(temp);}
        }
    }
}
