using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Input;
using Microsoft.Win32;

namespace QuickDict {
    static class UI {
        static UI() {}
        internal static string Resources=AppDomain.CurrentDomain.GetData("QuickDict.UI") as string??AppDomain.CurrentDomain.BaseDirectory;
        public static readonly FontFamily Font = new FontFamily(new Uri(Resources), "./assets/#MiSans, Microsoft YaHei UI");
        public static readonly BitmapFrame Logo = LoadLogo();
        static BitmapFrame LoadLogo() {
            var frames = new IconBitmapDecoder(new Uri(Resources + "assets/QuickDict.ico"),
                BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames;
            var best=frames[0];
            foreach(var frame in frames) if(frame.PixelWidth>best.PixelWidth) best=frame;
            return best;
        }
        public static SolidColorBrush Ink = new SolidColorBrush(), Muted = new SolidColorBrush(),
            Paper = new SolidColorBrush(), Base = new SolidColorBrush(), Line = new SolidColorBrush(),
            Hover = new SolidColorBrush(), Selected = new SolidColorBrush(),
            Link = new SolidColorBrush(), TabTrack = new SolidColorBrush(), TabFace = new SolidColorBrush();
        public static bool Dark;
        static bool initialized;
        public static void Theme(int mode) {
            Dark = mode == 2 || (mode == 0 && Convert.ToInt32(Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) ?? 1) == 0);
            string[] colors = Dark ?
                new [] {"F6F6F6","AEAEAF","252526","19191A","39393B","424244","555557","61ACFF","28282A","434345"} :
                new [] {"1B1B1D","707073","FFFFFF","F4F4F5","E6E6E8","ECECEE","DFDFE2","0066CC","E6E6E9","FFFFFF"};
            int i = 0;
            foreach (var brush in new [] { Ink,Muted,Paper,Base,Line,Hover,Selected,Link,TabTrack,TabFace }) {
                Color c = (Color)ColorConverter.ConvertFromString("#" + colors[i++]);
                Color from = brush.Color;
                brush.Color = c;
                if (initialized) brush.BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation(from,c,TimeSpan.FromMilliseconds(190)){FillBehavior=FillBehavior.Stop});
            }
            initialized = true;
        }
        public static void Animate(Animatable obj, DependencyProperty prop, double from, double to, int ms=170) {
            obj.SetValue(prop,to);
            obj.BeginAnimation(prop,Motion(from,to,ms));
        }
        public static void Animate(UIElement obj, DependencyProperty prop, double from, double to, int ms=170, Action end=null) {
            obj.SetValue(prop,to);
            var a = Motion(from,to,ms);
            if (end != null) a.Completed += delegate { end(); };
            obj.BeginAnimation(prop,a);
        }
        static DoubleAnimation Motion(double from,double to,int ms) {
            return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)) {
                FillBehavior=FillBehavior.Stop,EasingFunction=new CubicEase {EasingMode=EasingMode.EaseOut}
            };
        }
        public static Border Box(Brush bg,double radius,UIElement child=null, bool edge=false) {
            return new Border { Background=bg, CornerRadius=new CornerRadius(radius), Child=child,
                BorderBrush=Line, BorderThickness=new Thickness(edge?1:0) };
        }
        public static TextBlock Text(string value,double size=15, Brush color=null,bool strong=false) {
            return new TextBlock {Text=value,FontFamily=Font,FontSize=size,Foreground=color??Ink,
                FontWeight=strong ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis};
        }
        public static FrameworkElement Mark(double size) {
            var image = new Image {Source=Logo,Width=size,Height=size};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            return image;
        }
        public const string Search="M16 9.5 A6.5 6.5 0 1 1 3 9.5 A6.5 6.5 0 1 1 16 9.5 M14.4 14.4 L21 21";
        public const string Back="M15 5 L8 12 15 19";
        public const string Close="M6 6 L18 18 M18 6 L6 18";
        public const string Sound="M3 9 L7 9 12 4 12 20 7 15 3 15 Z M16 9 Q19 12 16 15 M19 6 Q25 12 19 18";
        public const string Check="M5 12 L10 17 19 7";
        public const string Power="M12 3 V11 M7 6 A8 8 0 1 0 17 6";
        public const string Appearance="M12 3 A9 9 0 1 0 12 21 A9 9 0 1 0 12 3 M12 3 V21";
        public const string Tune="M4 7 H20 M4 12 H20 M4 17 H20 M8 5 A2 2 0 1 0 8 9 A2 2 0 1 0 8 5 M16 10 A2 2 0 1 0 16 14 A2 2 0 1 0 16 10 M10 15 A2 2 0 1 0 10 19 A2 2 0 1 0 10 15";
        public const string Spark="M12 3 L14 9 L20 11 L14 13 L12 19 L10 13 L4 11 L10 9 Z";
        public static Viewbox Icon(string geometry, double size=22, Brush brush=null,double stroke=1.9) {
            var canvas = new Canvas {Width=24,Height=24};
            canvas.Children.Add(new Path {Data=Geometry.Parse(geometry),Stroke=brush??Ink,
                StrokeThickness=stroke, StrokeLineJoin=PenLineJoin.Round, StrokeStartLineCap=PenLineCap.Round,
                StrokeEndLineCap=PenLineCap.Round});
            return new Viewbox {Child=canvas,Width=size,Height=size};
        }
        static ControlTemplate buttonTemplate;
        public static Button Button(UIElement content, Action click, string name, double height=44,
            Brush fill=null,double radius=12,bool edge=false,bool calm=false) {
            var template=fill==null?buttonTemplate:null;
            if (template == null) {
                var root = new FrameworkElementFactory(typeof(Border));
                root.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
                root.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));
                if(edge) {
                    root.SetValue(Border.BorderThicknessProperty,new Thickness(1));
                    root.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));
                }
                root.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
                template = new ControlTemplate(typeof(Button)){VisualTree=root};
                if(fill==null) buttonTemplate=template;
            }
            var b = new Button {Content=content, Background=fill??Brushes.Transparent,BorderBrush=Line,Height=height,
                Template=template,Cursor=Cursors.Hand,Focusable=false, IsTabStop=false};
            System.Windows.Automation.AutomationProperties.SetName(b,name);
            b.Click += delegate {click();};
            // Fixed-size controls keep their footprint during touch and mouse input.
            if(calm) {
                if(fill==Ink) {
                    b.MouseEnter+=delegate {Animate(b,UIElement.OpacityProperty,b.Opacity,.90,110);};
                    b.MouseLeave+=delegate {Animate(b,UIElement.OpacityProperty,b.Opacity,1,110);};
                } else if(fill!=null) {
                    b.MouseEnter+=delegate {b.Background=Hover;};
                    b.MouseLeave+=delegate {b.Background=fill;};
                }
                return b;
            }
            if(fill==Ink) {
                b.MouseEnter += delegate { Animate(b,UIElement.OpacityProperty,b.Opacity,.84,110); };
                b.MouseLeave += delegate { Animate(b,UIElement.OpacityProperty,b.Opacity,1,110); };
            } else {
                b.MouseEnter += delegate { b.Background=Hover; };
                b.MouseLeave += delegate { b.Background=fill??Brushes.Transparent; };
            }
            return b;
        }
        public static Button ActionIcon(string icon,Action action,string label, double size=22,bool calm=false) {
            var b = Button(Icon(icon,size),action,label,44,calm?Brushes.Transparent:null,12,false,calm);
            b.Width=44;
            b.Clip=new EllipseGeometry(new Point(22,22),22,22);
            return b;
        }
        public static Grid Columns(params double[] widths) {
            var grid = new Grid();
            foreach (double width in widths) grid.ColumnDefinitions.Add(new ColumnDefinition {
                Width= width < 0 ? new GridLength(-width,GridUnitType.Star) :
                    width == 0 ? GridLength.Auto : new GridLength(width) });
            return grid;
        }
        public static void Add(Grid g,UIElement element,int column=0) {
            Grid.SetColumn(element,column); g.Children.Add(element);
        }
    }
}
