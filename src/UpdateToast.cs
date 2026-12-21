using System;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace QuickDict {
    partial class App {
        ToastNotification updateToast;
        bool updateFallback;
        void ViewUpdate() {
            Dispatcher.BeginInvoke(new Action(delegate {
                if(Dispatcher.HasShutdownStarted) return;
                OpenSettings();
                settings.ShowUpdates();
            }));
        }
        void NotifyUpdate(string message) {
            try {
                const string id="QuickDict.Desktop";
                using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\"+id))
                    key.SetValue("DisplayName","QuickDict");
                var xml=new XmlDocument();
                xml.LoadXml("<toast><visual><binding template=\"ToastGeneric\"><text>QuickDict</text><text>"+
                    System.Security.SecurityElement.Escape(message)+"</text></binding></visual></toast>");
                updateToast=new ToastNotification(xml){Tag="update"};
                updateToast.Activated+=(sender,args)=>ViewUpdate();
                ToastNotificationManager.CreateToastNotifier(id).Show(updateToast);
            } catch(Exception) {
                updateFallback=true;
                tray.ShowBalloonTip(6000,"QuickDict",message,System.Windows.Forms.ToolTipIcon.Info);
            }
        }
    }
}
