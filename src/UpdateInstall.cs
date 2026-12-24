using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;

namespace QuickDict {
    static class UpdateInstall {
        internal static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
        internal static string Stage(string id) {
            return Path.Combine(Root,".qd-"+Guid.ParseExact(id,"N").ToString("N"));
        }
        static Process Launch(string file,string args) {
            return Process.Start(new ProcessStartInfo(file,args) {
                WorkingDirectory=Path.GetDirectoryName(file),UseShellExecute=false,CreateNoWindow=true
            });
        }
        internal static void Start(string id,string version) {
            var helper=Path.Combine(Stage(id),"install.exe");
            File.Copy(Path.Combine(Root,"QuickDict.exe"),helper);
            Launch(helper,"--apply "+Process.GetCurrentProcess().Id+" "+version);
        }
        internal static void CheckParents(string root,string relative) {
            var path=root;
            foreach(var part in relative.Split('/')) {
                path=Path.Combine(path,part);
                if((Directory.Exists(path)||File.Exists(path)) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("更新路径含有重定向");
            }
        }
        internal static void Replace(string root,string stage,List<UpdateFile> changes,Action confirm) {
            var rollback=new Stack<Action>();
            try {
                foreach(var f in changes.OrderBy(f=>f.path=="QuickDict.exe")) {
                    CheckParents(root,f.path);
                    var file=Path.Combine(root,f.path);
                    var src=Path.Combine(stage,"new",f.path);
                    var bak=Path.Combine(stage,"old",f.path);
                    if(UpdatePackage.Digest(src)!=f.hash) throw new InvalidDataException("更新文件校验失败");
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    if(File.Exists(file)) {
                        Directory.CreateDirectory(Path.GetDirectoryName(bak));
                        File.Replace(src,file,bak);
                        rollback.Push(()=>File.Replace(bak,file,null));
                    } else {
                        File.Move(src,file);
                        rollback.Push(()=>File.Delete(file));
                    }
                }
                confirm();
            } catch {
                var errors=new List<Exception>();
                while(rollback.Count!=0) {
                    try {rollback.Pop()();} catch(Exception e){errors.Add(e);}
                }
                if(errors.Count>0) throw new AggregateException(errors);
                throw;
            }
        }
        internal static void Apply(string pid,string version) {
            var stage=new DirectoryInfo(Root);
            Guid guid;
            if(!stage.Name.StartsWith(".qd-") || !Guid.TryParseExact(stage.Name.Substring(4),"N",out guid)) return;
            var root=stage.Parent.FullName;
            var exe=Path.Combine(root,"QuickDict.exe");
            if(UpdatePackage.Digest(exe)!=UpdatePackage.Digest(Path.Combine(Root,"install.exe"))) return;
            try {
                using(var old=Process.GetProcessById(int.Parse(pid)))
                    if(!old.WaitForExit(30000)) return;
            } catch(ArgumentException) { }
            try {
                var m=UpdatePackage.Parse(File.ReadAllBytes(Path.Combine(Root,"manifest.json")),
                    File.ReadAllBytes(Path.Combine(Root,"manifest.sig")),version,File.Exists(Path.Combine(Root,"offline"))?"base":null);
                if(!ReleaseNumber.IsUpgrade(version,Release.Version)) throw new InvalidDataException();
                var changes=m.Changes(root);
                if(File.Exists(Path.Combine(root,"assets/installed/base.json")) && m.files.All(f=>Packs.Owns("base",f.path)))
                    Bundle.AddReceipt(Root,changes,"base",File.ReadAllBytes(Path.Combine(Root,"manifest.json")),
                        File.ReadAllBytes(Path.Combine(Root,"manifest.sig")));
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\QuickDict-"+guid.ToString("N"))) {
                    Replace(root,Root,changes,delegate {
                        using(var next=Launch(exe,"--updated "+guid.ToString("N"))) {
                            for(int i=0;i<120;i++) {
                                if(ready.WaitOne(250)) return;
                                if(next.HasExited) throw new IOException();
                            }
                            if(!next.HasExited) {next.Kill();next.WaitForExit(5000);}
                            throw new TimeoutException();
                        }
                    });
                }
            } catch(AggregateException) {
                // Preserve backups for manual recovery if the filesystem also refused rollback.
                if(File.Exists(exe)) Launch(exe,"--update-failed");
            } catch {Launch(exe,"--update-failed");}
        }
        internal static bool Confirm(string id) {
            Guid guid;
            if(!Guid.TryParseExact(id,"N",out guid)) return false;
            try {
                using(var e=EventWaitHandle.OpenExisting(@"Local\QuickDict-"+id)) e.Set();
            } catch(WaitHandleCannotBeOpenedException){return false;}
            System.Threading.Tasks.Task.Run(delegate {
                Thread.Sleep(2500);
                try {Directory.Delete(Stage(id),true);} catch(IOException) {} catch(UnauthorizedAccessException) {}
            });
            return true;
        }
    }
}
