using System;
using System.Windows;
using System.Windows.Controls;
namespace QuickDict {
    sealed partial class Settings {
        FrameworkElement SettingsLink(string message,string caption,string name,Action open){
            var panel=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,3,0,0)};
            var label=UI.Text(message,13,UI.Muted);
            label.MinWidth=130;
            panel.Children.Add(label);
            panel.Children.Add(UI.Button(Center(caption,13,UI.Link,true),open,name,34));
            ((Button)panel.Children[1]).Width=48;
            return panel;
        }
        // A missing engine has a separate install target. Browsing never changes the default.
        sealed class Engine {
            internal readonly string Name,Detail,Package;
            internal readonly bool Available;
            internal Engine(string name,string detail,string package,bool available){
                Name=name;Detail=detail;Package=package;Available=available;
            }
        }
        Border EngineCard(Engine first,Engine second,bool useSecond,Action<bool> select,Action back){
            var panel=new StackPanel();
            var marks=new[]{UI.Icon(UI.Check,21,UI.Link,2.4),UI.Icon(UI.Check,21,UI.Link,2.4)};
            foreach(var engine in new[]{first,second}){
                bool alternate=engine==second;
                if(alternate)panel.Children.Add(Divider());
                var row=UI.Columns(-1,engine.Available?0:56);
                var content=UI.Columns(-1,engine.Available?48:0);
                var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                text.Children.Add(UI.Text(engine.Name,15,engine.Available?UI.Ink:UI.Muted,true));
                var detail=UI.Text(engine.Detail,13,UI.Muted);
                detail.Margin=new Thickness(0,3,0,0);
                text.Children.Add(detail);
                UI.Add(content,text);
                var choice=UI.Button(content,delegate{
                    if(!engine.Available || useSecond==alternate)return;
                    useSecond=alternate;
                    marks[0].Visibility=alternate?Visibility.Hidden:Visibility.Visible;
                    marks[1].Visibility=alternate?Visibility.Visible:Visibility.Hidden;
                    select(alternate);
                },engine.Name,52,calm:true);
                UI.Add(row,choice);
                if(engine.Available){
                    var mark=marks[alternate?1:0];
                    mark.Visibility=alternate==useSecond?Visibility.Visible:Visibility.Hidden;
                    UI.Add(content,mark,1);
                }else{
                    choice.IsEnabled=false;
                    choice.Cursor=System.Windows.Input.Cursors.Arrow;
                    UI.Add(row,UI.Button(Center("安装",14,UI.Link,true),()=>OpenComponents(engine.Package,back),
                        "安装"+Packs.Title(engine.Package),44),1);
                }
                panel.Children.Add(row);
            }
            return Card(panel);
        }
        void ShowOffline(){
            var page=offlinePage=new StackPanel{Margin=new Thickness(24,16,24,12)};
            page.Children.Add(PageHeader("离线翻译引擎",ShowTranslationSettings));
            page.Children.Add(HelpHeading("默认翻译引擎","引擎选择指南",EngineGuide));
            var options=new StackPanel();
            bool useHy=prefs.PreferHy;
            var reveal=OptionDetails(options,useHy);
            page.Children.Add(EngineCard(
                new Engine("OPUS-MT","轻量，适合快速翻译短句","translation",Packs.Local),
                new Engine("Hy 1.5","本地大模型，首次加载较慢，占用内存较多","hy",Packs.Hy),
                useHy,hy=>{prefs.UseHy=hy;RevealDetails(reveal,hy);resized();Save();},ShowOffline));
            options.Children.Add(Label("Hy 1.5"));
            var config=new StackPanel();
            config.Children.Add(LookupOption("启动时预加载",()=>prefs.HyPreload,delegate{
                prefs.HyPreload=!prefs.HyPreload;resized();Save();
            },"仅在 Hy 1.5 为默认引擎时生效。"));
            config.Children.Add(Divider());
            config.Children.Add(UI.Text("空闲后释放内存",15));
            config.Children.Add(Segments(new[]{"30 秒","2 分钟","10 分钟"},prefs.HyIdle,i=>{prefs.HyIdle=i;resized();Save();},false));
            options.Children.Add(Card(config));page.Children.Add(reveal);
            SwitchPage(page);
        }
        Border ocrEngines;
        void ShowOcr(){
            var page=ocrPage=new StackPanel{Margin=new Thickness(24,16,24,12)};
            var header=PageHeader("截图识别",ShowTranslationSettings);
            header.Margin=new Thickness(0,0,0,14);
            page.Children.Add(header);
            var more=new StackPanel();
            var reveal=OptionDetails(more,prefs.OcrEnabled);
            var row=UI.Columns(-1,58);
            UI.Add(row,UI.Text("启用截图识别",15));
            UI.Add(row,Toggle("启用截图识别",()=>prefs.OcrEnabled,delegate{
                EndRecording();prefs.OcrEnabled=!prefs.OcrEnabled;resized();Save();
                if(prefs.OcrEnabled)RefreshShortcut(null);
                RevealDetails(reveal,prefs.OcrEnabled);
            }),1);
            page.Children.Add(Card(row));
            page.Children.Add(reveal);
            more.Children.Add(Label("框选方式"));
            var gestures=new StackPanel();
            var hold=UI.Columns(-1,58);
            UI.Add(hold,UI.Text("长按/右键悬浮按钮",15));
            UI.Add(hold,Toggle("长按/右键悬浮按钮",()=>prefs.OcrHold,delegate{prefs.OcrHold=!prefs.OcrHold;Save();}),1);
            gestures.Children.Add(hold);
            gestures.Children.Add(Divider());
            gestures.Children.Add(ShortcutEditor(true));
            more.Children.Add(Card(gestures));
            more.Children.Add(HelpHeading("文字识别引擎","截图识别指南",OcrGuide));
            ocrEngines=new Border();
            more.Children.Add(ocrEngines);
            RefreshOcrEngines();
            SwitchPage(page);
        }
        void RefreshOcrEngines(){
            bool installed=Packs.Ocr;
            ocrEngines.Child=EngineCard(
                new Engine("Windows OCR","使用 Windows 语言包识别文字",null,true),
                new Engine("RapidOCR","离线识别中英文，无需系统语言包","ocr",installed),
                installed && prefs.OcrEnhanced,rapid=>{prefs.OcrEnhanced=rapid;Save();},ShowOcr);
        }
    }
}
