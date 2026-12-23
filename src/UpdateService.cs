using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Web.Script.Serialization;
using System.Collections.Generic;

namespace QuickDict {
    sealed class UpdateService {
        internal sealed class Latest {
            public string html_url {get;set;}
            internal string Repository;
            public string tag_name {get;set;}
            public string body {get;set;}
            public bool draft {get;set;}
            public bool prerelease {get;set;}
        }
        readonly Preferences prefs;
        readonly DispatcherTimer timer=new DispatcherTimer();
        internal event Action Changed=delegate{};
        internal Action<string> Notify=delegate{};
        readonly Func<bool> save;
        readonly Func<HttpClient> client;
        internal Func<bool> Idle=()=>false,InstallBlocked=()=>false,CanRestart=()=>false;
        System.Threading.CancellationTokenSource download;
        internal object Transfer {get{return download;}}
        internal bool Cancelling {get{return download!=null && download.IsCancellationRequested;}}
        internal void CancelDownload(){
            if(!Downloading || download==null || Cancelling)return;
            download.Cancel();Status="正在取消下载…";Changed();
        }
        internal void InstallNow(){
            if(!Ready || Busy)return;
            if(InstallBlocked()){Status="等待组件任务完成";Changed();return;}
            if(!CanRestart()){Status="请先收起查词与翻译窗口";Changed();return;}
            LaunchInstaller();
        }
        void LaunchInstaller(){
            if(!Ready || Busy || InstallBlocked())return;
            try {UpdateInstall.Start(staged,Next);timer.Stop();Shutdown();}
            catch(Exception ex) {Fail(ex);}
        }
        internal Action Shutdown=delegate{};
        internal string Status="尚未检查更新",Notes="",Next="",ProgressText="";
        internal bool Busy,Downloading;
        internal double Percent;
        internal long Bytes;
        internal bool Ready {get{return staged!=null;}}
        string staged;
        bool manual;
        internal bool WillInstall {get{return manual || (!offline && prefs.AutoUpdate);}}
        DateTime due=DateTime.UtcNow.AddSeconds(30);
        internal UpdateService(Preferences p,Func<bool> persist=null,Func<HttpClient> createClient=null) {
            prefs=p;
            save=persist??p.Save;
            client=createClient??(()=>new HttpClient(new HttpClientHandler {
                SslProtocols=System.Security.Authentication.SslProtocols.Tls12
            }));
        }
        internal bool ShouldDownload(string version) {
            if(WillInstall) return true;
            if(prefs.Notified!=version) {
                Notify("发现新版本 "+version+"，点击查看更新");
                prefs.Notified=version;save();
            }
            return false;
        }
        internal void Start() {
            timer.Interval=TimeSpan.FromSeconds(2);
            timer.Tick+=delegate {
                if(Busy) return;
                if(Ready) {
                    if(WillInstall && Idle()) LaunchInstaller();
                } else if(due<=DateTime.UtcNow) Check(false);
            };
            timer.Start();
        }
        internal void Stop(){timer.Stop();if(download!=null)download.Cancel();}
        internal void Toggle() {
            if(!save()) {Status="自动更新设置保存失败";prefs.AutoUpdate=!prefs.AutoUpdate;}
            else if(Ready && !offline) Status=WillInstall?"下载完成，等待空闲后安装":"下载完成，等待手动安装";
            else if(prefs.AutoUpdate && !Ready && !Busy) Check(false);
            Changed();
        }
        void Fail(Exception ex) {
            staged=null;
            Status="更新失败 · "+ex.GetBaseException().Message;
            due=DateTime.UtcNow.AddMinutes(30);
            Changed();
        }
        static byte[] Get(HttpClient http,string url) {
            using(var response=http.GetAsync(url).GetAwaiter().GetResult()) {
                if(response.StatusCode==System.Net.HttpStatusCode.NotFound)
                    throw new FileNotFoundException("GitHub 上找不到正式版本或更新清单");
                response.EnsureSuccessStatusCode();
                return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            }
        }
        internal static Tuple<byte[],byte[]> Metadata(HttpClient http,string version,string repository) {
            var url="https://raw.githubusercontent.com/"+repository+"/updates/"+version+"/manifest.";
            try {
                return Tuple.Create(Get(http,url+"json"),Get(http,url+"sig"));
            } catch(Exception ex) {
                if(!(ex is FileNotFoundException || ex is HttpRequestException || ex is TaskCanceledException)) throw;
                // Never mix a branch manifest with a Release signature. Verification
                // happens outside the fallback so invalid signatures fail closed.
                var legacy="https://github.com/"+repository+"/releases/download/v"+version+"/manifest.";
                try {return Tuple.Create(Get(http,legacy+"json"),Get(http,legacy+"sig"));}
                catch(FileNotFoundException) {throw new IOException("无法读取 updates 分支的更新清单或签名",ex);}
            }
        }
        internal static Latest SelectRelease(IEnumerable<Latest> releases) {
            Latest best=null;
            ReleaseNumber highest=default(ReleaseNumber);
            foreach(var item in releases) {
                ReleaseNumber number;
                if(item==null || item.draft || item.prerelease || String.IsNullOrEmpty(item.tag_name) ||
                   item.tag_name[0]!='v' || !ReleaseNumber.TryParse(item.tag_name.Substring(1),out number)) continue;
                if(best==null || number.CompareTo(highest)>0) {
                    best=item;
                    highest=number;
                }
            }
            return best;
        }
        internal static Latest LatestRelease(HttpClient http) {
            // The repository ID survives account and repository renames.
            const string api="https://api.github.com/repositories/1503099923/releases?per_page=30";
            Latest latest=null;
            try {
                using(var result=http.GetAsync(api).GetAwaiter().GetResult()) {
                    if(result.IsSuccessStatusCode) {
                        var list=new JavaScriptSerializer().Deserialize<Latest[]>(result.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                        if(list!=null) latest=SelectRelease(list);
                    }
                }
            } catch(HttpRequestException) { }
              catch(TaskCanceledException) { }
            if(latest==null) {
                string fallback="https://github.com/"+UpdatePackage.FallbackRepo+"/releases/latest";
                using(var response=http.GetAsync(fallback,HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()) {
                    response.EnsureSuccessStatusCode();
                    latest=new Latest {html_url=response.RequestMessage.RequestUri.AbsoluteUri};
                }
            }
            // Only use the owner/name from a canonical GitHub release URL.
            // A redirect must never supply the download host or bypass signature checks.
            var match=System.Text.RegularExpressions.Regex.Match(latest.html_url??"",
                @"\Ahttps://github\.com/([a-zA-Z0-9-]+/[a-zA-Z0-9_][a-zA-Z0-9_.-]*)/releases/tag/(v[0-9.]+(?:-fix[0-9]+)?)\z");
            if(!match.Success || (latest.tag_name!=null && latest.tag_name!=match.Groups[2].Value))
                throw new InvalidDataException("无法确认 GitHub 发布地址或版本标签");
            latest.Repository=match.Groups[1].Value;
            latest.tag_name=match.Groups[2].Value;
            return latest;
        }
        internal static bool Newer(string tag) {
            if(String.IsNullOrEmpty(tag) || tag[0]!='v') throw new InvalidDataException("版本标签格式错误");
            return ReleaseNumber.IsUpgrade(tag.Substring(1),Release.Version);
        }
        HttpClient checking;
        string pendingImport;
        internal bool CanImport {get{return !Ready && (!Busy || (checking!=null && !Downloading));}}
        internal async void Import(string file) {
            if(!CanImport)return;
            if(Busy){pendingImport=file;checking.Dispose();return;}
            Busy=true;Next=Notes=ProgressText="";Status="验证离线包…";Changed();
            string temp=null;
            try {
                string id=Guid.NewGuid().ToString("N");
                await Task.Run(()=>{
                    using(var input=File.OpenRead(file))
                    using(var zip=new System.IO.Compression.ZipArchive(input,System.IO.Compression.ZipArchiveMode.Read)) {
                        var b=Bundle.Read(zip,"base");
                        if(!ReleaseNumber.IsUpgrade(b.Index.version,Release.Version))throw new InvalidDataException("请选择比当前版本更新的便携包");
                        temp=UpdateInstall.Stage(id);Directory.CreateDirectory(temp);
                        var diff=b.Extract(zip,temp,UpdateInstall.Root,System.Threading.CancellationToken.None,x=>{});
                        if(!diff.Any(f=>f.path=="QuickDict.exe"))throw new InvalidDataException("主程序未更新");
                        File.WriteAllBytes(Path.Combine(temp,"manifest.json"),b.Data);
                        File.WriteAllBytes(Path.Combine(temp,"manifest.sig"),b.Signature);
                        File.WriteAllText(Path.Combine(temp,"offline"),"base");
                        Next=b.Index.version;
                    }
                });
                staged=id;temp=null;manual=false;offline=true;
                Status="已验证离线包 "+Next+"，请确认安装";
            }catch(Exception ex){Fail(ex);}
            finally{Bundle.Clean(temp);Busy=false;Changed();}
        }
        bool offline;
        internal async void Check(bool install) {
            if(Busy) return;
            if(Ready) {manual=true;Status="等待空闲后安装";Changed();return;}
            Busy=true;manual=install;Status="正在检查更新…";
            ProgressText=Next=Notes="";Bytes=0;Percent=0;Changed();
            due=DateTime.UtcNow.AddHours(6);
            string temp=null;
            try {
                using(var http=client()) {
                    checking=http;
                    http.Timeout=TimeSpan.FromSeconds(45);
                    http.MaxResponseContentBufferSize=2097152;
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("QuickDict/"+Release.Version);
                    var latest=await Task.Run(()=>LatestRelease(http));
                    if(latest==null || latest.draft || latest.prerelease) throw new InvalidDataException("没有正式版本");
                    if(!Newer(latest.tag_name)) {Status="已是最新版本";return;}
                    var version=latest.tag_name.Substring(1);
                    var pair=await Task.Run(()=>Metadata(http,version,latest.Repository));
                    byte[] data=pair.Item1,sig=pair.Item2;
                    var m=UpdatePackage.Parse(data,sig,version);
                    m.Repository=latest.Repository;
                    var changes=await Task.Run(()=>m.Changes(UpdateInstall.Root));
                    if(!changes.Any(f=>f.path=="QuickDict.exe")) throw new InvalidDataException("版本与程序不匹配");
                    Next=version;Notes=latest.body??"";
                    Bytes=changes.Count>24?m.length:changes.Sum(f=>f.packed);
                    Status="发现新版本 "+version;
                    if(pendingImport!=null || !ShouldDownload(version)) return;
                    string id=Guid.NewGuid().ToString("N");
                    temp=UpdateInstall.Stage(id);
                    Directory.CreateDirectory(temp);
                    File.WriteAllBytes(Path.Combine(temp,"manifest.json"),data);
                    File.WriteAllBytes(Path.Combine(temp,"manifest.sig"),sig);
                    download=new System.Threading.CancellationTokenSource();
                    var token=download.Token;
                    Downloading=true;Status="正在下载 "+version;Changed();
                    var watch=Stopwatch.StartNew();
                    var ui=Dispatcher.CurrentDispatcher;
                    long last=0;
                    await Task.Run(()=>m.Fetch(http,changes,Path.Combine(temp,"new"),(done,total)=>{
                        if(watch.ElapsedMilliseconds-last<160 && done!=total) return;
                        last=watch.ElapsedMilliseconds;
                        var speed=Size((long)(done/Math.Max(.01,watch.Elapsed.TotalSeconds)));
                        ui.Invoke(new Action(delegate {
                            Percent=100.0*done/total;
                            ProgressText=Percent.ToString("0")+"%   "+Size(done)+" / "+Size(total)+"   "+speed+"/s";
                            Changed();
                        }));
                    },token));
                    token.ThrowIfCancellationRequested();
                    staged=id;temp=null;
                    Status=WillInstall?"下载完成，等待空闲后安装":"下载完成，等待手动安装";
                }
            } catch(Exception ex) {
                if(Cancelling){
                    Status="已取消下载";ProgressText="";Percent=0;manual=false;
                }else Fail(ex);
            }
            finally {
                if(download!=null){download.Dispose();download=null;}
                if(temp!=null) try {Directory.Delete(temp,true);} catch(IOException){} catch(UnauthorizedAccessException){}
                checking=null;
                Downloading=Busy=false;Changed();
                if(pendingImport!=null) {
                    string path=pendingImport;pendingImport=null;
                    Import(path);
                }
            }
        }
        internal static string Size(long n) {
            return n<1048576?(n/1024.0).ToString("0.#")+" KB":(n/1048576.0).ToString("0.#")+" MB";
        }
    }
}
