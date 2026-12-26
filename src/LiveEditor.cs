using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace QuickDict {
    sealed partial class Floating {
        const string CopyIcon="M9 9 H20 V21 H9 Z M5 15 H4 V3 H15 V5";
        const double FieldInset=63, ToolsWidth=84;
        readonly DispatcherTimer idleModel=new DispatcherTimer {Interval=TimeSpan.FromSeconds(35)};
        bool live,composing;
        Grid heading;
        StackPanel actions;
        Button returnButton,copyInput,clearInput,readInput;
        ScrollViewer output;
        Border rule;
        readonly RectangleGeometry fieldClip=new RectangleGeometry();
        double sourceHeight;
        double PanelTop {get{return barY-(layout.Up?layout.Room+Placement.Gap:0);}}
        static readonly DependencyProperty SheetProperty=DependencyProperty.Register(
            "SheetProgress",typeof(double),typeof(Floating),new PropertyMetadata(0.0,
            delegate(DependencyObject d,DependencyPropertyChangedEventArgs e) {
                var w=(Floating)d;
                w.DrawFrame((double)w.GetValue(ProgressProperty));
            }));
        double SheetProgress {get{return (double)GetValue(SheetProperty);}}

        void BuildEditor() {
            // Keep the TextBox in its original visual tree, including during reversals.
            heading=new Grid {Height=Bar-2,VerticalAlignment=VerticalAlignment.Top};
            var title=UI.Text("即时翻译",17,UI.Ink,true);
            title.HorizontalAlignment=HorizontalAlignment.Center;
            returnButton=UI.ActionIcon(UI.Back,ReturnToLookup,"清空并返回查词");
            returnButton.HorizontalAlignment=HorizontalAlignment.Left;
            returnButton.Margin=new Thickness(5,0,0,0);
            // Match the circular hover of the compact lookup bar; an unclipped
            // rounded-square hover gets cut by the capsule's much larger corner.
            returnButton.Clip=new EllipseGeometry(new Point(22,22),22,22);
            readInput=UI.ActionIcon(UI.Sound,SpeakSource,"朗读原文",20);
            readInput.HorizontalAlignment=HorizontalAlignment.Right;
            readInput.Margin=new Thickness(0,0,ToolsWidth+8,0);
            heading.Children.Add(returnButton);
            heading.Children.Add(title);
            heading.Children.Add(readInput);
            actions=new StackPanel {Orientation=Orientation.Horizontal,Height=Bar-2,
                VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Right};
            copyInput=UI.ActionIcon(CopyIcon,()=>CopyText(input.Text,"原文"),"复制输入内容",19);
            clearInput=UI.ActionIcon(UI.Close,ClearSource,"清空输入",19);
            foreach(var button in new[]{copyInput,clearInput}) {
                button.Width=ToolsWidth/2;
                button.Clip=new EllipseGeometry(new Point(ToolsWidth/4,22),ToolsWidth/4,21);
                actions.Children.Add(button);
            }
            rule=UI.Box(UI.Line,0);
            rule.Height=1;rule.VerticalAlignment=VerticalAlignment.Top;
            output=new ScrollViewer {Focusable=false,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,PanningMode=PanningMode.VerticalOnly};
            foreach(var item in new FrameworkElement[]{heading,actions,rule,output}) {
                Grid.SetColumnSpan(item,3);
                controls.Children.Add(item);
            }
            idleModel.Tick+=delegate {
                idleModel.Stop();
                if(translating==null && translator!=null) translator.Release();
            };
            // Postpone reflow and inference until the IME commits the composed text.
            TextCompositionManager.AddPreviewTextInputStartHandler(input,delegate {
                composing=true;
            });
            input.AddHandler(TextCompositionManager.PreviewTextInputEvent,
                new TextCompositionEventHandler(delegate {
                    if(!composing) return;
                    composing=false;
                    int version=generation;
                    Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                        if(expanded && !ignore && !composing && version==generation) Edited();
                    }));
                }),true);
            input.TextChanged+=delegate {
                UpdateTools();
                if(expanded && !ignore) Edited();
            };
            UpdateTools();
        }
        void SpeakSource() {
            string text=input.Text.Trim();
            if(text.Length>0 && Sentence.Language(text)!="zh_en") speaker.SayText(text,false,Status);
        }
        void CopyText(string text,string label) {
            if(text.Length==0) return;
            try {Clipboard.SetText(text);Status(label+"已复制");}
            catch(System.Runtime.InteropServices.ExternalException) {Status("剪贴板正忙，请重试");}
        }
        double ActionsWidth() {
            return copyInput!=null && copyInput.Visibility==Visibility.Visible ? ToolsWidth : ToolsWidth/2;
        }
        void UpdateTools() {
            bool empty=input.Text.Length==0;
            placeholder.Visibility=empty?Visibility.Visible:Visibility.Collapsed;
            actions.Visibility=empty?Visibility.Collapsed:Visibility.Visible;
            // In lookup the input-bar copy action is removed; the detail card
            // owns the word copy button. Live translation keeps copying source.
            copyInput.Visibility=live?Visibility.Visible:Visibility.Collapsed;
            readInput.Visibility=!empty && Sentence.Language(input.Text)!="zh_en"?Visibility.Visible:Visibility.Collapsed;
            SetFieldBounds();
        }
        void ArrangeEditor() {
            sourceHeight=Math.Max(36,Math.Min(114,Math.Floor(layout.Room*.43)));
            double line=Bar+sourceHeight+6;
            rule.Margin=new Thickness(18,line,18,0);
            output.Margin=new Thickness(5,line+4,5,10);
            SetFieldBounds();
        }
        void SetFieldBounds() {
            bool wide=live || SheetProgress>0;
            centerGrid.Height=wide?sourceHeight:Bar-2;
            centerGrid.Margin=wide?new Thickness(17,0,17,0):
                new Thickness(FieldInset,0,FieldInset+(input.Text.Length>0?ActionsWidth():0),0);
        }
        void DrawEditor(double t,double growth) {
            Canvas.SetTop(controls,barY+1-(layout.Up?growth:0));
            controls.Height=Bar-2+growth;
            double normal=1-Ramp(t,0,.32);
            orb.Opacity=search.Opacity=back.Opacity=normal;
            back.IsHitTestVisible=!live;
            divider.Opacity*=normal;
            double show=Ramp(t,.46,.94);
            foreach(var item in new FrameworkElement[]{heading,rule,output}) {
                item.Visibility=t==0?Visibility.Collapsed:Visibility.Visible;
                item.Opacity=show;
                item.IsHitTestVisible=live && t>.6;
            }
            actions.Margin=new Thickness(0,0,52-44*Ramp(t,.14,.64),0);
            actions.Opacity=normal+show;
            actions.IsHitTestVisible=t<.15 || t>.7;
            readInput.Opacity=Ramp(t,.64,.97);
            if(t>0 || live) {
                double field=Ramp(t,0,.66);
                textMotion.X+=(FieldInset-17)*(1-field);
                textMotion.Y=14+(Bar-16)*Ramp(t,0,.79);
                fieldClip.Rect=new Rect(0,0,
                    Math.Max(1,controls.Width-34-(2*(FieldInset-17)+ActionsWidth())*(1-field)),
                    29+(sourceHeight-29)*Ramp(t,.38,.97));
                centerGrid.Clip=fieldClip;
            } else textMotion.Y=0;
        }
        void Morph(bool toLive) {
            if(live==toLive) return;
            live=toLive;
            double from=SheetProgress,to=toLive?1:0;
            if(toLive) {
                input.TextWrapping=TextWrapping.Wrap;
                input.VerticalContentAlignment=VerticalAlignment.Top;
                placeholder.Text="输入要翻译的文字";
                placeholder.VerticalAlignment=VerticalAlignment.Top;
            }
            UpdateTools();
            var a=new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(
                Math.Max(80,(toLive?285:215)*Math.Sqrt(Math.Abs(to-from))))) {
                EasingFunction=new SineEase {EasingMode=EasingMode.EaseInOut}
            };
            a.Completed+=delegate {
                if(live!=toLive) return;
                if(!live) {
                    input.TextWrapping=TextWrapping.NoWrap;
                    input.VerticalContentAlignment=VerticalAlignment.Center;
                    placeholder.Text="输入英文或中文";
                    placeholder.VerticalAlignment=VerticalAlignment.Center;
                    output.Content=null;
                    UpdateTools();
                }
            };
            BeginAnimation(SheetProperty,a);
        }
        bool Overflows(string text) {
            if(text.IndexOfAny(new[]{'\r','\n'})>=0) return true;
            double width=controls.Width-2*FieldInset-ActionsWidth()-4;
            var measure=new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                new Typeface(input.FontFamily,input.FontStyle,input.FontWeight,input.FontStretch),
                input.FontSize,input.Foreground,scale);
            return measure.WidthIncludingTrailingWhitespace>width;
        }
        void Edited() {
            firstSearch=null;
            ++generation;
            pendingTabs=0;
            ResetAi();
            CancelTranslation();
            speaker.Stop();Status("");
            if(composing) return;
            if(!live) {Query(false);return;}
            if(input.Text.Length==0) StopTranslation();
            else if(translator!=null) {idleModel.Stop();idleModel.Start();}
            output.Content=input.Text.Trim().Length>0?ManualActions():null;
            output.ScrollToTop();
        }
        void RunLive() {
            string text=input.Text.Trim();
            if(!expanded || composing || translating!=null || text.Length==0) return;
            if(!live) {
                HideList();choices.Clear();buttons.Clear();selection=-1;
                Morph(true);
            }
            idleModel.Stop();
            if(prefs.AiEnabled && (prefs.PreferAi || !Packs.Offline)) {
                armedText=text;queuedAi=false;RequestAi(text);
            } else TranslateSentence(text,Sentence.Language(text));
        }
        void ShowTranslation(UIElement content) {
            if(!live) return;
            output.Content=content;
            output.ScrollToTop();
            output.IsEnabled=output.IsHitTestVisible=true;
            UI.Animate(output,OpacityProperty,Math.Min(.55,output.Opacity),1,160);
            idleModel.Start();
        }
        void StopTranslation() {
            ResetAi();
            pendingTabs=0;
            idleModel.Stop();
            CancelTranslation();
            if(translator!=null) translator.Release();
        }
        void ResetEditor() {
            temporaryHy=null;
            firstSearch=null;
            composing=false;
            StopTranslation();
            Morph(false);
        }
        void ClearSource() {
            composing=false;
            input.Clear();
            if(IsVisible) input.Focus();
        }
        void ReturnToLookup() {
            ClearSource();
            ResetEditor();
        }
    }
}
