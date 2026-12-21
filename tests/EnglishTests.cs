using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QuickDict {
    sealed partial class Floating {
        void CheckHiddenSelection() {
            using(var window=new System.Windows.Forms.Form {ShowInTaskbar=false})
            using(var box=new System.Windows.Forms.TextBox {Multiline=true,Text="first apple last"}) {
                window.Controls.Add(box);
                var host=window.Handle;
                var child=box.Handle;
                box.Select(6,5);
                var read=System.Threading.Tasks.Task.Run(()=>SelectionReader.Read(child,false));
                for(int i=0;i<100 && !read.IsCompleted;i++) Tests.Pump(30);
                Tests.Check(!window.Visible && read.IsCompleted && read.Result=="apple","hidden control selection");
                // Simulate a touch that clears the source selection before release.
                pressSelection=read;pressSource=GetForegroundWindow();pressStarted=Environment.TickCount;
                box.Select(0,0);
                Tests.Check(box.SelectionLength==0 && !expanded,"selection cleared before touch up");
                pointerDown=true;EndPointer(true);Tests.Pump(520);
                Tests.Check(!IsVisible && expanded && input.Text=="apple" && pressSelection==null &&
                    (ReadWindowStyle(handle,ExtendedStyle)&NoActivate)==0,"tap reuses original selection, editor can focus");
                CheckImported("apple");
                input.SelectedText="tru";Tests.Pump(250);
                Tests.Check(input.Text=="tru" && choices.Count>0 && choices[0].Word=="true","type to replace");
                Fold();Tests.Pump(360);
                Tests.Check((ReadWindowStyle(handle,ExtendedStyle)&NoActivate)!=0,"fold restores nonactivating style");
                pressSelection=read;pressSource=GetForegroundWindow();pointerDown=true;EndPointer(false);
                Tests.Check(!expanded && pressSelection==null && pressSource==IntPtr.Zero,"cancel discards selection");
                Console.WriteLine("Hidden UI Automation selection PASS");
            }
        }
        void CheckImported(string expected) {
            Tests.Check(input.Text==expected && input.SelectionStart==0 && input.SelectionLength==expected.Length &&
                choices.Count==0 && listTarget==0 && !live && translating==null && aiJob==null && armedText==null,
                "selected text is highlighted and idle: "+expected);
        }
        public void CheckEnglish() {
            string folder=AppDomain.CurrentDomain.BaseDirectory;
            foreach(var weight in new[]{FontWeights.Normal,FontWeights.SemiBold}) {
                var face=new Typeface(UI.Font,FontStyles.Normal,weight,FontStretches.Normal);
                GlyphTypeface glyphs;
                Tests.Check(face.TryGetGlyphTypeface(out glyphs) && glyphs.FontUri.LocalPath.StartsWith(
                    Path.Combine(folder,"assets","MiSans-"),StringComparison.OrdinalIgnoreCase),"portable font "+weight);
                Console.WriteLine("font "+weight+" "+glyphs.FontUri);
                if(weight==FontWeights.Normal) foreach(char ch in "əɜːˈˌʊɪʃɡðθŋ") {
                    ushort id;
                    Tests.Check(glyphs.CharacterToGlyphMap.TryGetValue(ch,out id) && id!=0 &&
                        glyphs.GetGlyphOutline(id,16,16).Bounds.Width>0,"IPA glyph "+ch);
                }
            }
            using(var lex=new Lexicon(Path.Combine(folder,"assets","words.qd"))) {
                var examples=new StackPanel {Background=UI.Paper};
                foreach(string item in new[]{"about əˈbaʊt","computer kəmˈpjuːtə","teacher ˈtiːtʃə",
                        "banana bəˈnɑːnə","world wɜːld","students ˈstjuːdənts","words wɜːdz","air eə"}) {
                    string[] pair=item.Split(' ');
                    var entry=lex.Lookup(pair[0],true,false)[0];
                    var detail=Definition(entry);
                    var ipa=(TextBlock)detail.Children[1];
                    Tests.Check(ipa.Text=="/"+pair[1]+"/" && ipa.TextTrimming==TextTrimming.None &&
                        ipa.TextWrapping==TextWrapping.Wrap,"IPA "+item+" actual "+ipa.Text);
                    detail.Children.Remove(ipa);
                    ipa.Text=entry.Word+"   "+ipa.Text;
                    examples.Children.Add(ipa);
                }
                Tests.Check(Phonetics.Display(new Entry {Word="unknown-form"})=="","missing phonetics");
                Tests.Check(Phonetics.Normalize("əˈbaʊt")=="əˈbaʊt","preserve IPA");
                Tests.Render(examples,270,310,"ipa-check");
                using(var second=new Lexicon(Path.Combine(folder,"assets","words.qd"))) {
                    Tests.Check(second.Count==lex.Count && lex.Find("苹果",true).Count>0 &&
                        second.Find("苹果",true).Count>0,"dictionary allows simultaneous readers");
                }
                foreach(string word in new[]{"aple","recieve","teh","helo","mispell","adress","tru","apple","went","children","studied","running","better","gone","mice","were"}) {
                    var entries=lex.Lookup(word,false,true);
                    Console.WriteLine(word+" -> "+String.Join(", ",entries.Select(e=>e.Word+(e.Correction?"*":"")+" "+e.Form)));
                }
                foreach(var pair in new[]{"aple apple","recieve receive","adress address","teh the"}) {
                    var parts=pair.Split(' ');
                    var fixes=lex.Lookup(parts[0],false,true);
                    Tests.Check(fixes.Any(e=>e.Word==parts[1] && e.Correction),"correction "+pair);
                    Tests.Check(!lex.Lookup(parts[0],false,false).Any(e=>e.Correction),"correction disabled");
                }
                foreach(var pair in new[]{"went go","children child","running run","mice mouse","better good","studied study","were be"}) {
                    var parts=pair.Split(' ');
                    var result=lex.Lookup(parts[0],true,false).First();
                    Tests.Check(result.Root!=null && result.Root.Word==parts[1] && result.Variants.Contains(parts[0]),"root "+pair);
                }
                Tests.Check(lex.Lookup("tru",false,true).First().Word=="true" && lex.Lookup("aple",false,true).First().Word=="apple","ranking");
            }
            Tests.Check(SelectionReader.Clean(" apple ")=="apple" && SelectionReader.Clean(new string('a',513))==null &&
                SelectionReader.Clean("  \r\n")==null,"selection length");
            prefs.ShowOrb=false;
            PrepareOrb();CheckHiddenSelection();SummonText("went");Tests.Pump(390);
            var bar=fixedBar;
            bar.CheckImported("went");
            bar.TestKey(Key.Enter);Tests.Pump(350);
            Tests.Check(!bar.IsVisible && bar.input.Text=="went" && HasAction((UIElement)bar.listScroll.Content,"查看原形 go"),"selected word");
            Tests.Render(bar.stage,bar.Width,bar.Height,"went");
            bar.Fold();SummonText(null);bar.input.Text="aple";Tests.Pump(350);
            Tests.Check(bar.input.Text=="aple" && bar.choices.First().Word=="apple","typing preserves source");
            Tests.Render(bar.stage,bar.Width,bar.Height,"aple");
            bar.TestKey(Key.Tab);Tests.Check(bar.input.Text=="apple","accept correction");
            bar.Fold();SummonText("Where is the library?");Tests.Pump(360);
            bar.CheckImported("Where is the library?");
            bar.Click(bar.search);bar.WaitForText("Where is the library?");
            Tests.Check(bar.live && !bar.showingAi && !bar.IsVisible,"sentence stays offline");
            bar.Fold();
            prefs.ShowOrb=true;
            bool handled=false;
            Tests.Check(OrbActivation(handle,0x24b,IntPtr.Zero,IntPtr.Zero,ref handled).ToInt32()==3 && handled,
                "touch down preserves focus");
            SummonText("children",true);Tests.Pump(610);
            CheckImported("children");
            Click(search);Tests.Pump(340);
            Tests.Check(!IsVisible && input.Text=="children" && !live && HasAction((UIElement)listScroll.Content,"查看原形 child"),"orb selected word");
            Fold();Tests.Pump(350);prefs.SelectionLookup=false;ApplyPreferences();
            Tests.Check((ReadWindowStyle(handle,ExtendedStyle)&NoActivate)==0,"switch releases passive mode");
            SummonText("apple",true);Tests.Pump(480);
            Tests.Check(expanded && input.Text=="" && !bar.expanded,"disabled orb ignores selection");
            Fold();Tests.Pump(350);Cleanup();Close();
            Console.WriteLine("ENGLISH PASS");
        }
    }
}
