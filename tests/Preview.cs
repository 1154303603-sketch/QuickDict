using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace QuickDict {
    sealed partial class Floating {
        // The host backdrop is external to WPF. Approximate that one layer
        // offline with a blurred copy of a synthetic scene and the real mask.
        static Brush TestBackground(int n) {
            if(n==6 || n==7) {
                var paper=new DrawingGroup();
                using(var dc=paper.Open()) {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(218,207,221)),null,new Rect(0,0,80,80));
                    if(n==6) {
                        for(int i=0;i<3;i++) dc.DrawText(new FormattedText(
                            new[]{"已知条件","求解过程","参考答案"}[i],System.Globalization.CultureInfo.CurrentCulture,
                            FlowDirection.LeftToRight,new Typeface("Microsoft YaHei"),19,Brushes.Black,3),
                            new Point(2,i*28-4));
                    } else {
                        for(int i=0;i<8;i++)
                            dc.DrawLine(new Pen(Brushes.Black,1.45),new Point(0,5+i*10),new Point(80,5+i*10));
                    }
                }
                return new DrawingBrush(paper);
            }
            var dark=Color.FromRgb(49,12,13);
            if(n==0) return new SolidColorBrush(dark);
            if(n==1) return new LinearGradientBrush(new GradientStopCollection {
                new GradientStop(Color.FromRgb(15,24,14),.39),new GradientStop(Colors.White,.39),
                new GradientStop(Colors.White,.45),new GradientStop(dark,.45)
            },0);
            if(n==4) return Brushes.White;
            if(n==5) {
                var track=new DrawingGroup();
                using(var dc=track.Open()) {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(236,236,236)),null,new Rect(0,0,80,80));
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(210,213,214)),null,new Rect(0,36,80,9));
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(73,148,236)),null,new Rect(-5,36,42,9),4.5,4.5);
                }
                return new DrawingBrush(track) {ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,80,80)};
            }
            if(n==3) return new LinearGradientBrush(new GradientStopCollection {
                new GradientStop(Color.FromRgb(26,81,76),.27),
                new GradientStop(Color.FromRgb(158,103,82),.275),
                new GradientStop(Color.FromRgb(106,48,38),.49),
                new GradientStop(Color.FromRgb(6,91,96),.495),
                new GradientStop(Color.FromRgb(17,62,61),1)
            },107);
            var scene=new DrawingGroup();
            using(var dc=scene.Open()) {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(208,198,198),
                    Color.FromRgb(244,179,143),78),null,new Rect(0,0,80,80));
                var wood=new Random(12);
                for(int x=0;x<32;x++) {
                    byte b=(byte)wood.Next(24,110);
                    dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(b,(byte)(b*.8),(byte)(b*.6))),.7),
                        new Point(50+x*.35,0),new Point(34+x*.35,80));
                }
            }
            return new DrawingBrush(scene);
        }
        RenderTargetBitmap StageRegion(Rect region,int scale) {
            stage.Measure(new Size(Width,Height));
            stage.Arrange(new Rect(0,0,Width,Height));stage.UpdateLayout();
            var view=new DrawingVisual();
            using(var dc=view.RenderOpen()) {
                var brush=new VisualBrush(stage) {ViewboxUnits=BrushMappingMode.Absolute,Viewbox=region};
                dc.DrawRectangle(brush,null,new Rect(region.Size));
            }
            var bitmap=new RenderTargetBitmap((int)region.Width*scale,(int)region.Height*scale,
                96*scale,96*scale,PixelFormats.Pbgra32);
            bitmap.Render(view);
            return bitmap;
        }
        BitmapSource OrbFrame() {
            return StageRegion(new Rect(orbX-40,orbY-40,80,80),3);
        }
        void PreviewRim(Brush bg,BitmapSource soft,Brush mask,RimMap map) {
            capsule.SetRim(null);
            var field=new DrawingVisual();
            var rect=new Rect(0,0,80,80);
            using(var dc=field.RenderOpen()) {
                dc.DrawRectangle(bg,null,rect);
                dc.PushOpacityMask(mask);
                dc.DrawImage(soft,rect);
                dc.Pop();
                dc.DrawImage(OrbFrame(),rect);
            }
            var underlay=new RenderTargetBitmap(240,240,288,288,PixelFormats.Pbgra32);
            underlay.Render(field);
            int w=map.Radius*2+1;
            using(var patch=new System.Drawing.Bitmap(w,w)) {
                var data=patch.LockBits(new System.Drawing.Rectangle(0,0,w,w),
                    System.Drawing.Imaging.ImageLockMode.WriteOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try {underlay.CopyPixels(new Int32Rect(120-map.Radius,120-map.Radius,w,w),data.Scan0,w*w*4,4*w);}
                finally {patch.UnlockBits(data);}
                capsule.SetRim(map.Project(patch));
            }
        }
        public void PreviewGlass() {
            UI.Theme(1);Tests.Pump(230);
            var area=new Rect(0,0,1200,800);
            center=Placement.Dock(area,new Point(20,250),prefs.Size);
            SetStage(Placement.For(area,center));
            var row=new DrawingVisual();
            var map=new RimMap(3*prefs.Size);
            double r=(prefs.Size-2)*.5;
            var mask=new RadialGradientBrush {RadiusX=r/80,RadiusY=r/80};
            for(int i=0;i<OrbBackdrop.Radii.Length;i++)
                mask.GradientStops.Add(new GradientStop(Color.FromArgb(OrbBackdrop.Diffusion[i],255,255,255),
                    OrbBackdrop.Radii[i]));
            mask.GradientStops.Add(new GradientStop(Colors.Transparent,1));
            using(var dc=row.RenderOpen()) {
                for(int n=0;n<8;n++) {
                    var rect=new Rect((n%4)*80,n/4*80,80,80);
                    var bg=TestBackground(n);
                    var layer=new System.Windows.Controls.Border {Background=bg,
                        Effect=new System.Windows.Media.Effects.BlurEffect {Radius=6}};
                    layer.Measure(rect.Size);layer.Arrange(new Rect(rect.Size));layer.UpdateLayout();
                    var soft=new RenderTargetBitmap(240,240,288,288,PixelFormats.Pbgra32);
                    soft.Render(layer);
                    dc.DrawRectangle(bg,null,rect);
                    dc.PushOpacityMask(mask);
                    dc.DrawImage(soft,rect);
                    dc.Pop();
                    bool dark=n<2 || n==3;
            ApplyLighting(new Ambient {Level=dark?30:215,Split=n==1,Contrast=n==1?200:0});
                    TiltTo(n==3?30:-10);
                    Tests.Pump(370);
                    Tests.Check(dark?capsule.Symbol.Color.R>240:capsule.Symbol.Color.R<25,"adaptive ink");
                    PreviewRim(bg,soft,mask,map);
                    dc.DrawImage(OrbFrame(),rect);
                }
            }
            var bitmap=new RenderTargetBitmap(960,480,288,288,PixelFormats.Pbgra32);
            bitmap.Render(row);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file=File.Create("QuickDict-glass.png")) png.Save(file);
            using(var file=File.Create("QuickDict-scroll.gif")) {
                for(int i=0;i<60;i++) {
                    var scene=new DrawingGroup();
                    var rect=new Rect(0,0,80,80);
                    using(var dc=scene.Open()) {
                        dc.DrawRectangle(Brushes.WhiteSmoke,null,rect);
                        dc.PushClip(new RectangleGeometry(rect));
                        for(int j=-1;j<=6;j++) {
                            double y=j*16-i*16.0/60;
                            dc.DrawLine(new Pen(Brushes.DimGray,1.45),new Point(0,y),new Point(80,y));
                        }
                        dc.Pop();
                    }
                    var bg=new DrawingBrush(scene) {ViewboxUnits=BrushMappingMode.Absolute,Viewbox=rect};
                    var layer=new System.Windows.Controls.Border {Background=bg,
                        Effect=new System.Windows.Media.Effects.BlurEffect {Radius=6}};
                    layer.Measure(rect.Size);layer.Arrange(rect);layer.UpdateLayout();
                    var soft=new RenderTargetBitmap(240,240,288,288,PixelFormats.Pbgra32);
                    soft.Render(layer);
                    PreviewRim(bg,soft,mask,map);
                    var view=new DrawingVisual();
                    using(var dc=view.RenderOpen()) {
                        dc.DrawRectangle(bg,null,rect);
                        dc.PushOpacityMask(mask);
                        dc.DrawImage(soft,rect);
                        dc.Pop();
                        dc.DrawImage(OrbFrame(),rect);
                    }
                    var frame=new RenderTargetBitmap(240,240,288,288,PixelFormats.Pbgra32);
                    frame.Render(view);
                    WriteFrame(file,new FormatConvertedBitmap(frame,PixelFormats.Indexed8,BitmapPalettes.Gray256,0),2);
                }
                file.WriteByte(0x3b);
            }
            capsule.SetRim(null);
            using(var file=File.Create("QuickDict-ink.gif")) {
                foreach(byte level in new byte[]{246,35,246}) {
                    stage.Background=new SolidColorBrush(Color.FromRgb(level,level,level));
                    ApplyLighting(new Ambient {Level=level});
                    var elapsed=System.Diagnostics.Stopwatch.StartNew();
                    while(true) {
                        long start=elapsed.ElapsedMilliseconds;
                        var frame=new FormatConvertedBitmap(OrbFrame(),PixelFormats.Indexed8,BitmapPalettes.Gray256,0);
                        bool done=elapsed.ElapsedMilliseconds>=350 || (level==246 && file.Position==0);
                        if(!done) Tests.Pump(12);
                        byte delay=(byte)Math.Max(2,Math.Min(25,(elapsed.ElapsedMilliseconds-start+5)/10));
                        WriteFrame(file,frame,done?(byte)65:delay);
                        if(done) break;
                    }
                }
                file.WriteByte(0x3b);
            }
            Cleanup();Close();
        }
        // Sample the application's actual keyframes on a fixed clock without
        // showing a window or relying on desktop capture or compositor timing.
        static double ValueAt(DoubleAnimationUsingKeyFrames curve,double time) {
            int k=1;
            while (curve.KeyFrames[k].KeyTime.TimeSpan.TotalMilliseconds<time) k++;
            var a=curve.KeyFrames[k-1];var b=curve.KeyFrames[k];
            double fraction=(time-a.KeyTime.TimeSpan.TotalMilliseconds)/
                (b.KeyTime.TimeSpan-a.KeyTime.TimeSpan).TotalMilliseconds;
            return b.InterpolateValue(a.Value,fraction);
        }
        public void ExportDock() {
            var area=new Rect(0,0,520,800);
            Point start=Placement.Dock(area,new Point(20,68),prefs.Size);
            Point release=Placement.Free(area,new Point(298,110),prefs.Size);
            Point end=Placement.Dock(area,release,prefs.Size);
            var spring=DockMotion((end-release).Length);
            double travel=spring.KeyFrames[2].KeyTime.TimeSpan.TotalMilliseconds;
            center=start;
            SetStage(Placement.For(area,center));
            var open=Motion(0,1);
            double duration=open.KeyFrames[2].KeyTime.TimeSpan.TotalMilliseconds;
            var bg=new SolidColorBrush(Color.FromRgb(233,233,233));
            using(var file=File.Create("QuickDict-dock.gif")) {
                int arrive=23+(int)Math.Ceiling(travel/20);
                int last=arrive+(int)Math.Ceiling(duration/20);
                for(int i=0;i<=last;i++) {
                    if(i<=23) {
                        double t=Ramp(i/23.0,0,1);
                        center=Placement.Free(area,start+(release-start)*t+new Vector(0,-27*Math.Sin(t*Math.PI)),prefs.Size);
                    } else if(i<=arrive) {
                        center=release+(end-release)*ValueAt(spring,Math.Min(travel,(i-23)*20));
                    }
                    if(i==arrive) {
                        Build();
                        SetStage(Placement.For(area,end));
                        ArrangeBar();
                    }
                    DrawFrame(i<=arrive?0:ValueAt(open,Math.Min(duration,(i-arrive)*20)));
                    var region=new Rect(BarX-Pad,barY-Pad,layout.Width+2*Pad,capsule.Height);
                    var layer=StageRegion(region,2);
                    var scene=new DrawingVisual();
                    using(var dc=scene.RenderOpen()) {
                        dc.DrawRectangle(bg,null,new Rect(0,0,520,190));
                        dc.DrawImage(layer,new Rect(center.X-orbX+region.X,center.Y-orbY+region.Y,region.Width,region.Height));
                    }
                    var bitmap=new RenderTargetBitmap(780,285,144,144,PixelFormats.Pbgra32);
                    bitmap.Render(scene);
                    WriteFrame(file,new FormatConvertedBitmap(bitmap,PixelFormats.Indexed8,BitmapPalettes.Gray256,0),
                        (byte)(i==0?45:i==arrive?40:i==last?95:2));
                }
                file.WriteByte(0x3b);
            }
            Cleanup();Close();
        }
        public void ExportMotion() {
            Build();
            center=Placement.Dock(new Rect(0,0,1200,800),new Point(900,160),prefs.Size);
            SetStage(Placement.For(new Rect(0,0,1200,800),center));
            ArrangeBar();
            stage.Background=new SolidColorBrush(Color.FromRgb(239,239,239));
            const int step=20;
            using(var output=File.Create("QuickDict-motion.gif")) {
            foreach (int target in new[]{1,0}) {
                var curve=Motion(1-target,target);
                double duration=curve.KeyFrames[curve.KeyFrames.Count-1].KeyTime.TimeSpan.TotalMilliseconds;
                int count=(int)Math.Ceiling(duration/step);
                for(int i=target==1?0:1;i<=count;i++) {
                    double time=Math.Min(duration,i*step);
                    DrawFrame(ValueAt(curve,time));
                    var bitmap=StageRegion(new Rect(BarX-Pad,barY-Pad,layout.Width+2*Pad,capsule.Height),2);
                    var indexed=new FormatConvertedBitmap(bitmap,PixelFormats.Indexed8,BitmapPalettes.Gray256,0);
                    byte delay=(byte)(i==0?35:i==count?(target==1?110:39):step/10);
                    WriteFrame(output,indexed,delay);
                }
            }
            output.WriteByte(0x3b);
            }
        }
        static void WriteFrame(Stream output,BitmapSource indexed,byte delay) {
            // WPF emits local palettes but omits frame delays. Preserve each
            // image block and write its graphics control extension explicitly.
            var gif=new GifBitmapEncoder();
            gif.Frames.Add(BitmapFrame.Create(indexed));
            using(var data=new MemoryStream()) {
                gif.Save(data);
                byte[] bytes=data.ToArray();
                int header=13+((bytes[10]&128)==0?0:6<<(bytes[10]&7));
                if (bytes[header]!=0x2c) throw new InvalidDataException("Missing image descriptor");
                if (output.Position==0) {
                    output.Write(bytes,0,header);
                    byte[] loop={33,255,11,78,69,84,83,67,65,80,69,50,46,48,3,1,0,0,0};
                    output.Write(loop,0,loop.Length);
                }
                byte[] timing={33,249,4,4,delay,0,0,0};
                output.Write(timing,0,timing.Length);
                output.Write(bytes,header,bytes.Length-header-1);
            }
        }
    }
}
