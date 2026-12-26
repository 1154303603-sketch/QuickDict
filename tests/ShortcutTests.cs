using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace QuickDict {
    sealed partial class Settings {
        void HoverPreview(Button button,string name,bool primary) {
            var face=(Border)System.Windows.Media.VisualTreeHelper.GetChild(button,0);
            var bounds=face.RenderSize;
            var fill=button.Background;
            button.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
                RoutedEvent=MouseEnterEvent});
            Tests.Pump(145);
            Tests.Render((Border)Content,Width,Height,name);
            Tests.Check(face.RenderSize==bounds && bounds.Height==button.ActualHeight &&
                face.CornerRadius.TopLeft==(primary?13:15) && button.Margin.Top==0 &&
                (primary?face.Background==UI.Ink && button.Opacity<1 && ((TextBlock)button.Content).Foreground==UI.Paper:
                    face.Background==UI.Hover),"single hover surface");
            button.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
                RoutedEvent=MouseLeaveEvent});
            Tests.Pump(145);
            Tests.Check(button.Background==fill && button.Opacity==1,"restore after hover");
        }
        void CheckFrame(double scale) {
            int w=(int)Math.Ceiling(Width*scale),h=(int)Math.Ceiling(Height*scale);
            var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(w,h,96*scale,96*scale,
                System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render((Border)Content);
            var data=new byte[w*h*4];
            bitmap.CopyPixels(data,w*4,0);
            // Integrate ink coverage across a 45-degree arc and the straight edge.
            // One-pixel samples alone vary significantly with subpixel alignment.
            double straight=0,corner=0;
            for(int y=0;y<50*scale;y++) for(int x=0;x<110*scale;x++) {
                double px=(x+.5)/scale,py=(y+.5)/scale;
                int pos=(y*w+x)*4;
                double coverage=(data[pos]-UI.Base.Color.B*data[pos+3]/255.0)/(UI.Ink.Color.B-UI.Base.Color.B);
                if(px>=60 && px<100 && py<19) straight+=coverage;
                double dx=39-px,dy=39-py;
                if(dx>0 && dy>0 && Math.Abs(Math.Sqrt(dx*dx+dy*dy)-24.5)<3) corner+=coverage;
            }
            double ratio=corner/(Math.PI*24.5/2)/(straight/40);
            Console.WriteLine("Corner / straight at "+scale+": "+ratio.ToString("F2"));
            Tests.Check(ratio>.88 && ratio<1.15,"consistent corner coverage");
        }
        public void CheckShortcutLayout(string suffix) {
            Tests.Pump(210);
            Tests.Render((Border)Content,Width,Height,"home-"+suffix);
            CheckFrame(1);CheckFrame(1.25);CheckFrame(1.5);
            Tests.Check(home.Children.Count==7 && scroll.ScrollableHeight==0,"six settings categories fit");
            for(int i=1;i<home.Children.Count;i++) {
                var row=(Grid)((Button)home.Children[i]).Content;
                var icon=(Border)row.Children[0];
                var text=(StackPanel)row.Children[1];
                var description=((TextBlock)text.Children[1]).Text;
                Tests.Check(!description.Contains("px") && !description.Contains("配置") &&
                    !description.Contains("Edge 语音") && !description.Contains("Windows") &&
                    !description.Contains(AiOptions.Names[prefs.Ai.Index]),"static category description");
                double gap=text.TranslatePoint(new Point(),row).X-icon.TranslatePoint(new Point(icon.ActualWidth,0),row).X;
                Tests.Check(Math.Abs(gap-14)<1.1,"icon and text spacing");
                Tests.Check(row.Margin.Left==row.Margin.Right,"equal row insets");
            }
            Tests.Check(feedback.Text=="","no footer label");
            Tests.FindButton(home,"查词设置").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Pump(370);
            Tests.Render((Border)Content,Width,Height,"lookup-settings-"+suffix);
            Tests.Check(scroll.ScrollableWidth==0 && Tests.FindButton(translationSettingsPage,"启用截图识别")==null,"OCR not on lookup page");
            int saved=0;
            var lookup=(StackPanel)translationSettingsPage.Children[1];
            lookup.Children.RemoveAt(lookup.Children.Count-1);
            var card=DirectTranslationCard(()=>saved++);
            lookup.Children.Add(card);
            var content=(StackPanel)card.Child;
            var toggle=(Button)((Grid)content.Children[0]).Children[1];
            var interval=(Border)content.Children[1];
            toggle.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=MouseEnterEvent});
            Tests.Check(toggle.Background==System.Windows.Media.Brushes.Transparent && toggle.RenderTransform.Value.IsIdentity,"switch hover is transparent");
            Tests.Check(prefs.DoubleEnter && interval.Visibility==Visibility.Visible,"double Enter on by default");
            prefs.DoublePressMs=700;
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(240);
            Tests.Render((Border)Content,Width,Height,"lookup-disabled-"+suffix);
            Tests.Check(!prefs.DoubleEnter && interval.Visibility==Visibility.Collapsed && saved==1,"interval hidden");
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(240);
            Tests.Render((Border)Content,Width,Height,"lookup-restored-"+suffix);
            toggle.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=MouseEnterEvent});
            Tests.Check(toggle.Background==System.Windows.Media.Brushes.Transparent && toggle.RenderTransform.Value.IsIdentity,"switch hover is transparent");
            Tests.Check(prefs.DoubleEnter && interval.Visibility==Visibility.Visible && interval.ActualHeight==44 &&
                saved==2 && prefs.DoublePressMs==700,"interval restored");
            Tests.FindButton(translationSettingsPage,"返回设置").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Check(scroll.Content==home,"lookup returns home");
            ((Button)home.Children[home.Children.Count-1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Pump(390);
            var about=(StackPanel)scroll.Content;
            var sections=(Grid)((Border)about.Children[5]).Child;
            Tests.Check(about.Children[3] is Grid,"website links immediately follow the app name");
            Tests.Check((Uri)Tests.FindButton(about,"官方网站").Tag==new Uri(Site) &&
                (Uri)Tests.FindButton(about,"使用文档").Tag==new Uri(Docs),"website and guide links");
            Tests.Check(VocabularyLabel().Contains("770,106") && BuildLabel()=="版本 "+Release.Version &&
                typeof(Settings).Assembly.GetName().Version.ToString(Release.Numeric.Split('.').Length)==Release.Numeric,"about metadata");
            for(int i=0;i<3;i++) {
                ((Button)sections.Children[i+1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Tests.Pump(245);
                Tests.Render((Border)Content,Width,Height,"about-"+suffix+"-"+i);
                Tests.Check(!IsVisible && scroll.ScrollableWidth==0 && scroll.ScrollableHeight==0,"about fits "+i);
            }
            ((Button)((Grid)about.Children[0]).Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Pump(360);
            Tests.Check(scroll.Content==home && pageHost.Children.Count==1,"about returns to settings");
            ShowStartup();Tests.Pump(90);
            Tests.Render((Border)Content,Width,Height,"forward-"+suffix);
            Tests.Check(pageHost.Children.Count==2,"push uses two moving pages");
            Tests.Pump(290);
            Tests.Render((Border)Content,Width,Height,"general-"+suffix);
            Tests.Check(!IsVisible && scroll.ScrollableWidth==0 && scroll.ScrollableHeight==0,"general fits");
            Tests.Check(Tests.FindButton(startupPage,"查词设置")==null,"lookup removed from general");
            Tests.Check(Tests.FindButton(home,"组件管理设置")==null,"no duplicate components shortcut");
            var packs=Tests.FindButton(startupPage,"组件管理");
            Tests.Check(startupPage.Children.IndexOf(packs)==startupPage.Children.IndexOf(Tests.FindButton(startupPage,"软件更新"))+1,"components follows updates");
            packs.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Check(scroll.Content==componentPage && (Uri)Tests.FindButton(componentPage,"如何迁移组件").Tag==new Uri(TransferGuide),"component docs");
            Tests.FindButton(componentPage,"返回设置").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Check(scroll.Content==startupPage,"components returns to general");
            Tests.Check(Tests.FindButton(startupPage,"快捷键设置")==null,"no separate shortcut category");
            Tests.Check(!scroll.Focusable && scroll.FocusVisualStyle==null,"no stock focus rectangle");
            Action<int> rebind=value=>{prefs.Shortcut=value;RefreshShortcut(null);};
            ShowLookup();Tests.Pump(355);
            Tests.Render((Border)Content,Width,Height,"shortcut-"+suffix);
            Tests.Check(scroll.ScrollableWidth==0 && scroll.Content==translationSettingsPage && languageTab==0 && !editingOcr,
                "shortcut moved into lookup");
            Tests.Check(prefs.Shortcut==LookupShortcut.Initial && !prefs.UseFixedLookup &&
                Tests.FindButton(translationSettingsPage,"录制唤出快捷键")!=null && Tests.FindButton(translationSettingsPage,"录制截图快捷键")==null,"default Alt P opens from orb");
            Tests.Check(!keyStatus.IsEnabled && keyLabel.Text=="Alt + P","normal shortcut indicator");
            RefreshShortcut(LookupShortcut.Conflict,0x779);
            Tests.Check(keyStatus.IsEnabled && keyLabel.Text==LookupShortcut.Label(0x779),"conflict marked");
            keyStatus.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
                RoutedEvent=MouseEnterEvent});
            Tests.Check(keyHint.Text=="快捷键被占用","hover shows conflict");
            keyStatus.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
                RoutedEvent=MouseLeaveEvent});
            Tests.Check(keyHint.Text==LookupShortcut.Conflict,"restore after hover");
            keyStatus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Check(keyHint.Text=="快捷键被占用","tap shows conflict");
            Tests.Render((Border)Content,Width,Height,"shortcut-busy-"+suffix);
            recording=true;RefreshShortcut(null);
            Tests.Check(FinishCurrentShortcut(prefs.Shortcut) && !recording && keyLabel.Text==LookupShortcut.Label(prefs.Shortcut),
                "record shortcut cancellation");
            prefs.ShowOrb=false;
            ShowLookup();rebindShortcut=rebind;Tests.Pump(350);
            var shortcutPage=(StackPanel)translationSettingsPage.Children[1];
            Tests.Render((Border)Content,Width,Height,"shortcut-fixed-"+suffix);
            var positions=(StackPanel)((Border)shortcutPage.Children[3]).Child;
            var choices=(Grid)((Border)positions.Children[0]).Child;
            Tests.Check(prefs.UseFixedLookup && !prefs.FixedLookup && !((Button)choices.Children[1]).IsEnabled &&
                locationMap.ActualWidth>100,"orb unavailable with hidden button");
            MoveLocation(new Point(locationMap.ActualWidth*.70,locationMap.Height*.35));
            Tests.Check(prefs.LookupX==700 && prefs.LookupY==350,"custom anchor");
            prefs.Shortcut=LookupShortcut.Enabled|0x779;
            var keyGrid=(Grid)((StackPanel)((Border)shortcutPage.Children[1]).Child).Children[0];
            ((Button)keyGrid.Children[3]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Check(prefs.Shortcut==LookupShortcut.Initial && keyLabel.Text=="Alt + P","reset to Alt P");
            MoveLocation(new Point(locationMap.ActualWidth*.5+6,locationMap.Height*.5-7));
            Tests.Check(prefs.LookupX==500 && prefs.LookupY==500,"snap both axes");
            MoveLocation(new Point(locationMap.ActualWidth*.5+11,locationMap.Height*.25));
            Tests.Check(prefs.LookupX==500 && prefs.LookupY==250,"follow guide");
            MoveLocation(new Point(locationMap.ActualWidth*.5+19,locationMap.Height*.25));
            Tests.Check(prefs.LookupX>500,"release guide");
            prefs.ShowOrb=true;
            Tests.Check(!prefs.UseFixedLookup,"restore orb preference");
            ShowStartup();Tests.Pump(355);
            ShowHome();Tests.Pump(80);
            Tests.Render((Border)Content,Width,Height,"pop-"+suffix);
            ShowStartup();Tests.Pump(55);ShowHome();Tests.Pump(370);
            Tests.Check(pageHost.Children.Count==1 && scroll.Content==home,"interrupted slides clean up");
            ShowAppearance();Tests.Pump(355);
            Tests.Render((Border)Content,Width,Height,"appearance-"+suffix);
            Tests.Check(scroll.ScrollableWidth==0 && scroll.ScrollableHeight==0,"appearance fits");
            var orbCard=OrbCard(delegate{});
            appearancePage.Children.RemoveAt(4);appearancePage.Children.Insert(4,orbCard);
            var panel=(StackPanel)orbCard.Child;
            var orbToggle=(Button)((Grid)panel.Children[0]).Children[1];
            orbToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(290);
            Tests.Render((Border)Content,Width,Height,"orb-hidden-"+suffix);
            Tests.Check(!prefs.ShowOrb && panel.Children[1].Visibility==Visibility.Collapsed && prefs.UseFixedLookup,
                "hide size when orb disabled");
            orbToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(290);
            Tests.Check(prefs.ShowOrb && panel.Children[1].Visibility==Visibility.Visible,"restore size");
            ShowHome();Tests.Pump(350);
            Tests.FindButton(home,"朗读设置").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(240);
            Tests.Render((Border)Content,Width,Height,"voice-"+suffix);
            Tests.Check(Tests.FindButton(translationSettingsPage,"朗读指南")!=null && languageTab==2 && Tests.FindButton(translationSettingsPage,"Edge 语音")!=null && scroll.ScrollableWidth==0,"voice tab");
            ShowHome();Tests.Pump(320);
            Tests.FindButton(home,"翻译设置").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(380);
            Tests.Render((Border)Content,Width,Height,"ai-features-"+suffix);
            var offlineMode=Tests.FindButton(translationSettingsPage,"离线");
            var onlineMode=Tests.FindButton(translationSettingsPage,"在线");
            var offlineLabel=(TextBlock)((StackPanel)offlineMode.Content).Children[0];
            var onlineLabel=(TextBlock)((StackPanel)onlineMode.Content).Children[0];
            Tests.Check(!offlineMode.IsEnabled && !onlineMode.IsEnabled && offlineMode.Opacity==onlineMode.Opacity &&
                offlineLabel.Foreground==onlineLabel.Foreground && offlineLabel.FontWeight==onlineLabel.FontWeight &&
                offlineLabel.FontWeight==FontWeights.Normal,"unavailable translation modes have identical neutral labels");
            var onlineSetup=Tests.FindButton(translationSettingsPage,"设置在线翻译");
            var offlineSetup=Tests.FindButton(translationSettingsPage,"启用离线翻译引擎");
            Tests.Check(((TextBlock)((StackPanel)onlineSetup.Parent).Children[0]).Text=="在线翻译未设置。" &&
                Math.Abs(onlineSetup.TranslatePoint(new Point(),translationSettingsPage).X-
                    offlineSetup.TranslatePoint(new Point(),translationSettingsPage).X)<1,"setup links aligned for missing engines");
            onlineSetup.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Check(scroll.Content==aiFeaturesPage && !prefs.AiTranslation,"online setup opens without switching on");
            Tests.FindButton(aiFeaturesPage,"返回设置").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Check(Tests.FindButton(translationSettingsPage,"启用截图识别")==null && scroll.ScrollableWidth==0,"translation menu separate from OCR controls");
            Tests.FindButton(translationSettingsPage,"截图识别").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(360);
            Tests.Check(scroll.Content==ocrPage && Tests.FindButton(ocrPage,"启用截图识别")!=null &&
                Tests.FindButton(ocrPage,"长按/右键悬浮按钮")!=null,"OCR gesture control");
            Tests.Check((Uri)Tests.FindButton(ocrPage,"截图识别指南").Tag==new Uri(Docs+"guide/ocr.html"),"OCR guide destination");
            Tests.Render((Border)Content,Width,Height,"ocr-settings-"+suffix);
            Tests.Check(scroll.ScrollableWidth==0 && Tests.FindButton(ocrPage,"Windows OCR").IsEnabled &&
                !Tests.FindButton(ocrPage,"RapidOCR").IsEnabled,"only available OCR engines enabled");
            Tests.FindButton(ocrPage,"安装截图识别 · RapidOCR").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(360);
            Tests.Check(scroll.Content==componentPage && componentFocus=="ocr" && !jobs.Active,"OCR installation link only opens components");
            ReturnFromComponents();Tests.Pump(360);
            Tests.Check(scroll.Content==ocrPage,"return to OCR settings");
            var ocrButton=Tests.FindButton(ocrPage,"录制截图快捷键");
            Tests.Check(ocrButton!=null && editingOcr && keyLabel.Text=="Alt + O" &&
                !keyStatus.IsEnabled && keyHint.Visibility==Visibility.Collapsed &&
                ((System.Windows.Media.SolidColorBrush)statusDot.Background).Color.G==185,"OCR green dot without redundant text");
            ocrButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Check(FinishCurrentShortcut(prefs.Shortcut) && !recording && keyStatus.IsEnabled &&
                prefs.OcrKey==Preferences.OcrDefault && ((System.Windows.Media.SolidColorBrush)statusDot.Background).Color.R==240,
                "lookup shortcut conflicts, OCR saved key retained");
            keyStatus.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=MouseEnterEvent});
            Tests.Check(keyHint.Text==BusyHint && keyHint.Visibility==Visibility.Visible,"OCR conflict hover");
            keyStatus.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=MouseLeaveEvent});
            keyStatus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Check(keyHint.Text==BusyHint,"OCR conflict tap");
            scroll.ScrollToEnd();Tests.Pump(180);
            Tests.Render((Border)Content,Width,Height,"ocr-busy-"+suffix);
            ocrButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Check(FinishCurrentShortcut(prefs.OcrKey) && !keyStatus.IsEnabled && keyLabel.Text=="Alt + O","restore OCR key");
            ocrButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RefreshOcrEngines();
            Tests.Check(recording && Tests.FindButton(ocrPage,"录制截图快捷键")==ocrButton,"component refresh keeps active OCR recorder");
            scroll.ScrollToTop();Tests.Pump(120);
            Tests.FindButton(ocrPage,"返回设置").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Check(!recording && scroll.Content==translationSettingsPage && Tests.FindButton(translationSettingsPage,"启用在线翻译")==null,"leaving OCR cancels recording");
            Tests.FindButton(translationSettingsPage,"在线翻译").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Check(scroll.Content==aiFeaturesPage && !recording,"online translation page");
            ShowAiFeatures(delegate{});Tests.Pump(350);
            var useAi=Tests.FindButton(aiFeaturesPage,"启用在线翻译");
            Tests.Check(!prefs.AiTranslation && !prefs.AiEnabled,"translation off by default");
            useAi.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(270);
            Tests.Check(!prefs.AiEnabled && prefs.AiTranslation,"unconfigured model remains disabled");
            Tests.Render((Border)Content,Width,Height,"ai-enabled-"+suffix);
            Tests.Check((Uri)Tests.FindButton(aiFeaturesPage,"如何申请 API 密钥").Tag==new Uri(ApiGuide),"direct API chapter");
            Tests.Check(Tests.FindButton(aiFeaturesPage,"恢复默认提示词")!=null && scroll.ScrollableWidth==0,"inline prompt");
            Tests.FindButton(aiFeaturesPage,"自定义").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Pump(220);
            var test=Tests.FindButton(aiFeaturesPage,"测试连接");
            var save=Tests.FindButton(aiFeaturesPage,"保存设置");
            test.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=MouseEnterEvent});
            Tests.Render((Border)Content,Width,Height,"ai-test-hover-"+suffix);
            var l=test.TranslatePoint(new Point(),aiFeaturesPage);
            var r=save.TranslatePoint(new Point(),aiFeaturesPage);
            Tests.Check(test.Background==UI.Hover && l.Y==r.Y && Math.Abs(r.X-l.X-test.ActualWidth-12)<1 &&
                test.ActualHeight==save.ActualHeight && scroll.ScrollableWidth==0,"model actions align");
            scroll.ScrollToEnd();Tests.Pump(160);
            Tests.Render((Border)Content,Width,Height,"save-"+suffix);
            Tests.FindButton(aiFeaturesPage,"返回设置").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Check(scroll.Content==translationSettingsPage,"AI returns to translation settings");
            Tests.FindButton(translationSettingsPage,"离线翻译引擎").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(360);
            Tests.Check(scroll.Content==offlinePage && !prefs.HyPreload && !prefs.UseHy && scroll.ScrollableWidth==0 &&
                !Tests.FindButton(offlinePage,"OPUS-MT").IsEnabled && !Tests.FindButton(offlinePage,"Hy 1.5").IsEnabled &&
                !Tests.FindButton(offlinePage,"启动时预加载").IsVisible,"absent model listed but disabled");
            Tests.Check((Uri)Tests.FindButton(offlinePage,"引擎选择指南").Tag==new Uri(Docs+"guide/engines.html"),"engine guide destination");
            Tests.Render((Border)Content,Width,Height,"offline-"+suffix);
            Tests.FindButton(offlinePage,"安装离线翻译 · Hy 1.5").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Check(scroll.Content==componentPage && componentFocus=="hy" && !jobs.Active,"model link targets Hunyuan without downloading");
            ReturnFromComponents();Tests.Pump(350);
            Tests.Check(scroll.Content==offlinePage,"back to offline engines");
            Tests.FindButton(offlinePage,"返回设置").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            bool alternate=false;
            var engines=EngineCard(new Engine("first","","",true),new Engine("second","","",true),false,x=>alternate=x,null);
            Tests.FindButton(engines,"second").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Check(alternate,"can select installed alternative");
            Tests.FindButton(engines,"first").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Check(!alternate,"can restore first engine");
            Tests.FindButton(translationSettingsPage,"启用离线翻译引擎").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Check(scroll.Content==offlinePage && !jobs.Active,"enable opens the engine chooser, not a download");
            Tests.FindButton(offlinePage,"安装离线翻译 · OPUS-MT").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Check(scroll.Content==componentPage && componentFocus=="translation" && !jobs.Active,"install opens components without downloading");
            Tests.Render((Border)Content,Width,Height,"install-"+suffix);
            Tests.Check(scroll.VerticalOffset==0,"installation target starts in view");
            ReturnFromComponents();Tests.Pump(350);
            Tests.Check(scroll.Content==offlinePage,"OPUS returns to engine chooser");
            Tests.FindButton(offlinePage,"返回设置").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Check(scroll.Content==translationSettingsPage,"back to translation");
            Close();
        }
    }
    sealed partial class Floating {
        [DllImport("user32.dll",EntryPoint="SendMessageW")]
        static extern IntPtr DeliverShortcut(IntPtr target,int message,IntPtr id,IntPtr data);
        public void CheckShortcut() {
            var desktop=new System.Drawing.Rectangle(-1600,-200,3520,1280);
            var monitor=new System.Drawing.Rectangle(-1600,-200,1600,900);
            var hint=CaptureSheet.HintBounds(monitor,desktop);
            Tests.Check(hint.Right==1588 && hint.Bottom==888 && CaptureSheet.CancelBounds(hint).Contains(1565,865) &&
                !CaptureSheet.CancelBounds(hint).Contains(1565,25),"lower-right OCR hint and close target on offset monitor");
            Tests.Check(!LookupShortcut.Valid(65) && !LookupShortcut.Valid(123) &&
                LookupShortcut.Valid(117) && LookupShortcut.Label(LookupShortcut.Default)=="Alt + P" &&
                !LookupShortcut.Valid(0x020d),"valid keys");
            PrepareOrb();
            var area=Area(new Point(0,0));
            Tests.Check(center==Placement.Dock(area,area.BottomLeft,prefs.Size) && !prefs.UseFixedLookup,"initial bottom left");
            prefs.ShowOrb=false;
            var standard=Placement.Fixed(new Rect(0,0,1536,816),prefs.LookupX,prefs.LookupY);
            Tests.Check(Math.Abs(standard.Left+standard.Width/2-768)<1 && Math.Abs(standard.Top+29-180)<1,
                "fixed default upper center");
            var bottom=Placement.Fixed(new Rect(-1600,0,1600,800),1000,1000);
            Tests.Check(bottom.Up && bottom.Left+bottom.Width<=-19 && bottom.Top+58<=781,"clamped other screen");
            var before=center;
            Summon();
            Tests.Check(!expanded && fixedBar!=null && fixedBar.expanded && !fixedBar.moving &&
                !fixedBar.IsVisible && fixedBar.capsule.Face.Value.Width==fixedBar.layout.Width &&
                center==before,"instant fixed bar leaves orb in place");
            fixedBar.input.Text="tru";Tests.Pump(370);
            Tests.Check(fixedBar.choices.Count>0 && fixedBar.choices[0].Word=="true","fixed predictions");
            Tests.Render(fixedBar.stage,Width,Height,"fixed");
            fixedBar.Fold();
            prefs.SelectionLookup=false;
            SummonText("Please translate",false,true);Tests.Pump(370);
            Tests.Check(fixedBar.live && fixedBar.input.SelectedText=="Please translate" && fixedBar.choices.Count==0 &&
                fixedBar.aiJob==null && fixedBar.translating==null && fixedBar.offlineText==null && !fixedBar.IsVisible,"OCR enters translation, selected and unsent");
            prefs.SelectionLookup=true;
            fixedBar.Fold();prefs.LookupX=750;prefs.LookupY=900;Summon();
            Tests.Check(fixedBar.layout.Up && fixedBar.input.Text=="" && !fixedBar.moving,"custom position immediate reopen");
            fixedBar.Fold();
            foreach(int length in new[]{380,720,440}) {
                prefs.LookupWidth=length;
                prefs.AlwaysOnTop=length!=380;
                ApplyPreferences();
                Summon();
                Tests.Check(!IsVisible && !fixedBar.IsVisible && Topmost==prefs.AlwaysOnTop &&
                    fixedBar.Topmost==Topmost && !pinWatch.IsEnabled,"topmost tracks toggle without showing");
                Tests.Check(layout.Width==length && fixedBar.layout.Width==length &&
                    fixedBar.results.Width==length && fixedBar.capsule.Face.Value.Width==length &&
                    fixedBar.BarX>=0 && fixedBar.BarX+length<=fixedBar.Width,"both windows honor width");
                fixedBar.Fold();
            }
            Tests.Check(Placement.Fixed(new Rect(0,0,480,720),500,220,720).Width==442,"narrow screen clamp");
            prefs.ShowOrb=true;prefs.FixedLookup=false;
            var other=new Window {ShowInTaskbar=false,ShowActivated=false};
            int first=LookupShortcut.Enabled|0x779,second=LookupShortcut.Enabled|0x77a;
            int saved=0;
            using(var a=new LookupShortcut(this,LookupShortcut.Default,Summon))
            using(var b=new LookupShortcut(other,LookupShortcut.Default,delegate {})) {
                Tests.Check(!a.Active && !b.Active,"explicitly disabled shortcuts not registered");
                Tests.Check(a.Apply(first,v=>{saved=v;return true;})==null && saved==first && a.Active,"register");
                Tests.Check(b.Apply(first,null)!=null && !b.Active,"duplicate detected");
                int stored=first & ~LookupShortcut.Enabled;
                b.Apply(stored,null);
                Tests.Check(b.Apply(first,v=>{stored=v;return true;})!=null && !b.Active && stored==first,
                    "conflict during re-enable keeps shortcut editable");
                Tests.Check(b.Apply(first & ~LookupShortcut.Enabled,v=>{stored=v;return true;})==null &&
                    stored==(first & ~LookupShortcut.Enabled),"can disable after conflict");
                Tests.Check(b.Apply(second,null)==null && a.Apply(second,null)!=null,"preserve on conflict");
                Tests.Check(b.Apply(LookupShortcut.Default,null)==null && a.Apply(second,v=>false)!=null,"save rollback");
                // Deliver directly to this invisible test HWND. No system keyboard input.
                DeliverShortcut(handle,0x312,new IntPtr(0x5144),new IntPtr((0x79<<16)|7));
                Tests.Pump(490);
                Tests.Check(expanded && input!=null && !IsVisible,"opens existing hidden bar");
                input.Text="tru";Tests.Pump(260);
                Tests.Check(a.Apply(second,null)==null && b.Apply(first,null)==null,"rebind frees original");
                DeliverShortcut(handle,0x312,new IntPtr(0x5145),new IntPtr((0x7a<<16)|7));
                Tests.Check(input.Text=="tru" && !IsVisible,"preserve active query");
                Tests.Check(a.Apply(LookupShortcut.Default,null)==null && !a.Active,"turn off");
                Tests.Check(b.Apply(second,null)==null,"released key available");
            }
            other.Close();Fold();Tests.Pump(350);Cleanup();Close();
            new Settings(new Preferences(),delegate{},delegate{}).CheckShortcutLayout("light");
            UI.Theme(2);Tests.Pump(240);
            new Settings(new Preferences {Shortcut=LookupShortcut.Enabled|LookupShortcut.Default},delegate{},delegate{})
                .CheckShortcutLayout("dark");
            Console.WriteLine("PASS: shortcut registration, conflict, rollback, rebind, hidden lookup, 14px gaps, both themes");
        }
    }
}
