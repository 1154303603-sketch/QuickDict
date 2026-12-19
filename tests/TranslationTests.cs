using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QuickDict {
    sealed partial class Floating {
        void TestKey(Key key) {
            var e=new KeyEventArgs(Keyboard.PrimaryDevice,System.Windows.Interop.HwndSource.FromHwnd(handle),
                Environment.TickCount,key) {RoutedEvent=Keyboard.PreviewKeyDownEvent};
            HandleKey(e,ModifierKeys.None);
        }
        void WaitForText(string text) {
            var clock=Stopwatch.StartNew();
            while((translator==null || translator.Cached(text)==null) && clock.ElapsedMilliseconds<12000)
                Tests.Pump(25);
            Tests.Check(translator!=null && translator.Cached(text)!=null,"no result for "+text);
            Console.WriteLine(text+" -> "+translator.Cached(text)+" ("+clock.ElapsedMilliseconds+"ms)");
        }
        void Click(Button button) {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        bool HasAction(DependencyObject element,string label) {
            return Tests.FindButton(element,label)!=null;
        }
        public void CheckTranslation() {
            foreach(var phrase in new[]{"true","apple","take care of","look forward to","good morning",
                "do homework","have to","go to school","a lot of","New York","苹果","非常开心",
                "下雨天用来挡雨的东西","非常喜欢","不开心","形容一个人特别开心","1234",""}) {
                Tests.Check(Sentence.Direction(phrase)==null,"word or clue: "+phrase);
            }
            foreach(var s in new[]{"How are you today?","I love you","I am happy","Where is the library?",
                "Please open the window","The sky is blue","How do I get there?"})
                Tests.Check(Sentence.Direction(s)=="en_zh","English sentence: "+s);
            foreach(var s in new[]{"我今天很开心","我爱你","你好吗？","明天会下雨吗","今天天气很好。"})
                Tests.Check(Sentence.Direction(s)=="zh_en","Chinese sentence: "+s);
            PrepareOrb();
            OpenBar();Tests.Pump(500);
            input.Text="tru";Tests.Pump(300);
            Tests.Check(choices.Count>0 && choices[0].Word=="true","word predictions");
            TestKey(Key.Enter);
            Tests.Pump(300);
            Tests.Check(translator==null && input.Text=="tru" && HasAction((UIElement)listScroll.Content,"复制单词"),
                "word Enter preserves input while showing the exact abbreviation");
            input.Text="take care of";TestKey(Key.Enter);Tests.Pump(240);
            Tests.Check(translator==null && !live,"phrase Enter stays local dictionary");
            input.Text="ice cream";Click(search);Tests.Pump(220);
            Tests.Check(translator==null && input.Text=="ice cream","matching phrase search");
            input.Text="xzzzzz";Tests.Pump(120);
            Tests.Check(!live && !Overflows(input.Text),"short unknown waits for submit");
            Tests.Check(!Overflows("iiiiiiiiiiiiii") && Overflows("WWWWWWWWWWWWWW"),"width, not character count");
            Tests.Check(HasAction(controls,"复制输入内容") && HasAction(controls,"清空输入"),"input actions");
            input.Text="small robots";Tests.Pump(280);
            Tests.Check(translator==null && !live,"unmatched phrase waits");
            Tests.Render(stage,Width,Height,"short-phrase");
            Click(clearInput);Tests.Pump(200);
            Tests.Check(input.Text=="" && listTarget==0 && actions.Visibility==Visibility.Collapsed,"clear word");
            input.Text="How are you today?";
            Tests.Pump(250);
            Tests.Check(translator==null && listTarget==0 && choices.Count==0,"no automatic translation");
            TestKey(Key.ImeProcessed);
            Tests.Check(translator==null,"IME does not translate");
            input.Text="apple";
            composing=true;TestKey(Key.Enter);TestKey(Key.Enter);
            Tests.Check(!live,"no force during IME composition");
            composing=false;SubmitEnter(ModifierKeys.Control);
            WaitForText("apple");
            Tests.Check(live && !showingAi && firstSearch==null,"Ctrl Enter overrides dictionary");
            Click(returnButton);Tests.Pump(300);
            Tests.Check(prefs.DoubleEnter,"default double Enter enabled");
            prefs.DoubleEnter=false;
            input.Text="apple";TestKey(Key.Enter);TestKey(Key.Enter);Tests.Pump(270);
            Tests.Check(!live && firstSearch==null && input.Text=="apple","disabled Enter stays in dictionary");
            SubmitEnter(ModifierKeys.Control);
            Tests.Check(live && !showingAi,"Ctrl Enter independent of toggle");
            Click(returnButton);Tests.Pump(300);
            input.Text="apple";Click(search);Click(search);Tests.Pump(270);
            Tests.Check(live && !showingAi,"magnifier independent of toggle");
            Click(returnButton);Tests.Pump(300);
            prefs.DoubleEnter=true;
            input.Text="apple";
            Tests.Check(prefs.DoublePressMs==400,"default double press interval");
            prefs.DoublePressMs=200;
            TestKey(Key.Enter);Tests.Pump(270);TestKey(Key.Enter);Tests.Pump(250);
            Tests.Check(!live && translating==null,"slow presses keep dictionary");
            prefs.DoublePressMs=1000;
            TestKey(Key.Enter);WaitForText("apple");
            Tests.Check(live && !showingAi && input.Text=="apple","longer interval allows same presses");
            Click(returnButton);Tests.Pump(300);
            input.Text="苹果";TestKey(Key.Enter);
            var lookupTime=Stopwatch.StartNew();
            while(!HasAction((UIElement)listScroll.Content,"朗读 apple") && lookupTime.ElapsedMilliseconds<900)
                Tests.Pump(15);
            Tests.Check(input.Text=="苹果" && !live && HasAction((UIElement)listScroll.Content,"朗读 apple"),"single Enter reverse lookup");
            TestKey(Key.Enter);WaitForText("苹果");
            Tests.Check(live && input.Text=="苹果","double Enter restores source");
            Click(returnButton);Tests.Pump(300);
            input.Text="apple";TestKey(Key.Enter);input.Text="book";TestKey(Key.Enter);Tests.Pump(240);
            Tests.Check(!live && input.Text=="book","different inputs do not combine");
            input.Text="apple";Click(search);TestKey(Key.Enter);Tests.Pump(240);
            Tests.Check(!live,"tap and key do not combine");
            prefs.DoublePressMs=400;
            input.Text="本地磁盘";TestKey(Key.Enter);Tests.Pump(680);
            Tests.Check(!live && input.Text=="本地磁盘" && listTarget>0,"delayed double Enter keeps Chinese clue");
            TestKey(Key.Enter);Tests.Pump(100);TestKey(Key.Enter);WaitForText("本地磁盘");
            Tests.Check(live && input.Text=="本地磁盘" && offlineText=="本地磁盘","force translation after lookup");
            Click(returnButton);Tests.Pump(300);
            input.Text="苹果";TestKey(Key.Enter);Tests.Pump(480);SubmitEnter(ModifierKeys.Control);
            Tests.Check(live && input.Text=="苹果","Ctrl Enter after lookup uses Chinese clue");
            Click(returnButton);Tests.Pump(300);
            input.Text="苹果";lookupTime.Restart();
            while(buttons.Count==0 && lookupTime.ElapsedMilliseconds<1600) Tests.Pump(20);
            Tests.Check(buttons.Count>0,"reverse lookup candidates ready");
            Click(buttons[0]);
            Tests.Check(input.Text=="apple","explicit click accepts English word");
            input.Text="ice cream";TestKey(Key.Enter);TestKey(Key.Enter);WaitForText("ice cream");
            Tests.Check(live && !showingAi && !queuedAi,"rapid Enter overrides dictionary");
            Click(returnButton);Tests.Pump(300);
            input.Text="今天是星期五。";TestKey(Key.Enter);TestKey(Key.Enter);
            Tests.Check(live && !queuedAi && aiJob==null,"double Enter does not send to AI");
            WaitForText(input.Text);
            Click(returnButton);Tests.Pump(300);
            input.Text="苹果";Tests.Pump(450);Click(search);Tests.Pump(160);
            Tests.Check(!live && input.Text=="苹果","single tap reverse lookup");
            Click(search);WaitForText("苹果");
            Tests.Check(live && !showingAi && input.Text=="苹果","double tap restores original clue");
            Click(returnButton);Tests.Pump(300);
            input.Text="ice cream";Click(search);Click(search);WaitForText("ice cream");
            Tests.Pump(300);
            Tests.Check(live && !showingAi && listTarget==0 && offlineText=="ice cream","double tap beats async lookup");
            Click(returnButton);Tests.Pump(300);
            foreach(var text in new[]{"How are you today?","我今天很开心","Where is the library?","明天会下雨吗？","small robots","blue elephant"}) {
                input.Text=text;
                Tests.Check(!live,"short text stays compact: "+text);
                if(text=="How are you today?" || text=="small robots") Click(search);
                else TestKey(Key.Enter);
                for(int i=0;i<50 && translating==null;i++) Tests.Pump(10);
                var request=translating;
                TestKey(Key.Enter);
                Tests.Check(request!=null && request==translating,"single active translation");
                WaitForText(text);
                string result=translator.Cached(text);
                Tests.Check(!String.IsNullOrWhiteSpace(result) && text!=result,"real translation");
                if(text.StartsWith("Where")) Tests.Check(result.Contains("图书馆"),"library");
                if(text.StartsWith("明天")) Tests.Check(result.ToLowerInvariant().Contains("rain"),"rain");
                var translated=(live?output.Content:listScroll.Content) as StackPanel;
                Tests.Check(live && listTarget==0 && choices.Count==0 && input.Text==text && translated!=null,
                    "original sentence preserved");
                bool enSource=Sentence.Language(text)=="en_zh";
                Tests.Check(HasAction(heading,"朗读原文") && (readInput.Visibility==Visibility.Visible)==enSource &&
                    HasAction(translated,"朗读译文")==!enSource && !HasAction(translated,"AI") &&
                    !HasAction(translated,"本地") && HasAction(translated,"重试"),"local-only touch controls");
                TestKey(Key.Enter);
                Tests.Check(translating==null,"cache hit completes immediately");
                Tests.Pump(240);
                Tests.Render(stage,Width,Height,Sentence.Language(text)=="en_zh"?"translated-zh":"translated-en");
                Tests.Check(listScroll.ScrollableWidth==0,"no horizontal overflow");
                if(live) {Click(returnButton);Tests.Pump(300);}
            }
            foreach(string sample in new[]{"small robots","我今天很开心","How are you today?"}) {
                foreach(bool click in new[]{true,false}) {
                    input.Text=sample;
                    if(click) Click(search);else TestKey(Key.Enter);
                    Tests.Pump(420);
                    Tests.Check(live && output.Content is StackPanel && listTarget==0 &&
                        offlineText==sample && !showingAi,"same sheet from either action: "+sample);
                    Click(returnButton);Tests.Pump(265);
                }
            }
            input.Text="Can you help me?";TestKey(Key.Enter);
            input.Text="tru";Tests.Pump(650);
            Tests.Check(!live && translating==null && choices.Count>0 && choices[0].Word=="true","edit cancels pending lookup");
            Tests.Check(copyInput.Visibility==Visibility.Collapsed,"lookup input copy hidden");
            string original="I am going to visit the library after school today.";
            foreach(bool up in new[]{false,true}) {
                center=new Point(up?1100:100,up?695:115);
                SetExpansion(Placement.For(new Rect(0,0,1200,800),center));
                ArrangeBar();DrawFrame(1);
                UI.Theme(up?2:1);
                composing=true;
                input.Text=original;
                Tests.Pump(245);
                Tests.Check(!live && translating==null,"no live mode during composition");
                composing=false;
                Edited();
                Tests.Pump(350);
                Tests.Check(!live && translating==null && listTarget==0,"long input waits for Enter");
                TestKey(Key.Enter);
                input.CaretIndex=12;
                Tests.Pump(125);
                Tests.Render(stage,Width,Height,"editor-mid-"+up);
                Tests.Check(SheetProgress>0 && SheetProgress<1 && live,"vertical morph");
                WaitForText(original);
                Tests.Pump(350);
                Tests.Render(stage,Width,Height,"editor-"+up);
                var face=capsule.Face.Value;
                double y=Canvas.GetTop(capsule)+face.Y;
                Tests.Check(Math.Abs((up?y+face.Height:y)-(up?barY+Bar:barY))<.1,"growth direction");
                Tests.Check(input.CaretIndex==12 && input.Text==original && live && SheetProgress==1 &&
                    output.Content is StackPanel && !IsVisible && output.ScrollableWidth==0,"live without interrupted input");
                Tests.Check(HasAction(heading,"朗读原文") && !HasAction(output.Content as UIElement,"朗读译文") &&
                    HasAction(output.Content as UIElement,"复制译文") && heading.IsHitTestVisible && output.IsEnabled,
                    "live actions");
                Tests.Check(readInput.Clip is EllipseGeometry && copyInput.Visibility==Visibility.Visible,
                    "round voice button and live copy visible");
                input.Select(24,7);input.SelectedText=up?"station":"museum";
                string edited=input.Text;
                int caret=input.CaretIndex;
                Tests.Pump(330);
                Tests.Check(translating==null && translator.Cached(edited)==null,"no automatic retranslation");
                Tests.Check(HasAction((UIElement)output.Content,"翻译") && !HasAction((UIElement)output.Content,"AI"),
                    "manual translation available without AI");
                Click((Button)((Grid)output.Content).Children[1]);WaitForText(edited);
                Tests.Check(input.CaretIndex==caret && live,"keep selection after word edit");
                input.Text="the train";Tests.Pump(40);input.Text="airport";
                TestKey(Key.Enter);WaitForText("airport");
                Tests.Check(translator.Cached("the train")==null && live,"coalesced edits");
                input.Text="今天的天气很好。\r\n我们一起去图书馆吧。";
                TestKey(Key.Enter);WaitForText(input.Text.Trim());
                Tests.Pump(200);
                Tests.Render(stage,Width,Height,"editor-chinese-"+up);
                Tests.Check(output.IsEnabled && output.Content is StackPanel && input.Text.Contains("\n"),"direction switch");
                input.Text=new string('w',460);
                Tests.Render(stage,Width,Height,"editor-scroll");
                Tests.Check(input.LineCount>5 && input.ExtentHeight>input.ViewportHeight &&
                    input.ExtentWidth<=input.ViewportWidth+1,"long text wraps and scrolls vertically");
                Click(clearInput);
                Tests.Check(input.Text=="" && output.Content==null && live && translating==null,"clear in editor");
                input.Text="Is the station nearby?";Tests.Pump(270);
                Click(returnButton);Tests.Pump(350);
                Tests.Render(stage,Width,Height,"return-"+up);
                Tests.Check(!live && input.Text=="" && input.TextWrapping==TextWrapping.NoWrap &&
                    SheetProgress==0 && translating==null && listTarget==0 && output.Content==null,"return to empty lookup");
                original="I am going to visit the library after school tomorrow.";
            }
            input.Text="This request will be interrupted.";TestKey(Key.Enter);
            Fold();Tests.Pump(400);
            Tests.Check(translating==null && !expanded && !IsVisible && listTarget==0,"fold cancels");
            // Inputs with no dictionary entry, including numbers, translate on
            // Enter and on the magnifier rather than showing "not found".
            OpenBar();Tests.Pump(500);
            input.Text="1313313";Tests.Pump(300);
            Tests.Check(!live && listTarget==0 && choices.Count==0,"numeric waits for Enter");
            TestKey(Key.Enter);WaitForText("1313313");Tests.Pump(300);
            Tests.Check(live && translator.Cached("1313313")!=null,"numeric Enter translates");
            Click(returnButton);Tests.Pump(350);
            input.Text="12345";Tests.Pump(250);
            Click(search);WaitForText("12345");Tests.Pump(300);
            Tests.Check(live && translator.Cached("12345")!=null,"numeric search translates");
            Click(returnButton);Tests.Pump(350);
            // Esc in the translation editor clears and returns to lookup; only
            // the compact lookup bar folds back to the orb.
            OpenBar();Tests.Pump(500);
            input.Text=original;TestKey(Key.Enter);WaitForText(original);Tests.Pump(300);
            Tests.Check(live && expanded,"live editor before Esc");
            TestKey(Key.Escape);Tests.Pump(450);
            Tests.Check(expanded && !live && input.Text=="" && input.TextWrapping==TextWrapping.NoWrap &&
                SheetProgress==0 && translating==null && output.Content==null && listTarget==0 && !moving &&
                returnButton.Clip is EllipseGeometry,"Esc clears and returns to lookup");
            TestKey(Key.Escape);Tests.Pump(450);
            Tests.Check(!expanded && !moving && input.Text=="" && controls.Visibility==Visibility.Collapsed,
                "Esc in compact lookup folds");
            Cleanup();Close();
            Console.WriteLine("TRANSLATION PASS");
        }
    }
}
