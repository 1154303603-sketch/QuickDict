using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QuickDict {
    // Keep WPF touch panning and text-field scrolling. Smooth only wheel steps
    // that reach the page, using elapsed time rather than the display refresh rate.
    sealed class SettingsScroll : ScrollViewer {
        readonly Stopwatch clock=new Stopwatch();
        double goal,origin;
        Border underTitle;
        TranslateTransform pin;
        readonly GradientStop start=new GradientStop(Colors.Black,.94);
        readonly GradientStop end=new GradientStop(Colors.Black,1);
        static readonly DependencyProperty FaderProperty=DependencyProperty.RegisterAttached(
            "Fader",typeof(Border),typeof(SettingsScroll));

        public SettingsScroll(){
            var fade=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
            fade.GradientStops.Add(new GradientStop(Colors.Black,0));
            fade.GradientStops.Add(start);fade.GradientStops.Add(end);
            OpacityMask=fade;
            Unloaded+=delegate{StopMotion();};
            PreviewTouchDown+=delegate{StopMotion();};
            PreviewMouseDown+=delegate{StopMotion();};
        }
        protected override Size ArrangeOverride(Size size){
            var arranged=base.ArrangeOverride(size);
            Fade(VerticalOffset);
            return arranged;
        }
        protected override void OnContentChanged(object oldContent,object newContent){
            base.OnContentChanged(oldContent,newContent);
            underTitle=null;pin=null;
            var page=newContent as StackPanel;
            if(page==null || page.Children.Count==0)return;
            var first=page.Children[0];
            var group=first as StackPanel;
            var head=(group==null?first:group.Children[0]) as Grid;
            if(head==null)return;
            Panel.SetZIndex(first,5);Panel.SetZIndex(head,5);
            head.RenderTransform=pin=new TranslateTransform();
            underTitle=(Border)head.GetValue(FaderProperty);
            if(underTitle==null){
                var cover=new Border{Background=UI.Base,Margin=new Thickness(-24,-16,-24,0)};
                Grid.SetColumnSpan(cover,head.ColumnDefinitions.Count);
                Panel.SetZIndex(cover,-1);head.Children.Add(cover);
                var mask=new LinearGradientBrush(Colors.Black,Colors.Transparent,90);
                mask.GradientStops.Insert(1,new GradientStop(Color.FromArgb(190,0,0,0),.32));
                underTitle=new Border{Height=30,Margin=new Thickness(-24,0,-24,-30),VerticalAlignment=VerticalAlignment.Bottom,
                    Background=UI.Base,OpacityMask=mask,IsHitTestVisible=false};
                Grid.SetColumnSpan(underTitle,head.ColumnDefinitions.Count);
                head.SetValue(FaderProperty,underTitle);head.Children.Add(underTitle);
            }
            Fade(0);
        }
        protected override void OnScrollChanged(ScrollChangedEventArgs e){
            base.OnScrollChanged(e);
            Fade(VerticalOffset);
        }
        void Fade(double top){
            if(pin!=null)pin.Y=top;
            if(underTitle!=null)underTitle.Opacity=Math.Min(1,top/22);
            double stop=Math.Max(0,1-42/Math.Max(1,ViewportHeight));
            if(start.Offset!=stop)start.Offset=stop;
            byte alpha=(byte)Math.Round(255*(1-Math.Min(1,Math.Max(0,ScrollableHeight-top)/32)));
            if(end.Color.A!=alpha)end.Color=Color.FromArgb(alpha,0,0,0);
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e){
            if(e.Handled || ScrollableHeight<=0)return;
            e.Handled=true;
            double step=SystemParameters.WheelScrollLines<0?ViewportHeight*.85:Math.Min(132,SystemParameters.WheelScrollLines*26);
            double next=Math.Max(0,Math.Min(ScrollableHeight,(clock.IsRunning?goal:VerticalOffset)-step*e.Delta/120.0));
            if(!SystemParameters.ClientAreaAnimation){ScrollToVerticalOffset(next);return;}
            origin=VerticalOffset;goal=next;
            if(!clock.IsRunning)CompositionTarget.Rendering+=Tick;
            clock.Restart();
        }
        void Tick(object sender,EventArgs e){
            double t=Math.Min(1,clock.Elapsed.TotalMilliseconds/210);
            ScrollToVerticalOffset(goal+(origin-goal)*Math.Pow(1-t,3));
            if(t==1)StopMotion();
        }
        internal void StopMotion(){
            CompositionTarget.Rendering-=Tick;
            clock.Reset();
        }
    }
}
