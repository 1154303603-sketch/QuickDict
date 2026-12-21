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
        sealed class Latest {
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
        internal Func<bool> Idle=()=>false;
        internal Action Shutdown=delegate{};
        internal string Status="尚未检查更新",Notes="",Next="",ProgressText="";
        internal bool Busy,Downloading;
        internal double Percent;
        internal long Bytes;
        internal bool Ready {get{return staged!=null;}}
        string staged;
        bool manual;
        internal bool WillInstall {get{return manual || prefs.AutoUpdate;}}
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
                    if(WillInstall && Idle()) {
                        try {UpdateInstall.Start(staged,Next);timer.Stop();Shutdown();}
                        catch(Exception ex) {Fail(ex);}
                    }
                } else if(due<=DateTime.UtcNow) Check(false);
            };
            timer.Start();
        }
        internal void Stop(){timer.Stop();}
        internal void Toggle() {
            if(!save()) {Status="自动更新设置保存失败";prefs.AutoUpdate=!prefs.AutoUpdate;}
            else if(Ready) Status=WillInstall?"下载完成，等待空闲后安装":"下载完成，等待手动安装";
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
        internal static Tuple<byte[],byte[]> Metadata(HttpClient http,string version) {
            var url="https://raw.githubusercontent.com/"+UpdatePackage.Repo+"/updates/"+version+"/manifest.";
            try {
                return Tuple.Create(Get(http,url+"json"),Get(http,url+"sig"));
            } catch(Exception ex) {
                if(!(ex is FileNotFoundException || ex is HttpRequestException || ex is TaskCanceledException)) throw;
                // Never mix a branch manifest with a Release signature. Verification
                // happens outside the fallback so invalid signatures fail closed.
                var legacy="https://github.com/"+UpdatePackage.Repo+"/releases/download/v"+version+"/manifest.";
                try {return Tuple.Create(Get(http,legacy+"json"),Get(http,legacy+"sig"));}
                catch(FileNotFoundException) {throw new IOException("无法读取 updates 分支的更新清单或签名",ex);}
            }
        }
        static Latest LatestRelease(HttpClient http) {
            var api="https://api.github.com/repos/"+UpdatePackage.Repo+"/releases/latest";
            using(var result=http.GetAsync(api).GetAwaiter().GetResult()) {
                if((int)result.StatusCode!=403 && (int)result.StatusCode!=429) {
                    result.EnsureSuccessStatusCode();
                    return new JavaScriptSerializer().Deserialize<Latest>(result.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                }
            }
            // The public latest-release redirect also works without an API quota.
            string releases="https://github.com/"+UpdatePackage.Repo+"/releases/";
            using(var response=http.GetAsync(releases+"latest",HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()) {
                response.EnsureSuccessStatusCode();
                var location=response.RequestMessage.RequestUri.AbsoluteUri;
                if(!location.StartsWith(releases+"tag/",StringComparison.OrdinalIgnoreCase))
                    throw new IOException("暂时无法确认 GitHub 最新版本，请稍后重试");
                return new Latest {tag_name=location.Substring(releases.Length+4)};
            }
        }
        internal static bool Newer(string tag) {
            Version v;
            if(String.IsNullOrEmpty(tag) || !System.Text.RegularExpressions.Regex.IsMatch(tag,@"^v\d+\.\d+(\.\d+)?$") ||
               !Version.TryParse(tag.Substring(1),out v)) throw new InvalidDataException("版本标签格式错误");
            var current=new Version(Release.Version);
            return new Version(v.Major,v.Minor,Math.Max(0,v.Build))>
                new Version(current.Major,current.Minor,Math.Max(0,current.Build));
        }
        internal async void Check(bool install) {
            if(Busy) return;
            if(Ready) {manual=true;Status="等待空闲后安装";Changed();return;}
            Busy=true;manual=install;Status="正在检查更新…";
            ProgressText=Next=Notes="";Bytes=0;Percent=0;Changed();
            due=DateTime.UtcNow.AddHours(6);
            string temp=null;
            try {
                using(var http=client()) {
                    http.Timeout=TimeSpan.FromSeconds(45);
                    http.MaxResponseContentBufferSize=2097152;
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("QuickDict/"+Release.Version);
                    var latest=await Task.Run(()=>LatestRelease(http));
                    if(latest==null || latest.draft || latest.prerelease) throw new InvalidDataException("没有正式版本");
                    if(!Newer(latest.tag_name)) {Status="已是最新版本";return;}
                    var version=latest.tag_name.Substring(1);
                    var pair=await Task.Run(()=>Metadata(http,version));
                    byte[] data=pair.Item1,sig=pair.Item2;
                    var m=UpdatePackage.Parse(data,sig,version);
                    var changes=await Task.Run(()=>m.Changes(UpdateInstall.Root));
                    if(!changes.Any(f=>f.path=="QuickDict.exe")) throw new InvalidDataException("版本与程序不匹配");
                    Next=version;Notes=latest.body??"";
                    Bytes=changes.Count>24?m.length:changes.Sum(f=>f.packed);
                    Status="发现新版本 "+version;
                    if(!ShouldDownload(version)) return;
                    string id=Guid.NewGuid().ToString("N");
                    temp=UpdateInstall.Stage(id);
                    Directory.CreateDirectory(temp);
                    File.WriteAllBytes(Path.Combine(temp,"manifest.json"),data);
                    File.WriteAllBytes(Path.Combine(temp,"manifest.sig"),sig);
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
                    }));
                    staged=id;temp=null;
                    Status=WillInstall?"下载完成，等待空闲后安装":"下载完成，等待手动安装";
                }
            } catch(Exception ex) {Fail(ex);}
            finally {
                if(temp!=null) try {Directory.Delete(temp,true);} catch(IOException){} catch(UnauthorizedAccessException){}
                Downloading=Busy=false;Changed();
            }
        }
        internal static string Size(long n) {
            return n<1048576?(n/1024.0).ToString("0.#")+" KB":(n/1048576.0).ToString("0.#")+" MB";
        }
    }
}
