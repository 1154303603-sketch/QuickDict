using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows;
using QuickDict;

namespace QuickDict {
    sealed partial class Settings {
        internal void PreviewUpdate() {
            Updates=new UpdateService(prefs){Status="已是最新版本"};
            ShowStartup();
            Tests.Render((Border)Content,Width,Height,"update-general");
            ShowUpdates();Tests.Pump(380);
            Tests.Render((Border)Content,Width,Height,"update-current");
            Tests.Check(prefs.AutoUpdate && scroll.ScrollableHeight==0 && !IsVisible,"default update page");
            Updates.Status="正在下载 1.7.5";Updates.Downloading=Updates.Busy=true;
            Updates.Next="1.7.5";Updates.Notes="fixed some bugs";Updates.Percent=62;
            Updates.ProgressText="62%   81 KB / 131 KB   45 KB/s";
            refreshUpdate();
            Tests.Render((Border)Content,Width,Height,"update-progress");
            Tests.Check(scroll.ScrollableHeight==0 && scroll.ScrollableWidth==0,"progress fits");
            Close();
        }
    }
}
sealed class PackageTests : HttpMessageHandler {
    string zip;
    bool full;
    bool missingSignature;
    bool limited;
    string repository="renamed/QuickDict";
    int branchReads,legacyReads;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token) {
        if(request.RequestUri.Host=="api.github.com") {
            Tests.Check(request.RequestUri.PathAndQuery=="/repositories/1503099923/releases?per_page=30","stable repository id");
            if(limited) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            string tag="v"+Release.Version;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){
                Content=new StringContent("[{\"tag_name\":\""+tag+"\",\"html_url\":\"https://github.com/"+repository+"/releases/tag/"+tag+"\"}]")});
        }
        if(request.RequestUri.AbsolutePath.EndsWith("/releases/latest")) {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){
                RequestMessage=new HttpRequestMessage(HttpMethod.Get,"https://github.com/"+repository+"/releases/tag/v1.7.5.1-fix2")});
        }
        if(request.RequestUri.AbsolutePath.Contains("/manifest.")) {
            bool branch=request.RequestUri.Host=="raw.githubusercontent.com";
            string version=QuickDict.Release.Version;
            string name=request.RequestUri.Segments.Last();
            Tests.Check(request.RequestUri.AbsoluteUri==(branch?"https://raw.githubusercontent.com/"+repository+"/updates/"+version:
                "https://github.com/"+repository+"/releases/download/v"+version)+"/"+name,"metadata URL");
            if(branch) branchReads++; else legacyReads++;
            if(branch && missingSignature && name=="manifest.sig")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            byte[] content=File.ReadAllBytes("dist/"+name);
            if(branch && missingSignature) content[0]^=1;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(content)});
        }
        Tests.Check(request.RequestUri.AbsoluteUri=="https://github.com/"+repository+"/releases/download/v"+
            Release.Version+"/QuickDict-"+Release.Version+"-Windows-x64.zip","renamed ZIP URL");
        var r=request.Headers.Range.Ranges.Single();
        var stream=File.OpenRead(zip);
        var response=new HttpResponseMessage(full?HttpStatusCode.OK:HttpStatusCode.PartialContent);
        if(full) response.Content=new StreamContent(stream);
        else using(stream) {
            stream.Position=r.From.Value;
            var bytes=new BinaryReader(stream).ReadBytes((int)(r.To.Value-r.From.Value+1));
            response.Content=new ByteArrayContent(bytes);
            response.Content.Headers.ContentRange=new ContentRangeHeaderValue(r.From.Value,r.To.Value,stream.Length);
        }
        return Task.FromResult(response);
    }
    internal static void Run() {
        string[] order={"1.7.5","1.7.5-fix1","1.7.5-fix2","1.7.5-fix10","1.7.5.1","1.7.5.1-fix1","1.7.5.2","1.7.5.10","1.7.6"};
        for(int i=0;i<order.Length;i++)
            for(int j=0;j<order.Length;j++)
                Tests.Check(ReleaseNumber.IsUpgrade(order[i],order[j])==(i>j),"version order "+order[i]+" / "+order[j]);
        Tests.Check(!ReleaseNumber.IsUpgrade("1.7.5.0","1.7.5"),"no reinstall for zero revision");
        foreach(string invalid in new[]{"1.7.5-fix0","1.7.5-fix","1.7.5-fix-1","1.7.5-fix2147483648","1.7.5.1.2","1.7.5-beta","../1.7.5"}) {
            ReleaseNumber unused;
            Tests.Check(!ReleaseNumber.TryParse(invalid,out unused),"reject "+invalid);
        }
        var chosen=UpdateService.SelectRelease(new[]{
            new UpdateService.Latest{tag_name="v1.7.5-fix10"},
            new UpdateService.Latest{tag_name="v1.7.6",draft=true},
            new UpdateService.Latest{tag_name="v1.8",prerelease=true},
            new UpdateService.Latest{tag_name="v1.7.5.1-fix1"},
            new UpdateService.Latest{tag_name="v1.7.5.1"}});
        Tests.Check(chosen.tag_name=="v1.7.5.1-fix1","highest stable version wins");
        using(var http=new HttpClient(new PackageTests{limited=true})) {
            var latest=UpdateService.LatestRelease(http);
            Tests.Check(latest.Repository=="renamed/QuickDict" && latest.tag_name=="v1.7.5.1-fix2","rate limited after rename");
        }
        var prefs=new QuickDict.Preferences();
        int notifications=0;
        var service=new QuickDict.UpdateService(prefs,()=>true,()=>new HttpClient(new PackageTests()));
        service.Notify=message=>notifications++;
        Tests.Check(service.ShouldDownload("1.7.5") && notifications==0,"silent automatic mode");
        prefs.AutoUpdate=false;service.Toggle();
        Tests.Check(!service.ShouldDownload("1.7.5") && !service.ShouldDownload("1.7.5") && notifications==1,
            "only remind once per version");
        Tests.Check(!service.ShouldDownload("1.9") && notifications==2,"remind again on version change");
        service.Check(false);
        for(int i=0;i<200 && service.Busy;i++) Tests.Pump(10);
        Tests.Check(service.Status=="已是最新版本",service.Status);
        string dir="dist/";
        var data=File.ReadAllBytes(dir+"manifest.json");
        var sig=File.ReadAllBytes(dir+"manifest.sig");
        var m=QuickDict.UpdatePackage.Parse(data,sig,QuickDict.Release.Version);
        foreach(bool missing in new[]{false,true}) {
            var source=new PackageTests{missingSignature=missing};
            using(var http=new HttpClient(source)) {
                var latest=UpdateService.LatestRelease(http);
                m.Repository=latest.Repository;
                var pair=QuickDict.UpdateService.Metadata(http,m.version,m.Repository);
                Tests.Check(source.branchReads==2 && source.legacyReads==(missing?2:0) &&
                    QuickDict.UpdatePackage.Parse(pair.Item1,pair.Item2,m.version).hash==m.hash,"signed metadata pair");
            }
        }
        sig[0]^=1;
        try {QuickDict.UpdatePackage.Parse(data,sig,m.version);throw new Exception("bad signature accepted");}
        catch(InvalidDataException){}
        foreach(var p in new[]{"../file","assets/../../evil","voice/a:bad","bin.exe","assets/CON","voice/..\\x"})
            Tests.Check(!QuickDict.UpdatePackage.ValidPath(p),"path traversal");
        Tests.Check(!QuickDict.UpdateService.Newer("v"+m.version) && QuickDict.UpdateService.Newer("v999.10"),"version order");
        Tests.Check(m.Changes(AppDomain.CurrentDomain.BaseDirectory).Count==0,"local hashes");
        var tmp=Path.GetFullPath(".cache/test-"+Guid.NewGuid().ToString("N"));
        var root=Path.Combine(tmp,"install");
        var stage=Path.Combine(tmp,"stage");
        Directory.CreateDirectory(root);
        string file=Path.Combine(root,"QuickDict.exe");
        File.WriteAllText(file,"old");
        var changes=m.files.Where(f=>f.path=="QuickDict.exe" || f.path=="README.md").ToList();
        var handler=new PackageTests {zip=Path.Combine(dir,"QuickDict-"+m.version+"-Windows-x64.zip")};
        using(var http=new HttpClient(handler)) {
            foreach(bool full in new[]{false,true}) {
                handler.full=full;
                long size=0;
                m.Fetch(http,changes,Path.Combine(stage,"new"),(n,total)=>size=n);
                Tests.Check(size==(full?m.length:changes.Sum(f=>f.packed)),"transfer size");
                Console.WriteLine("Full="+full+" bytes="+size);
                try {
                    QuickDict.UpdateInstall.Replace(root,stage,changes,delegate{throw new TimeoutException();});
                    throw new Exception("expected simulated failure");
                } catch(TimeoutException){}
                Tests.Check(File.ReadAllText(file)=="old" && !File.Exists(Path.Combine(root,"README.md")),"rollback");
                Directory.Delete(stage,true);
            }
            using(var cancel=new CancellationTokenSource()){
                try{
                    m.Fetch(http,changes,Path.Combine(stage,"new"),(n,total)=>cancel.Cancel(),cancel.Token);
                    throw new Exception("ignored update cancellation");
                }catch(OperationCanceledException) {Tests.Check(cancel.IsCancellationRequested,"explicit cancellation");}
                Tests.Check(File.ReadAllText(file)=="old","cancel keeps running files");
                Directory.Delete(stage,true);
            }
            handler.full=false;
            m.Fetch(http,changes,Path.Combine(stage,"new"),(n,total)=>{});
            QuickDict.UpdateInstall.Replace(root,stage,changes,delegate{});
            Tests.Check(QuickDict.UpdatePackage.Digest(file)==changes.Single(f=>f.path=="QuickDict.exe").hash,"install");
        }
        Directory.Delete(tmp,true);
        new QuickDict.Settings(new QuickDict.Preferences(),delegate{},delegate{}).PreviewUpdate();
        Console.WriteLine("PACKAGE PASS");
    }
}
