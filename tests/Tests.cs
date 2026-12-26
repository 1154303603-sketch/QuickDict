using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickDict;

// No Application.Run, Window.Show, activation, registry writes, or audio playback.
namespace QuickDict {
    sealed partial class Floating {
        public void CheckDock() {
            var area=new Rect(-1200,0,1200,800);
            foreach(int size in new[]{40,44,80}) {
                foreach(int x in new[]{-1300,-1190,-1027,-601,-599,-210,-14,50}) {
                    var free=Placement.Free(area,new Point(x,127),size);
                    Tests.Check(free.X==Placement.Clamp(x,area.Left+size/2,area.Right-size/2)
                        && free.Y==127,"horizontal drag without snapping");
                    Point target=Placement.Dock(area,free,size);
                    Tests.Check(target.X==(free.X<-600?area.Left+21+size/2:-21-size/2)
                        && target.Y==free.Y,"release chooses nearest edge");
                    double distance=(target-free).Length;
                    var curve=DockMotion(distance);
                    double over=curve.KeyFrames[1].Value-1;
                    Tests.Check(over>0 && over*distance<=5.001 && curve.KeyFrames[2].Value==1,
                        "limited rebound then rest");
                    Tests.Check(Placement.Free(area,new Point(x,-50),size).Y==size/2 &&
                        Placement.Free(area,new Point(x,901),size).Y==800-size/2,"vertical bounds");
                }
            }
            PrepareOrb();
            // Window coordinates are rounded to the nearest physical pixel.
            double tolerance=.51/scale;
            var work=Area(center);
            MoveOrb(new Point(work.Left+work.Width*.41,work.Top+work.Height*.5));
            bool finished=false;
            var start=center;
            var end=Placement.Dock(work,start,prefs.Size);
            AnimateDock(end,delegate {finished=true;});
            Tests.Pump(95);
            Tests.Check(docking && center.X<start.X && center.X>end.X,"animated return");
            CancelDock();
            var grabbed=center;
            Tests.Pump(400);
            Tests.Check(!finished && center==grabbed,"new press cancels snap without jumping");
            MoveOrb(new Point(work.Left+work.Width*.74,work.Top+work.Height*.55));
            end=Placement.Dock(work,center,prefs.Size);
            AnimateDock(end,delegate {finished=true;});
            Tests.Pump(480);
            Tests.Check(!docking && finished && center==end && layout.OpensLeft &&
                Math.Abs(Left+orbX-end.X)<tolerance && Math.Abs(Top+orbY-end.Y)<tolerance,
                "right dock and stage anchored");
            // Observe every position write, including callbacks between
            // rendering ticks. A final-position assertion misses a flash.
            var positions=new List<Point>();
            var xProperty=System.ComponentModel.DependencyPropertyDescriptor.FromProperty(LeftProperty,typeof(Floating));
            var yProperty=System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TopProperty,typeof(Floating));
            EventHandler record=delegate {positions.Add(new Point(Left+orbX,Top+orbY));};
            xProperty.AddValueChanged(this,record);yProperty.AddValueChanged(this,record);
            int frames=0;
            for(int pass=0;pass<10;pass++) {
                bool right=pass%2!=0;
                bool bottom=pass%4==1 || pass%4==2;
                start=new Point(work.Left+work.Width*(right?.64:.36),
                    bottom?work.Bottom-24:work.Top+24);
                MoveOrb(start);
                positions.Clear();
                end=Placement.Dock(work,start,prefs.Size);
                int completions=0;
                AnimateDock(end,delegate {completions++;});
                EndPointer(false);
                EndPointer(true);
                Tests.Pump(470);
                Tests.Check(positions.Count>1 && completions==1 && !docking && center==end,
                    "one return for one release");
                double furthest=0,sign=right?1:-1;
                foreach(var p in positions) {
                    double travel=(p.X-start.X)*sign;
                    if(travel<furthest-5-tolerance*2 || travel>Math.Abs(end.X-start.X)+5+tolerance) {
                        Console.WriteLine("Pass "+pass+" "+start+" -> "+end+" positions: "+
                            String.Join(" ",positions.ConvertAll(pnt=>pnt.X.ToString("F1")+","+pnt.Y.ToString("F1"))));
                        throw new Exception("no secondary jump to release point");
                    }
                    Tests.Check(Math.Abs(p.Y-start.Y)<=Math.Abs(end.Y-start.Y)+5+tolerance,
                        "no list-direction jump");
                    furthest=Math.Max(furthest,travel);
                }
                frames+=positions.Count;
                Tests.Check(layout.OpensLeft==right && layout.Up==bottom &&
                    Math.Abs(Left+BarX-layout.Left)<tolerance && Math.Abs(Top+barY-layout.Top)<tolerance,
                    "new expansion direction without window rebase");
                Tests.Check(Math.Abs(Left+Canvas.GetLeft(orb)+orb.Width/2-end.X)<tolerance &&
                    Math.Abs(Top+Canvas.GetTop(orb)+orb.Height/2-end.Y)<tolerance,"visual and window agree");
            }
            xProperty.RemoveValueChanged(this,record);yProperty.RemoveValueChanged(this,record);
            Console.WriteLine("10 alternating corners, checked "+frames+" window coordinate updates");
            Tests.Check(!IsVisible,"drag tests remain hidden");
            Cleanup();Close();
            Console.WriteLine("Free drag, snap and interruption passed");
        }
        void CheckRim() {
            var map=new RimMap(prefs.Size);
            int side=2*map.Radius+1;
            using(var patch=new System.Drawing.Bitmap(side,side)) {
                var target=Tests.Render(stage,Width,Height,"rim"+prefs.Size);
                var data=new byte[4*side*side];
                target.CopyPixels(new Int32Rect((int)orbX-map.Radius,(int)orbY-map.Radius,side,side),data,side*4,0);
                for(int y=0;y<side;y++) for(int x=0;x<side;x++) {
                    int i=(side*y+x)*4;
                    int level=Math.Min(255,255-data[i+3]+data[i]);
                    patch.SetPixel(x,y,System.Drawing.Color.FromArgb(level,level,level));
                }
                Tests.Check(map.Project(patch)==null,"no symbol feedback at "+prefs.Size);
                using(var g=System.Drawing.Graphics.FromImage(patch)) {
                    g.Clear(System.Drawing.Color.White);
                    g.FillRectangle(System.Drawing.Brushes.DodgerBlue,0,map.Radius-prefs.Size/10,
                        map.Radius,prefs.Size/5);
                }
                var rim=map.Project(patch);
                Tests.Check(rim!=null && rim.Reflection.B>rim.Reflection.R+75,"rim picks up blue");
                Tests.Check(map.Project(patch)==rim,"static backdrop reuses projection");
                int w=prefs.Size;
                byte[] projection=new byte[w*w*4];
                rim.Image.CopyPixels(projection,w*4,0);
                Tests.Check(projection[(w/2*w+w/2)*4+3]==0,"undistorted centre");
                bool spread=false;
                // Measure relative to the rasterized half-width (integer
                // division above), including sizes between multiples of ten.
                for(int y=0;y+.5<=w*.5-1.6*(w/10);y++) for(int x=0;x<w*.25;x++) {
                    int index=4*(y*w+x);
                    if(projection[index]-projection[index+2]>60) spread=true;
                }
                Tests.Check(spread,"blue band bends upward at edge "+w);
                using(var g=System.Drawing.Graphics.FromImage(patch)) {
                    g.Clear(System.Drawing.Color.White);
                    g.FillRectangle(System.Drawing.Brushes.Black,0,map.Radius+w*.093f,
                        map.Radius,w*.057f);
                }
                var ink=map.Project(patch);
                Tests.Check(ink!=null && ink.Reflection.A==0,"monochrome uses geometry");
                ink.Image.CopyPixels(projection,w*4,0);
                bool bent=false;
                for(int y=(int)Math.Ceiling(.68*w);y<w;y++) for(int x=0;x<w*.23;x++) {
                    int p=4*(y*w+x);
                    if(projection[p+3]-projection[p]>85) bent=true;
                }
                Tests.Check(bent,"black line bends beyond its original height "+w);
                rimCenter=center;
                capsule.SetRim(rim);
                center.Y+=w*.12;UpdateRimPosition();
                Tests.Check(capsule.RimOpacity>0 && capsule.RimOpacity<1,"fade during drag");
                center.Y+=w;UpdateRimPosition();
                Tests.Check(capsule.RimOpacity==0,"drop stale reflection");
                center=rimCenter;UpdateRimPosition();
            }
        }
        public void CheckMotion(bool left,bool up,bool preview) {
            Build();
            var area=new Rect(0,0,1200,800);
            center=Placement.Dock(area,new Point(left?650:490,up?730:70),prefs.Size);
            Tests.Check(Math.Min(center.X,1200-center.X)==21+prefs.Size/2.0,"edge gap");
            SetStage(Placement.For(area,center));
            ArrangeBar();
            Tests.Check(layout.Width==440,"fixed search width");
            if(left && !up) CheckRim();
            if(preview) {
                using(var patch=new System.Drawing.Bitmap(29,29)) {
                    using(var g=System.Drawing.Graphics.FromImage(patch)) {
                        g.Clear(System.Drawing.Color.FromArgb(42,7,7));
                        Tests.Check(!Ambient.Measure(patch).Split,"uniform background");
                        g.FillRectangle(System.Drawing.Brushes.White,0,0,14,29);
                    }
                    var seam=Ambient.Measure(patch);
                    Tests.Check(seam.Split && seam.WhiteIcon(true) && !seam.WhiteIcon(false),"stable seam");
                }
                ApplyLighting(new Ambient {Level=19});Tests.Pump(140);
                byte mid=capsule.Symbol.Color.R;
                Tests.Check(mid>35 && mid<230,"lightening through grey");
                ApplyLighting(new Ambient {Level=247});
                Tests.Check(Math.Abs(capsule.Symbol.Color.R-mid)<2,"reversal without jump");
                Tests.Pump(105);
                Tests.Check(capsule.Symbol.Color.R<mid,"reversing towards black");
                ApplyLighting(new Ambient {Level=19});Tests.Pump(365);
                Tests.Check(capsule.Symbol.Color.R>240,"light symbol on dark red");
                ApplyLighting(new Ambient {Level=130,Split=true,Contrast=200});
                Tests.Check(whiteInk==true && capsule.Halo.Opacity<.2,"soft contrast onset");
                Tests.Pump(230);
                Tests.Check(Math.Abs(capsule.Halo.Opacity-.54)<.01 &&
                    capsule.Symbol.Color.R>240,"light ink with a subtle halo on seam");
                DrawFrame(1);
                Tests.Check(capsule.Symbol.Color==UI.Ink.Color,"theme restored on open");
                DrawFrame(0);
                ApplyLighting(new Ambient {Level=247});Tests.Pump(145);
                byte down=capsule.Symbol.Color.R;
                Tests.Check(down>35 && down<230,"darkening through grey");
                Tests.Pump(210);
                Console.WriteLine("Ink during lightening: "+mid+", darkening: "+down);
                Tests.Check(capsule.Symbol.Color.R<25,"dark symbol on white");
                ApplyLighting(new Ambient {Level=119,Split=true,Contrast=200});
                Tests.Check(whiteInk==false && mixed,"stay dark on seam");
                ApplyLighting(new Ambient {Level=250});Tests.Pump(230);
            }
            Tests.Check(layout.OpensLeft==left && layout.Up==up,"independent axes");
            Tests.Check(Grid.GetColumn(back)==(left?2:0) && Grid.GetColumn(search)==(left?0:2),"buttons");
            DrawFrame(1);
            Tests.Check(backScale.ScaleX==(left?-1:1),"chevron");
            Tests.Check(back.Clip is EllipseGeometry && search.Clip is EllipseGeometry,"round hover");
            var motion=Motion(0,1);
            double peak=motion.KeyFrames[1].Value;
            Tests.Check(peak>1 && peak<=1.03 && motion.KeyFrames[2].Value==1,"single opening rebound");
            DrawFrame(peak);
            var wide=capsule.Face.Value;
            Tests.Check(wide.Width>layout.Width && wide.Left>=0 && wide.Right<=Width &&
                Math.Abs(left?wide.Right-BarX-layout.Width:wide.Left-BarX)<.01,"anchored spring without clipping");
            Tests.Check(capsule.Glass==0 && centerGrid.Opacity==1 && controls.Opacity==1,
                "rebound keeps input solid");
            DrawFrame(1);
            Tests.Check(capsule.Face.Value.Width==layout.Width,"settled width");
            double last=0;
            var fold=Motion(1,0);
            for(int sample=1;sample<=100;sample++) {
                double value=motion.KeyFrames[1].InterpolateValue(0,sample/100.0);
                Tests.Check(value>=last && value<=peak,"smooth travel to peak");
                double settle=motion.KeyFrames[2].InterpolateValue(peak,sample/100.0);
                Tests.Check(settle>=1 && settle<=peak,"controlled settle");
                double closing=fold.KeyFrames[1].InterpolateValue(1,sample/100.0);
                Tests.Check(closing>=0 && closing<=1,"no rebound on collapse");
                last=value;
            }
            Tests.Check(motion.KeyFrames[1].InterpolateValue(0,.2)<.2 &&
                motion.KeyFrames[1].InterpolateValue(0,.8)>.9,"ease at both ends");
            double previous=0;
            for(int i=0;i<=10;i++) {
                DrawFrame(i/10.0);
                Rect face=capsule.Face.Value;
                double x=face.X,y=Canvas.GetTop(capsule)+face.Y;
                Tests.Check(face.Width>=previous && Math.Abs(y+face.Height/2-orbY)<.01,"continuous face");
                Tests.Check(x>=Pad-.01 && x+face.Width<=Width-Pad+.01 && y>=Pad-.01 &&
                    y+face.Height<=Height-Pad+.01,"face within bounds");
                previous=face.Width;
                if (preview && i%2==0) {
                    var bitmap=Tests.Render(stage,Width,Height,"motion"+i);
                    int stride=bitmap.PixelWidth*4;
                    var pixels=new byte[stride*bitmap.PixelHeight];
                    bitmap.CopyPixels(pixels,stride,0);
                    // Sample through the lens hole, not its contrast stroke.
                    int anchor=((int)orbY-3)*stride+((int)orbX-3)*4;
                    Console.WriteLine("frame "+i+" width "+face.Width+" alpha "+pixels[anchor+3]);
                    Tests.Check(i==0 ? pixels[anchor+3]<80 && pixels[anchor+3]>20 : pixels[anchor+3]>65,"clear glass to solid");
                    if (i==10) {
                        Tests.Check(pixels[anchor+3]==255 && capsule.Glass==0,"solid search");
                        int mid=(int)(BarX+layout.Width/2)*4+3, bottom=(int)(y+Bar);
                        Tests.Check(pixels[mid+(bottom+2)*stride]==0 &&
                            pixels[mid+((int)y-2)*stride]==0,"no shadow");
                    }
                }
            }
        }
        void CheckInputMode() {
            Tests.Check(InputMethod.GetIsInputMethodEnabled(input) &&
                InputMethod.GetPreferredImeState(input)==InputMethodState.Off &&
                InputMethod.GetPreferredImeConversionMode(input)==ImeConversionModeValues.Alphanumeric,
                "direct Latin input, IME remains switchable");
            Tests.Check(input.ReadLocalValue(InputLanguageManager.InputLanguageProperty)==DependencyProperty.UnsetValue &&
                System.Globalization.CultureInfo.InvariantCulture.Equals(InputLanguageManager.GetInputLanguage(input)) &&
                !InputLanguageManager.GetRestoreInputLanguage(input),"keep active keyboard layout");
        }
        public void PreviewOrb(Stopwatch timer) {
            PrepareOrb();
            Tests.Check(!IsVisible,"no foreground window");
            Tests.Render(stage,Width,Height,"orb");
            Console.WriteLine("Hidden orb rendered: "+timer.ElapsedMilliseconds+"ms");
            var initial=new Rect(Left,Top,Width,Height);
            OpenBar();
            Tests.Pump(500);
            Tests.Check(!moving && initial.Equals(new Rect(Left,Top,Width,Height)),"stationary on open");
            CheckInputMode();
            input.Text="t";input.Text="tr";input.Text="tru";
            for(int i=0;i<30 && choices.Count==0;i++) Tests.Pump(50);
            Tests.Check(choices.Count==5 && choices[0].Word=="true","latest input wins");
            int epoch=listEpoch;
            input.Text="tr";Tests.Pump();
            Tests.Check(listEpoch==epoch && choices.Count==5 && results.Opacity==1,"same height during reveal");
            input.Text="tru";Tests.Pump(70);
            Tests.Check(choices[0].Word=="true" && listEpoch==epoch && listOffset.Y==0 && results.Opacity==1,"same height stable");
            input.Clear();Tests.Pump(35);input.Text="tru";Tests.Pump();
            Tests.Check(results.Visibility==Visibility.Visible && results.Opacity==1,"resume interrupted hide");
            double top=Canvas.GetTop(capsule);
            input.Text="true"; Lookup();
            Tests.Pump();
            Tests.Check(input.Text=="true" && choices.Count==0 && top==Canvas.GetTop(capsule),"lookup stayed anchored");
            input.Text="非常开心";
            for(int i=0;i<40 && choices.Count==0;i++) Tests.Pump(50);
            Tests.Check(choices.Count>0 && choices[0].Word=="happy" && choices[0].Summary.Contains("开心"),"Chinese prediction");
            Tests.Pump();
            Tests.Render(stage,Width,Height,"chinese");
            input.Clear();
            Tests.Pump();
            Tests.Check(results.Visibility==Visibility.Collapsed,"hide results");
            Fold();Tests.Pump(380);
            Tests.Check(initial.Equals(new Rect(Left,Top,Width,Height)),"stationary on fold");
            Tests.Check(!expanded && !moving && !IsVisible,"fold completed");
            OpenBar();Tests.Pump(110);
            CheckInputMode();
            Console.WriteLine("Input mode: alphanumeric, IME enabled, no layout override on first open or reopen");
            double before=capsule.Face.Value.Width;
            Fold();Tests.Pump(380);
            Tests.Check(before<layout.Width && !moving && capsule.Face.Value.Width==prefs.Size,"reverse while opening");
            Cleanup();
            Close();
        }
        public void Preview(List<Entry> entries,bool up,bool detail,string name) {
            Build();
            center=new Point(up?900:100,up?720:150);
            SetStage(Placement.For(new Rect(0,0,1200,800),center));
            expanded=true;
            ArrangeBar();
            DrawFrame(1);
            ignore=true;input.Text=detail?entries[0].Word:"tru";
            ShowList(detail?Definition(entries[0]):Candidates(entries));
            if(detail) Tests.Check(HasAction(stage,"复制单词"),"detail copy button");
            Tests.Pump();
            Tests.Render(stage,Width,Height,name);
            var pos=capsule.TranslatePoint(capsule.Face.Value.TopLeft,stage);
            Console.WriteLine("bar Y: "+pos.Y+" expected "+barY); Tests.Check(Math.Abs(pos.Y-barY)<=0.51,"bar position");
            var other=results.TranslatePoint(new Point(0,0),stage);
            Tests.Check(up?other.Y+results.ActualHeight<barY:other.Y>barY+Bar,"direction");
            Tests.Check(((ScrollViewer)results.Child).ScrollableWidth==0,"no horizontal overflow");
            if(!detail) {
                back.Background=UI.Hover;
                ShowList(Candidates(new List<Entry>{entries[0]}));
                Tests.Pump();
                Tests.Render(stage,Width,Height,name+"-single");
                double single=results.ActualHeight;
                int epoch=listEpoch;
                ShowList(Message("未找到匹配词条，请检查拼写"));
                Tests.Render(stage,Width,Height,name+"-empty");
                Tests.Check(single==results.ActualHeight && listEpoch==epoch,"single and empty heights");
                Tests.Check(((FloatingSurface)results).Glass==0,"solid results");
            }
        }
    }
}
class Tests {
    static void CheckGridAmbient() {
        // A 1px dark grid at luminance 125 sits right below the split threshold
        // once a light tint is overlaid: 19% tint -> contrast > 94, 28% tint ->
        // contrast < 94. Sampling the orb's own tinted pixels can therefore
        // oscillate, while sampling outside the orb sees the untinted grid.
        using(var grid=new System.Drawing.Bitmap(33,33)) {
            using(var g=System.Drawing.Graphics.FromImage(grid)) {
                g.Clear(System.Drawing.Color.White);
                var plain=Ambient.Measure(grid,16);
                Check(plain.Uniform && !plain.WhiteIcon(true),"uniform white page releases old rim");
                g.Clear(System.Drawing.Color.FromArgb(16,4,38));
                var dark=Ambient.Measure(grid,16);
                Check(dark.Uniform && dark.WhiteIcon(false),"dark page restores the white icon");
                g.Clear(System.Drawing.Color.White);
                using(var pen=new System.Drawing.Pen(System.Drawing.Color.FromArgb(125,125,125),1)) {
                    for(int p=0;p<33;p+=6) {
                        g.DrawLine(pen,p,0,p,32);
                        g.DrawLine(pen,0,p,32,p);
                    }
                }
            }
            var outside=Ambient.Measure(grid,16);
            Check(!outside.Uniform && outside.Split && outside.Contrast>94,"grid outside sample is stable");
            using(var t19=new System.Drawing.Bitmap(33,33))
            using(var t28=new System.Drawing.Bitmap(33,33)) {
                for(int y=0;y<33;y++) for(int x=0;x<33;x++) {
                    int v=grid.GetPixel(x,y).R;
                    int a=(int)Math.Round(v*.81+255*.19), b=(int)Math.Round(v*.72+255*.28);
                    t19.SetPixel(x,y,System.Drawing.Color.FromArgb(a,a,a));
                    t28.SetPixel(x,y,System.Drawing.Color.FromArgb(b,b,b));
                }
                var inside19=Ambient.Measure(t19,16);
                var inside28=Ambient.Measure(t28,16);
                Check(inside19.Split && !inside28.Split,"grid tint feedback is avoided by outside sampling");
            }
        }
        Console.WriteLine("Grid ambient stability passed");
    }
    static void CheckAudio(bool online) {
        var speaker=new Speaker();
        var messages=new List<string>();
        string phrase="true";
        var first=speaker.Synthesize(phrase,online,CancellationToken.None,messages.Add);
        for(int i=0;i<300 && !first.IsCompleted;i++) Pump(50);
        Check(first.IsCompleted && first.Result.Length>500,"silent synthesis");
        Check(first.Result[0]==(online?255:'R'),"audio header");
        Check(messages.Count==2 && messages[0]=="语音合成中" && messages[1]=="","busy message");
        var repeat=speaker.Synthesize(phrase,online,CancellationToken.None,messages.Add);
        Check(repeat.IsCompleted && object.ReferenceEquals(repeat.Result,first.Result) && messages.Count==2,"cached audio replay");
        Console.WriteLine((online?"Edge":"Windows")+" "+phrase+" reused "+first.Result.Length+" bytes, no playback");
    }
    public static void Check(bool ok,string message) {if(!ok) throw new Exception(message);}
    public static Button FindButton(DependencyObject element,string name) {
        if(element==null) return null;
        if(element is Button && System.Windows.Automation.AutomationProperties.GetName(element)==name)
            return (Button)element;
        foreach(var child in LogicalTreeHelper.GetChildren(element)) {
            var found=FindButton(child as DependencyObject,name);
            if(found!=null) return found;
        }
        return null;
    }
    public static void Pump(int ms=260) {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(ms)};
        timer.Tick+=delegate {timer.Stop();frame.Continue=false;};
        timer.Start();Dispatcher.PushFrame(frame);
    }
    public static RenderTargetBitmap Render(FrameworkElement root,double w,double h,string name) {
        root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();
        var target=new RenderTargetBitmap((int)w,(int)h,96,96,PixelFormats.Pbgra32);
        target.Render(root);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(target));
        using(var f=File.Create(".cache/"+name+".png")) png.Save(f);
        return target;
    }
    [STAThread]
    static int Main(string[] args) {
        try {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            if(args.Length>0 && args[0]=="optional") {
                OptionalTests.Run(args);return 0;
            }
            if(args.Length>0 && args[0]=="tasks") {
                UI.Theme(1);new Settings(new Preferences(),delegate{},delegate{}).CheckTasks();return 0;
            }
            if(args.Length>0 && args[0]=="package") {
                UI.Theme(1);
                PackageTests.Run();
                return 0;
            }
            if(args.Length>0 && args[0]=="updates") {
                UI.Theme(1);
                new Floating(new Preferences()).CheckUpdates();
                return 0;
            }
            if(args.Length>0 && args[0]=="english") {
                UI.Theme(1);
                new Floating(new Preferences()).CheckEnglish();
                return 0;
            }
            if(args.Length>0 && args[0]=="shortcut") {
                UI.Theme(1);
                new Floating(new Preferences()).CheckShortcut();
                return 0;
            }
            if(args.Length>0 && args[0]=="ai") {
                UI.Theme(1);
                new Floating(new Preferences()).CheckAi();
                return 0;
            }
            if(args.Length>0 && args[0]=="translation") {
                UI.Theme(1);
                new Floating(new Preferences()).CheckTranslation();
                return 0;
            }
            if(args.Length>0 && args[0]=="dock") {
                UI.Theme(1);
                new Floating(new Preferences()).CheckDock();
                return 0;
            }
            if(args.Length>0 && args[0]=="outline") {OutlineTests.Run();return 0;}
            if(args.Length>0 && args[0]=="rim") {
                UI.Theme(1);
                for(int size=40;size<=80;size+=2)
                    new Floating(new Preferences {Size=size}).CheckMotion(true,false,false);
                Console.WriteLine("All rim sizes passed");
                System.Threading.Tasks.Task.Run(delegate {
                    var map=new RimMap(55);
                    int side=map.Radius*2+1;
                    using(var patch=new System.Drawing.Bitmap(side,side)) {
                        var clock=Stopwatch.StartNew();
                        RimFrame last=null;
                        for(int i=0;i<500;i++) {
                            using(var g=System.Drawing.Graphics.FromImage(patch)) {
                                g.Clear(System.Drawing.Color.White);
                                for(int y=i%10;y<side;y+=10)
                                    g.FillRectangle(System.Drawing.Brushes.Black,0,y,side,2);
                            }
                            var frame=map.Project(patch);
                            Check(frame!=null && frame.Image.IsFrozen && frame!=last,"new moving frame");
                            last=frame;
                        }
                        Console.WriteLine("500 synthetic scrolling frames, 55px: "+clock.ElapsedMilliseconds+"ms");
                    }
                }).GetAwaiter().GetResult();
                return 0;
            }
            if(args.Length>0 && args[0]=="zh") {
                using(var lex=new Lexicon(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","words.qd"))) {
                    foreach(var q in new[]{"苹果","电脑","真实的","非常开心","开心","心情不好","漂亮","雨伞","下雨天用来挡雨的东西","跑步","书","水","人工智能","阳光","学习","很快","忘记","开心的","狗","你好","难过","美味","勇敢","猫","不开心","中文","爱情","高兴","努力","喜欢","疲惫","爱","热爱","放弃","快速的","手机","天空中飞的交通工具","记不住","自由","图书馆","幸福","难以置信"}) {
                        var watch=Stopwatch.StartNew();
                        var result=lex.Find(q,false);
                        Console.WriteLine(q+" "+watch.ElapsedMilliseconds+"ms "+string.Join(" | ", result.ConvertAll(e=>e.Word+" "+e.Summary)));
                    }
                }
                return 0;
            }
            if(args.Length>0 && args[0]=="glass") {
                using (var glass=new OrbBackdrop()) {
                    glass.Initialize(); glass.Resize(52); glass.RefreshScene();glass.Resize(64);glass.RefreshScene();
                    Pump(80);
                    Console.WriteLine("Hidden Windows compositor initialized and resized; radial mask: "+glass.Radial);
                }
                return 0;
            }
            if(args.Length>0 && args[0]=="preview") {
                UI.Theme(1);
                new Floating(new Preferences()).ExportMotion();
                new Floating(new Preferences()).ExportDock();
                new Floating(new Preferences()).PreviewGlass();
                return 0;
            }
            if(args.Length>0 && args[0]=="load") {
                // Limit competition to one logical processor and stay below foreground priority.
                var process=Process.GetCurrentProcess();
                process.PriorityClass=ProcessPriorityClass.BelowNormal;
                long mask=process.ProcessorAffinity.ToInt64();
                process.ProcessorAffinity=new IntPtr(mask & -mask);
                var busy=new Thread(new ThreadStart(delegate {
                    var watch=Stopwatch.StartNew();
                    while(watch.ElapsedMilliseconds<2000) Thread.SpinWait(1000);
                })) {IsBackground=true};
                busy.Start();
                var start=Stopwatch.StartNew();
                UI.Theme(0);
                new Floating(new Preferences()).PreviewOrb(start);
                Console.WriteLine("Contended core test passed");return 0;
            }
            if(args.Length>0 && args[0]=="online") {
                CheckAudio(true);return 0;
            }
            var timer=Stopwatch.StartNew();
            UI.Theme(0);
            new Floating(new Preferences()).PreviewOrb(timer);
            new Floating(new Preferences()).CheckDock();
            UI.Theme(1);Pump();
            foreach(var size in new[]{40,44,54,80})
                foreach(bool left in new[]{true,false})
                    foreach(bool up in new[]{true,false})
                        new Floating(new Preferences {Size=size}).CheckMotion(left,up,size==44 && left && !up);
            timer.Restart();
            using(var lex=new Lexicon(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","words.qd"))) {
                Console.WriteLine("Entries: "+lex.Count+" / mapped in "+timer.ElapsedMilliseconds+"ms");
                var entries=lex.Find(" TRu ",false);
                Check(entries.Count==5 && entries[0].Word=="true" && entries[0].Summary=="真实的，正确的","tru ranking");
                Check(lex.Find("tru",true)[0].Word=="TRU","exact abbreviation");
                Check(lex.Find("Apple",true)[0].Summary=="苹果","case");
                Check(lex.Find("zzzzznonword",false).Count==0,"unknown");
                Check(lex.Find("",false).Count==0,"empty");
                Check(lex.Find("x",false).Count==5,"prefix x");
                Check(lex.Find("苹果",true)[0].Word=="apple","Chinese noun");
                Check(lex.Find("下雨天用来挡雨的东西",false)[0].Word=="umbrella","description");
                Check(lex.Find("不开心",false)[0].Word=="unhappy","negative clue");
                Check(lex.Find("trU",false)[0].Word=="true","English after Chinese");
                timer.Restart();
                for(int i=0;i<100;i++)
                    foreach(string word in new[]{"a","s","t","tr","tru","true","hello","diction","x","abc"})
                        lex.Find(word,false);
                Console.WriteLine("1000 warm queries: "+timer.ElapsedMilliseconds+"ms");
                foreach(int x in new[]{-1400,0,100,1700})
                    foreach(int y in new[]{46,300,650,754}) {
                        var area=new Rect(x<0?-1600:0,0,1600,800);
                        var docked=Placement.Dock(area,new Point(x,y),44);
                        Check(docked.X==(x>area.Left+800?area.Right-43:area.Left+43),"nearest edge");
                        var p=Placement.For(area,new Point(x,y));
                        Check(p.Left>=area.Left && p.Left+p.Width<=area.Right && p.Top==Placement.Clamp(y-29,19,723),"clamp");
                        Check(p.Up==(y>450),"flip");
                    }
                foreach(var dark in new[]{false,true}) {
                    var prefs=new Preferences{Theme=dark?2:1,Online=dark,Startup=true};
                    UI.Theme(prefs.Theme);Pump();
                    var settings=new Settings(prefs,delegate{},delegate{});
                    var border=(Border)settings.Content;
                    Render(border,settings.Width,settings.Height,dark?"settings-dark":"settings");
                    if (settings.Height>=666) {
                        var shell=(Grid)border.Child;
                        Check(((ScrollViewer)((Grid)shell.Children[0]).Children[0]).ScrollableHeight==0,"settings overflow");
                    }
                    new Floating(prefs).Preview(entries,dark,false,dark?"up":"down");
                    if(!dark) new Floating(prefs).Preview(lex.Find("true",true),true,true,"detail");
                }
            }
            CheckGridAmbient();
            var cache=new AudioCache();
            cache.Put("first",new byte[5*1024*1024]);cache.Put("second",new byte[5*1024*1024]);
            Check(cache.Get("first")==null && cache.Get("second")!=null,"cache byte cap");
            for(int n=0;n<128;n++) cache.Put(n.ToString(),new byte[10]);
            Check(cache.Get("second")==null && cache.Get("0")!=null,"cache entry cap");
            Check(AudioCache.Key("true",true)!=AudioCache.Key("true",false),"separate voices");
            if(args.Length>0 && args[0]=="ui") {Console.WriteLine("UI PASS");return 0;}
            CheckAudio(false);
            Console.WriteLine("PASS");return 0;
        } catch(Exception e) {Console.Error.WriteLine(e);return 1;}
    }
}
