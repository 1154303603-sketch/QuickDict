using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QuickDict {
    sealed partial class Settings {
        public void CheckAiPage() {
            ShowAiFeatures();Tests.Pump(330);
            Tests.FindButton(aiFeaturesPage,"AI 设置").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Pump(200);
            Tests.Render((Border)Content,Width,Height,"ai-page");
            Console.WriteLine("AI page scroll="+scroll.ScrollableHeight);
            Tests.Check(!IsVisible && scroll.ScrollableWidth==0,"AI page renders without horizontal overflow");
            ShowHome();
            Tests.Pump(190);
            Tests.Render((Border)Content,Width,Height,"ai-general");
            ShowAppearance(); Tests.Pump(180); Tests.Render((Border)Content,Width,Height,"settings-appearance");
            ShowLanguage(2); Tests.Pump(360); Tests.Render((Border)Content,Width,Height,"settings-voice");
            ShowStartup(); Tests.Pump(180); Tests.Render((Border)Content,Width,Height,"settings-startup");
            ShowHome(); Tests.Pump(180);
            Close();
        }
    }

    // The transport never opens a socket and never uses the current user's settings.
    sealed class MockAi : HttpMessageHandler {
        public int Calls;
        public string Body,Url;
        public HttpStatusCode Code=HttpStatusCode.OK;
        public bool Sse=true;
        public string Answer;
        public static string Envelope(string value) {
            return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new {translation=value});
        }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token) {
            ++Calls;
            Url=req.RequestUri.AbsoluteUri;
            Body=await req.Content.ReadAsStringAsync();
            await Task.Delay(130,token);
            var json=new System.Web.Script.Serialization.JavaScriptSerializer();
            string answer=Answer??Envelope(Body.Contains("译为英语")?"I am happy today.":"模拟译文");
            if(Sse && Body.Contains("\"stream\":true")) {
                var sse=new StringBuilder();
                for(int i=0;i<answer.Length;i+=3) {
                    string part=answer.Substring(i,Math.Min(3,answer.Length-i));
                    sse.Append("data: "+json.Serialize(new {choices=new[]{new {delta=new {content=part}}}})+"\n\n");
                }
                sse.Append("data: [DONE]\n\n");
                return new HttpResponseMessage(Code) {Content=new StringContent(sse.ToString(),Encoding.UTF8,"text/event-stream")};
            }
            return new HttpResponseMessage(Code) {
                Content=new StringContent(json.Serialize(new {choices=new[]{new {message=new {content=answer}}}}))
            };
        }
    }

    sealed partial class Floating {
        void CheckCaption(bool sheet,string expected) {
            var body=(StackPanel)(sheet?output.Content:listScroll.Content);
            var head=(Grid)body.Children[0];
            Tests.Check(((TextBlock)head.Children[0]).Text==(Sentence.Language(input.Text)=="zh_en"?"中文 → 英语":"英语 → 中文"),
                "direction only");
            Tests.Check(showingAi==(expected=="AI") && HasAction(head,"重试") && HasAction(head,"本地") &&
                HasAction(head,"AI") && !HasAction(head,"AI 翻译"),"engine selector "+expected);
        }
        public void CheckAi() {
            new Settings(prefs,delegate{},delegate{}).CheckAiPage();
            Tests.Check(AiOptions.Endpoint("http://example.org/v1")==null &&
                AiOptions.Endpoint("https://example.org/v1?key=x")==null && !prefs.Ai.Ready,"no unconfigured requests");
            Tests.Check(AiOptions.Endpoint("https://example.org/v1").AbsoluteUri=="https://example.org/v1/chat/completions" &&
                AiOptions.Endpoint("https://example.org/v1/chat/completions").AbsoluteUri=="https://example.org/v1/chat/completions" &&
                AiOptions.Endpoint("https://example.org/custom").AbsoluteUri=="https://example.org/custom",
                "v1 base gets chat/completions; full and other paths stay verbatim");
            for(int i=0;i<AiOptions.Custom;i++)
                Tests.Check(AiOptions.Endpoint(AiOptions.Presets[i]).Scheme=="https" &&
                    prefs.Ai.Models[i].Length>0,"provider defaults");
            var mock=new MockAi();
            aiClient=new AiClient(mock);
            Tests.Check((ServicePointManager.SecurityProtocol&SecurityProtocolType.Tls12)!=0,"TLS 1.2 enabled for AI");
            var opt=prefs.Ai;
            opt.Index=AiOptions.Custom;
            opt.CustomUrl="http://127.0.0.1:1234/v1";
            opt.Models[opt.Index]="demo-model";
            opt.Prompt="简短，译为{目标语言}";
            using(var dict=new Lexicon(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","words.qd"))) {
                Tests.Check(dict.Count==770106 && dict.Find("politics",true).Count>0 &&
                    dict.Find("government",true).Count>0 && dict.Find("China",true).Count>0,"general terms remain");
                Tests.Check(dict.Find("Cultural Revolution",true).Count==1 && dict.Find("文化大革命",false).Count>0,"unfiltered bilingual lookup");
            }
            PrepareOrb();OpenBar();Tests.Pump(485);
            input.Text="tru";TestKey(Key.Tab);Tests.Pump(280);
            Tests.Check(input.Text=="true" && selection==0,"first Tab before lookup finished");
            for(int i=1;i<=choices.Count;i++) {
                TestKey(Key.Tab);
                Tests.Check(selection==i%choices.Count && input.Text==choices[selection].Word,"cycle");
            }
            TestKey(Key.Enter);Tests.Pump(220);
            Tests.Check(input.Text=="true" && choices.Count==0 && mock.Calls==0,"accept completion");
            input.Text="xzzzzz";Tests.Pump(310);
            Tests.Check(!live && translator==null && listTarget==0,"unknown waits for Enter");
            TestKey(Key.Enter);
            WaitForText(input.Text);
            Tests.Check(live && mock.Calls==0,"first Enter offline");
            TestKey(Key.Enter);SelectTranslation(true,true);RequestAi(input.Text);
            Tests.Pump(180);
            Tests.Check(mock.Calls==0 && !queuedAi && !HasAction((StackPanel)output.Content,"AI"),"AI disabled with provider configured");
            prefs.AiTranslation=true;ApplyPreferences();
            CheckCaption(true,"离线");
            TestKey(Key.Enter);TestKey(Key.Enter);
            for(int i=0;i<100 && !showingAi;i++) Tests.Pump(10);
            Tests.Check(showingAi && mock.Calls==1,"AI stream starts");
            var streaming=(TextBlock)((StackPanel)output.Content).Children[1];
            Tests.Check(streaming.Text.Length<"模拟译文".Length,"typewriter reveals progressively");
            for(int i=0;i<100 && streaming.Text!="模拟译文";i++) Tests.Pump(10);
            Tests.Check(mock.Calls==1 && mock.Url==opt.CustomUrl+"/chat/completions" &&
                mock.Body.Contains("demo-model") && mock.Body.Contains("简短，译为简体中文") &&
                mock.Body.Contains("xzzzzz") && mock.Body.Contains("\"stream\":true"),
                "only second Enter sends latest text and prompt, streaming enabled");
            Tests.Check(streaming.Text=="模拟译文","typewriter finishes the streamed answer");
            CheckCaption(true,"AI");
            Tests.Pump(220);
            Tests.Render(stage,Width,Height,"ai-live");
            TestKey(Key.Enter);
            CheckCaption(true,"离线");
            Tests.Check(translating==null && mock.Calls==1,"instant cached local result");
            TestKey(Key.Enter);
            Tests.Check(aiJob==null && mock.Calls==1 && showingAi,"instant cached AI result");
            input.Text="我今天很开心";TestKey(Key.Enter);TestKey(Key.Enter);
            WaitForText(input.Text);Tests.Pump(380);
            Tests.Check(mock.Calls==2 && mock.Body.Contains("译为英语"),"quick double Enter queues after offline");
            CheckCaption(true,"AI");
            input.Text="hello";TestKey(Key.Enter);WaitForText(input.Text);
            TestKey(Key.Enter);input.Text="world";Tests.Pump(180);
            Tests.Check(aiJob==null && armedText==null && offlineText==null && mock.Calls==3,"edited AI cancelled");
            Click(returnButton);Tests.Pump(350);
            input.Text="small robots";TestKey(Key.Enter);
            WaitForText(input.Text);
            CheckCaption(true,"离线");
            var first=output.Content;
            mock.Code=HttpStatusCode.Unauthorized;
            TestKey(Key.Enter);Tests.Pump(270);
            Tests.Check(mock.Calls==4 && output.Content==first && notice.Text.Contains("密钥"),"keep offline on failure");
            mock.Code=HttpStatusCode.OK;
            TestKey(Key.Enter);Tests.Pump(450);
            Tests.Check(mock.Calls==5 && input.Text=="small robots","retry");
            CheckCaption(true,"AI");
            Tests.Render(stage,Width,Height,"ai-phrase");
            Click(returnButton);Tests.Pump(350);
            input.Text="small robots!";Click(search);Click(search);
            WaitForText(input.Text);Tests.Check(mock.Calls==5,"search never triggers AI");
            Tests.Check(live,"search expands translation");
            var row=(Grid)((StackPanel)output.Content).Children[0];
            Click((Button)((Grid)((Border)row.Children[1]).Child).Children[2]);Tests.Pump(420);
            Tests.Check(mock.Calls==6,"touch AI");
            CheckCaption(true,"AI");
            row=(Grid)((StackPanel)output.Content).Children[0];
            Click((Button)row.Children[2]);Tests.Pump(415);
            Tests.Check(mock.Calls==7 && showingAi,"AI retry bypasses cache");
            row=(Grid)((StackPanel)output.Content).Children[0];
            Click((Button)((Grid)((Border)row.Children[1]).Child).Children[1]);
            CheckCaption(true,"离线");
            row=(Grid)((StackPanel)output.Content).Children[0];
            Click((Button)row.Children[2]);
            Tests.Check(translating!=null,"local retry actually runs");
            for(int i=0;i<240 && translating!=null;i++) Tests.Pump(35);
            Tests.Check(translating==null && mock.Calls==7,"local retry finishes");
            TestKey(Key.Enter);Tests.Check(mock.Calls==7 && showingAi,"AI cache survives local retry");
            TestKey(Key.Enter);opt.Prompt="更换提示词";
            TestKey(Key.Enter);Tests.Pump(400);
            Tests.Check(mock.Calls==8 && showingAi,"changed prompt gets a new translation");
            Click(returnButton);Tests.Pump(350);
            input.Text="rhhtr";TestKey(Key.Enter);
            WaitForText(input.Text);
            Tests.Check(live && !showingAi && mock.Calls==8,"screenshot input opens once, locally");
            var local=output.Content;
            Tests.Check(((TextBlock)((StackPanel)local).Children[1]).Text.Contains("检查拼写") &&
                !HasAction((StackPanel)local,"复制译文"),"no language-label guess presented as a translation");
            string chat="It looks like \"rhhtr\" might be a typo or random keystrokes. Could you let me know what you'd like help with?";
            foreach(string bad in new[]{chat,MockAi.Envelope(chat),MockAi.Envelope("您提供的是一串随机字母，请提供需要翻译的原文。"),
                    MockAi.Envelope(null),"{\"translation\":\"部分",MockAi.Envelope("有效译文")+"\nHere is more."}) {
                mock.Answer=bad;
                int calls=mock.Calls;
                TestKey(Key.Enter);
                for(int i=0;i<100 && aiJob!=null;i++) {
                    Tests.Pump(10);
                    Tests.Check(!showingAi && output.Content==local,"chat never reaches editor");
                }
                Tests.Check(aiJob==null && mock.Calls==calls+1 && notice.Text.Contains("有效译文"),"invalid response was not cached");
                Tests.Check(Canvas.GetLeft(toast)+toast.DesiredSize.Width<=BarX+layout.Width-ToolsWidth-52,
                    "invalid response notice leaves speaker accessible");
                mock.Sse=!mock.Sse;
            }
            Tests.Render(stage,Width,Height,"ai-rejected");
            mock.Sse=false;
            mock.Answer=MockAi.Envelope("测试译文");
            TestKey(Key.Enter);Tests.Pump(380);
            var previousBody=(TextBlock)((StackPanel)output.Content).Children[1];
            Tests.Check(showingAi && previousBody.Text=="测试译文","valid non-stream response after rejection");
            mock.Answer=chat;
            SelectTranslation(true,true);Tests.Pump(300);
            Tests.Check(showingAi && ((StackPanel)output.Content).Children[1]==previousBody &&
                previousBody.Text=="测试译文","bad retry preserves good result");
            int last=mock.Calls;
            TestKey(Key.Enter);TestKey(Key.Enter);
            Tests.Check(mock.Calls==last && aiStreamBody.Text=="测试译文","bad retry does not poison cache");
            SelectTranslation(true,true);
            Tests.Check(aiJob!=null,"AI retry active before disabling");
            prefs.AiTranslation=false;ApplyPreferences();Tests.Pump(270);
            Tests.Check(!prefs.AiEnabled && !prefs.AiTranslation,"translation switch disables AI");
            Tests.Check(!showingAi && aiJob==null && !queuedAi && !HasAction((UIElement)output.Content,"AI") &&
                !HasAction((UIElement)output.Content,"本地"),"disabled AI cancels retry, hides selectors");
            int stopped=mock.Calls;
            TestKey(Key.Enter);TestKey(Key.Enter);Tests.Pump(200);
            Tests.Check(mock.Calls==stopped && !showingAi,"no AI after disabling");
            prefs.AiTranslation=true;prefs.PreferAi=true;ApplyPreferences();
            mock.Answer=MockAi.Envelope("直接翻译");input.Text="This is a different sentence.";Tests.Pump(120);
            TestKey(Key.Enter);Tests.Pump(470);
            Tests.Check(showingAi && mock.Calls==stopped+1 && offlineText==null,"AI preferred without a local request");
            Fold();Tests.Pump(400);
            Tests.Check(!IsVisible && aiJob==null,"hidden and clean");
            Cleanup();Close();
            Console.WriteLine("AI / original dictionary / Tab PASS (mock transport only)");
        }
    }
}
