using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QuickDict {
    sealed partial class Settings {
        Grid drawerHost,drawer;
        TranslateTransform drawerMotion;
        bool drawerClosing;
        StackPanel homeTasks;
        TaskStrip componentStrip,updateStrip;
        internal void BindTasks(ComponentJobs components,UpdateService service){
            jobs=components;Updates=service;
            jobs.Progress+=TaskProgress;
            jobs.Changed+=TasksChanged;
            Updates.Changed+=UpdateStrip;
            TaskProgress();
        }
        void UnbindTasks(){
            jobs.Progress-=TaskProgress;
            jobs.Changed-=TasksChanged;
            if(Updates!=null)Updates.Changed-=UpdateStrip;
        }
        void TasksChanged(){
            TaskProgress();RefreshPacks();
            if(refreshUpdate!=null)refreshUpdate();
            if(!jobs.Active && translationSettingsPage!=null && scroll.Content==translationSettingsPage) ShowLanguage(languageTab);
            else if(!jobs.Active && offlinePage!=null && scroll.Content==offlinePage)ShowOffline();
            else if(!jobs.Active && ocrPage!=null && scroll.Content==ocrPage)RefreshOcrEngines();
        }
        int languageTab;
        void TaskProgress(){
            ShowPackProgress();
            var title=jobs.Label.Split('·')[0].Trim();
            if(jobs.Active && jobs.Fraction>0)title+="  "+jobs.Fraction.ToString("P0");
            if(jobs.Pending>0)title+="  ·  排队 "+jobs.Pending;
            componentStrip.Set(jobs.Active,title,"取消",!jobs.Cancelling);
            UpdateStrip();
        }
        void UpdateStrip(){
            if(Updates==null)return;
            bool ready=Updates.Ready;
            bool blocked=ready && Updates.InstallBlocked();
            var text=ready?(blocked?"等待安装 · 组件任务进行中":"等待安装 "+Updates.Next):
                Updates.Cancelling?"正在取消下载…":"正在下载更新  "+Updates.Percent.ToString("0")+"%";
            updateStrip.Set(ready || Updates.Downloading,text,ready?"立即安装":"取消",!blocked && !Updates.Cancelling);
        }
        void BuildHomeTasks(){
            componentStrip=new TaskStrip(homeTasks,"M3 7 L12 2 L21 7 V17 L12 22 L3 17 Z M3 7 L12 12 L21 7 M12 12 V22",ShowComponents,CancelComponent);
            updateStrip=new TaskStrip(homeTasks,"M12 3 V15 M7 10 L12 15 L17 10 M4 15 V20 H20 V15",ShowUpdates,()=>{
                if(Updates.Ready)RequestInstall();else CancelUpdate();
            });
            TaskProgress();
        }
        sealed class TaskStrip {
            readonly Border box;
            readonly TextBlock title,caption;
            readonly Button action;
            bool visible;
            public TaskStrip(Panel parent,string glyph,Action open,Action click){
                title=UI.Text("",13,UI.Ink,true);
                var left=UI.Columns(32,-1);left.Margin=new Thickness(4,0,0,0);
                UI.Add(left,UI.Icon(glyph,17));UI.Add(left,title,1);
                var row=UI.Columns(-1,1,82);
                UI.Add(row,UI.Button(left,open,"查看任务",40,null,12,false,true));
                var line=UI.Box(UI.Line,0);line.Height=18;UI.Add(row,line,1);
                caption=Center("",13,UI.Ink,true);
                action=UI.Button(caption,click,"任务操作",40,Brushes.Transparent,12,false,true);
                UI.Add(row,action,2);
                var card=UI.Box(UI.Paper,13,row,true);
                card.Margin=new Thickness(6,0,6,8);card.VerticalAlignment=VerticalAlignment.Top;
                box=new Border{Child=card,Height=0,Opacity=0,ClipToBounds=true,Visibility=Visibility.Collapsed};
                parent.Children.Add(box);
            }
            public void Set(bool show,string message,string label,bool enabled){
                if(title.Text!=message)title.Text=message;
                caption.Text=label;action.IsEnabled=enabled;action.Opacity=enabled?1:.4;
                System.Windows.Automation.AutomationProperties.SetName(action,label);
                if(visible==show)return;
                visible=show;box.Visibility=Visibility.Visible;box.IsHitTestVisible=show;
                UI.Animate(box,OpacityProperty,box.Opacity,show?1:0,145);
                UI.Animate(box,HeightProperty,box.ActualHeight,show?50:0,205,()=>{
                    if(!visible)box.Visibility=Visibility.Collapsed;
                });
            }
        }
        void CancelComponent(){
            var id=jobs.Identity;
            if(id==null || jobs.Cancelling)return;
            Ask("取消当前组件任务？",jobs.Label+"。已安装的组件会保留。","取消任务",()=>{
                if(jobs.Identity==id)jobs.Cancel();
            },"继续任务");
        }
        void CancelUpdate(){
            var id=Updates.Transfer;
            if(!Updates.Downloading || Updates.Cancelling)return;
            Ask("取消下载更新？","已下载的临时文件会清理，当前版本仍可使用。","取消下载",()=>{
                if(Updates.Transfer==id)Updates.CancelDownload();
            },"继续下载");
        }
        void RequestInstall(){
            if(!Updates.Ready || Updates.InstallBlocked())return;
            Ask("立即安装 "+Updates.Next+"？","QuickDict 将退出并重启。请先收起查词窗口。","立即安装",()=>{
                if(Updates.InstallBlocked() || !Updates.CanRestart())ShowUpdates();
                Updates.InstallNow();
            });
        }
        // All confirmations in Settings share this sheet. The overlay never
        // leaves the rounded frame or replaces the page underneath.
        void Ask(string title,string detail,string confirm,Action yes,string cancel="取消",FrameworkElement extra=null){
            if(drawer!=null)return;
            drawer=new Grid();
            Grid.SetRowSpan(drawer,2);
            var shade=UI.Box(new SolidColorBrush(Color.FromArgb(76,0,0,0)),24);
            shade.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;HideDrawer(null);};
            drawer.Children.Add(shade);
            var body=new StackPanel();
            var grip=UI.Box(UI.Line,2);grip.Width=36;grip.Height=4;
            grip.Margin=new Thickness(0,0,0,18);body.Children.Add(grip);
            body.Children.Add(Center(title,19,UI.Ink,true));
            var note=Center(detail,14,UI.Muted);
            note.Margin=new Thickness(0,8,0,extra==null?20:4);body.Children.Add(note);
            if(extra!=null){extra.Margin=new Thickness(0,0,0,14);body.Children.Add(extra);}
            var row=UI.Columns(-1,12,-1);
            UI.Add(row,UI.Button(Center(cancel,14,UI.Ink,true),()=>HideDrawer(null),cancel,46,UI.Base,14,true,true));
            UI.Add(row,UI.Button(Center(confirm,14,UI.Paper,true),()=>HideDrawer(yes),confirm,46,UI.Ink,14,false,true),2);
            body.Children.Add(row);
            var sheet=UI.Box(UI.Paper,23,body,true);
            sheet.Padding=new Thickness(20,12,20,22);
            sheet.VerticalAlignment=VerticalAlignment.Bottom;
            drawer.Children.Add(sheet);
            drawer.SizeChanged+=delegate(object s,SizeChangedEventArgs e){
                ((Grid)s).Clip=new RectangleGeometry(new Rect(e.NewSize),24,24);
            };
            drawerHost.Children.Add(drawer);
            sheet.RenderTransform=drawerMotion=new TranslateTransform();
            UI.Animate(drawerMotion,TranslateTransform.YProperty,210,0,245);
            UI.Animate(drawer,OpacityProperty,0,1,185);
        }
        void HideDrawer(Action after){
            if(drawer==null || drawerClosing)return;
            drawerClosing=true;
            UI.Animate(drawerMotion,TranslateTransform.YProperty,drawerMotion.Y,210,190);
            UI.Animate(drawer,OpacityProperty,drawer.Opacity,0,190,()=>{
                drawerHost.Children.Remove(drawer);drawer=null;drawerClosing=false;
                if(after!=null)after();
            });
        }
    }
}
