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
            Tests.Check(home.Children.Count==7,"header and six entries only");
            for(int i=1;i<home.Children.Count;i++) {
                var row=(Grid)((Button)home.Children[i]).Content;
                var icon=(Border)row.Children[0];
                var text=(StackPanel)row.Children[1];
                var description=((TextBlock)text.Children[1]).Text;
                Tests.Check(!description.Contains("px") && !description.Contains("配置") &&
                    !description.Contains("晓晓") && !description.Contains("Windows") &&
                    !description.Contains(AiOptions.Names[prefs.Ai.Index]),"static category description");
                double gap=text.TranslatePoint(new Point(),row).X-icon.TranslatePoint(new Point(icon.ActualWidth,0),row).X;
                Tests.Check(Math.Abs(gap-14)<1.1,"icon and text spacing");
                Tests.Check(row.Margin.Left==row.Margin.Right,"equal row insets");
            }
            Tests.Check(feedback.Text=="","no footer label");
            ((Button)home.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Pump(370);
            Tests.Render((Border)Content,Width,Height,"lookup-settings-"+suffix);
            Tests.Check(scroll.ScrollableWidth==0 && scroll.ScrollableHeight==0,"lookup page fits");
            int saved=0;
            var lookup=(StackPanel)scroll.Content;
            lookup.Children.RemoveAt(lookup.Children.Count-1);
            var card=DirectTranslationCard(()=>saved++);
            lookup.Children.Add(card);
            var content=(StackPanel)card.Child;
            var toggle=(Button)((Grid)content.Children[0]).Children[1];
            var interval=(Border)content.Children[1];
            Tests.Check(prefs.DoubleEnter && interval.Visibility==Visibility.Visible,"double Enter on by default");
            prefs.DoublePressMs=700;
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(240);
            Tests.Render((Border)Content,Width,Height,"lookup-disabled-"+suffix);
            Tests.Check(!prefs.DoubleEnter && interval.Visibility==Visibility.Collapsed && saved==1,"interval hidden");
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(240);
            Tests.Render((Border)Content,Width,Height,"lookup-restored-"+suffix);
            Tests.Check(prefs.DoubleEnter && interval.Visibility==Visibility.Visible && interval.ActualHeight==44 &&
                saved==2 && prefs.DoublePressMs==700,"interval restored");
            ShowHome();Tests.Pump(350);
            ((Button)home.Children[home.Children.Count-1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Pump(390);
            var about=(StackPanel)scroll.Content;
            var sections=(Grid)((Border)about.Children[5]).Child;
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
            HoverPreview((Button)startupPage.Children[startupPage.Children.Count-1],"shortcut-hover-"+suffix,false);
            Tests.Check(!scroll.Focusable && scroll.FocusVisualStyle==null,"no stock focus rectangle");
            Action<int> rebind=value=>{prefs.Shortcut=value;RefreshShortcut(null);};
            ShowShortcuts(rebind);Tests.Pump(355);
            Tests.Render((Border)Content,Width,Height,"shortcut-"+suffix);
            Tests.Check(scroll.ScrollableWidth==0 && scroll.ScrollableHeight==0 && scroll.Content==shortcutPage,
                "shortcut settings fit their own page");
            Tests.Check(prefs.Shortcut==LookupShortcut.Initial && !prefs.UseFixedLookup &&
                shortcutPage.Children.Count==4,"default Alt P opens from orb");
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
            Tests.Check(FinishCurrentShortcut() && !recording && keyLabel.Text==LookupShortcut.Label(prefs.Shortcut),
                "record shortcut cancellation");
            prefs.ShowOrb=false;
            ShowShortcuts(rebind);Tests.Pump(350);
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
            ((Button)home.Children[5]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Render((Border)Content,Width,Height,"ai-features-"+suffix);
            Tests.Check(scroll.Content==aiFeaturesPage,"AI category");
            var topCard=(Border)aiFeaturesPage.Children[1];
            var modelCard=Tests.FindButton(aiFeaturesPage,"AI 设置");
            var translateCard=Tests.FindButton(aiFeaturesPage,"AI 翻译");
            var group=(StackPanel)topCard.Child;
            Tests.Check(group.Children.Count==3 && ((Border)group.Children[1]).Height==1 &&
                Tests.FindButton(group.Children[0],"使用 AI 功能")!=null && group.Children[2]==modelCard &&
                translateCard.TranslatePoint(new Point(),topCard).Y>=topCard.ActualHeight+9,
                "one AI card with a divider and separate translation card");
            ShowAiFeatures(delegate{});Tests.Pump(350);
            var useAi=Tests.FindButton(aiFeaturesPage,"使用 AI 功能");
            Tests.Check(!prefs.UseAi && !prefs.AiTranslation,"both switches off by default");
            useAi.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Check(prefs.UseAi && !prefs.AiEnabled,"master alone cannot send translations");
            Tests.FindButton(aiFeaturesPage,"AI 设置").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Render((Border)Content,Width,Height,"ai-model-"+suffix);
            Tests.Check(scroll.Content==aiModelPage && scroll.ScrollableHeight==0,"AI model settings page");
            ShowAiFeatures(delegate{});Tests.Pump(350);
            Tests.FindButton(aiFeaturesPage,"AI 翻译").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(350);
            Tests.Render((Border)Content,Width,Height,"ai-disabled-"+suffix);
            var aiDetails=(Border)aiTranslationPage.Children[2];
            var aiToggle=(Button)((Grid)((Border)aiTranslationPage.Children[1]).Child).Children[1];
            Tests.Check(!prefs.AiEnabled && aiDetails.Visibility==Visibility.Collapsed,"AI defaults off");
            aiToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(270);
            Tests.Render((Border)Content,Width,Height,"save-"+suffix);
            var aiPage=(StackPanel)aiDetails.Child;
            var prompt=(TextBox)((Border)aiPage.Children[2]).Child;
            Tests.Check(prefs.AiEnabled && aiDetails.Visibility==Visibility.Visible && prompt.ActualHeight>0 &&
                prompt.Text==prefs.Ai.Prompt && aiDetails.ActualHeight>=aiPage.DesiredSize.Height-1,"AI prompt fully revealed");
            Tests.Check(scroll.ScrollableHeight==0 && scroll.ScrollableWidth==0,"AI settings fit");
            var footer=(Grid)aiPage.Children[aiPage.Children.Count-1];
            HoverPreview((Button)footer.Children[1],"save-hover-"+suffix,true);
            aiToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Tests.Pump(270);
            Tests.Check(!prefs.AiEnabled && aiDetails.Visibility==Visibility.Collapsed,"hide AI options");
            ((Button)((Grid)aiTranslationPage.Children[0]).Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Pump(345);
            Tests.Check(scroll.Content==aiFeaturesPage,"AI back navigation");
            Close();
        }
    }
    sealed partial class Floating {
        [DllImport("user32.dll",EntryPoint="SendMessageW")]
        static extern IntPtr DeliverShortcut(IntPtr target,int message,IntPtr id,IntPtr data);
        public void CheckShortcut() {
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
