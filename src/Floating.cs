using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;

namespace QuickDict {
    struct Placement {
        public double Left,Top,Width,Room;
        public bool Up, OpensLeft;
        public const double Bar=58, Gap=9, List=272, Pad=19, EdgeGap=21;
        public static double Clamp(double x,double min,double max) {return Math.Max(min,Math.Min(max,x));}
        public static Point Free(Rect area,Point pointer,double diameter) {
            double r=diameter/2;
            return new Point(Clamp(pointer.X,area.Left+r,area.Right-r),
                Clamp(pointer.Y,area.Top+r,area.Bottom-r));
        }
        public static Point Dock(Rect area,Point pointer,double diameter) {
            double x=EdgeGap+diameter/2;
            double y=Math.Max(Bar,diameter)/2+Pad;
            return new Point(pointer.X>area.Left+area.Width/2 ? area.Right-x : area.Left+x,
                Clamp(pointer.Y,area.Top+y,area.Bottom-y));
        }
        public static Placement For(Rect area,Point center,int width=Preferences.DefaultWidth,double verticalPad=Pad) {
            var p=new Placement();
            p.Width=Math.Min(width,area.Width-2*Pad);
            p.OpensLeft=center.X>area.Left+area.Width/2;
            double start=p.OpensLeft ? center.X+Bar/2-p.Width : center.X-Bar/2;
            p.Left=Clamp(start,area.Left+Pad,area.Right-Pad-p.Width);
            p.Top=Clamp(center.Y-Bar/2,area.Top+verticalPad,area.Bottom-verticalPad-Bar);
            double above=p.Top-area.Top-Pad-Gap,below=area.Bottom-p.Top-Bar-Pad-Gap;
            p.Up=below<List && above>below;
            p.Room=Math.Max(1,Math.Min(List,p.Up?above:below));
            return p;
        }
        public static Placement Fixed(Rect area,int x,int y,int width=Preferences.DefaultWidth) {
            var p=For(area,new Point(area.Left,area.Top+area.Height*y/1000.0),width);
            p.Left=Clamp(area.Left+area.Width*x/1000.0-p.Width/2,area.Left+Pad,area.Right-Pad-p.Width);
            return p;
        }
    }
    sealed partial class Floating : Window {
        const double Pad=Placement.Pad,Bar=Placement.Bar, RowHeight=51, ControlInset=Bar/2-26;
        readonly Preferences prefs;
        readonly Canvas stage=new Canvas();
        readonly Border orb;
        readonly FloatingSurface capsule=new FloatingSurface {CornerRadius=new CornerRadius(50)};
        readonly RectangleGeometry reveal=new RectangleGeometry();
        readonly TranslateTransform textMotion=new TranslateTransform();
        readonly TranslateTransform searchMotion=new TranslateTransform();
        readonly ScaleTransform lensScale=new ScaleTransform(),sizeZoom=new ScaleTransform();
        readonly RotateTransform lensTilt=new RotateTransform();
        readonly ScaleTransform backScale=new ScaleTransform();
        readonly TranslateTransform listOffset=new TranslateTransform();
        Border results,toast,divider;
        ScrollViewer listScroll;
        double listTarget;
        int listEpoch;
        Button back,search;
        Grid controls,centerGrid;
        TextBox input;
        TextBlock placeholder,notice;
        readonly DispatcherTimer messageTimer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(2.5)};
        readonly Speaker speaker=new Speaker();
        OrbBackdrop backdrop;
        IntPtr handle;
        readonly object sync=new object();
        Lexicon lexicon;
        Placement layout;
        Point center,press,origin,dockStart,dockEnd;
        bool docking,resumeDock,pointerDown;
        int dockEpoch;
        static readonly DependencyProperty DockProgressProperty=DependencyProperty.Register(
            "DockProgress",typeof(double),typeof(Floating),new PropertyMetadata(0.0,
            delegate(DependencyObject d,DependencyPropertyChangedEventArgs e) {
                var window=(Floating)d;
                if(window.docking) window.MoveOrb(window.dockStart+
                    (window.dockEnd-window.dockStart)*(double)e.NewValue);
            }));
        // Keep one local anchor even when both the bar and list change
        // direction. Moving a layered HWND and rebasing its bitmap in the
        // same frame can briefly show the old bitmap at the new origin.
        double orbX;
        const double barY=Pad+Placement.List+Placement.Gap,orbY=barY+Bar/2;
        double scale=1,BarX,restLight,zoom=1;
        double OrbDiameter {get{return prefs.Size/zoom;}}
        bool dragging,expanded,moving,ignore,closed;
        static readonly DependencyProperty ProgressProperty=DependencyProperty.Register(
            "Progress",typeof(double),typeof(Floating),new PropertyMetadata(0.0,
            delegate(DependencyObject d,DependencyPropertyChangedEventArgs e) {
                ((Floating)d).DrawFrame((double)e.NewValue);
            }));
        volatile int generation;
        int selection=-1;
        int pendingTabs;
        List<Entry> choices=new List<Entry>();
        readonly List<Button> buttons=new List<Button>();
        public Floating(Preferences preferences) {
            prefs=preferences;
            aiAvailable=prefs.AiEnabled;
            Title="QuickDict"; Icon=UI.Logo;
            ShowInTaskbar=false; ShowActivated=false; Topmost=prefs.AlwaysOnTop;
            AllowsTransparency=true; WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
            Background=Brushes.Transparent; FontFamily=UI.Font; Content=stage;
            UseLayoutRounding=true;
            orbX=prefs.LookupWidth;
            Width=orbX*2;Height=orbY*2;
            IsVisibleChanged+=delegate {UpdatePin();};
            pinWatch.Tick+=delegate {CheckPin();};
            var lens=new Grid {Width=24,Height=24};
            lens.Children.Add(UI.Icon(UI.Search,24,capsule.Halo,3.1));
            lens.Children.Add(UI.Icon(UI.Search,24,capsule.Symbol));
            lens.RenderTransformOrigin=new Point(.5,.5);
            lens.RenderTransform=new TransformGroup {Children={lensScale,lensTilt,sizeZoom}};
            orb=UI.Box(Brushes.Transparent,50,lens);
            orb.RenderTransform=searchMotion;
            Panel.SetZIndex(orb,1);
            orb.Cursor=Cursors.Hand;
            stage.Children.Add(capsule);
            stage.Children.Add(orb);
            orb.MouseLeftButtonDown += Press;
            orb.MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                // Start on release so the same right click cannot dismiss the capture sheet.
                if(!OrbOcrEnabled || pointerDown || dragging || moving || docking || expanded || capturing)return;
                e.Handled=true;
                DiscardOrbRead();
                StartOcr(true);
            };
            holdOcr.Tick+=delegate{
                holdOcr.Stop();
                if(!pointerDown || dragging || !OrbOcrEnabled || resumeDock)return;
                EndPointer(false);orb.ReleaseMouseCapture();StartOcr(true);
            };
            orb.PreviewStylusDown+=delegate {BeginOrbRead();};
            orb.PreviewTouchDown+=delegate {BeginOrbRead();};
            orb.MouseMove += Drag;
            orb.MouseLeave += delegate {TiltTo(0);};
            orb.MouseLeftButtonUp += Release;
            orb.LostMouseCapture += delegate {
                if(!orb.IsMouseCaptured) EndPointer(false);
            };
            Stylus.SetIsPressAndHoldEnabled(orb,false);
            Stylus.SetIsFlicksEnabled(orb,false);
            PreviewKeyDown += OnKey;
            Deactivated += delegate { if (expanded) Fold(); };
            messageTimer.Tick += delegate {Status("");};
        }
        void PrepareOrb() {
            handle=new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
            if(orbWindow==null) System.Windows.Interop.HwndSource.FromHwnd(handle).AddHook(OrbActivation);
            UpdateOrbActivation();
            scale=System.Windows.Interop.HwndSource.FromHwnd(handle).CompositionTarget.TransformToDevice.M11;
            Rect area=Area(new Point(0,0));
            center=double.IsNaN(prefs.X) ? area.BottomLeft : new Point(prefs.X,prefs.Y);
            PlaceOrb();
        }
        bool started;
        public void Start() {
            PrepareOrb();
            started=true;
            SyncOrb();
        }
        void SyncOrb() {
            if(!started || closed || pickingArea || prefs.ShowOrb==IsVisible) return;
            if(!prefs.ShowOrb) {
                ++shortcutEpoch;
                summonPending=false;pendingSelection=null;
                DiscardOrbRead();
                CancelDock();
                if(expanded) Fold();
                StopLighting();
                Hide();
                UpdateGlass();
                return;
            }
            if(!moving) PlaceOrb();
            Show();
            StartLighting();
            UI.Animate(stage,OpacityProperty,0,1,190);
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(InitializeGlass));
        }
        void InitializeGlass() {
            if (closed || !IsVisible || SystemParameters.HighContrast) return;
            if(backdrop!=null) {UpdateGlass();return;}
            try {
                backdrop=new OrbBackdrop();
                backdrop.Initialize(prefs.AlwaysOnTop);
                UpdateGlass();
            } catch (Exception) {
                // Older systems without host backdrop keep the translucent tint.
                if (backdrop!=null) backdrop.Dispose();
                backdrop=null;
            }
        }
        void UpdateGlass() {
            if (backdrop==null) return;
            if (!IsVisible || capsule.Glass==0 || closed || flatBackdrop) backdrop.Hide();
            else backdrop.Place(handle,center.X,center.Y,prefs.Size,scale,capsule.Glass);
        }
        Rect Area(Point point) {
            var rect=Forms.Screen.FromPoint(new System.Drawing.Point((int)(point.X*scale),(int)(point.Y*scale))).WorkingArea;
            return new Rect(rect.Left/scale,rect.Top/scale,rect.Width/scale,rect.Height/scale);
        }
        bool reposition;
        public void ResetPosition() {
            if (expanded || moving) {reposition=true;Fold();}
            else PlaceOrb();
        }
        void PlaceOrb() {
            CancelDock();
            capsule.SetRim(null);
            var area=Area(center);
            center=Placement.Dock(area,center,prefs.Size);
            // Keep the layered HWND still across both transitions. Pixels
            // outside the painted surfaces stay transparent to pointer input.
            SetStage(OrbPlacement(area));
        }
        // Layout is in zoomed content coordinates. Docking and desktop sampling
        // stay in screen DIPs so the resting orb never scales with the editor.
        Rect ContentArea(Rect area) {
            double z=prefs.Zoom;
            return new Rect(area.X/z,area.Y/z,area.Width/z,area.Height/z);
        }
        Placement OrbPlacement(Rect area) {
            double z=prefs.Zoom;
            double pad=Math.Min(Pad,(Bar/2+Pad)/z-Bar/2);
            return Placement.For(ContentArea(area),new Point(center.X/z,center.Y/z),prefs.LookupWidth,pad);
        }
        void SetStage(Placement placement) {
            orbX=prefs.LookupWidth;
            zoom=prefs.Zoom;
            stage.LayoutTransform=zoom==1?Transform.Identity:new ScaleTransform(zoom,zoom);
            stage.Width=orbX*2;stage.Height=orbY*2;
            Width=stage.Width*zoom;Height=stage.Height*zoom;
            Left=center.X-orbX*zoom;Top=center.Y-orbY*zoom;
            SetExpansion(placement);
            capsule.Width=stage.Width;
            capsule.Height=Math.Max(Bar,OrbDiameter)+2*Pad;
            Canvas.SetLeft(capsule,0);Canvas.SetTop(capsule,orbY-capsule.Height/2);
            orb.Width=orb.Height=OrbDiameter;
            Canvas.SetLeft(orb,orbX-OrbDiameter/2); Canvas.SetTop(orb,orbY-OrbDiameter/2);
            DrawFrame(0);
        }
        void SetExpansion(Placement placement) {
            layout=placement;
            BarX=orbX+layout.Left-center.X/zoom;
        }
        public void ApplyPreferences() {
            SyncOrb();
            UpdateAiAvailability();
            if(fixedBar!=null) fixedBar.UpdateAiAvailability();
            UpdateOrbActivation();
            if(!prefs.SelectionLookup) DiscardOrbRead();
            if(Topmost!=prefs.AlwaysOnTop) UpdatePin();
            if(fixedBar!=null && fixedBar.Topmost!=prefs.AlwaysOnTop) fixedBar.UpdatePin();
            if(orb.Width==OrbDiameter && orbX==prefs.LookupWidth && zoom==prefs.Zoom) return;
            if(expanded || moving) {reposition=true;return;}
            bool resizeOrb=orb.Width!=OrbDiameter;
            double old=orb.ActualWidth*zoom;
            PlaceOrb();
            if(!resizeOrb || old<=0) return;
            UI.Animate(sizeZoom,ScaleTransform.ScaleXProperty,old/prefs.Size,1);
            UI.Animate(sizeZoom,ScaleTransform.ScaleYProperty,old/prefs.Size,1);
        }
        Point CursorPosition(MouseEventArgs e) {
            var p=PointToScreen(e.GetPosition(this));
            return new Point(p.X/scale,p.Y/scale);
        }
        void Press(object sender,MouseButtonEventArgs e) {
            if (pointerDown || moving || expanded) return;
            BeginOrbRead();
            if(!orb.CaptureMouse()) {DiscardOrbRead();return;}
            pointerDown=true;
            if(OrbOcrEnabled)holdOcr.Start();
            ++shortcutEpoch;
            resumeDock=docking;
            CancelDock();
            press=CursorPosition(e);origin=center;dragging=false;
            e.Handled=true;
        }
        double aim;
        void TiltTo(double degrees) {
            if(Math.Abs(aim-degrees)<.5) return;
            aim=degrees;
            UI.Animate(capsule,FloatingSurface.TiltProperty,capsule.Tilt,degrees,145);
        }
        void Drag(object sender,MouseEventArgs e) {
            if (!moving && !expanded && !orb.IsMouseCaptured) {
                var p=e.GetPosition(orb);
                TiltTo(36*(p.X/orb.Width-.5)-16*(p.Y/orb.Height-.5));
                return;
            }
            if (!pointerDown || docking || !orb.IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed) return;
            Point pointer=CursorPosition(e);
            Vector delta=pointer-press;
            if (!dragging && delta.Length<5) return;
            if(!dragging) {holdOcr.Stop();dragging=true;DiscardOrbRead();FollowMotion();}
            double dy=origin.Y+delta.Y-center.Y;
            TiltTo(28*Math.Tanh(dy/6)+16*Math.Sin((pointer.Y-origin.Y)/75));
            MoveOrb(Placement.Free(Area(pointer),origin+delta,prefs.Size));
            e.Handled=true;
        }
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(System.Drawing.Point point);
        readonly DispatcherTimer pinWatch=new DispatcherTimer(DispatcherPriority.Background) {
            Interval=TimeSpan.FromMilliseconds(500)
        };
        IntPtr lastObstruction;
        void UpdatePin() {
            pinWatch.Stop();
            if(closed) return;
            Topmost=prefs.AlwaysOnTop;
            UpdateOrbActivation();
            if(backdrop!=null) backdrop.SetPinned(Topmost);
            if(!IsVisible || handle==IntPtr.Zero) return;
            lastObstruction=IntPtr.Zero;
            if(Topmost) {RaisePinned();pinWatch.Start();}
            else UpdateGlass();
        }
        void RaisePinned() {
            // Restore Z order without activation, movement or focus changes.
            SetWindowPos(handle,new IntPtr(-1),0,0,0,0,0x01|0x02|0x10|0x200);
            UpdateGlass();
        }
        void CheckPin() {
            if(!IsVisible || !Topmost || closed || moving || pointerDown || docking) return;
            var probe=stage.PointToScreen(expanded?new Point(BarX+layout.Width/2,orbY):new Point(orbX,orbY));
            var above=WindowFromPoint(new System.Drawing.Point((int)probe.X,(int)probe.Y));
            if(above==handle || (fixedBar!=null && above==fixedBar.handle) ||
               (orbWindow!=null && above==orbWindow.handle)) above=IntPtr.Zero;
            // Avoid fighting an exclusive overlay that Windows keeps above us.
            if(above!=IntPtr.Zero && above!=lastObstruction) RaisePinned();
            lastObstruction=above;
        }
        void MoveOrb(Point location) {
            center=location;
            UpdateRimPosition();
            // Commit both coordinates together without changing size, Z order
            // or activation. WPF synchronizes Left and Top through WM_MOVE.
            const uint moveOnly=0x01|0x04|0x10|0x200;
            if(handle==IntPtr.Zero || !SetWindowPos(handle,IntPtr.Zero,
                (int)Math.Round((center.X-orbX*zoom)*scale),(int)Math.Round((center.Y-orbY*zoom)*scale),0,0,moveOnly)) {
                Left=center.X-orbX*zoom;Top=center.Y-orbY*zoom;
            }
            capsule.LightX=GlintPosition();
            capsule.InvalidateVisual();
            UpdateGlass();
        }
        void Release(object sender,MouseButtonEventArgs e) {
            if (!orb.IsMouseCaptured) return;
            EndPointer(true);
            e.Handled=true;
        }
        void EndPointer(bool released) {
            // ReleaseMouseCapture can synchronously raise LostMouseCapture.
            // Consume this press once before either path can start a spring.
            if(!pointerDown) return;
            pointerDown=false;holdOcr.Stop();
            bool click=released && !dragging;
            if(!click) DiscardOrbRead();
            bool returnToEdge=dragging || resumeDock;
            dragging=resumeDock=false;
            if(released) orb.ReleaseMouseCapture();
            if(closed) return;
            TiltTo(0);
            if(!returnToEdge) {
                if(click) LookupGesture(true);
                return;
            }
            var target=Placement.Dock(Area(center),center,prefs.Size);
            prefs.X=target.X;prefs.Y=target.Y;prefs.Save();
            AnimateDock(target,delegate {
                if(click) LookupGesture(true);
                else SampleLighting();
            });
        }
        void CancelDock() {
            if(!docking) return;
            docking=false;
            ++dockEpoch;
            BeginAnimation(DockProgressProperty,null);
        }
        void AnimateDock(Point target,Action settled) {
            CancelDock();
            double distance=(target-center).Length;
            if(distance<.5) {FinishDock(target,settled);return;}
            int token=++dockEpoch;
            dockStart=center;dockEnd=target;
            docking=true;
            if(IsVisible) FollowMotion();
            var animation=DockMotion(distance);
            animation.Completed+=delegate {
                if(token!=dockEpoch || closed) return;
                CancelDock();
                FinishDock(target,settled);
            };
            BeginAnimation(DockProgressProperty,animation);
        }
        void FinishDock(Point target,Action settled) {
            if(center!=target) MoveOrb(target);
            // The last spring frame already positioned the window. Only the
            // next expansion needs new layout information.
            SetExpansion(OrbPlacement(Area(target)));
            settled();
        }
        static DoubleAnimationUsingKeyFrames DockMotion(double distance) {
            double travel=140+Math.Min(154,6*Math.Sqrt(distance));
            double overshoot=Math.Min(.10,5/Math.Max(1,distance));
            return Spring(travel,1+overshoot,110);
        }
        void Build() {
            controls=UI.Columns(52,-1,52);
            back=UI.ActionIcon(UI.Back,Fold,"收起");
            // The moving lens also serves as the final search glyph.
            search=UI.Button(new Grid(),Lookup,"查词或翻译");
            search.Width=44;
            Stylus.SetIsPressAndHoldEnabled(search,false);
            Stylus.SetIsFlicksEnabled(search,false);
            foreach (var button in new[]{back,search})
                button.Clip=new EllipseGeometry(new Point(22,22),22,22);
            centerGrid=new Grid {RenderTransform=textMotion,VerticalAlignment=VerticalAlignment.Top};
            divider=UI.Box(UI.Line,.5);
            divider.Width=1;divider.Height=24;divider.IsHitTestVisible=false;
            placeholder=UI.Text("输入英文或中文",18,UI.Muted);
            placeholder.IsHitTestVisible=false;
            input=new TextBox {FontFamily=UI.Font,FontSize=20,Background=Brushes.Transparent,
                Foreground=UI.Ink,CaretBrush=UI.Ink,SelectionBrush=UI.Muted,
                BorderThickness=new Thickness(0),Padding=new Thickness(0), MaxLength=512,
                VerticalContentAlignment=VerticalAlignment.Center,VerticalAlignment=VerticalAlignment.Stretch,
                AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,
                FocusVisualStyle=null,ContextMenu=null};
            // Request direct Latin input within the user's current IME.
            // Never select a keyboard layout or disable manual mode changes.
            InputMethod.SetIsInputMethodEnabled(input,true);
            InputMethod.SetPreferredImeState(input,InputMethodState.Off);
            InputMethod.SetPreferredImeConversionMode(input,ImeConversionModeValues.Alphanumeric);
            centerGrid.Children.Add(placeholder);centerGrid.Children.Add(input);
            UI.Add(controls,back);UI.Add(controls,centerGrid);UI.Add(controls,search,2);
            Grid.SetColumnSpan(centerGrid,3);
            UI.Add(controls,divider,1);
            BuildEditor();
            controls.Clip=reveal;
            controls.Height=Bar-2;
            controls.Opacity=0;
            results=new FloatingSurface {CornerRadius=new CornerRadius(21),BorderThickness=new Thickness(1)};
            results.Padding=new Thickness(7,6,7,6);
            listScroll=new ScrollViewer {HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,PanningMode=PanningMode.VerticalOnly,
                Focusable=false};
            results.Child=listScroll;
            results.RenderTransform=listOffset;
            results.Visibility=Visibility.Collapsed;
            notice=UI.Text("",13,UI.Paper);
            toast=UI.Box(UI.Ink,13,notice);toast.Padding=new Thickness(12,5,12,5);
            toast.Visibility=Visibility.Collapsed;toast.IsHitTestVisible=false;
            stage.Children.Insert(0,results);stage.Children.Add(controls);stage.Children.Add(toast);
        }
        void ArrangeBar() {
            Grid.SetColumn(back,layout.OpensLeft?2:0);
            Grid.SetColumn(search,layout.OpensLeft?0:2);
            divider.HorizontalAlignment=layout.OpensLeft?HorizontalAlignment.Right:HorizontalAlignment.Left;
            var arrow=(FrameworkElement)back.Content;
            arrow.RenderTransformOrigin=new Point(.5,.5);
            arrow.RenderTransform=backScale;
            controls.Width=layout.Width-2*ControlInset;
            ArrangeEditor();
            Canvas.SetLeft(controls,BarX+ControlInset);
            Canvas.SetTop(controls,barY+1);
            results.Width=layout.Width;results.MaxHeight=layout.Room;
            Canvas.SetLeft(results,BarX);
            Canvas.SetTop(results,layout.Up?double.NaN:barY+Bar+Placement.Gap);
            Canvas.SetBottom(results,layout.Up?stage.Height-barY+Placement.Gap:double.NaN);
        }
        static double Ramp(double t,double start,double end) {
            double x=Placement.Clamp((t-start)/(end-start),0,1);
            return x*x*(3-2*x);
        }
        double GlintPosition() {
            var area=Area(center);
            double tilt=(center.Y-area.Top)/area.Height;
            return (center.X<area.Left+area.Width/2?.28:.58)+.12*tilt;
        }
        void DrawFrame(double progress) {
            double size=OrbDiameter;
            double t=Placement.Clamp(progress,0,1);
            double stretch=Math.Sin(Math.PI*t);
            // Only the moving end goes past the final width. Keep the
            // input, collapse button, glass and opacity at their endpoints.
            double extra=Math.Max(0,progress-1)*(layout.Width-size);
            double width=size+(layout.Width-size)*t+extra;
            double height=size+(Bar-size)*t;
            double left=(orbX-size/2)*(1-t)+BarX*t-(layout.OpensLeft?extra:0);
            double panel=SheetProgress*t;
            double growth=panel*(layout.Room+Placement.Gap);
            double baseHeight=Math.Max(Bar,OrbDiameter)+2*Pad;
            capsule.Height=baseHeight+growth;
            Canvas.SetTop(capsule,orbY-baseHeight/2-(layout.Up?growth:0));
            capsule.CornerRadius=new CornerRadius(Bar/2-6*panel+(1-t)*15);
            capsule.Face=new Rect(left,(baseHeight-height)/2,width,height+growth);
            if(t==0) restLight=GlintPosition();
            capsule.LightX=restLight+(.5-restLight)*Ramp(t,0,.52);
            capsule.Glass=SystemParameters.HighContrast?0:1-Ramp(t,0,.52);
            UpdateGlass();
            capsule.InvalidateVisual();
            double direction=layout.OpensLeft?-1:1;
            double destination=BarX+(layout.OpensLeft?Bar/2:layout.Width-Bar/2);
            searchMotion.X=(destination-orbX)*t+direction*extra;
            lensTilt.Angle=direction*7*stretch;
            double lensSize=size*RimMap.IconScale;
            lensScale.ScaleX=lensScale.ScaleY=(lensSize+(22-lensSize)*Ramp(t,0,.85))/24;
            if (controls==null) return;
            reveal.Rect=new Rect(left-BarX-ControlInset,orbY-height/2-barY-1,width,height+growth);
            reveal.RadiusX=reveal.RadiusY=height/2-6*panel;
            backScale.ScaleY=.55+.45*Ramp(t,.1,.72);
            backScale.ScaleX=direction*backScale.ScaleY;
            controls.Opacity=Ramp(t,.11,.55);
            divider.Opacity=Ramp(t,.35,.78);
            centerGrid.Opacity=Ramp(t,.59,.95);
            textMotion.X=Math.Max(0,left-BarX)-direction*9*(1-centerGrid.Opacity);
            double inset=ControlInset+52+11;
            centerGrid.Clip=t==1?null:new RectangleGeometry(new Rect(0,0,Math.Max(0,width-2*inset-9),Bar));
            controls.IsHitTestVisible=expanded && progress>.65;
            DrawEditor(panel,growth);
            search.IsHitTestVisible=progress>.98 && !live;
        }
        static DoubleAnimationUsingKeyFrames Spring(double travel,double peak,double settle) {
            var anim=new DoubleAnimationUsingKeyFrames();
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            anim.KeyFrames.Add(new SplineDoubleKeyFrame(peak,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(travel)),
                new KeySpline(.34,0,.24,1)));
            anim.KeyFrames.Add(new SplineDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(travel+settle)),
                new KeySpline(.36,0,.29,1)));
            return anim;
        }
        DoubleAnimationUsingKeyFrames Motion(double from,double target) {
            if(target==1 && from==0) return Spring(300,1.025,130);
            var anim=new DoubleAnimationUsingKeyFrames();
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            double duration=Math.Max(100,280*Math.Sqrt(Math.Abs(target-from)));
            anim.KeyFrames.Add(new SplineDoubleKeyFrame(target,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(duration)),
                new KeySpline(.42,0,.28,1)));
            return anim;
        }
        void Transition(double target) {
            moving=true;
            var anim=Motion((double)GetValue(ProgressProperty),target);
            anim.Completed+=delegate {
                if (expanded!=(target==1)) return;
                moving=false;
                if (!expanded) {
                    ignore=true;input.Clear();ignore=false;
                    controls.Visibility=Visibility.Collapsed;
                    if (orb.Width!=OrbDiameter || reposition) {reposition=false; PlaceOrb();}
                }
                orb.IsHitTestVisible=!expanded;
                if(!expanded && summonPending) {
                    summonPending=false;
                    string pending=pendingSelection;pendingSelection=null;
                    bool capture=pendingOcr;pendingOcr=false;
                    SummonText(pending,false,capture);return;
                }
                if(!expanded && IsVisible) {FollowMotion();SampleLighting();}
            };
            BeginAnimation(ProgressProperty,anim);
        }
        bool summonPending;
        Floating fixedBar,orbWindow;
        void OpenFixed(Rect area,bool show) {
            if(!expanded) {
                var p=Placement.Fixed(ContentArea(area),prefs.LookupX,prefs.LookupY,prefs.LookupWidth);
                center=new Point((p.Left+p.Width/2)*prefs.Zoom,(p.Top+Bar/2)*prefs.Zoom);
                SetStage(p);
                OpenBar();
            }
            if(!show) return;
            if(!IsVisible) Show();
            if(Topmost) RaisePinned();
            Activate();input.Focus();Keyboard.Focus(input);
            if(input.IsKeyboardFocused && input.Text.Length==0) {
                InputMethod.Current.ImeConversionMode=ImeConversionModeValues.Alphanumeric;
                InputMethod.Current.ImeState=InputMethodState.Off;
            }
        }
        public void Summon() {
            if(closed || pointerDown) return;
            if(prefs.UseFixedLookup && !expanded && orbWindow==null) {
                if(fixedBar==null) {
                    fixedBar=new Floating(prefs) {orbWindow=this};
                    fixedBar.PrepareOrb();
                }
                fixedBar.OpenFixed(Area(center),started);
                return;
            }
            if(!expanded && moving) {summonPending=true;return;}
            if(docking) {
                CancelDock();
                FinishDock(dockEnd,delegate{});
            }
            if(!expanded) Expand();
            else if(IsVisible) {Activate();input.Focus();Keyboard.Focus(input);}
        }
        void Expand() {
            if (expanded || moving) return;
            OpenBar();
            if(!IsVisible) return;
            Activate();input.Focus();Keyboard.Focus(input);
            // Reopening can retain keyboard focus, skipping WPF's focus preferences.
            if (input.IsKeyboardFocused) {
                InputMethod.Current.ImeConversionMode=ImeConversionModeValues.Alphanumeric;
                InputMethod.Current.ImeState=InputMethodState.Off;
            }
        }
        void OpenBar() {
            if (expanded || moving) return;
            if(IsVisible && Topmost) RaisePinned();
            expanded=true;
            UpdateOrbActivation();
            DiscardOrbRead();
            StopLighting();
            TiltTo(0);
            if (controls==null) Build();
            ArrangeBar();
            controls.Visibility=Visibility.Visible;
            orb.IsHitTestVisible=false;
            if(orbWindow!=null) {
                SetValue(ProgressProperty,1.0);
                DrawFrame(1);
                return;
            }
            DrawFrame(0);
            Transition(1);
        }
        void Fold() {
            if (!expanded) return;
            expanded=false;++generation;
            UpdateOrbActivation();
            ResetEditor();
            controls.IsHitTestVisible=false;
            speaker.Stop();Status("");HideList();
            choices.Clear();buttons.Clear();selection=-1;
            if(orbWindow!=null) {
                if(IsVisible) Hide();
                ++listEpoch;results.Visibility=Visibility.Collapsed;listScroll.Content=null;
                BeginAnimation(SheetProperty,null);
                input.TextWrapping=TextWrapping.NoWrap;
                input.VerticalContentAlignment=VerticalAlignment.Center;
                placeholder.Text="输入英文或中文";
                placeholder.VerticalAlignment=VerticalAlignment.Center;
                output.Content=null;input.Clear();UpdateTools();
                return;
            }
            Transition(0);
        }
        string firstSearch;
        bool firstWasEnter;
        int searchTime;
        void Lookup() {
            if(!live) SearchAction(false);
        }
        void SearchAction(bool enter) {
            if(composing || !expanded) return;
            if(enter && !prefs.DoubleEnter) {
                firstSearch=null;
                Submit();
                return;
            }
            int now=Environment.TickCount;
            if(firstSearch!=null && firstWasEnter==enter &&
                unchecked((uint)(now-searchTime))<=prefs.DoublePressMs) {
                firstSearch=null;
                // The first press may already have opened a local translation.
                // Consume the second press without queuing AI or starting over.
                if(live) return;
                ForceTranslation();
                return;
            }
            firstSearch=live || input.Text.Trim().Length==0?null:input.Text;
            firstWasEnter=enter;
            searchTime=now;
            Submit(enter);
        }
        void ForceTranslation() {
            if(!expanded || composing || input.Text.Trim().Length==0) return;
            firstSearch=null;
            if(live) {SelectTranslation(false,false);return;}
            ++generation;
            pendingTabs=0;
            ResetAi();
            armedText=input.Text.Trim();
            RunLive();
        }
        async void Query(bool exact) {
            int id=++generation;
            CancelTranslation();
            string text=input.Text.Trim();
            choices.Clear();buttons.Clear();selection=-1;
            Status("");
            if (text=="") {HideList();return;}
            // Width only affects preview. Both submit actions use the same
            // dictionary match, even for a long phrase or a narrow work area.
            if((!exact && Overflows(input.Text)) || text.IndexOfAny(new[]{'\r','\n'})>=0 ||
                Sentence.Direction(text)=="zh_en") {
                if(exact) RunLive();
                else HideList();
                return;
            }
            var owner=orbWindow??this;
            try {
                var list=await Task.Run(delegate {
                    lock(owner.sync) {
                        if (closed || owner.closed || id!=generation) return null;
                        if (owner.lexicon==null) owner.lexicon=new Lexicon(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","words.qd"));
                        return owner.lexicon.Lookup(text,exact,prefs.Spelling);
                    }
                });
                if (id!=generation || list==null || !expanded) return;
                if (list.Count==0) {
                    if(exact) RunLive();
                    else HideList();
                    return;
                }
                if (exact) {Detail(list[0],false);return;}
                choices=list;
                ShowList(Candidates(list));
                if(pendingTabs>0) Complete(pendingTabs);
            } catch (Exception) {
                if(id==generation) {
                    if(exact) RunLive();
                    else ShowList(Message("无法读取离线词库，请检查 assets 文件夹"));
                }
            }
        }
        static UIElement Message(string text) {
            var t=UI.Text(text,15,UI.Muted);
            t.Margin=new Thickness(14,0,14,0);
            return new Border {Height=RowHeight,Child=t};
        }
        internal StackPanel Candidates(List<Entry> list) {
            var stack=new StackPanel();
            foreach (var entry in list) {
                var line=UI.Columns(-1,46);
                line.Height=RowHeight;
                var pair=UI.Columns(-.40,-.60);
                pair.Margin=new Thickness(14,0,4,0);
                var word=UI.Text(entry.Word,17,UI.Ink,true);word.Margin=new Thickness(0,0,9,0);
                UI.Add(pair,word);
                UI.Add(pair,UI.Text(entry.Correction?"纠错  ·  "+entry.Summary:entry.Summary,15,UI.Muted),1);
                var b=UI.Button(pair,()=>Detail(entry),entry.Word+" "+entry.Summary,RowHeight);
                buttons.Add(b);
                UI.Add(line,b);UI.Add(line,SpeakButton(entry),1);
                stack.Children.Add(line);
            }
            return stack;
        }
        Button SpeakButton(Entry entry) {
            return UI.ActionIcon(UI.Sound,()=>speaker.Say(entry,prefs,Status),"朗读 "+entry.Word,21);
        }
        internal StackPanel Definition(Entry entry) {
            var block=new StackPanel {Margin=new Thickness(14,4,6,10)};
            var line=UI.Columns(-1,0,0);
            var title=UI.Text(entry.Word,24,UI.Ink,true);
            title.TextWrapping=TextWrapping.Wrap; UI.Add(line,title);
            UI.Add(line,UI.ActionIcon(CopyIcon,()=>CopyText(entry.Word,"单词"),"复制单词",19),1);
            UI.Add(line,SpeakButton(entry),2);
            block.Children.Add(line);
            string pronunciation=Phonetics.Display(entry);
            if(pronunciation.Length>0) {
                var ipa=UI.Text("/"+pronunciation+"/",16,UI.Muted);
                ipa.TextWrapping=TextWrapping.Wrap;
                ipa.TextTrimming=TextTrimming.None;
                ipa.Margin=new Thickness(0,0,0,8);block.Children.Add(ipa);
            }
            if(entry.Root!=null) {
                var root=entry.Root;
                var jump=UI.Columns(-1,24);
                jump.Margin=new Thickness(10,0,4,0);
                UI.Add(jump,UI.Text(entry.Form+"   ·   "+root.Summary,14));
                UI.Add(jump,UI.Icon("M9 5 L16 12 L9 19",15,UI.Muted),1);
                var button=UI.Button(jump,()=>Detail(root),"查看原形 "+root.Word,40,UI.Base,10);
                button.Margin=new Thickness(0,0,6,6);block.Children.Add(button);
            }
            if(!String.IsNullOrEmpty(entry.Variants)) {
                var forms=UI.Text(entry.Variants,13,UI.Muted);
                forms.Margin=new Thickness(0,2,10,8);
                forms.TextWrapping=TextWrapping.Wrap;forms.TextTrimming=TextTrimming.None;forms.LineHeight=21;
                block.Children.Add(forms);
            }
            if(entry.Root!=null && entry.Meaning.Trim().Replace(" ","")==entry.Form.Replace(" ","")) return block;
            var desc=UI.Text(entry.Meaning,16);
            desc.TextWrapping=TextWrapping.Wrap;desc.LineHeight=26;
            desc.Margin=new Thickness(0,3,10,0);
            block.Children.Add(desc);
            return block;
        }
        void Detail(Entry entry,bool acceptWord=true) {
            if(live) return;
            ResetAi();
            ++generation; selection=-1;buttons.Clear();choices.Clear();
            // An automatic reverse lookup is only a preview, not a correction.
            if(acceptWord) {
                firstSearch=null;
                ignore=true;
                try {input.Text=entry.Word;} finally {ignore=false;}
            }
            input.Focus();input.SelectAll();
            ShowList(Definition(entry));
        }
        void ShowList(UIElement content) {
            double available=Math.Max(1,layout.Room-14);
            content.Measure(new Size(layout.Width-16,double.PositiveInfinity));
            double next=Math.Min(layout.Room,Math.Ceiling(content.DesiredSize.Height)+15);
            listScroll.MaxHeight=available;
            listScroll.Content=content;
            listScroll.ScrollToTop();
            // Compare the destination, not the current animated height. Fast
            // typing must not restart an in-flight reveal or resize.
            if (listTarget==next) return;
            bool hidden=results.Visibility!=Visibility.Visible;
            bool opening=listTarget==0;
            listTarget=next;
            ++listEpoch;
            if (hidden) {
                results.BeginAnimation(HeightProperty,null);
                results.Height=next;
                results.Visibility=Visibility.Visible;
            } else {
                UI.Animate(results,HeightProperty,results.Height,next,150);
            }
            if (!opening) return;
            results.IsHitTestVisible=true;
            double initialY=hidden?(layout.Up?8:-8):listOffset.Y;
            UI.Animate(listOffset,TranslateTransform.YProperty,initialY,0,185);
            UI.Animate(results,OpacityProperty,hidden?0:results.Opacity,1,145);
        }
        void HideList() {
            if (listTarget==0) return;
            listTarget=0;
            int epoch=++listEpoch;
            results.IsHitTestVisible=false;
            UI.Animate(listOffset,TranslateTransform.YProperty,listOffset.Y,layout.Up?6:-6,120);
            UI.Animate(results,OpacityProperty,results.Opacity,0,120,delegate {
                if (epoch!=listEpoch) return;
                results.Visibility=Visibility.Collapsed;
                listScroll.Content=null;
            });
        }
        void Complete(int count) {
            pendingTabs=0;
            if(selection>=0) buttons[selection].Background=Brushes.Transparent;
            selection=(selection+count)%choices.Count;
            var word=choices[selection].Word;
            // Do not re-query the completed text. The whole cycle must use
            // the ranked list for the originally typed prefix.
            ignore=true;
            try {input.Text=word;input.CaretIndex=word.Length;}
            finally {ignore=false;}
            buttons[selection].Background=UI.Hover;
            buttons[selection].BringIntoView();
            ResetAi();
        }
        void OnKey(object sender,KeyEventArgs e) {
            HandleKey(e,Keyboard.Modifiers);
        }
        void HandleKey(KeyEventArgs e,ModifierKeys modifiers) {
            if(e.Key!=Key.Enter || modifiers!=ModifierKeys.None || composing) firstSearch=null;
            if (e.Key==Key.ImeProcessed || e.Key==Key.DeadCharProcessed) return;
            if (e.SystemKey==Key.F4) {e.Handled=true;Fold();return;}
            if(!expanded) return;
            // In the translation editor Esc returns to lookup; only the compact
            // lookup bar folds all the way back to the orb.
            if (e.Key==Key.Escape) { if (live) ReturnToLookup(); else Fold(); }
            else if(e.Key==Key.Tab && !live && !composing && modifiers==ModifierKeys.None) {
                if(!e.IsRepeat) {
                    if(choices.Count>0) Complete(1);
                    else if(input.Text.Length>0) pendingTabs++;
                }
            } else if (e.Key==Key.Enter) {
                if(composing || (live && (modifiers&ModifierKeys.Shift)!=0)) return;
                if(!e.IsRepeat) SubmitEnter(modifiers);
            } else if ((e.Key==Key.Up || e.Key==Key.Down) && choices.Count>0) {
                if(selection>=0) buttons[selection].Background=Brushes.Transparent;
                selection=selection<0?(e.Key==Key.Down?0:choices.Count-1):
                    (selection+(e.Key==Key.Down?1:-1)+choices.Count)%choices.Count;
                buttons[selection].Background=UI.Hover;
                buttons[selection].BringIntoView();
            } else return;
            e.Handled=true;
        }
        void SubmitEnter(ModifierKeys modifiers) {
            if(modifiers==ModifierKeys.Control) ForceTranslation();
            else if(modifiers==ModifierKeys.None) SearchAction(true);
            else if(modifiers==ModifierKeys.Shift && !live) Submit();
        }
        void Status(string text) {
            messageTimer.Stop();
            if(!expanded || text=="") {toast.Visibility=Visibility.Collapsed;return;}
            notice.Text=text;toast.Visibility=Visibility.Visible;
            // Keep translation notices between Back and the source actions.
            double right=layout.Width-(live?ToolsWidth+14+(readInput.Visibility==Visibility.Visible?44:0):0);
            toast.MaxWidth=live?Math.Max(1,right-55):layout.Width;
            toast.Measure(new Size(layout.Width,40));
            Canvas.SetTop(toast,live?PanelTop+12:barY+(layout.Up?-39:Bar+9));
            Canvas.SetLeft(toast,BarX+Math.Min((layout.Width-toast.DesiredSize.Width)/2,right-toast.DesiredSize.Width));
            UI.Animate(toast,OpacityProperty,0,1,120);
            if (text!=Speaker.Busy) messageTimer.Start();
        }
        public void Cleanup() {
            holdOcr.Stop();if(captureCancel!=null)captureCancel.Cancel();
            ++shortcutEpoch;DiscardOrbRead();
            pinWatch.Stop();
            if(fixedBar!=null) {fixedBar.Cleanup();fixedBar=null;}
            CancelDock();
            StopLighting();
            StopTranslation();
            ++generation; messageTimer.Stop(); speaker.Stop();
            if (backdrop!=null) {backdrop.Dispose();backdrop=null;}
            lock(sync) {closed=true;if(lexicon!=null) lexicon.Dispose();}
        }
    }
}
