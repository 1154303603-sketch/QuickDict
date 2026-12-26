using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
namespace QuickDict {
    sealed partial class Settings {
        readonly LookupShortcut ocrShortcut;
        bool recordOcr;
        TextBlock ocrKeyLabel,ocrKeyHint;

        FrameworkElement InstallLink(string message,string key,Action back=null){
            int tab=languageTab;
            var panel=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,3,0,0)};
            panel.Children.Add(UI.Text(message,13,UI.Muted));
            panel.Children.Add(UI.Button(Center("安装",13,UI.Link,true),()=>OpenComponents(key,back??(()=>ShowLanguage(tab))),"安装"+Packs.Title(key),34));
            ((Button)panel.Children[1]).Width=48;
            return panel;
        }
        void ShowOffline(){
            if(!Packs.Hy){ShowTranslationSettings();return;}
            var page=offlinePage=new StackPanel{Margin=new Thickness(24,16,24,12)};
            page.Children.Add(PageHeader("离线翻译引擎",ShowTranslationSettings));
            page.Children.Add(Label("默认引擎"));
            var box=new StackPanel();
            bool opus=Packs.Local,hy=Packs.Hy;
            var options=new StackPanel();
            var reveal=OptionDetails(options,prefs.PreferHy);
            box.Children.Add(Segments(new[]{"OPUS-MT","混元 1.5"},prefs.PreferHy?1:0,i=>{
                prefs.UseHy=i==1;RevealDetails(reveal,prefs.UseHy);resized();Save();
            },false,opus?(hy?-1:1):(hy?0:-2)));
            box.Children.Add(LookupHint("OPUS-MT 适合快速短句翻译。混元 1.5 在本机运行，首次加载较慢，内存占用较高。"));
            if(!opus)box.Children.Add(InstallLink("离线翻译组件未安装。","translation",ShowOffline));
            page.Children.Add(Card(box));
            options.Children.Add(Label("混元 1.5"));
            var config=new StackPanel();
            config.Children.Add(LookupOption("启动时预加载",()=>prefs.HyPreload,delegate{
                prefs.HyPreload=!prefs.HyPreload;resized();Save();
            },"仅在混元为默认引擎时生效。"));
            config.Children.Add(Divider());
            config.Children.Add(UI.Text("空闲后释放内存",15));
            config.Children.Add(Segments(new[]{"30 秒","2 分钟","10 分钟"},prefs.HyIdle,i=>{prefs.HyIdle=i;resized();Save();},false));
            options.Children.Add(Card(config));page.Children.Add(reveal);
            SwitchPage(page);
        }
        void BuildOcr(StackPanel page){
            page.Children.Add(Label("截图识别"));
            var box=new StackPanel();
            var more=new StackPanel();
            var reveal=OptionDetails(more,prefs.OcrEnabled);
            var row=UI.Columns(-1,58);
            UI.Add(row,UI.Text("启用截图识别",15));
            UI.Add(row,Toggle("启用截图识别",()=>prefs.OcrEnabled,delegate{
                prefs.OcrEnabled=!prefs.OcrEnabled;resized();Save();
                RevealDetails(reveal,prefs.OcrEnabled);
                if(prefs.OcrEnabled && ocrShortcut!=null && !ocrShortcut.Active) feedback.Text="截图快捷键被占用，请在通用中修改";
            }),1);
            box.Children.Add(row);box.Children.Add(reveal);
            more.Children.Add(Divider());
            more.Children.Add(LookupOption("长按悬浮按钮",()=>prefs.OcrHold,delegate{prefs.OcrHold=!prefs.OcrHold;Save();},
                "快捷键 "+LookupShortcut.Label(prefs.OcrKey)+"。框选后进入翻译，确认原文再提交。"));
            more.Children.Add(Divider());
            bool installed=Packs.Ocr;
            more.Children.Add(Segments(new[]{"系统识别","增强识别"},installed && prefs.OcrEnhanced?1:0,
                i=>{prefs.OcrEnhanced=i==1;Save();},false,installed?-1:1));
            more.Children.Add(LookupHint("系统识别使用 Windows 语言包。增强识别支持离线中英文识别，无需系统语言包。"));
            if(!installed)more.Children.Add(InstallLink("增强识别组件未安装。","ocr"));
            page.Children.Add(Card(box));
        }
        void AddOcrShortcut(StackPanel page){
            page.Children.Add(Label("截图识别"));
            var box=new StackPanel();
            var row=UI.Columns(96,-1,78);
            UI.Add(row,UI.Text("框选识别",15));
            ocrKeyLabel=Center(LookupShortcut.Label(prefs.OcrKey),14,UI.Ink,true);
            UI.Add(row,UI.Button(ocrKeyLabel,delegate{
                bool start=!recordOcr;EndRecording();recordOcr=start;
                if(start)ocrKeyLabel.Text="请按下快捷键…";
            },"设置截图快捷键",42,UI.Base,12),1);
            UI.Add(row,UI.Button(Center("重置",14,UI.Ink,true),()=>ChangeOcr(Preferences.OcrDefault),"重置截图快捷键"),2);
            box.Children.Add(row);
            ocrKeyHint=LookupHint(ocrShortcut!=null && !ocrShortcut.Active?LookupShortcut.Conflict:"点击组合键修改，按 Esc 取消。");
            box.Children.Add(ocrKeyHint);page.Children.Add(Card(box));
        }
        void EndOcrRecording(){
            if(!recordOcr)return;
            recordOcr=false;ocrKeyLabel.Text=LookupShortcut.Label(prefs.OcrKey);
        }
        void CaptureOcr(KeyEventArgs e){
            e.Handled=true;
            var key=e.Key==Key.System?e.SystemKey:e.Key==Key.ImeProcessed?e.ImeProcessedKey:e.Key;
            if(key==Key.Escape){EndOcrRecording();return;}
            if(e.IsRepeat || (key>=Key.LeftShift && key<=Key.RightAlt) || key==Key.LWin || key==Key.RWin)return;
            int value=LookupShortcut.Enabled|((int)Keyboard.Modifiers<<8)|KeyInterop.VirtualKeyFromKey(key);
            if(!LookupShortcut.Valid(value)){ocrKeyHint.Text="请按 Ctrl、Alt 或 Win 加字母或数字，或单独按 F1 至 F11。";return;}
            ChangeOcr(value);
        }
        void ChangeOcr(int value){
            EndRecording();
            string error=ocrShortcut==null?"快捷键服务不可用":ocrShortcut.Apply(value,delegate(int next){
                int old=prefs.OcrKey;prefs.OcrKey=next;
                if(prefs.Save())return true;
                prefs.OcrKey=old;return false;
            });
            ocrKeyLabel.Text=LookupShortcut.Label(prefs.OcrKey);
            ocrKeyHint.Text=error??"点击组合键修改，按 Esc 取消。";
        }
    }
}
