using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace QuickDict {
    sealed partial class Floating {
        internal bool UpdateIdle {get{return !capturing && !expanded && !moving && !pointerDown && !docking &&
            (fixedBar==null || fixedBar.UpdateIdle);}}
    }
    sealed partial class Settings {
        StackPanel updatePage;
        internal UpdateService Updates;
        Action refreshUpdate;
        internal void ShowUpdates() {
            EndRecording();
            if(Updates==null) Updates=new UpdateService(prefs);
            if(updatePage==null) BuildUpdatePage();
            SwitchPage(updatePage);
            refreshUpdate();
            // The import action must remain available on an offline machine.
        }
        static TextBlock Center(string value,double size,Brush color,bool strong=false) {
            var label=UI.Text(value,size,color,strong);
            label.TextAlignment=TextAlignment.Center;label.TextWrapping=TextWrapping.Wrap;
            label.TextTrimming=TextTrimming.None;
            return label;
        }
        void BuildUpdatePage() {
            var service=Updates;
            var page=updatePage=new StackPanel {Margin=new Thickness(24,16,24,12)};
            page.Children.Add(PageHeader("软件更新",ShowStartup));
            var auto=LookupOption("自动更新",()=>prefs.AutoUpdate,delegate {
                prefs.AutoUpdate=!prefs.AutoUpdate;
                service.Toggle();
            },"开启后在空闲时自动安装并重启，关闭后仅提醒新版本。");
            var card=Card(auto);card.Margin=new Thickness(0,10,0,0);page.Children.Add(card);
            var logo=new Grid {Width=90,Height=90,Margin=new Thickness(0,22,0,10)};
            logo.Children.Add(UI.Mark(70));
            var spin=new RotateTransform();
            var ring=new Ellipse {Stroke=UI.Ink,StrokeThickness=3,StrokeDashCap=PenLineCap.Round,
                RenderTransform=spin,RenderTransformOrigin=new Point(.5,.5)};
            logo.Children.Add(ring);page.Children.Add(logo);
            page.Children.Add(Center("QuickDict "+Release.Version,19,UI.Ink,true));
            var status=Center("",15,UI.Muted);status.Margin=new Thickness(6,7,6,12);
            page.Children.Add(status);
            var notes=UI.Text("",14);notes.TextWrapping=TextWrapping.Wrap;notes.TextTrimming=TextTrimming.None;
            var log=Card(notes);log.Margin=new Thickness(0,0,0,12);page.Children.Add(log);
            var progress=new ProgressBar {Height=5,Margin=new Thickness(16,2,16,8),Foreground=UI.Ink,
                Background=UI.Line,BorderThickness=new Thickness(0),Maximum=100};
            page.Children.Add(progress);
            var info=Center("",13,UI.Muted);info.Margin=new Thickness(0,0,0,12);page.Children.Add(info);
            var label=Center("",15,UI.Paper,true);label.HorizontalAlignment=HorizontalAlignment.Center;
            var button=UI.Button(label,()=>{
                if(service.Downloading)CancelUpdate();
                else if(service.Ready)RequestInstall();
                else service.Check(service.Next!="");
            },"检查更新",46,UI.Ink,14,false,true);
            button.Width=182;page.Children.Add(button);
            var import=UI.Button(Center("导入更新包",14,UI.Ink),delegate{
                var picker=new Microsoft.Win32.OpenFileDialog {Filter="QuickDict 便携包|*.zip"};
                if(picker.ShowDialog(this)==true)service.Import(picker.FileName);
            },"导入更新包",42);
            import.Width=182;import.Margin=new Thickness(0,6,0,0);
            page.Children.Add(import);
            bool spinning=false;
            refreshUpdate=delegate {
                bool loading=service.Busy && !service.Downloading;
                if(loading!=spinning) {
                    spinning=loading;
                    spin.BeginAnimation(RotateTransform.AngleProperty,loading?
                        new DoubleAnimation(0,360,TimeSpan.FromSeconds(1)){RepeatBehavior=RepeatBehavior.Forever}:null);
                }
                ring.Visibility=service.Busy?Visibility.Visible:Visibility.Collapsed;
                double arc=loading?24:Math.Max(.1,service.Percent*.91);
                ring.StrokeDashArray=new DoubleCollection {arc,100};
                status.Text=service.Status;
                var active=service.Next!="";
                notes.Text=service.Notes;
                log.Visibility=active && service.Notes!=""?Visibility.Visible:Visibility.Collapsed;
                progress.Visibility=service.Downloading?Visibility.Visible:Visibility.Collapsed;
                progress.Value=service.Percent;
                info.Text=service.Downloading?service.ProgressText:service.Ready?
                    (service.InstallBlocked()?"组件任务完成前不会重启安装":service.WillInstall?"关闭设置并收起查词窗口后自动安装":"准备就绪，可立即安装"):
                    active?"下载大小约 "+UpdateService.Size(service.Bytes):"";
                info.Visibility=info.Text==""?Visibility.Collapsed:Visibility.Visible;
                button.Visibility=loading?Visibility.Collapsed:Visibility.Visible;
                button.IsEnabled=!service.Cancelling && !(service.Ready && service.InstallBlocked());
                button.Opacity=button.IsEnabled?1:.5;
                import.IsEnabled=service.CanImport;import.Opacity=import.IsEnabled?1:.4;
                label.Text=service.Downloading?"取消下载":service.Ready?"立即安装":active?"立即更新":"检查更新";
                System.Windows.Automation.AutomationProperties.SetName(button,label.Text);
            };
            service.Changed+=refreshUpdate;
            Closed+=delegate {service.Changed-=refreshUpdate;};
        }
    }
}
