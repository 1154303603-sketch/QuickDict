using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QuickDict {
    sealed partial class Settings {
        ScrollViewer scroll;
        readonly Grid pageHost=new Grid {ClipToBounds=true};
        ScrollViewer previousPage;
        StackPanel aiFeaturesPage,aiTranslationPage;
        void ClearPrevious() {
            if(previousPage==null) return;
            previousPage.Content=null;
            pageHost.Children.Remove(previousPage);
            previousPage=null;
        }
        void SwitchPage(StackPanel panel) {
            if(panel==scroll.Content) return;
            ClearPrevious();
            var previous=scroll.Content;
            double offset=scroll.VerticalOffset;
            scroll.Content=null;
            scroll.Content=panel;
            scroll.ScrollToTop();
            scroll.Background=UI.Base;
            if(previous==null || pageHost.ActualWidth<=0) return;
            bool back=panel==home || (panel==startupPage && previous==shortcutPage) ||
                (panel==aiFeaturesPage && previous==aiTranslationPage);
            double width=pageHost.ActualWidth;
            var outgoing=new ScrollViewer {Content=previous,Background=UI.Base,IsHitTestVisible=false,Focusable=false,FocusVisualStyle=null,
                VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            previousPage=outgoing;
            pageHost.Children.Add(outgoing);
            outgoing.ScrollToVerticalOffset(offset);
            Panel.SetZIndex(outgoing,back?1:-1);
            var leaving=new TranslateTransform();
            var arriving=new TranslateTransform();
            outgoing.RenderTransform=leaving;
            scroll.RenderTransform=arriving;
            UI.Animate(leaving,TranslateTransform.XProperty,0,back?width:-width*.27,310);
            UI.Animate(arriving,TranslateTransform.XProperty,back?-width*.27:width,0,310);
            UI.Animate(scroll,OpacityProperty,back?.78:1,1,295);
            UI.Animate(outgoing,OpacityProperty,1,back?1:.76,310,delegate {
                if(previousPage==outgoing) ClearPrevious();
            });
        }
        static TextBox Field(string name) {
            var box=new TextBox {Background=Brushes.Transparent,Foreground=UI.Ink,CaretBrush=UI.Ink,
                FontFamily=UI.Font,FontSize=14,Height=38,Padding=new Thickness(7,4,7,4),
                BorderThickness=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center,
                MaxLength=512};
            System.Windows.Automation.AutomationProperties.SetName(box,name);
            return box;
        }
        static Grid FormRow(string caption,Control value) {
            var row=UI.Columns(74,-1);
            row.Margin=new Thickness(0,1,0,1);
            UI.Add(row,UI.Text(caption,14));
            UI.Add(row,UI.Box(UI.Base,9,value),1);
            return row;
        }
        void ShowAiFeatures() {
            var page=aiFeaturesPage=new StackPanel {Margin=new Thickness(24,16,24,12)};
            page.Children.Add(PageHeader("AI 功能",ShowHome));
            var item=CategoryRow(UI.Spark,"AI 翻译","启用翻译、选择服务商与编辑提示词",OpenAi,true);
            item.Margin=new Thickness(0,10,0,0);
            page.Children.Add(item);
            SwitchPage(page);
        }
        void OpenAi() {OpenAi(Save);}
        void OpenAi(Action save) {
            var root=aiTranslationPage=new StackPanel {Margin=new Thickness(24,12,24,8)};
            root.Children.Add(PageHeader("AI 翻译",ShowAiFeatures));
            var page=new StackPanel();
            var details=OptionDetails(page,prefs.AiEnabled);
            var row=UI.Columns(-1,58);
            UI.Add(row,UI.Text("启用 AI 翻译",15));
            UI.Add(row,Toggle("启用 AI 翻译",()=>prefs.AiEnabled,delegate {
                prefs.AiEnabled=!prefs.AiEnabled;
                RevealDetails(details,prefs.AiEnabled);
                resized();save();
            }),1);
            var toggle=Card(row);
            toggle.Padding=new Thickness(16,6,16,6);
            toggle.Margin=new Thickness(0,6,0,4);
            root.Children.Add(toggle);
            root.Children.Add(details);
            var hint=UI.Text("使用 AI 会向服务商发送原文和提示词，可能产生 API 费用。",13,UI.Muted);
            hint.TextWrapping=TextWrapping.Wrap;hint.LineHeight=20;
            hint.Margin=new Thickness(5,4,5,8);page.Children.Add(hint);
            var ai=prefs.Ai;
            int index=ai.Index;
            var url=Field("接口地址");
            var model=Field("模型名称");
            var password=new PasswordBox {Height=38,Background=Brushes.Transparent,Foreground=UI.Ink,
                CaretBrush=UI.Ink,BorderThickness=new Thickness(0),Padding=new Thickness(8,4,8,4),
                MaxLength=2048,VerticalContentAlignment=VerticalAlignment.Center};
            System.Windows.Automation.AutomationProperties.SetName(password,"API 密钥");
            var state=UI.Text("",12,UI.Muted);
            bool forget=false;
            var eraseLabel=UI.Text("移除密钥",13);
            eraseLabel.HorizontalAlignment=HorizontalAlignment.Center;
            eraseLabel.VerticalAlignment=VerticalAlignment.Center;
            var erase=UI.Button(eraseLabel,delegate {
                password.Clear();forget=true;
                state.Text="保存后移除当前服务的密钥";
            },"移除密钥",34);
            var note=UI.Text("",13,UI.Muted);
            Action<int> choose=delegate(int i) {
                index=i;password.Clear();forget=false;
                model.Text=ai.Models[i];
                url.Text=ai.Address(i);
                url.IsReadOnly=i!=AiOptions.Custom;
                url.CaretIndex=0;url.ScrollToHome();
                state.Text=ai.HasKey(i)?"密钥已加密保存，留空沿用":"密钥仅在此 Windows 账户下加密保存";
                erase.Visibility=ai.HasKey(i)?Visibility.Visible:Visibility.Hidden;
                note.Text=i==AiOptions.Custom?"兼容 OpenAI：可填以 /v1 结尾的基础地址，或完整的 /chat/completions 地址；完整地址按原样使用":"选择服务后请保存，密钥按服务独立保管";
            };
            page.Children.Add(Segments(AiOptions.Names,index,choose,false));
            var form=new StackPanel();
            form.Children.Add(FormRow("接口",url));
            form.Children.Add(FormRow("模型",model));
            form.Children.Add(FormRow("API 密钥",password));
            var status=UI.Columns(-1,66);
            UI.Add(status,state);UI.Add(status,erase,1);
            form.Children.Add(status);
            var card=Card(form);card.Margin=new Thickness(0,7,0,4);card.Padding=new Thickness(16,6,16,4);page.Children.Add(card);
            var prompt=Field("翻译提示词");
            prompt.TextWrapping=TextWrapping.Wrap;prompt.AcceptsReturn=true;
            prompt.VerticalContentAlignment=VerticalAlignment.Top;
            prompt.MaxLength=2048;prompt.Height=74;prompt.FontSize=13;prompt.Text=ai.Prompt;
            prompt.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            prompt.Background=UI.Paper;
            var line=UI.Columns(-1,72);
            UI.Add(line,UI.Text("提示词   ·   {目标语言} 自动替换",14,UI.Muted,true));
            var resetLabel=UI.Text("恢复默认",13);
            resetLabel.HorizontalAlignment=HorizontalAlignment.Center;
            resetLabel.VerticalAlignment=VerticalAlignment.Center;
            UI.Add(line,UI.Button(resetLabel,()=>prompt.Text=AiOptions.DefaultPrompt,"恢复默认提示词",36),1);
            page.Children.Add(line);
            var paper=Card(prompt);paper.Padding=new Thickness(8,4,8,4);page.Children.Add(paper);
            var footer=UI.Columns(-1,94);
            footer.Margin=new Thickness(2,4,0,0);
            note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(0,0,8,0);
            UI.Add(footer,note);
            var caption=UI.Text("保存设置",14,UI.Paper,true);
            caption.HorizontalAlignment=HorizontalAlignment.Center;
            var saveButton=UI.Button(caption,delegate {
                string error=ai.Save(index,url.Text,model.Text,password.Password,prompt.Text,forget);
                if(error!=null) {note.Text=error;return;}
                choose(index);
                prompt.Text=ai.Prompt;
                note.Text=ai.Ready?"已保存 · "+AiOptions.Names[index]:"已保存，填写密钥后可用";
            },"保存 AI 设置",44,UI.Ink,13);
            UI.Add(footer,saveButton,1);
            page.Children.Add(footer);
            choose(index);
            SwitchPage(root);
        }
    }
}
