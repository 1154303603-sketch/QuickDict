using System;
using System.Drawing;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace QuickDict {
    // Retain only brightness statistics and the current refracted rim.
    // Neither is written to disk or used by search or speech.
    struct Ambient {
        public double Level;
        public bool Split;
        public bool Uniform;
        public int Contrast;
        public RimFrame Rim;
        public bool WhiteIcon(bool? previous) {
            // Two thresholds keep the contrast stable on moving boundaries.
            return Level<(previous.HasValue?(previous.Value?141:113):127);
        }

        public static Ambient Measure(Bitmap patch) {
            return Measure(patch,patch.Width/2);
        }
        public static Ambient Measure(Bitmap patch,int radius) {
            var values=new int[24];
            int center=patch.Width/2;
            int total=0;
            int delta=0;
            Color first=patch.GetPixel(center+radius,center);
            for(int i=0;i<values.Length;i++) {
                // Avoid the symbol's stroke and the specular rim.
                double angle=2*Math.PI*i/values.Length;
                Color c=patch.GetPixel(center+(int)Math.Round(radius*Math.Cos(angle)),
                                       center+(int)Math.Round(radius*Math.Sin(angle)));
                values[i]=(54*c.R+183*c.G+19*c.B)>>8;
                delta=Math.Max(delta,Math.Max(Math.Abs(c.R-first.R),Math.Max(Math.Abs(c.G-first.G),Math.Abs(c.B-first.B))));
                total+=values[i];
            }
            Array.Sort(values);
            int contrast=values[19]-values[4];
            bool split=contrast>94;
            double mean=(double)total/values.Length;
            // Across a sharp seam, the median alone jumps by an entire tonal
            // range as soon as one sample crosses the halfway point.
            return new Ambient {
                Level=split?mean:.65*mean+.35*(values[11]+values[12])/2,
                Split=split, Contrast=contrast, Uniform=delta<=5
            };
        }

        public static Ambient? Read(int x,int y,RimMap map) {
            int radius=map.Radius;
            try {
                // Contrast/icon tone must come from outside the orb. Sampling
                // under the orb reads our own tint and can oscillate on high
                // contrast grids. One larger capture covers both the outer
                // ring and the rim source; a second CopyFromScreen per frame
                // halves the achievable sampling rate.
                int outer=(int)Math.Round(radius*1.62);
                const int margin=3;
                int side=(outer+margin)*2+1;
                using(var background=new Bitmap(side,side)) {
                    using(var g=Graphics.FromImage(background))
                        g.CopyFromScreen(x-outer-margin,y-outer-margin,0,0,background.Size,CopyPixelOperation.SourceCopy);
                    var sample=Measure(background,outer);
                    // A flat surround has no edge to refract. In particular,
                    // don't keep feeding a previous page's lit rim back into itself.
                    if(sample.Uniform) return sample;
                    int center=outer+margin;
                    using(var patch=background.Clone(new Rectangle(center-radius,center-radius,radius*2+1,radius*2+1),
                        System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                        sample.Rim=map.Project(patch);
                    return sample;
                }
            } catch(Win32Exception) {return null;}
              catch(ExternalException) {return null;}
              catch(ArgumentException) {return null;}
        }
    }

    sealed partial class Floating {
        bool following;
        DispatcherTimer lightWatch;
        int lightEpoch,lastRead;
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        IntPtr lastForeground;
        int refreshedAt;
        void RefreshScene() {
            capsule.SetRim(null);lastRim=null;whiteInk=null;
            capsule.InvalidateVisual();
            if(backdrop==null || unchecked(Environment.TickCount-refreshedAt)<400 && refreshedAt!=0) return;
            refreshedAt=Environment.TickCount;
            try {backdrop.RefreshScene();UpdateGlass();}
            catch(COMException) { /* Retain the WPF surface while the desktop compositor recovers. */ }
        }
        TimeSpan lastFrame;
        RimFrame lastRim;
        double lastLevel;
        bool sampling;
        bool? whiteInk;
        bool mixed;
        RimMap rimMap;
        int rimSize;
        System.Windows.Point rimCenter;
        void UpdateRimPosition() {
            double shift=(center-rimCenter).Length/prefs.Size;
            capsule.RimOpacity=1-Ramp(shift,.105,.32);
            if(capsule.RimOpacity==0) capsule.SetRim(null);
        }
        void StartLighting() {
            FollowMotion();
            SampleLighting();
        }
        void FollowMotion() {
            if(following || expanded || closed || System.Windows.SystemParameters.HighContrast) return;
            following=true;
            if(lightWatch==null) {
                lightWatch=new DispatcherTimer(DispatcherPriority.Background) {Interval=TimeSpan.FromMilliseconds(120)};
                lightWatch.Tick+=delegate {
                    if(!following || expanded || closed) return;
                    IntPtr foreground=GetForegroundWindow();
                    if(foreground!=lastForeground) {
                        lastForeground=foreground;
                        ++lightEpoch;
                        RefreshScene();
                        SampleLighting();
                        return;
                    }
                    if(unchecked(Environment.TickCount-lastRead)>=100) SampleLighting();
                };
            }
            lightWatch.Start();
            lastFrame=TimeSpan.MinValue;
            System.Windows.Media.CompositionTarget.Rendering+=OnGlassFrame;
        }
        void OnGlassFrame(object sender,EventArgs e) {
            var now=((System.Windows.Media.RenderingEventArgs)e).RenderingTime;
            if(now==lastFrame) return;
            lastFrame=now;
            // Stay on the display's render cadence while the orb is collapsed.
            // The single-flight guard skips a frame only if its capture is late.
            SampleLighting();
        }
        void StopLighting() {
            ++lightEpoch;
            if(lightWatch!=null) lightWatch.Stop();
            if(following) System.Windows.Media.CompositionTarget.Rendering-=OnGlassFrame;
            following=false;
            lastRim=null;
        }
        async void SampleLighting() {
            if(sampling || closed || !IsVisible || expanded || moving || capsule.Glass==0) return;
            sampling=true;
            int epoch=lightEpoch;
            lastRead=Environment.TickCount;
            int x=(int)Math.Round(center.X*scale),y=(int)Math.Round(center.Y*scale);
            int size=(int)Math.Round(prefs.Size*scale);
            try {
                var sample=await Task.Run(()=>{
                    if(rimMap==null || size!=rimSize) {
                        rimMap=new RimMap(size);
                        rimSize=size;
                    }
                    return Ambient.Read(x,y,rimMap);
                });
                if(epoch!=lightEpoch || closed || moving || expanded || size!=(int)Math.Round(prefs.Size*scale)) return;
                if(!sample.HasValue) {
                    capsule.SetRim(null);lastRim=null;whiteInk=null;
                    return;
                }
                double drift=Math.Max(Math.Abs(center.X*scale-x),Math.Abs(center.Y*scale-y));
                if(drift>size*.35) return;
                var next=sample.Value;
                if(unchecked(Environment.TickCount-lastRead)>250) next.Rim=null;
                if(!dragging && !docking && Math.Abs(next.Level-lastLevel)>64) RefreshScene();
                if(next.Rim!=lastRim || Math.Abs(next.Level-lastLevel)>2) FollowMotion();
                lastLevel=next.Level;
                lastRim=next.Rim;
                if(drift<=size*.24) {
                    rimCenter=new System.Windows.Point(x/scale,y/scale);
                    capsule.SetRim(next.Rim);
                    UpdateRimPosition();
                }
                ApplyLighting(next);
            } finally {
                if(expanded || closed) rimMap=null;
                sampling=false;
            }
        }
        void ApplyLighting(Ambient sample) {
            bool white=sample.WhiteIcon(whiteInk);
            // Keep the split state through a small hysteresis band so a grid
            // seam near the threshold cannot flip the tint every sample.
            bool split=mixed?sample.Contrast>82:sample.Split;
            if(whiteInk==white && mixed==split) return;
            mixed=split;
            whiteInk=white;
            capsule.Adapt(white,split);
        }
    }
}
