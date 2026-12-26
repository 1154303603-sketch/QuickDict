using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QuickDict {
    sealed partial class Settings {
        const string Site="https://quickdict.potatohub.top/";
        const string Docs=Site+"docs/";
        const string ApiGuide=Docs+"guide/ai.html#申请-api-key";
        const string TransferGuide=Docs+"guide/update.html#transfer";
        const string OcrGuide=Docs+"guide/ocr.html";
        const string EngineGuide=Docs+"guide/engines.html";
        const string VoiceGuide=Docs+"guide/voice.html";
        Button HelpLink(string title,string url,double height=34){
            var content=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,6,0)};
            content.Children.Add(UI.Text(title,13,UI.Link));
            var arrow=UI.Icon("M5 19 L19 5 M7 5 H19 V17",12,UI.Link,2);
            arrow.Margin=new Thickness(4,1,0,0);
            content.Children.Add(arrow);
            var uri=new Uri(url);
            var link=UI.Button(content,delegate{
                try{
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});
                    feedback.Text="";
                }catch(System.ComponentModel.Win32Exception){feedback.Text="无法打开网站，请检查默认浏览器设置。";}
                catch(InvalidOperationException){feedback.Text="无法打开网站，请检查默认浏览器设置。";}
            },title,height,null,10,false,true);
            link.ToolTip=uri.ToString();
            link.Tag=uri;
            return link;
        }
        Grid HelpHeading(string title,string link,string url){
            var row=UI.Columns(-1,0);
            var label=Label(title);
            var button=HelpLink(link,url);
            button.Margin=new Thickness(0,6,0,0);
            UI.Add(row,label);
            UI.Add(row,button,1);
            return row;
        }
    }
}
