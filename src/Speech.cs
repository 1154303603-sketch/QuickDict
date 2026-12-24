using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;

namespace QuickDict {
    // All cache access runs on the UI context. Audio lives only for this session.
    sealed class AudioCache {
        const int MaxItems=128, MaxBytes=8*1024*1024;
        readonly Dictionary<string,byte[]> data=new Dictionary<string,byte[]>();
        readonly LinkedList<string> order=new LinkedList<string>();
        int used;
        public static string Key(string text,bool online) {
            return (online?"xiaoxiao":"windows")+"/"+text;
        }
        public byte[] Get(string key) {
            byte[] audio;
            if (!data.TryGetValue(key,out audio)) return null;
            order.Remove(key);order.AddFirst(key);
            return audio;
        }
        public void Remove(string key) {
            byte[] previous;
            if (!data.TryGetValue(key,out previous)) return;
            used-=previous.Length;order.Remove(key);data.Remove(key);
        }
        public void Put(string key,byte[] audio) {
            if (audio==null || audio.Length==0 || audio.Length>MaxBytes) return;
            Remove(key);
            while (used+audio.Length>MaxBytes || data.Count>=MaxItems) Remove(order.Last.Value);
            data[key]=audio;used+=audio.Length;order.AddFirst(key);
        }
    }

    sealed class Speaker {
        public const string Busy="语音合成中";
        readonly AudioCache cache=new AudioCache();
        string pending;
        string playing;
        CancellationTokenSource current;
        SoundPlayer sound;
        MediaPlayer media;
        string temporary;

        public void Stop() {
            pending=null;playing=null;
            if (current!=null) {current.Cancel(); current.Dispose(); current=null;}
            if (sound!=null) {sound.Stop(); sound.Stream.Dispose(); sound.Dispose(); sound=null;}
            if (media!=null) {media.Close(); media=null;}
            if (temporary!=null) {
                try {File.Delete(temporary);} catch (IOException) {}
                temporary=null;
            }
        }
        public static byte[] Offline(string text) {
            using (var synth=new SpeechSynthesizer())
            using (var stream=new MemoryStream()) {
                var voice=synth.GetInstalledVoices().FirstOrDefault(v => v.Enabled &&
                    v.VoiceInfo.Culture.TwoLetterISOLanguageName=="en");
                if (voice==null) throw new InvalidOperationException();
                synth.SelectVoice(voice.VoiceInfo.Name);
                synth.SetOutputToWaveStream(stream);
                synth.Speak(text);
                synth.SetOutputToNull();
                return stream.ToArray();
            }
        }
        public static byte[] Online(string text,CancellationToken ct) {
            var folder=AppDomain.CurrentDomain.BaseDirectory;
            var info=new ProcessStartInfo(Path.Combine(folder,@"voice\python.exe"),"-B speak.py") {
                WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
            };
            using (var child=Process.Start(info))
            using (var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct))
            using (var audio=new MemoryStream()) {
                timeout.CancelAfter(11000);
                using (timeout.Token.Register(delegate {
                    try { if (!child.HasExited) child.Kill(); } catch (InvalidOperationException) {}
                })) {
                    child.BeginErrorReadLine();
                    byte[] data=Encoding.UTF8.GetBytes(text);
                    child.StandardInput.BaseStream.Write(data,0,data.Length);
                    child.StandardInput.Close();
                    child.StandardOutput.BaseStream.CopyTo(audio);
                    child.WaitForExit();
                    ct.ThrowIfCancellationRequested();
                    if (child.ExitCode!=0 || audio.Length<100) throw new IOException();
                    return audio.ToArray();
                }
            }
        }
        internal async Task<byte[]> Synthesize(string text,bool online,CancellationToken token,Action<string> status) {
            string key=AudioCache.Key(text,online);
            var cached=cache.Get(key);
            if(cached!=null) return cached;
            pending=key;
            status(Busy);
            try {
                byte[] bytes=await Task.Run(()=>online?Online(text,token):Offline(text),token);
                token.ThrowIfCancellationRequested();
                cache.Put(key,bytes);
                return bytes;
            } finally {
                if(!token.IsCancellationRequested) {pending=null;status("");}
            }
        }
        public void Say(Entry entry, Preferences prefs,Action<string> status) {
            SayText(entry.Word,prefs.Online && !Packs.Busy && Packs.Voice,status);
        }
        public async void SayText(string text,bool online,Action<string> status) {
            string key=AudioCache.Key(text,online);
            if (pending==key) return;
            if (playing==key && media!=null) {
                media.Position=TimeSpan.Zero;media.Play();return;
            }
            Stop();
            status("");
            current=new CancellationTokenSource();
            var token=current.Token;
            if (online) {
                try {
                    byte[] mp3=await Synthesize(text,true,token,status);
                    if (token.IsCancellationRequested) return;
                    temporary=Path.Combine(Path.GetTempPath(),"QuickDict-"+Guid.NewGuid().ToString("N")+".mp3");
                    File.WriteAllBytes(temporary,mp3);
                    media=new MediaPlayer();
                    media.MediaEnded += delegate { if(!token.IsCancellationRequested) media.Stop(); };
                    media.MediaFailed += delegate {
                        if (!token.IsCancellationRequested) {
                            playing=null;
                            cache.Remove(key);
                            status("在线播放失败，使用离线语音");
                            PlayLocal(text,token,status);
                        }
                    };
                    media.Open(new Uri(temporary)); media.Play();playing=key;
                    return;
                } catch (Exception) {
                    if(token.IsCancellationRequested) return;
                    status("Edge 语音暂不可用，使用离线语音");
                }
            }
            PlayLocal(text,token,status);
        }
        async void PlayLocal(string text,CancellationToken token,Action<string> status) {
            try {
                byte[] wave=await Synthesize(text,false,token,status);
                if (token.IsCancellationRequested) return;
                sound=new SoundPlayer(new MemoryStream(wave));
                sound.Play();
            } catch (Exception) {
                if (!token.IsCancellationRequested) status("请检查 Windows 英文语音和声音设备");
            }
        }
    }
}
