using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Windows.Threading;
using QuickDict;
namespace QuickDict {
    sealed partial class Settings {
        public void ModuleViews(){
            Tests.Pump(320);Tests.Render((Border)Content,Width,Height,"modules-home");
            ShowComponents();Tests.Pump(360);Tests.Render((Border)Content,Width,Height,"modules-components");
            ShowAiFeatures(delegate{});Tests.Pump(360);Tests.Render((Border)Content,Width,Height,"modules-settings");
            Tests.Check(!prefs.AiEnabled,"AI off");
            Tests.FindButton(aiFeaturesPage,"启用 AI 翻译").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tests.Pump(370);Tests.Render((Border)Content,Width,Height,"modules-enabled");
            Tests.Check(!prefs.AiEnabled && prefs.AiTranslation,"no model");
            Tests.Check(!IsVisible,"offscreen");Close();
        }
    }
}
#if SETUP_TEST
class ModuleRun {
    [STAThread] static int Main(string[] args) {
        try {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            UI.Theme(1);
            Setup.Source=Path.GetFullPath("dist");
            foreach(int theme in new[]{1,2}){
                UI.Theme(theme);Tests.Pump(250);
                var win=new Setup();
                var frame=(Border)win.Content;
                var host=(Grid)frame.Child;
                Action<string> render=name=>Tests.Render(frame,win.Width,win.Height,"setup-"+name+(theme==1?"":"-dark"));
                Action<string> tap=name=>{
                    var button=Tests.FindButton(frame,name);
                    Tests.Check(button!=null,name);
                    var mouse=new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left);
                    mouse.RoutedEvent=UIElement.PreviewMouseLeftButtonDownEvent;
                    button.RaiseEvent(mouse);Tests.Pump(120);
                    Tests.Check(button.RenderTransform.Value.IsIdentity,"unexpected button zoom");
                    if(name=="离线翻译")render("pressed");
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                };
                render("front");
                tap("自定义安装");Tests.Pump(65);render("slide");Tests.Pump(340);render("options");
                Tests.Check(host.Children.Count==1,"old page removed");
                var view=(ScrollViewer)((Grid)host.Children[0]).Children[1];
                if(win.Height>=666)Tests.Check(view.ScrollableHeight<1,"unexpected scroll "+view.ScrollableHeight);
                if(Tests.FindButton(frame,"离线翻译")!=null){
                    tap("离线翻译");Tests.Pump(45);render("switch");Tests.Pump(200);render("selected");
                }
                Tests.Render(frame,488,510,"setup-small");
                tap("返回");Tests.Pump(370);render("returned");
                var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                object[] progress={null};
                typeof(Setup).GetMethod("ProgressPage",flags).Invoke(win,progress);
                ((Action<string,double>)progress[0])("安装基础文件",.53);
                Tests.Pump(280);render("progress");
                typeof(Setup).GetMethod("Result",flags).Invoke(win,new object[]{true,null});
                Tests.Pump(230);render("complete");
                Tests.Check(!win.IsVisible,"no visible setup");win.Close();
            }
            UI.Theme(1);Tests.Pump(260);
            new Settings(new Preferences(),delegate{},delegate{}).ModuleViews();
            if(args.Length>0)return 0;
            string root=Path.GetFullPath(".cache/sandbox-"+Guid.NewGuid().ToString("N"));
            Console.WriteLine(root);
            var token=CancellationToken.None;
            Setup.InstallCore(root,token,n=>{});
            Tests.Check(File.Exists(Path.Combine(root,"QuickDict.exe")) && !Packs.Present(root,"runtime"),"clean install");
            File.WriteAllText(Path.Combine(root,"README.md"),"corrupt");
            Setup.InstallCore(root,token,n=>{});
            Tests.Check(Packs.Receipt(root,"base").Index.Changes(root).Count==0,"offline repair");
            Packs.Import("dist/Components/translation.qdpkg",root,null,token,n=>{});
            Tests.Check(Packs.Present(root,"runtime")&&Packs.Present(root,"translation")&&!Packs.Present(root,"voice"),"shared dependency");
            Packs.Import("dist/Components/voice.qdpkg",root,null,token,n=>{});
            Tests.Check(Packs.Present(root,"voice"),"voice installed");
            try{Packs.Remove(root,"runtime");throw new Exception("runtime removed");}catch(IOException){}
            string folder=Path.Combine(root,"export");Directory.CreateDirectory(folder);
            Packs.Export(root,folder,"voice",token);
            Packs.Remove(root,"voice");
            Tests.Check(!Packs.Present(root,"voice") && Packs.Present(root,"translation"),"independent removal");
            var file=Path.Combine(folder,"voice.qdpkg");
            Packs.Import(file,root,null,token,n=>{});
            using(var stream=File.Open(file,FileMode.Open,FileAccess.ReadWrite))
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Update))
            using(var sig=zip.GetEntry("signed/voice.sig").Open()){int b=sig.ReadByte();sig.Position=0;sig.WriteByte((byte)(b^1));}
            try {Packs.Import(file,root,null,token,n=>{});throw new Exception("accepted bad signature");}catch(InvalidDataException){}
            Tests.Check(Packs.Receipt(root,"voice").Index.Changes(root).Count==0,"tamper rollback");
            var updates=new UpdateService(new Preferences(),()=>true);
            updates.Import("dist/QuickDict-"+QuickDict.Release.Version+"-Windows-x64.zip");
            for(int i=0;i<150 && updates.Busy;i++)Tests.Pump(30);
            Tests.Check(!updates.Ready && updates.Status.Contains("更新的便携包"),"reject current version "+updates.Status);
            Console.WriteLine("SETUP AND COMPONENTS PASS");return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
#endif
