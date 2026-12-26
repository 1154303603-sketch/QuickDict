using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace QuickDict {
    // Owned by the UI dispatcher and shared by both lookup surfaces.
    sealed class OfflineWorker {
        Process child;
        readonly DispatcherTimer idle=new DispatcherTimer();
        readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
        bool warm;
        int revision;
        public OfflineWorker(int idleIndex){
            SetIdle(idleIndex);
            idle.Tick+=delegate{Stop();};
        }
        void SetIdle(int index){idle.Interval=TimeSpan.FromSeconds(new[]{30,120,600}[index]);}
        public void Configure(Preferences prefs){
            SetIdle(prefs.HyIdle);
            bool preload=prefs.HyPreload && prefs.PreferHy;
            if(!Packs.Hy || (warm && !preload && gate.CurrentCount!=0))Stop();
            if(preload && !warm && !Packs.Busy)Preload();
            warm=preload;
        }
        async void Preload(){
            try{await Run(null,CancellationToken.None);}catch(Exception){ /* A real request retries startup. */ }
        }
        public void Stop(){
            ++revision;
            idle.Stop();
            var p=child;child=null;
            if(p==null)return;
            try{if(!p.HasExited){p.Kill();p.WaitForExit(500);}}
            catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            finally{p.Dispose();}
        }
        public Task<string> Translate(string text,string direction,CancellationToken token){
            return Run((direction=="en_zh"?"Z:":"E:")+text,token);
        }
        async Task<string> Run(string prompt,CancellationToken token){
            await gate.WaitAsync(token);
            int epoch=revision;
            try{
                token.ThrowIfCancellationRequested();
                if(Packs.Busy || !Packs.Hy)throw new OperationCanceledException();
                idle.Stop();
                if(child!=null && child.HasExited){child.Dispose();child=null;}
                using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(120)))
                using(var cancel=CancellationTokenSource.CreateLinkedTokenSource(token,timeout.Token)){
                    bool fresh=child==null;
                    if(fresh){
                        string dir=Path.Combine(Packs.Root,"hy");
                        child=Process.Start(new ProcessStartInfo(Path.Combine(dir,"worker.exe")){
                            WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
                            RedirectStandardInput=true,RedirectStandardOutput=true
                        });
                    }
                    var current=child;
                    using(cancel.Token.Register(()=>{try{current.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}})){
                        if(fresh && await current.StandardOutput.ReadLineAsync()!="ready")throw new IOException();
                        if(prompt==null)return null;
                        await current.StandardInput.WriteLineAsync(BitConverter.ToString(Encoding.UTF8.GetBytes(prompt)).Replace("-",""));
                        var line=await current.StandardOutput.ReadLineAsync();
                        if(timeout.IsCancellationRequested)throw new TimeoutException();
                        token.ThrowIfCancellationRequested();
                        if(String.IsNullOrEmpty(line) || line.Length%2!=0 || line.Length>131072)throw new InvalidDataException();
                        var bytes=new byte[line.Length/2];
                        for(int i=0;i<bytes.Length;i++)bytes[i]=Convert.ToByte(line.Substring(i*2,2),16);
                        return new UTF8Encoding(false,true).GetString(bytes).Trim();
                    }
                }
            }catch{if(epoch==revision)Stop();throw;}
            finally{if(child!=null)idle.Start();gate.Release();}
        }
    }
}
