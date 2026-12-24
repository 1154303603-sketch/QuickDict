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
        StackPanel translationSettingsPage,aiFeaturesPage,aiModelPage,aiTranslationPage;
        void ClearPrevious() {
            if(previousPage==null) return;
            previousPage.Content=null;
            pageHost.Children.Remove(previousPage);
            previousPage=null;
        }
        void SwitchPage(StackPanel panel) {
            if(panel==scroll.Content) return;
            deferLighting();
            ClearPrevious();
            var previous=scroll.Content;
            double offset=scroll.VerticalOffset;
            scroll.Content=null;
            scroll.Content=panel;
            scroll.ScrollToTop();
            scroll.Background=UI.Base;
            if(previous==null || pageHost.ActualWidth<=0) return;
            bool back=panel==home || (panel==startupPage && (previous==shortcutPage || previous==updatePage || previous==componentPage)) ||
                (panel==translationSettingsPage && previous==aiFeaturesPage) ||
                (panel==aiFeaturesPage && (previous==aiTranslationPage || previous==aiModelPage));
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
        void BuildTranslation(StackPanel page) {
            page.Children.Add(Label("默认翻译模式"));
            var mode=new StackPanel();
            bool local=Packs.Local,ai=prefs.AiEnabled;
            mode.Children.Add(Segments(new[]{"本地","AI"},ai && (!local || prefs.PreferAi)?1:0,
                i=>{prefs.PreferAi=i==1;Save();},false,local?(ai?-1:1):(ai?0:-2)));
            if(!local) mode.Children.Add(LookupHint("离线翻译可在「通用 → 组件管理」中安装。"));
            if(!ai) mode.Children.Add(LookupHint("启用 AI 翻译并配置模型后，可选择 AI。"));
            page.Children.Add(Card(mode));
            var link=CategoryRow(UI.Spark,"AI 翻译","启用翻译、配置模型与提示词",ShowAiFeatures,true);
            link.Margin=new Thickness(0,16,0,0);
            page.Children.Add(link);
        }
        void ShowAiFeatures() {ShowAiFeatures(Save);}
        void ShowAiFeatures(Action save) {
            var page=aiFeaturesPage=new StackPanel {Margin=new Thickness(24,16,24,12)};
            var header=PageHeader("AI 翻译",ShowTranslationSettings);
            header.Margin=new Thickness(0,0,0,14);
            page.Children.Add(header);
            var group=new StackPanel();
            var options=new StackPanel();
            var details=OptionDetails(options,prefs.AiTranslation);
            var row=UI.Columns(-1,58);
            UI.Add(row,UI.Text("启用 AI 翻译",15));
            UI.Add(row,Toggle("启用 AI 翻译",()=>prefs.AiTranslation,delegate {
                prefs.AiTranslation=!prefs.AiTranslation;
                RevealDetails(details,prefs.AiTranslation);
                resized();save();
            }),1);
            group.Children.Add(row);
            // Let the highlight extend into the card padding without moving
            // the text or clipping its rounded ends during the reveal.
            details.Margin=new Thickness(-LinkInset,0,-LinkInset,0);
            AddAiLink(options,"AI 设置",OpenAiModel);
            AddAiLink(options,"提示词",OpenPrompt);
            group.Children.Add(details);
            page.Children.Add(Card(group));
            page.Children.Add(LookupHint("使用 AI 时，原文和提示词将发送给所选服务商，可能产生费用。"));
            SwitchPage(page);
        }
        const double LinkInset=9;
        static void AddAiLink(StackPanel options,string title,Action open) {
            var divider=Divider();
            divider.Margin=new Thickness(LinkInset,9,LinkInset,9);
            options.Children.Add(divider);
            var line=UI.Columns(-1,18);
            // The 16 px chevron already has 6 px of optical padding.
            line.Margin=new Thickness(LinkInset,0,LinkInset-6,0);
            UI.Add(line,UI.Text(title,15));
            UI.Add(line,UI.Icon("M9 5 L16 12 L9 19",16,UI.Muted),1);
            options.Children.Add(UI.Button(line,open,title,48,Brushes.Transparent,12,false,true));
        }
        void OpenPrompt() {
            var page=aiTranslationPage=new StackPanel {Margin=new Thickness(24,16,24,12)};
            page.Children.Add(PageHeader("提示词",ShowAiFeatures));
            var ai=prefs.Ai;
            var prompt=Field("翻译提示词");
            prompt.TextWrapping=TextWrapping.Wrap;prompt.AcceptsReturn=true;
            prompt.VerticalContentAlignment=VerticalAlignment.Top;
            prompt.MaxLength=2048;prompt.Height=164;prompt.FontSize=14;prompt.Text=ai.Prompt;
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
            var note=UI.Text("",13,UI.Muted);
            prompt.TextChanged+=delegate {note.Text="";};
            page.Children.Add(AiFooter(note,"保存提示词",delegate {
                var error=ai.SavePrompt(prompt.Text);
                if(error==null) prompt.Text=ai.Prompt;
                note.Text=error??"提示词已保存";
            }));
            SwitchPage(page);
        }
        void OpenAiModel() {
            var page=aiModelPage=new StackPanel {Margin=new Thickness(24,12,24,8)};
            page.Children.Add(PageHeader("AI 设置",ShowAiFeatures));
            page.Children.Add(Label("服务商"));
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
            note.TextWrapping=TextWrapping.Wrap;
            note.TextTrimming=TextTrimming.None;
            note.Margin=new Thickness(4,6,4,14);
            page.Children.Add(note);
            var actions=UI.Columns(-1,12,-1);
            var save=UI.Button(Center("保存设置",14,UI.Paper,true),delegate {
                string error=ai.SaveModel(index,url.Text,model.Text,password.Password,forget);
                if(error!=null) {note.Text=error;return;}
                choose(index);resized();
                note.Text=ai.Ready?"已保存 · "+AiOptions.Names[index]:"已保存，填写密钥后可用";
            },"保存设置",46,UI.Ink,14,false,true);
            var test=UI.Button(Center("测试连接",14,UI.Ink,true),delegate{},"测试连接",46,UI.Paper,14,true,true);
            test.Click+=async delegate {
                if(!ai.Ready || ai.Index!=index || ai.Address(index)!=url.Text || ai.Models[index]!=model.Text || password.Password.Length>0 || forget){
                    note.Text="请先保存模型和密钥";return;
                }
                test.IsEnabled=false;note.Text="正在测试连接…";
                try {
                    using(var client=new AiClient(new System.Net.Http.HttpClientHandler{AllowAutoRedirect=false}))
                    using(var deadline=new System.Threading.CancellationTokenSource(15000))
                        await client.Translate(ai,"Hello",true,deadline.Token);
                    note.Text="连接成功，模型已返回译文";
                }catch(AiFailure ex){note.Text=ex.Message;}
                 catch(Exception){note.Text="连接失败，请检查网络或接口地址";}
                finally{test.IsEnabled=true;}
            };
            UI.Add(actions,test);
            UI.Add(actions,save,2);
            page.Children.Add(actions);
            var cost=UI.Text("测试会向已保存的模型发送 Hello 和当前提示词，可能产生费用。",12,UI.Muted);
            cost.Margin=new Thickness(4,12,4,0);
            cost.TextWrapping=TextWrapping.Wrap;
            page.Children.Add(cost);
            choose(index);
            SwitchPage(page);
        }
        static Grid AiFooter(TextBlock note,string label,Action save) {
            var footer=UI.Columns(-1,100);
            footer.Margin=new Thickness(2,8,0,0);
            note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(0,0,8,0);
            UI.Add(footer,note);
            var caption=UI.Text(label,14,UI.Paper,true);
            caption.HorizontalAlignment=HorizontalAlignment.Center;
            UI.Add(footer,UI.Button(caption,save,label,44,UI.Ink,13),1);
            return footer;
        }
    }
}
