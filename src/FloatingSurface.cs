using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace QuickDict {
    // Only the orb opts into glass. List surfaces always use solid paper.
    sealed class FloatingSurface : Border {
        static readonly Pen Edge = new Pen(UI.Ink,.8);
        static GradientStop White(byte alpha,double at) {
            return new GradientStop(Color.FromArgb(alpha,255,255,255),at);
        }
        static GradientStop Ink(byte alpha,double at) {
            return new GradientStop(Color.FromArgb(alpha,9,13,20),at);
        }
        // Keep the field flat. Confine the moving highlights to the bevel.
        readonly RotateTransform angle=new RotateTransform(0,.5,.5);
        readonly Pen specular,underLight,glassEdge,paperBevel;
        readonly LinearGradientBrush reflection;
        readonly Pen reflectedEdge;
        readonly Brush sheen;
        public readonly SolidColorBrush Symbol=new SolidColorBrush();
        public readonly SolidColorBrush Halo=new SolidColorBrush();
        readonly SolidColorBrush tint=new SolidColorBrush();
        double glass;
        bool darkTarget,splitTarget,paperTarget;
        public FloatingSurface() {
            glassEdge=new Pen(Symbol,.8);
            paperBevel=new Pen(Ramp(White(245,0),White(120,.12),White(0,.42),
                Ink(0,.64),Ink(12,.88),Ink(30,1)),1.45);
            reflection=Ramp(White(0,0),White(0,.5),White(0,1));
            reflectedEdge=new Pen(reflection,.92);
            sheen=Ramp(Ink(21,0),Ink(0,.17),White(0,.46),White(32,.88),White(88,1));
            underLight=new Pen(Ramp(Ink(28,0),Ink(8,.17),Ink(0,.35),
                Ink(0,.61),Ink(9,.87),Ink(19,1)),1);
            specular=new Pen(Ramp(White(232,0),White(168,.07),White(84,.32),
                White(48,.60),White(86,.87),White(161,1)),.90);
            darkTarget=UI.Dark;
            SetValue(DarkGroundProperty,UI.Dark?1.0:0.0);
            Palette();
        }
        LinearGradientBrush Ramp(params GradientStop[] stops) {
            return new LinearGradientBrush(new GradientStopCollection(stops),new Point(.5,0),new Point(.5,1)) {
                RelativeTransform=angle
            };
        }
        public static readonly DependencyProperty TiltProperty=DependencyProperty.Register(
            "Tilt",typeof(double),typeof(FloatingSurface),
            new FrameworkPropertyMetadata(0.0,FrameworkPropertyMetadataOptions.AffectsRender));
        public double Tilt {get{return (double)GetValue(TiltProperty);}}
        static readonly DependencyProperty DarkGroundProperty=DependencyProperty.Register(
            "DarkGround",typeof(double),typeof(FloatingSurface),new FrameworkPropertyMetadata(
                0.0,FrameworkPropertyMetadataOptions.AffectsRender,
                (d,e)=>((FloatingSurface)d).Palette()));
        double DarkGround {get{return (double)GetValue(DarkGroundProperty);}}
        static readonly DependencyProperty SplitProperty=DependencyProperty.Register(
            "Split",typeof(double),typeof(FloatingSurface),new PropertyMetadata(
                0.0,(d,e)=>((FloatingSurface)d).Palette()));
        double Split {get{return (double)GetValue(SplitProperty);}}
        static readonly DependencyProperty PaperProperty=DependencyProperty.Register(
            "Paper",typeof(double),typeof(FloatingSurface),new FrameworkPropertyMetadata(
                0.0,FrameworkPropertyMetadataOptions.AffectsRender,(d,e)=>((FloatingSurface)d).Palette()));
        double Paper {get{return (double)GetValue(PaperProperty);}}
        public double Glass {
            get{return glass;}
            set{glass=value;if(glass==0) rim=null;Palette();}
        }
        public void Adapt(bool dark,bool split,bool paper=false) {
            if(paperTarget!=paper) Fade(PaperProperty,Paper,paper,230);
            paperTarget=paper;
            if(darkTarget!=dark) Fade(DarkGroundProperty,DarkGround,dark,300);
            if(splitTarget!=split) Fade(SplitProperty,Split,split,180);
            darkTarget=dark;
            splitTarget=split;
        }
        void Fade(DependencyProperty property,double current,bool target,int ms) {
            // Reversals start at the displayed value, including during a drag.
            double end=target?1:0;
            double duration=ms*Math.Sqrt(Math.Abs(end-current));
            BeginAnimation(property,new DoubleAnimation(current,end,TimeSpan.FromMilliseconds(duration)) {
                EasingFunction=new SineEase {EasingMode=EasingMode.EaseInOut}
            });
        }
        void Palette() {
            double dark=DarkGround;
            Symbol.Color=Blend(UI.Ink.Color,20+232*dark+26*Paper*(1-dark),glass);
            // A uniform, translucent wash lifts dark backgrounds slightly.
            // Fade into the theme paper as the capsule opens.
            tint.Color=Blend(UI.Paper.Color,255-123*dark-106*Paper*(1-dark),glass);
            tint.Opacity=1-(.81-.09*Split)*glass;
            // Keep the fine contrast stroke light as the symbol passes grey.
            Halo.Color=Blend(Colors.White,12,dark*dark*dark);
            Halo.Opacity=glass*(.12+.42*Split+.30*Math.Sin(Math.PI*dark));
        }
        static Color Blend(Color from,double grey,double t) {
            return Color.FromRgb((byte)Math.Round(from.R+(grey-from.R)*t),
                (byte)Math.Round(from.G+(grey-from.G)*t),(byte)Math.Round(from.B+(grey-from.B)*t));
        }
        public double LightX=.34;
        public Rect? Face;
        RimFrame rim;
        public double RimOpacity {
            get{return rimOpacity;}
            set{if(rimOpacity!=value) {rimOpacity=value;InvalidateVisual();}}
        }
        double rimOpacity=1;
        public void SetRim(RimFrame value) {
            if(rim==value) return;
            rim=value;
            if(value!=null) {
                Color hue=value.Reflection;
                reflection.GradientStops[0].Color=hue;
                hue.A=(byte)(hue.A*.78);
                reflection.GradientStops[1].Color=hue;
            }
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc) {
            var bounds=Face??new Rect(RenderSize);
            if (bounds.Width<1 || bounds.Height<1) return;
            double radius=Math.Min(CornerRadius.TopLeft,bounds.Height/2);
            bounds.Inflate(-.4,-.4);
            radius-=.4;
            if (Glass>0) {
                double direction=(LightX-.5)*165+Tilt;
                if(angle.Angle!=direction) angle.Angle=direction;
                dc.DrawRoundedRectangle(tint,null,bounds,radius,radius);
                // Release the circular distortion before the bar widens.
                double fade=RimOpacity*Glass*Math.Max(0,1-3*(bounds.Width-bounds.Height)/bounds.Height);
                if(rim!=null && Face.HasValue && fade>0) {
                    dc.PushOpacity(fade);
                    dc.DrawImage(rim.Image,Face.Value);
                    dc.Pop();
                }
                dc.PushOpacity(Glass*(1-.75*DarkGround)*(1-.9*Paper));
                dc.DrawRoundedRectangle(sheen,null,bounds,radius,radius);
                dc.Pop();
                dc.PushOpacity(Glass);
                var inner=bounds;
                inner.Inflate(-.98,-.98);
                dc.PushOpacity((1-.8*DarkGround)*(1-Paper));
                dc.DrawRoundedRectangle(null,underLight,inner,radius-.98,radius-.98);
                dc.Pop();
                if(Paper>0) {
                    dc.PushOpacity(Paper);
                    dc.DrawRoundedRectangle(null,paperBevel,inner,radius-.98,radius-.98);
                    dc.Pop();
                }
                inner.Inflate(.87,.87);
                dc.DrawRoundedRectangle(null,specular,inner,radius-.11,radius-.11);
                dc.Pop();
                dc.PushOpacity(1-(.86+.08*DarkGround-.11*Paper)*Glass);
                dc.DrawRoundedRectangle(null,glassEdge,bounds,radius,radius);
                dc.Pop();
                if(rim!=null && fade>0) {
                    dc.PushOpacity(fade*(1-.73*DarkGround));
                    dc.DrawRoundedRectangle(null,reflectedEdge,bounds,radius,radius);
                    dc.Pop();
                }
            } else dc.DrawRoundedRectangle(UI.Paper,Edge,bounds,radius,radius);
        }
    }
}
