using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QuickDict {
    // Paint the frame and inset panel as concentric fills. The full dark
    // underlay keeps the two antialiased edges from leaving a pale seam.
    sealed class SettingsFrame : Border {
        protected override void OnRender(DrawingContext dc) {
            var r=new Rect(RenderSize);
            if(r.Width<=3 || r.Height<=3) return;
            dc.DrawRoundedRectangle(UI.Ink,null,r,25,25);
            r.Inflate(-1,-1);
            dc.DrawRoundedRectangle(UI.Base,null,r,24,24);
        }
    }
    sealed partial class Settings : Window {
        readonly Preferences prefs;
        readonly Action resized;
        readonly Action deferLighting;
        readonly TextBlock feedback=UI.Text("",12,UI.Muted);
        TextBlock voiceHint=UI.Text("",12,UI.Muted);
        StackPanel home, appearancePage, startupPage;
        bool dismissing;

        public Settings(Preferences preferences, Action changeSize, Action pauseSampling,LookupShortcut shortcut=null,LookupShortcut capture=null) {
            ocrShortcut=capture;
            lookupShortcut=shortcut;
            prefs=preferences; resized=changeSize; deferLighting=pauseSampling;
            Title="QuickDict 设置"; Icon=UI.Logo;
            Width=488; Height=Math.Min(666,SystemParameters.WorkArea.Height);
            FontFamily=UI.Font; AllowsTransparency=true; Background=Brushes.Transparent;
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            UseLayoutRounding=true;

            scroll=new SettingsScroll {Focusable=false,FocusVisualStyle=null,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,PanningMode=PanningMode.VerticalOnly};
            var shell=new Grid();
            shell.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            shell.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            pageHost.Background=UI.Base;
            pageHost.Children.Add(scroll);
            pageHost.SizeChanged+=delegate {
                // Keep the sliding page's background off the antialiased rim,
                // including when 125% scaling rounds the one-DIP padding down.
                pageHost.Clip=new RectangleGeometry(new Rect(1,1,Math.Max(0,pageHost.ActualWidth-2),
                    pageHost.ActualHeight+25),23,23);
            };
            shell.Children.Add(pageHost);
            drawerHost=shell;

            feedback.Margin=new Thickness(28,0,28,12);
            Grid.SetRow(feedback,1); shell.Children.Add(feedback);

            var card=new SettingsFrame {Margin=new Thickness(14),Padding=new Thickness(1),Child=shell};
            Content=card;
            Loaded+=delegate {
                var slide=new TranslateTransform(); card.RenderTransform=slide;
                UI.Animate(slide,TranslateTransform.YProperty,9,0,220);
                UI.Animate(card,OpacityProperty,0,1,210);
            };
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){
                if(drawer!=null){if(e.Key==Key.Escape)HideDrawer(null);e.Handled=true;return;}
                if(recording) {CaptureShortcut(e);return;}
                if(e.Key!=Key.Escape) return;
                if(scroll.Content==home) Dismiss();
                else if(scroll.Content==updatePage) ShowStartup();
                else if(scroll.Content==componentPage) ReturnFromComponents();
                else if(scroll.Content==aiFeaturesPage || scroll.Content==offlinePage || scroll.Content==ocrPage) ShowTranslationSettings();
                else ShowHome();
            };
            Deactivated+=delegate {EndRecording();};
            Closed+=delegate {UnbindTasks();};
            ShowHome();
        }

        void ShowHome() {
            EndRecording();
            var page=new StackPanel {Margin=new Thickness(24,16,24,12)};
            var header=HomeHeader();
            header.Margin=new Thickness(0,0,0,12);
            var top=new StackPanel();
            homeTasks=new StackPanel();
            top.Children.Add(header);top.Children.Add(homeTasks);page.Children.Add(top);
            BuildHomeTasks();
            page.Children.Add(CategoryRow(UI.Appearance,"外观","主题、悬浮按钮、查词窗口长度与缩放",ShowAppearance));
            page.Children.Add(CategoryRow(UI.Search,"查词","快捷键、查词辅助与直接翻译",ShowLookup));
            page.Children.Add(CategoryRow("M3 5 H15 M9 3 V5 M13 5 Q12 13 4 17 M6 8 Q8 13 12 15 M12 21 L17 9 L22 21 M14 17 H20","翻译","翻译方式、截图识别与在线服务",ShowTranslationSettings));
            page.Children.Add(CategoryRow(UI.Sound,"朗读","朗读方式与语音设置",()=>ShowLanguage(2)));
            page.Children.Add(CategoryRow(UI.Tune,"通用","运行与显示、软件更新与组件管理",ShowStartup));
            page.Children.Add(CategoryRow("M12 2 A10 10 0 1 0 12 22 A10 10 0 1 0 12 2 M12 11 V17 M12 7 V7.3",
                "关于 QuickDict","版本信息、使用技巧与开源致谢",ShowAbout));
            home=page;
            SwitchPage(page);
        }
        void ShowAppearance() {
            if(appearancePage==null) appearancePage=BuildAppearance();
            SwitchPage(appearancePage);
        }
        public void OrbChanged() {
            bool visible=scroll.Content==appearancePage;
            appearancePage=null;
            if(visible) ShowAppearance();
            else if(scroll.Content==translationSettingsPage && languageTab==0)ShowLookup();
        }
        void ShowLookup(){ShowLanguage(0);}
        void ShowTranslationSettings(){ShowLanguage(1);}
        void ShowLanguage(int selected) {
            EndRecording();
            var page=translationSettingsPage=new StackPanel {Margin=new Thickness(24,16,24,6)};
            languageTab=selected;
            page.Children.Add(PageHeader(new[]{"查词","翻译","朗读"}[selected],ShowHome));
            var body=new StackPanel();
            page.Children.Add(body);
            if(selected==0)BuildLookup(body);
            else if(selected==1)BuildTranslation(body);
            else BuildVoice(body);
            SwitchPage(page);
        }
        void BuildLookup(StackPanel page) {
            page.Children.Add(Label("快捷键"));
            page.Children.Add(Card(ShortcutEditor(false)));
            AddLocationCard(page);
            page.Children.Add(Label("查词辅助"));
            var panel=new StackPanel();
            panel.Children.Add(LookupOption("拼写纠错",()=>prefs.Spelling,delegate {prefs.Spelling=!prefs.Spelling;Save();},
                "点选建议或按 Tab 采用，不自动修改原文。"));
            panel.Children.Add(Divider());
            panel.Children.Add(UI.Text("词形还原",15));
            panel.Children.Add(LookupHint("查 went 时显示原形 go 及其变形。"));
            panel.Children.Add(Divider());
            panel.Children.Add(LookupOption("划词翻译",()=>prefs.SelectionLookup,
                delegate {prefs.SelectionLookup=!prefs.SelectionLookup;resized();Save();},
                "选中文字后点悬浮按钮或按快捷键，只填入并全选。"));
            page.Children.Add(Card(panel));
            page.Children.Add(Label("直接翻译"));
            page.Children.Add(DirectTranslationCard(Save));
        }
        Border DirectTranslationCard(Action save) {
            var timing=new StackPanel();
            var interval=RangeRow("双击间隔",Preferences.MinDoubleMs,Preferences.MaxDoubleMs,100,
                ()=>prefs.DoublePressMs,n=>prefs.DoublePressMs=n,
                n=>(n/1000.0).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+" 秒");
            interval.Height=44;
            var reveal=OptionDetails(interval,prefs.DoubleEnter);
            var row=UI.Columns(-1,58);
            UI.Add(row,UI.Text("双击 Enter 翻译",15));
            UI.Add(row,Toggle("双击 Enter 翻译",()=>prefs.DoubleEnter,delegate {
                prefs.DoubleEnter=!prefs.DoubleEnter;
                RevealDetails(reveal,prefs.DoubleEnter);
                save();
            }),1);
            timing.Children.Add(row);
            timing.Children.Add(reveal);
            timing.Children.Add(LookupHint("Ctrl + Enter 和双击放大镜始终可用。"));
            return Card(timing);
        }
        static Border OptionDetails(FrameworkElement content,bool enabled) {
            content.VerticalAlignment=VerticalAlignment.Top;
            return new Border {Child=content,ClipToBounds=true,Opacity=enabled?1:0,
                Visibility=enabled?Visibility.Visible:Visibility.Collapsed};
        }
        static void RevealDetails(Border host,bool enabled) {
            double from=host.Visibility==Visibility.Collapsed?0:host.ActualHeight;
            host.Visibility=Visibility.Visible;
            host.IsEnabled=enabled;
            host.Child.Measure(new Size(((FrameworkElement)host.Parent).ActualWidth,double.PositiveInfinity));
            UI.Animate(host,OpacityProperty,host.Opacity,enabled?1:0,145);
            UI.Animate(host,HeightProperty,from,enabled?host.Child.DesiredSize.Height:0,180,delegate {
                if(host.IsEnabled!=enabled) return;
                if(!enabled) host.Visibility=Visibility.Collapsed;
                host.ClearValue(HeightProperty);
            });
        }
        static TextBlock LookupHint(string text) {
            var hint=UI.Text(text,13,UI.Muted);
            hint.TextWrapping=TextWrapping.Wrap;hint.LineHeight=21;
            hint.Margin=new Thickness(0,5,0,3);
            return hint;
        }
        static StackPanel LookupOption(string label,Func<bool> get,Action change,string help) {
            var panel=new StackPanel();
            var row=UI.Columns(-1,58);
            UI.Add(row,UI.Text(label));UI.Add(row,Toggle(label,get,change),1);
            panel.Children.Add(row);panel.Children.Add(LookupHint(help));
            return panel;
        }
        void ShowStartup() {
            EndRecording();
            startupPage=BuildStartup();
            SwitchPage(startupPage);
        }

        Grid HomeHeader() {
            var head=UI.Columns(42,-1,44);
            head.Background=Brushes.Transparent;
            head.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e) {
                if (e.LeftButton==MouseButtonState.Pressed) DragMove();
            };
            var logo=UI.Mark(34); logo.HorizontalAlignment=HorizontalAlignment.Left;
            UI.Add(head,logo);
            UI.Add(head,UI.Text("QuickDict 设置",21,UI.Ink,true),1);
            UI.Add(head,UI.ActionIcon(UI.Close,Dismiss,"关闭设置",20),2);
            return head;
        }
        Grid PageHeader(string title,Action back) {
            var head=UI.Columns(44,-1,44);
            head.Background=Brushes.Transparent;
            head.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e) {
                if (e.LeftButton==MouseButtonState.Pressed) DragMove();
            };
            UI.Add(head,UI.ActionIcon(UI.Back,back,"返回设置"));
            UI.Add(head,UI.Text(title,21,UI.Ink,true),1);
            UI.Add(head,UI.ActionIcon(UI.Close,Dismiss,"关闭设置",20),2);
            return head;
        }
        internal static Button CategoryRow(string icon,string title,string detail,Action click,bool card=false,bool calm=false) {
            var grid=UI.Columns(50,-1,16);
            grid.Margin=new Thickness(16,0,16,0);
            var box=UI.Box(card?UI.Base:UI.Paper,11,UI.Icon(icon,19,UI.Ink));
            box.Width=36; box.Height=36; box.VerticalAlignment=VerticalAlignment.Center;
            box.HorizontalAlignment=HorizontalAlignment.Left;
            UI.Add(grid,box);
            var text=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            text.Children.Add(UI.Text(title,15,UI.Ink,true));
            var sub=UI.Text(detail,12,UI.Muted); sub.Margin=new Thickness(0,2,0,0); text.Children.Add(sub);
            UI.Add(grid,text,1);
            var chevron=UI.Icon("M9 5 L16 12 L9 19",16,UI.Muted);
            chevron.VerticalAlignment=VerticalAlignment.Center;
            UI.Add(grid,chevron,2);
            if(card) return UI.Button(grid,click,title,72,UI.Paper,15,true,calm);
            var button=UI.Button(grid,click,title=="关于 QuickDict"?title:title+"设置",64);
            button.Margin=new Thickness(0,3,0,3);
            return button;
        }

        StackPanel BuildAppearance() {
            var page=new StackPanel {Margin=new Thickness(24,16,24,12)};
            page.Children.Add(PageHeader("外观",ShowHome));
            page.Children.Add(Label("主题"));
            var themes=new StackPanel();
            themes.Children.Add(Segments(new [] {"跟随系统","浅色","深色"},prefs.Theme,
                delegate(int i){prefs.Theme=i;UI.Theme(i);Save();},true));
            page.Children.Add(Card(themes));
            page.Children.Add(Label("悬浮按钮"));
            page.Children.Add(OrbCard(Save));
            page.Children.Add(Label("查词窗口"));
            var lookup=new StackPanel();
            lookup.Children.Add(RangeRow("长度",Preferences.MinWidth,Preferences.MaxWidth,10,
                ()=>prefs.LookupWidth,n=>{prefs.LookupWidth=n;resized();},n=>n+" px"));
            lookup.Children.Add(Divider());
            lookup.Children.Add(RangeRow("缩放",Preferences.MinZoom,Preferences.MaxZoom,5,
                ()=>prefs.LookupZoom,n=>{prefs.LookupZoom=n;resized();},n=>n+"%"));
            page.Children.Add(Card(lookup));
            return page;
        }
        Border OrbCard(Action save) {
            var panel=new StackPanel();
            var details=new StackPanel();
            details.Children.Add(Divider());
            details.Children.Add(RangeRow("大小",40,80,2,()=>prefs.Size,n=>{prefs.Size=n;resized();},n=>n+" px"));
            var size=OptionDetails(details,prefs.ShowOrb);
            var row=UI.Columns(-1,58);
            UI.Add(row,UI.Text("显示悬浮按钮",15));
            UI.Add(row,Toggle("显示悬浮按钮",()=>prefs.ShowOrb,delegate {
                prefs.ShowOrb=!prefs.ShowOrb;
                RevealDetails(size,prefs.ShowOrb);
                feedback.Text=!prefs.ShowOrb && lookupShortcut!=null && !lookupShortcut.Active?
                    "快捷键已被占用，请在「查词」中修改":"";
                resized();save();
            }),1);
            panel.Children.Add(row);
            panel.Children.Add(size);
            return Card(panel);
        }
        void BuildVoice(StackPanel page) {
            page.Children.Add(HelpHeading("朗读方式","朗读指南",VoiceGuide));
            var sound=new StackPanel();
            sound.Children.Add(Segments(new [] {"Windows 离线","Edge 语音"},prefs.Online && Packs.Voice?1:0,
                delegate(int i){prefs.Online=i==1;Hint();Save();},false,Packs.Voice?-1:1));
            voiceHint=UI.Text("",12,UI.Muted);voiceHint.TextWrapping=TextWrapping.Wrap;
            Hint(); voiceHint.Margin=new Thickness(0,10,0,1);
            if(Packs.Voice)sound.Children.Add(voiceHint);
            else sound.Children.Add(SettingsLink("Edge 在线语音组件未安装。","安装","安装"+Packs.Title("voice"),()=>OpenComponents("voice",()=>ShowLanguage(2))));
            var note=UI.Text("仅英文词条、英文原文和英文译文支持朗读，中文不提供发音。",12,UI.Muted);
            note.TextWrapping=TextWrapping.Wrap; note.Margin=new Thickness(0,8,0,1);
            sound.Children.Add(note);
            page.Children.Add(Card(sound));
        }
        StackPanel BuildStartup() {
            var page=new StackPanel {Margin=new Thickness(24,16,24,12)};
            page.Children.Add(PageHeader("通用",ShowHome));
            var row=OptionRow("开机启动",Toggle("开机启动",()=>prefs.Startup,delegate {
                if (!prefs.SetStartup(!prefs.Startup)) feedback.Text="无法更改开机启动";
            }));
            row.ColumnDefinitions[0].Width=new GridLength(1,GridUnitType.Star);
            row.ColumnDefinitions[1].Width=GridLength.Auto;
            var general=new StackPanel();
            general.Children.Add(row);
            general.Children.Add(Divider());
            var pin=UI.Columns(-1,58);
            UI.Add(pin,UI.Text("窗口置顶"));
            UI.Add(pin,Toggle("窗口置顶",()=>prefs.AlwaysOnTop,delegate {
                prefs.AlwaysOnTop=!prefs.AlwaysOnTop;resized();Save();
            }),1);
            general.Children.Add(pin);
            page.Children.Add(Label("运行与显示"));
            page.Children.Add(Card(general));
            page.Children.Add(Label("系统"));
            page.Children.Add(CategoryRow("M12 3 V15 M7 10 L12 15 L17 10 M4 15 V20 H20 V15",
                "软件更新","检查新版本与管理自动更新",ShowUpdates,true));
            var components=CategoryRow("M3 7 L12 2 L21 7 V17 L12 22 L3 17 Z M3 7 L12 12 L21 7 M12 12 V22",
                "组件管理","下载、导入与管理本地组件",ShowComponents,true);
            components.Margin=new Thickness(0,10,0,0);
            page.Children.Add(components);
            return page;
        }

        void Dismiss() {
            if(dismissing)return;
            dismissing=true;
            UI.Animate(this,OpacityProperty,Opacity,0,135,Close);
        }
        void Save() {if (!prefs.Save()) feedback.Text="设置保存失败，请检查权限";}
        void Hint() {voiceHint.Text=prefs.Online?"点击英文词条喇叭时，会将朗读内容发送给微软在线合成。":"使用本机已安装的英文语音，无需联网。";}
        internal static TextBlock Label(string text) {
            var label=UI.Text(text,14,UI.Muted,true);
            label.Margin=new Thickness(4,16,0,8);
            return label;
        }
        internal static Border Card(UIElement child) {
            var box=UI.Box(UI.Paper,18,child,true);box.Padding=new Thickness(16,12,16,12);return box;
        }
        internal static Border Divider() {
            return new Border {Height=1,Background=UI.Line,Margin=new Thickness(0,9,0,9)};
        }
        static Grid OptionRow(string text,UIElement control) {
            var row=UI.Columns(91,-1);UI.Add(row,UI.Text(text));UI.Add(row,control,1);
            return row;
        }
        static UIElement MiniTheme(int type) {
            var scene=new Grid {Height=34,Width=66,Margin=new Thickness(0,0,0,5)};
            var dark=new SolidColorBrush(Color.FromRgb(47,47,50));
            var light=new SolidColorBrush(Color.FromRgb(219,219,222));
            Brush wallpaper=type==1?(Brush)light:dark;
            if (type==0) {
                var mix=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,.4)};
                mix.GradientStops.Add(new GradientStop(light.Color,.5));
                mix.GradientStops.Add(new GradientStop(dark.Color,.5));
                wallpaper=mix;
            }
            scene.Children.Add(UI.Box(wallpaper,7));
            var preview=UI.Columns(12,-1);
            preview.Margin=new Thickness(3,0,6,0);
            UI.Add(preview,UI.Icon(UI.Search,8,type==2?Brushes.White:Brushes.Black));
            var stroke=UI.Box(Brushes.Gray,1);stroke.Height=2;UI.Add(preview,stroke,1);
            var bar=UI.Box(type==2?Brushes.Black:Brushes.White,8,preview);
            bar.Height=13;bar.Width=46;
            scene.Children.Add(bar);
            return scene;
        }
        static Border Segments(string[] names,int selected,Action<int> change,bool themes,int disabled=-1) {
            var grid=new Grid();
            var highlight=UI.Box(UI.TabFace,10);
            var move=new TranslateTransform();highlight.RenderTransform=move;
            grid.Children.Add(highlight);Grid.SetColumn(highlight,selected);
            bool allDisabled=disabled==-2;
            if(allDisabled) highlight.Visibility=Visibility.Hidden;
            var labels=new TextBlock[names.Length];
            for(int j=0;j<names.Length;j++) {
                int index=j;
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                var stack=new StackPanel {VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
                if(themes) stack.Children.Add(MiniTheme(j));
                bool active=!allDisabled && j==selected;
                var label=UI.Text(names[j],14,active?UI.Ink:UI.Muted,active);
                label.HorizontalAlignment=HorizontalAlignment.Center;labels[j]=label;
                stack.Children.Add(label);
                var button=UI.Button(stack,delegate {
                    if(selected==index) return;
                    double dx=(selected-index)*highlight.ActualWidth+move.X;
                    labels[selected].Foreground=UI.Muted;labels[selected].FontWeight=FontWeights.Normal;
                    selected=index; label.Foreground=UI.Ink;label.FontWeight=FontWeights.SemiBold;
                    Grid.SetColumn(highlight,index);
                    UI.Animate(move,TranslateTransform.XProperty,dx,0,200);
                    change(index);
                },names[j],themes?76:40,calm:true);
                if(j==disabled || allDisabled) {button.IsEnabled=false;button.Opacity=allDisabled?.65:.42;button.Cursor=Cursors.Arrow;}
                UI.Add(grid,button,j);
            }
            var box=UI.Box(UI.TabTrack,13,grid);box.Padding=new Thickness(3);return box;
        }
        Grid RangeRow(string label,int min,int max,int step,Func<int> get,Action<int> set,Func<int,string> format) {
            var line=UI.Columns(76,-1,64);
            var value=UI.Text("",14,UI.Muted);
            value.HorizontalAlignment=HorizontalAlignment.Right;
            var row=UI.Columns(39,-1,39);
            var track=new Canvas {Height=42,Background=Brushes.Transparent,Cursor=Cursors.Hand};
            var rail=UI.Box(UI.Line,3);
            var fill=UI.Box(UI.Ink,3);
            var knob=UI.Box(UI.Paper,13);
            rail.Height=fill.Height=5;
            Canvas.SetTop(rail,19);Canvas.SetTop(fill,19);
            knob.Width=knob.Height=22;knob.BorderBrush=UI.Ink;knob.BorderThickness=new Thickness(3);
            Canvas.SetTop(knob,10);
            track.Children.Add(rail);track.Children.Add(fill);track.Children.Add(knob);
            Action<bool> draw=delegate(bool animate) {
                value.Text=format(get());
                double x=Math.Max(0,track.ActualWidth-22)*(get()-min)/(max-min);
                if(animate) {
                    UI.Animate(knob,Canvas.LeftProperty,Canvas.GetLeft(knob),x,120);
                    UI.Animate(fill,WidthProperty,fill.Width,x+11,120);
                } else {Canvas.SetLeft(knob,x);fill.Width=x+11;}
            };
            Action<int> change=delegate(int n) {
                n=Math.Max(min,Math.Min(max,n));
                if(n==get()) return;
                set(n);draw(!track.IsMouseCaptured);
                if(!track.IsMouseCaptured) Save();
            };
            Action<MouseEventArgs> move=delegate(MouseEventArgs e) {
                if(track.ActualWidth>22) change(min+step*(int)Math.Round((e.GetPosition(track).X-11)*
                    (max-min)/step/(track.ActualWidth-22)));
            };
            UI.Add(row,UI.Button(UI.Icon("M5 12 H19",18),()=>change(get()-step),"减小"+label));
            UI.Add(row,track,1);
            UI.Add(row,UI.Button(UI.Icon("M5 12 H19 M12 5 V19",18),()=>change(get()+step),"增大"+label),2);
            track.SizeChanged+=delegate {rail.Width=track.ActualWidth;draw(false);};
            track.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e) {
                if(track.CaptureMouse()) move(e);
                e.Handled=true;
            };
            track.MouseMove+=delegate(object s,MouseEventArgs e) {if(track.IsMouseCaptured) move(e);};
            track.MouseLeftButtonUp+=delegate {track.ReleaseMouseCapture();};
            track.LostMouseCapture+=delegate {Save();};
            Stylus.SetIsPressAndHoldEnabled(track,false);
            Stylus.SetIsFlicksEnabled(track,false);
            UI.Add(line,UI.Text(label));UI.Add(line,row,1);UI.Add(line,value,2);
            draw(false);
            return line;
        }
        internal static Button Toggle(string label,Func<bool> enabled,Action toggle) {
            var switchRail=UI.Box(UI.Base,16);
            var thumb=UI.Box(UI.Ink,12);
            switchRail.Width=52;switchRail.Height=30;
            thumb.Width=thumb.Height=22;thumb.HorizontalAlignment=HorizontalAlignment.Left;
            thumb.Margin=new Thickness(4,0,0,0);
            var position=new TranslateTransform(enabled()?22:0,0);
            thumb.RenderTransform=position; switchRail.Child=thumb;
            Action update=delegate {
                switchRail.Background=enabled()?UI.Ink:UI.Line;
                thumb.Background=enabled()?UI.Paper:UI.Muted;
                UI.Animate(position,TranslateTransform.XProperty,position.X,enabled()?22:0);
            };
            update();
            var b=UI.Button(switchRail,delegate {
                toggle();
                update();
            },label,40,calm:true);
            b.Width=58;
            return b;
        }
    }
}
