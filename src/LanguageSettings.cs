using System;
using System.Windows;
using System.Windows.Controls;
namespace QuickDict {
    sealed partial class Settings {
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
                EndRecording();prefs.OcrEnabled=!prefs.OcrEnabled;resized();Save();
                if(prefs.OcrEnabled)RefreshShortcut(null);
                RevealDetails(reveal,prefs.OcrEnabled);
            }),1);
            box.Children.Add(row);box.Children.Add(reveal);
            more.Children.Add(Divider());
            var hold=UI.Columns(-1,58);
            UI.Add(hold,UI.Text("长按/右键悬浮按钮",15));
            UI.Add(hold,Toggle("长按/右键悬浮按钮",()=>prefs.OcrHold,delegate{prefs.OcrHold=!prefs.OcrHold;Save();}),1);
            more.Children.Add(hold);
            more.Children.Add(Divider());
            more.Children.Add(ShortcutEditor(true));
            more.Children.Add(Divider());
            bool installed=Packs.Ocr;
            more.Children.Add(Segments(new[]{"系统识别","增强识别"},installed && prefs.OcrEnhanced?1:0,
                i=>{prefs.OcrEnhanced=i==1;Save();},false,installed?-1:1));
            more.Children.Add(LookupHint("系统识别使用 Windows 语言包。增强识别支持离线中英文识别，无需系统语言包。"));
            if(!installed)more.Children.Add(InstallLink("增强识别组件未安装。","ocr"));
            page.Children.Add(Card(box));
        }
    }
}
