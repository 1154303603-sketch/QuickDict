using System;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;

namespace QuickDict {
    sealed partial class Settings {
        internal void CheckTasks(){
            var jobs=new ComponentJobs();
            var service=new UpdateService(prefs,()=>true);
            service.InstallBlocked=()=>jobs.Active;
            BindTasks(jobs,service);
            var pending=new TaskCompletionSource<string>();
            jobs.Enqueue("translation","下载离线翻译",(token,report,write)=>{
                token.Register(()=>pending.TrySetCanceled());
                report("下载离线翻译 · 665 KB/s",.54);
                return pending.Task;
            });
            Tests.Pump(250);
            service.Busy=service.Downloading=true;service.Percent=37;
            UpdateStrip();Tests.Pump(300);
            Tests.Render((Border)Content,Width,Height,"tasks-download");
            Tests.Check(!IsVisible && scroll.ScrollableHeight==0 && Math.Abs(homeTasks.ActualHeight-100)<2 && !Packs.Busy,"two stacked strips");
            var head=(StackPanel)home.Children[0];
            Tests.Check(head.Children[1]==homeTasks && homeTasks.TranslatePoint(new Point(),head).Y>=44,"strips below title");
            ShowComponents();Tests.Pump(350);
            Tests.Render((Border)Content,Width,Height,"tasks-components");
            Tests.Check(packRows.IsEnabled && packStop.IsEnabled && jobs.Active,"component page usable");
            ConfirmRemove("translation");Tests.Pump(320);
            Tests.Render((Border)Content,Width,Height,"tasks-drawer");
            Tests.Check(drawer!=null && scroll.Content==componentPage && packRows.Children.Count>3,"sheet keeps page");
            Tests.FindButton(drawer,"取消").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Pump(260);
            Tests.Check(drawer==null && jobs.Active,"dismiss drawer");
            ShowHome();Tests.Pump(350);
            service.Busy=service.Downloading=false;service.Next="1.7.7";
            var staged=typeof(UpdateService).GetField("staged",BindingFlags.Instance|BindingFlags.NonPublic);
            staged.SetValue(service,"not-an-install-id");
            UpdateStrip();Tests.Pump(220);
            Tests.Render((Border)Content,Width,Height,"tasks-waiting");
            Tests.Check(!Tests.FindButton(homeTasks,"立即安装").IsEnabled,"install blocked");
            service.InstallNow();Tests.Check(service.Ready && service.Status.Contains("组件"),"guard at installation");
            Close();
            Tests.Check(jobs.Active,"closing settings retains download");
            var next=new Settings(prefs,delegate{},delegate{});
            next.BindTasks(jobs,service);
            next.CancelComponent();Tests.Pump(300);
            Tests.Render((Border)next.Content,Width,Height,"tasks-cancel");
            Tests.FindButton(next.drawer,"取消任务").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Pump(590);
            Tests.Render((Border)next.Content,Width,Height,"tasks-install");
            Tests.Check(!jobs.Active && Math.Abs(next.homeTasks.ActualHeight-50)<2 && Tests.FindButton(next.homeTasks,"立即安装").IsEnabled,"install unlocked");
            next.RequestInstall();Tests.Pump(270);
            Tests.Check(next.drawer!=null,"install confirmation");
            next.HideDrawer(null);Tests.Pump(250);
            staged.SetValue(service,null);
            var queue=new TaskCompletionSource<string>();
            int count=0;
            jobs.Enqueue("one","first",(token,report,write)=>queue.Task);
            jobs.Enqueue("two","second",(token,report,write)=>{Interlocked.Increment(ref count);return Task.FromResult("ok");});
            jobs.Enqueue("two","duplicate",(token,report,write)=>{Interlocked.Increment(ref count);return Task.FromResult("duplicate");});
            Tests.Check(jobs.Pending==1,"deduplicated queue");
            queue.SetResult("complete");Tests.Pump(440);
            Tests.Check(!jobs.Active && count==1 && jobs.Result=="ok","queue complete");
            next.Close();
            Console.WriteLine("TASKS PASS");
        }
    }
}
