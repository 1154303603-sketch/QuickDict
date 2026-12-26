using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace QuickDict {
    static class Sentence {
        static readonly Regex Han=new Regex(@"[\u3400-\u9fff]");
        static readonly Regex Word=new Regex(@"[a-z]+(?:['’\-][a-z]+)*",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex Clause=new Regex(
            @"\b(am|is|are|was|were|has|does|did|will|would|should|could|must|might|shall|can't|cannot|don't|doesn't|didn't|won't|isn't|aren't|wasn't|haven't)\b|"+
            @"^(i|we|you|he|she|it|they|please|let's)\b|"+
            @"\b(can|do|have|had)\s+(i|we|you|he|she|it|they|the)\b|"+
            @"\b(i'm|you're|he's|she's|it's|we're|they're|i've|i'll|that's|what's|there's)\b");
        static readonly Regex ChineseClause=new Regex(
            @"^(我(?!的)|你(?!的)|他(?!的)|她(?!的)|它(?!的)|大家|请|能否|能不能|可以|为什么|怎么|如何|今天|明天|昨天|现在)|"+
            @"(是|正在|已经|应该|有没有|因为|如果|但是|所以|还是|能不能)|[吗呢吧了]$");
        static readonly Regex Clue=new Regex(@"(的东西|的感觉|的样子|的人|的意思|的英文单词|的英文|用英语怎么说|英文怎么说)$|^(形容|表示|一个人|我想表达)");
        public static string Language(string text) {
            int han=Han.Matches(text).Count;
            return han>0 && han>=Word.Matches(text).Count ? "zh_en" : "en_zh";
        }
        public static bool HasTarget(string text,bool chinese) {
            return chinese?Han.IsMatch(text):Word.IsMatch(text);
        }

        // A null direction leaves dictionary words, phrases and reverse clues alone.
        public static string Direction(string text) {
            if(text.Length<2 || text.Contains("://") || text.Contains("@")) return null;
            int han=Han.Matches(text).Count;
            int words=Word.Matches(text).Count;
            bool stop=Regex.IsMatch(text,@"[.!?。！？][’”""')）]*$");
            if(han>0 && han>=words) {
                if(!stop && Clue.IsMatch(text)) return null;
                if((stop && han>=2) || (han>=3 && ChineseClause.IsMatch(text)) ||
                    (han>=6 && text.IndexOfAny(new[]{'，','；',','})>=0) || han>=12)
                    return "zh_en";
                return null;
            }
            if(words<2) return null;
            string lower=text.ToLowerInvariant().Replace('’','\'');
            if(stop || Clause.IsMatch(lower) || words>=6 ||
                (words>=3 && Regex.IsMatch(lower,@"^(tell|give|help|show|why|where|who)\b|\s(like|love|want|need|go|went|say|said|think|know|live|work|see|saw|plays|runs|goes|makes|has|have|had|can|[a-z]{3,}ed)\b")))
                return "en_zh";
            return null;
        }
    }

    sealed class TranslationCache {
        readonly Dictionary<string,string> cache=new Dictionary<string,string>();
        readonly Queue<string> order=new Queue<string>();
        public string Get(string text) {
            string result;
            return cache.TryGetValue(text,out result)?result:null;
        }
        public void Put(string key,string value) {
            if(!cache.ContainsKey(key)) {
                if(cache.Count>=48) cache.Remove(order.Dequeue());
                order.Enqueue(key);
            }
            cache[key]=value;
        }
    }
    sealed class LocalTranslator {
        readonly TranslationCache cache;
        public LocalTranslator(TranslationCache results) {cache=results;}
        public string Cached(string text) {return cache.Get(text);}
        readonly SemaphoreSlim gate=new SemaphoreSlim(1);
        Process worker;
        string language;
        public void Release() {
            var child=Interlocked.Exchange(ref worker,null);
            if(child==null) return;
            try {if(!child.HasExited) child.Kill();}
            catch(InvalidOperationException) {}
            catch(System.ComponentModel.Win32Exception) {}
            child.Dispose();
        }
        public async Task<string> Translate(string text,string direction,CancellationToken token,bool retry) {
            token.ThrowIfCancellationRequested();
            var hit=Cached(text);
            if(!retry && hit!=null) return hit;
            await gate.WaitAsync(token);
            string result;
            try {
                token.ThrowIfCancellationRequested();
                if(worker!=null && (worker.HasExited || language!=direction)) Release();
                if(worker==null) {
                    worker=await Task.Run(()=>Start(direction),token);
                    language=direction;
                    token.ThrowIfCancellationRequested();
                }
                var child=worker;
                using(var timeout=new CancellationTokenSource(30000))
                using(timeout.Token.Register(delegate {
                    try {if(!child.HasExited) child.Kill();}
                    catch(InvalidOperationException) {}
                    catch(System.ComponentModel.Win32Exception) {}
                })) {
                    result=await Task.Run(()=>Exchange(child,text));
                    if(timeout.IsCancellationRequested) throw new TimeoutException();
                    if(String.IsNullOrWhiteSpace(result)) throw new InvalidDataException();
                }
            } catch {
                Release();
                throw;
            } finally {
                gate.Release();
            }
            token.ThrowIfCancellationRequested();
            // Some unknown tokens become a Latin guess followed only by a
            // language label. Cache a miss so toggling engines won't run it again.
            if(direction=="en_zh" && Regex.IsMatch(text,@"^[a-zA-Z]+$") &&
                Regex.IsMatch(result,@"^[a-zA-Z .'-]+[（(]\s*(?:英语|英文)\s*[)）][.。]?$"))
                result=String.Empty;
            cache.Put(text,result);
            return result;
        }
        static string Exchange(Process child,string text) {
            // Base64 frames keep multiple lines and Unicode independent of the host code page.
            child.StandardInput.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));
            child.StandardInput.Flush();
            string reply=child.StandardOutput.ReadLine();
            return reply==null?null:Encoding.UTF8.GetString(Convert.FromBase64String(reply)).Trim();
        }
        static Process Start(string direction) {
            if(direction!="en_zh" && direction!="zh_en") throw new ArgumentException();
            var folder=AppDomain.CurrentDomain.BaseDirectory;
            var python=Path.Combine(folder,@"voice\python.exe");
            if(!File.Exists(python) || !File.Exists(Path.Combine(folder,"translate.py")) ||
                !File.Exists(Path.Combine(folder,"translation","translate-"+direction+"-1_9","model","model.bin")))
                throw new FileNotFoundException();
            var info=new ProcessStartInfo(python,"-I -B translate.py "+direction+" --stream") {
                WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=Encoding.UTF8
            };
            var child=Process.Start(info);
            child.BeginErrorReadLine();
            return child;
        }
    }

    sealed partial class Floating {
        internal void StopWorkers() {
            if(captureCancel!=null)captureCancel.Cancel();
            if(fixedBar!=null)fixedBar.StopWorkers();
            CancelTranslation();prefs.StopOptional();speaker.Stop();
            if(translator!=null)translator.Release();
            if(live) {ResetAi();output.Content=ManualActions();}
        }
        LocalTranslator translator;
        CancellationTokenSource translating;
        void CancelTranslation() {
            if(translating==null) return;
            translating.Cancel();
            translating=null;
        }
        void Submit(bool enter=true) {
            if(composing || !expanded || aiJob!=null) return;
            string text=input.Text.Trim();
            if(text.Length==0) {input.Focus();return;}
            if(!live && selection>=0 && selection<choices.Count) {Detail(choices[selection]);return;}
            if(live && enter && translating==null && (offlineText==text || showingAi)) {
                if(prefs.AiEnabled && Packs.Offline) SelectTranslation(!showingAi,false);
                return;
            }
            if(armedText==text) {
                // A second key can arrive before the offline dictionary scan completes.
                if(enter && prefs.AiEnabled) queuedAi=true;
                return;
            }
            armedText=text;
            queuedAi=false;
            if(translating!=null) return;
            if(live) RunLive();else Query(true);
        }
        bool showingAi;
        bool? temporaryHy;
        bool UsingHy {get{return Packs.Hy && ((temporaryHy??prefs.PreferHy) || !Packs.Local);}}
        bool BothOffline {get{return Packs.Local && Packs.Hy;}}
        Button OfflineMenu(){
            var picker=UI.ActionIcon("M6 9 L12 15 L18 9",delegate{},"临时选择离线引擎",15);
            picker.Width=32;
            picker.ToolTip=UsingHy?"Hy 1.5":"OPUS-MT";
            picker.Click+=delegate{
                var menu=new ContextMenu {PlacementTarget=picker,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,
                    Background=UI.Paper,Foreground=UI.Ink,BorderBrush=UI.Line,FontFamily=picker.FontFamily};
                foreach(bool use in new[]{false,true}){
                    bool requested=use;
                    var item=new MenuItem{Header=use?"Hy 1.5":"OPUS-MT",IsChecked=UsingHy==use,Height=42,MinWidth=140};
                    item.Click+=delegate{
                        if(!live || !expanded || !BothOffline)return;
                        if(!showingAi && UsingHy==requested && offlineText==input.Text.Trim())return;
                        temporaryHy=requested;offlineText=null;
                        SelectTranslation(false,false);
                    };
                    menu.Items.Add(item);
                }
                menu.IsOpen=true;
            };
            return picker;
        }
        void SelectTranslation(bool ai,bool retry) {
            if(ai?!prefs.AiEnabled:!Packs.Offline) return;
            firstSearch=null;
            string text=input.Text.Trim();
            if(composing || !expanded || !live || text.Length==0 || translating!=null) return;
            if(aiJob!=null) {
                if(ai) return;
                CancelAi();
                Status("");
            }
            if(!retry && ai==showingAi && (ai || offlineText==text)) return;
            CancelAi();
            speaker.Stop();Status("");
            armedText=text;queuedAi=false;
            if(ai) RequestAi(text,retry);
            else TranslateSentence(text,Sentence.Language(text),retry);
        }
        Border EngineChoice(bool? selected,bool slide) {
            var grid=UI.Columns(52,52);
            if(selected.HasValue) {
                var mark=UI.Box(UI.Paper,10,null,true);
                mark.Margin=new Thickness(1,2,1,2);
                UI.Add(grid,mark,selected.Value?1:0);
                if(slide) {
                    var move=new System.Windows.Media.TranslateTransform();
                    mark.RenderTransform=move;
                    UI.Animate(move,System.Windows.Media.TranslateTransform.XProperty,selected.Value?-52:52,0,185);
                }
            }
            for(int i=0;i<2;i++) {
                bool ai=i==1;
                var label=UI.Text(ai?"在线":"离线",14,selected==ai?UI.Ink:UI.Muted,selected==ai);
                label.HorizontalAlignment=HorizontalAlignment.Center;
                var b=UI.Button(label,()=>SelectTranslation(ai,false),label.Text,40);
                if(!ai && !Packs.Offline) {b.IsEnabled=false;b.Opacity=.38;}
                b.MouseEnter+=delegate {b.Background=System.Windows.Media.Brushes.Transparent;};
                UI.Add(grid,b,i);
            }
            var box=UI.Box(UI.Base,12,grid);
            box.Padding=new Thickness(2,0,2,0);
            box.VerticalAlignment=VerticalAlignment.Center;
            return box;
        }
        UIElement ManualActions() {
            if(!Packs.Offline && !prefs.AiEnabled) {
                var note=UI.Text("离线翻译引擎未启用。请在「设置 → 翻译 → 离线翻译引擎」中选择引擎，或配置在线翻译。",15,UI.Muted);
                note.TextWrapping=TextWrapping.Wrap;note.TextTrimming=TextTrimming.None;note.Margin=new Thickness(14,6,14,8);
                return note;
            }
            if(!prefs.AiEnabled) {
                var local=UI.Columns(-1,80,BothOffline?36:0);
                local.Margin=new Thickness(14,2,12,0);
                UI.Add(local,UI.Text("按回车或点按翻译",14,UI.Muted));
                var caption=UI.Text("翻译",14,UI.Ink,true);
                caption.HorizontalAlignment=HorizontalAlignment.Center;
                UI.Add(local,UI.Button(caption,()=>SelectTranslation(false,false),"翻译",40,UI.Base),1);
                if(BothOffline)UI.Add(local,OfflineMenu(),2);
                return local;
            }
            var line=UI.Columns(-1,108,BothOffline?36:12);
            line.Margin=new Thickness(14,2,0,0);
            UI.Add(line,UI.Text("选择翻译方式，或按回车",14,UI.Muted));
            UI.Add(line,EngineChoice(null,false),1);
            if(BothOffline)UI.Add(line,OfflineMenu(),2);
            return line;
        }
        async void TranslateSentence(string text,string direction,bool retry=false) {
            if(Packs.Busy){armedText=null;Status("组件正在维护");return;}
            if(!Packs.Offline) {armedText=null;queuedAi=false;ShowTranslation(ManualActions());return;}
            int id=++generation;
            speaker.Stop();Status("");
            choices.Clear();buttons.Clear();selection=-1;
            bool hy=UsingHy;
            if(!hy && translator==null)translator=new LocalTranslator(prefs.LocalResults);
            string cached=hy?prefs.HyResults.Get(text):translator.Cached(text);
            if(retry) Status("正在重新翻译…");
            else if(cached==null) ShowTranslation(Message(hy?"正在使用 Hy 1.5 翻译…":"正在离线翻译…"));
            using(var job=new CancellationTokenSource()) {
                translating=job;
                try {
                    string result;
                    if(hy){
                        result=!retry && cached!=null?cached:await prefs.Hy.Translate(text,direction,job.Token);
                        if(!job.IsCancellationRequested)prefs.HyResults.Put(text,result);
                    }else result=await translator.Translate(text,direction,job.Token,retry);
                    if(!job.IsCancellationRequested && id==generation && expanded && !closed) {
                        offlineText=text;
                        Status("");
                        ShowTranslation(Translated(result,direction=="en_zh"));
                        if(prefs.AiEnabled && queuedAi && armedText==text) {queuedAi=false;RequestAi(text);}
                    }
                } catch(Exception ex) {
                    if(!job.IsCancellationRequested && id==generation && expanded && !closed) {
                        armedText=null;queuedAi=false;
                        string error=ex is FileNotFoundException?"请在组件管理中修复离线翻译":
                            ex is TimeoutException?"翻译超时，请尝试较短的句子":"离线翻译失败，请检查翻译组件";
                        if(retry && offlineText==text) Status(error);
                        else {showingAi=false;ShowTranslation(ManualActions());Status(error);}
                    }
                } finally {
                    if(translating==job) translating=null;
                }
            }
        }
        UIElement Translated(string result,bool chinese,bool ai=false) {
            var block=new StackPanel {Margin=new Thickness(14,0,4,8)};
            bool missing=result.Length==0;
            // Only English text is read aloud: source is English when the
            // result is Chinese; result is English when the source is Chinese.
            bool readResult=!chinese && !missing;
            bool slide=showingAi!=ai;
            showingAi=ai;
            var widths=new List<double>{-1,prefs.AiEnabled?108:0,BothOffline?32:0,44};
            if(readResult) widths.Add(44);
            widths.Add(44);
            var line=UI.Columns(widths.ToArray());
            string caption=chinese?"英语 → 中文":"中文 → 英语";
            if(BothOffline && prefs.AiEnabled && prefs.LookupWidth<430)caption=chinese?"英 → 中":"中 → 英";
            UI.Add(line,UI.Text(caption,14,UI.Muted));
            if(BothOffline)UI.Add(line,OfflineMenu(),2);
            if(prefs.AiEnabled) UI.Add(line,EngineChoice(ai,slide),1);
            UI.Add(line,UI.ActionIcon("M20 10 A8 8 0 1 0 19.2 16 M20 4 V10 H14",
                ()=>SelectTranslation(ai,true),"重试",19),3);
            Action read=()=>speaker.SayText(result,false,Status);
            int col=4;
            if(readResult) UI.Add(line,UI.ActionIcon(UI.Sound,read,"朗读译文",19),col++);
            if(!missing) UI.Add(line,UI.ActionIcon(CopyIcon,()=>CopyText(result,"译文"),"复制译文",19),col++);
            block.Children.Add(line);
            var body=missing?UI.Text("未识别出词义，请检查拼写。",16,UI.Muted):UI.Text(result,18);
            body.Margin=new Thickness(0,0,12,0);
            body.TextWrapping=TextWrapping.Wrap;
            body.TextTrimming=TextTrimming.None;
            body.LineHeight=28;
            block.Children.Add(body);
            if(ai) aiStreamBody=body;
            return block;
        }
    }
}
