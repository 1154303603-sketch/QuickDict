using System;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Diagnostics;
using System.Threading;

namespace QuickDict {
    static class Maintenance {
        const string Entry=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\QuickDict";
        const string Startup=@"Software\Microsoft\Windows\CurrentVersion\Run";
        internal static string Registered {
            get {using(var k=Registry.CurrentUser.OpenSubKey(Entry))return k==null?null:k.GetValue("InstallLocation") as string;}
        }
        internal static string Program(string root){return Path.Combine(root,"QuickDict.exe");}
        static string Link {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"QuickDict.lnk");}}
        internal static bool Desktop {get{return File.Exists(Link);}}
        internal static void Register(string root,bool startup,bool desktop){
            string exe=Program(root);
            using(var key=Registry.CurrentUser.CreateSubKey(Entry)){
                key.SetValue("DisplayName","QuickDict");key.SetValue("DisplayVersion",Release.Version);
                key.SetValue("InstallLocation",root);key.SetValue("DisplayIcon",exe);
                key.SetValue("UninstallString","\""+exe+"\" --uninstall");
                key.SetValue("NoModify",1);key.SetValue("NoRepair",1);
            }
            using(var key=Registry.CurrentUser.CreateSubKey(@"Software\QuickDict"))key.SetValue("Installed",1);
            using(var key=Registry.CurrentUser.CreateSubKey(Startup)){
                if(startup)key.SetValue("QuickDict","\""+exe+"\"");
                else key.DeleteValue("QuickDict",false);
            }
            if(desktop || Desktop) {
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic shortcut=shell.CreateShortcut(Link);
                if(desktop) {
                    shortcut.TargetPath=exe;shortcut.WorkingDirectory=root;shortcut.IconLocation=exe+",0";shortcut.Save();
                } else if(String.Equals((string)shortcut.TargetPath,exe,StringComparison.OrdinalIgnoreCase))File.Delete(Link);
            }
        }
        internal static bool Running(string root) {
            foreach(var p in Process.GetProcessesByName("QuickDict"))using(p)try {
                if(p.Id!=Process.GetCurrentProcess().Id && String.Equals(p.MainModule.FileName,Program(root),StringComparison.OrdinalIgnoreCase)) return true;
            } catch(System.ComponentModel.Win32Exception){} catch(InvalidOperationException){}
            return false;
        }
        static void RemoveFiles(string root,string k) {
            string prefix=Path.Combine(root,"assets","installed",k);
            if(k!="base" && !File.Exists(prefix+".json") && !Packs.Present(root,k))return;
            Bundle b=Packs.Receipt(root,k);
            if(b.Index.asset!=null && b.Index.asset.Valid(root,System.Threading.CancellationToken.None))File.Delete(Path.Combine(root,b.Index.asset.Relative));
            foreach(var f in b.Index.files) {
                UpdateInstall.CheckParents(root,f.path);
                string path=Path.Combine(root,f.path);
                if(!File.Exists(path))continue;
                if(UpdatePackage.Digest(path)==f.hash || (k=="base" && f.path=="QuickDict.exe" &&
                    UpdatePackage.Digest(path)==UpdatePackage.Digest(System.Reflection.Assembly.GetExecutingAssembly().Location)))File.Delete(path);
            }
            UpdateInstall.CheckParents(root,"assets/installed/"+k+".json");
            File.Delete(prefix+".json");File.Delete(prefix+".sig");
        }
        internal static int Remove(int pid) {
            try {
                try{using(var parent=Process.GetProcessById(pid))if(!parent.WaitForExit(10000))return 2;}catch(ArgumentException){}
                string root=Registered;
                if(String.IsNullOrEmpty(root)||Running(root)||UpdatePackage.Digest(Program(root))!=UpdatePackage.Digest(System.Reflection.Assembly.GetExecutingAssembly().Location))return 2;
                Packs.Receipt(root,"base");
                foreach(var k in new[]{"hy","ocr","translation","voice","runtime","base"})RemoveFiles(root,k);
                using(var key=Registry.CurrentUser.CreateSubKey(Startup))
                    if(String.Equals((string)key.GetValue("QuickDict"),"\""+Program(root)+"\"",StringComparison.OrdinalIgnoreCase))key.DeleteValue("QuickDict",false);
                if(Desktop){
                    dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    dynamic link=shell.CreateShortcut(Link);
                    if(String.Equals((string)link.TargetPath,Program(root),StringComparison.OrdinalIgnoreCase))File.Delete(Link);
                }
                Registry.CurrentUser.DeleteSubKey(Entry,false);
                return 0;
            }catch{return 1;}
        }
        internal static void Ask() {
            string root=Registered;
            if(String.IsNullOrEmpty(root)||!String.Equals(Program(root),System.Reflection.Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase))return;
            var app=new Application();UI.Theme(0);
            var window=new Window{Width=422,Height=244,Title="卸载 QuickDict",WindowStartupLocation=WindowStartupLocation.CenterScreen,
                WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize};
            var body=new StackPanel{Margin=new Thickness(28)};
            body.Children.Add(UI.Text("卸载 QuickDict？",21,UI.Ink,true));
            var note=UI.Text("将移除程序与已安装组件，保留个人设置和密钥。",14,UI.Muted);
            note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(0,12,0,24);body.Children.Add(note);
            var line=UI.Columns(-1,-1);body.Children.Add(line);
            UI.Add(line,UI.Button(UI.Text("取消"),window.Close,"取消"));
            var title=UI.Text("卸载",15,UI.Paper,true);title.HorizontalAlignment=HorizontalAlignment.Center;
            UI.Add(line,UI.Button(title,delegate{
                if(Running(root)){note.Text="请从托盘退出 QuickDict 后重试。";return;}
                string path=Path.Combine(Path.GetTempPath(),"QuickDict-Remove-"+Guid.NewGuid().ToString("N")+".exe");
                File.Copy(Program(root),path);
                Process.Start(new ProcessStartInfo(path,"--remove "+Process.GetCurrentProcess().Id){UseShellExecute=false,CreateNoWindow=true});
                window.Close();
            },"卸载",44,UI.Ink),1);
            window.Content=new SettingsFrame{Child=body,Margin=new Thickness(8)};
            app.Run(window);
        }
    }
}
