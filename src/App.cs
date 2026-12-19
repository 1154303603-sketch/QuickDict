using Microsoft.Win32;
using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace QuickDict {
    sealed class Preferences {
        const string Key = @"Software\QuickDict";
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const int DefaultSize=44;
        public const int MinWidth=380,DefaultWidth=440,MaxWidth=720;
        public int LookupWidth=DefaultWidth;
        public bool AlwaysOnTop=true;
        public bool Spelling=true,SelectionLookup=true;
        public const int MinDoubleMs=200,MaxDoubleMs=1000;
        public bool DoubleEnter=true;
        public int DoublePressMs=400;
        public int Theme, Size=DefaultSize;
        public bool Online, Startup;
        public int Shortcut=LookupShortcut.Initial;
        public bool ShowOrb=true, FixedLookup, AiEnabled;
        public bool UseFixedLookup {get{return !ShowOrb || FixedLookup;}}
        public const int CenterX=500, UpperY=220;
        public int LookupX=CenterX,LookupY=UpperY;
        public readonly AiOptions Ai=new AiOptions();
        public readonly TranslationCache LocalResults=new TranslationCache(), AiResults=new TranslationCache();
        public double X=double.NaN, Y=double.NaN;
        public bool Load() {
            using (var k=Registry.CurrentUser.OpenSubKey(Key)) {
                if (k==null) return false;
                Theme=Clamp(Read(k,"Theme",0),0,2);
                Size=Clamp(Read(k,"Size",DefaultSize),40,80);
                LookupWidth=Clamp(Read(k,"LookupWidth",DefaultWidth),MinWidth,MaxWidth);
                AlwaysOnTop=Read(k,"AlwaysOnTop",1)!=0;
                Spelling=Read(k,"Spelling",1)!=0;
                SelectionLookup=Read(k,"SelectionLookup",1)!=0;
                DoubleEnter=Read(k,"DoubleEnter",1)!=0;
                DoublePressMs=Clamp(Read(k,"DoublePressMs",400),MinDoubleMs,MaxDoubleMs);
                if (Read(k,"LayoutVersion",0)==0 && Size==54) Size=DefaultSize;
                Online=Read(k,"Online",0)==1;
                int combo=Read(k,"LookupShortcut",LookupShortcut.Initial);
                if(LookupShortcut.Valid(combo)) Shortcut=combo|LookupShortcut.Enabled;
                ShowOrb=Read(k,"ShowOrb",1)!=0;
                FixedLookup=Read(k,"FixedLookup",0)!=0;
                AiEnabled=Read(k,"AiEnabled",0)!=0;
                LookupX=Clamp(Read(k,"LookupX",CenterX),0,1000);
                LookupY=Clamp(Read(k,"LookupY",UpperY),0,1000);
                Ai.Load(k);
                if (k.GetValue("X") is int && k.GetValue("Y") is int) {
                    X=Read(k,"X",0); Y=Read(k,"Y",0);
                }
            }
            using (var k=Registry.CurrentUser.OpenSubKey(Run))
                Startup=k!=null && k.GetValue("QuickDict")!=null;
            return true;
        }
        static int Read(RegistryKey k,string name,int def) {
            object v=k.GetValue(name); return v is int ? (int)v : def;
        }
        static int Clamp(int i,int lo,int hi) {return Math.Min(hi,Math.Max(lo,i));}
        public bool SaveShortcut(int value) {
            try {
                using(var k=Registry.CurrentUser.CreateSubKey(Key)) k.SetValue("LookupShortcut",value);
                Shortcut=value;
                return true;
            } catch(Exception) {return false;}
        }
        public bool SetStartup(bool value) {
            try {
                using (var k=Registry.CurrentUser.CreateSubKey(Run)) {
                    if (value) k.SetValue("QuickDict","\"" + Forms.Application.ExecutablePath + "\"");
                    else k.DeleteValue("QuickDict",false);
                }
                Startup=value; return true;
            } catch (Exception) { return false; }
        }
        public bool Save() {
            try {
                using (var k=Registry.CurrentUser.CreateSubKey(Key)) {
                    k.SetValue("LayoutVersion",1);
                    k.SetValue("Size",Size); k.SetValue("Theme",Theme);
                    k.SetValue("LookupWidth",LookupWidth);
                    k.SetValue("AlwaysOnTop",AlwaysOnTop?1:0);
                    k.SetValue("Spelling",Spelling?1:0);
                    k.SetValue("SelectionLookup",SelectionLookup?1:0);
                    k.SetValue("DoubleEnter",DoubleEnter?1:0);
                    k.SetValue("DoublePressMs",DoublePressMs);
                    k.SetValue("Online",Online?1:0);
                    k.SetValue("ShowOrb",ShowOrb?1:0);
                    k.SetValue("AiEnabled",AiEnabled?1:0);
                    k.SetValue("FixedLookup",FixedLookup?1:0);
                    k.SetValue("LookupX",LookupX);k.SetValue("LookupY",LookupY);
                    if (!double.IsNaN(X)) {
                        k.SetValue("X",(int)Math.Round(X)); k.SetValue("Y",(int)Math.Round(Y));
                    }
                }
                return true;
            } catch (Exception) { return false; }
        }
    }

    class App : Application {
        [STAThread]
        static void Main() {
            bool first;
            using (var mutex=new Mutex(true,@"Local\QuickDict.Desktop",out first)) {
                if (!first) return;
                var app=new App { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                app.Run();
                GC.KeepAlive(mutex);
            }
        }
        readonly Preferences prefs=new Preferences();
        Floating floating;
        Settings settings;
        LookupShortcut shortcut;
        Forms.NotifyIcon tray;
        protected override void OnStartup(StartupEventArgs e) {
            base.OnStartup(e);
            bool existing=prefs.Load();
            UI.Theme(prefs.Theme);
            floating = new Floating(prefs);
            floating.Start();
            shortcut=new LookupShortcut(floating,prefs.Shortcut,delegate {
                if(settings!=null && settings.FinishCurrentShortcut()) return;
                floating.SummonShortcut();
            });
            tray = new Forms.NotifyIcon {Icon=System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath),
                Text="QuickDict · 单击打开设置",Visible=true};
            tray.MouseClick += delegate(object sender,Forms.MouseEventArgs args) {
                if (args.Button==Forms.MouseButtons.Left) Dispatcher.BeginInvoke(new Action(OpenSettings));
            };
            SystemEvents.UserPreferenceChanged += SystemChanged;
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            if (!existing) {prefs.SetStartup(true); prefs.Save();}
        }
        void OpenSettings() {
            if (settings==null) {
                settings=new Settings(prefs,floating.ApplyPreferences,delegate {Shutdown();},shortcut);
                settings.Closed += delegate {settings=null;};
                settings.Show();
            }
            settings.WindowState=WindowState.Normal;
            settings.Activate();
        }
        void SystemChanged(object sender,UserPreferenceChangedEventArgs e) {
            Dispatcher.BeginInvoke(new Action(delegate {if(prefs.Theme==0) UI.Theme(0);}));
        }
        void DisplayChanged(object sender,EventArgs e) {
            Dispatcher.BeginInvoke(new Action(delegate {floating.ResetPosition();}));
        }
        protected override void OnExit(ExitEventArgs e) {
            SystemEvents.UserPreferenceChanged -= SystemChanged;
            SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            if (tray!=null) { tray.Visible=false; tray.Dispose(); }
            if (shortcut!=null) shortcut.Dispose();
            if (floating!=null) floating.Cleanup();
            base.OnExit(e);
        }
    }
}
