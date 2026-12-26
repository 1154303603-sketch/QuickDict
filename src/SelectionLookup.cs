using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace QuickDict {
    static class SelectionReader {
        internal static string Clean(string value) {
            if(String.IsNullOrWhiteSpace(value) || value.Length>512 || value.IndexOf('\0')>=0) return null;
            return value.Trim();
        }
        [StructLayout(LayoutKind.Sequential)]
        struct GuiInfo {
            public int Size,Flags;
            public IntPtr Active,Focus,Capture,Menu,Move,Caret;
            public int Left,Top,Right,Bottom;
        }
        [DllImport("user32.dll")]
        static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo info);
        public static IntPtr FocusHandle(IntPtr source) {
            var info=new GuiInfo {Size=Marshal.SizeOf(typeof(GuiInfo))};
            return GetGUIThreadInfo(0,ref info) && info.Active==source?info.Focus:IntPtr.Zero;
        }
        // Retain the initial control handle across touch-to-mouse promotion.
        // Query only on a press or shortcut and never synthesize Copy.
        public static string Read(IntPtr focus,bool stillFocused) {
            try {
                if(stillFocused) {
                    var element=AutomationElement.FocusedElement;
                    if(element!=null && element.Current.IsPassword) return null;
                    var text=FromElement(element);
                    if(text!=null || (element!=null && element.Current.ControlType==ControlType.Edit)) return text;
                }
                return focus==IntPtr.Zero?null:FromElement(AutomationElement.FromHandle(focus));
            }
            catch(Exception) {return null;}
        }
        internal static string FromElement(AutomationElement element) {
            try {
                for(int depth=0;element!=null && depth<5;depth++) {
                    if(element.Current.IsPassword) return null;
                    object pattern;
                    if(element.TryGetCurrentPattern(TextPattern.Pattern,out pattern)) {
                        var ranges=((TextPattern)pattern).GetSelection();
                        if(ranges==null || ranges.Length!=1) return null;
                        return Clean(ranges[0].GetText(513));
                    }
                    if(element.Current.ControlType==ControlType.Window || element.Current.ControlType==ControlType.Edit) break;
                    element=TreeWalker.ControlViewWalker.GetParent(element);
                }
            } catch(Exception) {
                // Another app may close or decline access while servicing UIA.
            }
            return null;
        }
    }
    sealed partial class Floating {
        string pendingSelection;
        Task<string> readingSelection,pressSelection;
        IntPtr pressSource;
        int pressStarted;
        int shortcutEpoch;
        const int ExtendedStyle=-20,NoActivate=0x08000000;
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")]
        static extern int ReadWindowStyle(IntPtr hwnd,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongW")]
        static extern int WriteWindowStyle(IntPtr hwnd,int index,int value);
        void UpdateOrbActivation() {
            if(handle==IntPtr.Zero || orbWindow!=null || closed) return;
            int style=ReadWindowStyle(handle,ExtendedStyle);
            int next=!expanded && prefs.SelectionLookup?style|NoActivate:style&~NoActivate;
            if(style!=next) WriteWindowStyle(handle,ExtendedStyle,next);
        }
        IntPtr OrbActivation(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled) {
            if(expanded || !prefs.SelectionLookup) return IntPtr.Zero;
            // WM_POINTERACTIVATE can precede all WPF stylus and mouse events.
            if(message==0x24b || message==0x21) {
                if(message==0x24b || ((l.ToInt64()>>16)&0xffff)==0x201) BeginOrbRead();
                handled=true;
                return new IntPtr(3);
            }
            if(message==0x246 || message==0x201) BeginOrbRead(); // pointer / left down
            return IntPtr.Zero;
        }
        Task<string> StartRead(IntPtr source) {
            if(readingSelection!=null && !readingSelection.IsCompleted) return null;
            var focus=SelectionReader.FocusHandle(source);
            var read=Task.Run(()=>SelectionReader.Read(focus,GetForegroundWindow()==source));
            readingSelection=read;
            read.ContinueWith(done=>{
                if(!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(delegate {
                    if(readingSelection==done) readingSelection=null;
                }));
            });
            return read;
        }
        void BeginOrbRead() {
            if(!IsVisible || closed || expanded || moving || dragging || !prefs.SelectionLookup ||
                (fixedBar!=null && fixedBar.expanded)) return;
            if(pressSelection!=null && unchecked((uint)(Environment.TickCount-pressStarted))<2000) return;
            DiscardOrbRead();
            var source=GetForegroundWindow();
            if(source==IntPtr.Zero || source==handle) return;
            pressSource=source;
            pressStarted=Environment.TickCount;
            var read=pressSelection=StartRead(source);
            if(read==null) return;
            // Some cancelled native touches never produce a matching mouse-up.
            Task.Delay(2000).ContinueWith(_=>{
                if(!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(delegate {
                    if(pressSelection==read) DiscardOrbRead();
                }));
            });
        }
        void DiscardOrbRead() {
            pressSelection=null;
            pressSource=IntPtr.Zero;
        }
        public void SummonShortcut() {if(!pickingArea)LookupGesture(false);}
        void LookupGesture(bool orbTap) {
            var foreground=GetForegroundWindow();
            var early=orbTap?pressSelection:null;
            var source=early==null?foreground:pressSource;
            DiscardOrbRead();
            int ticket=++shortcutEpoch;
            if(!prefs.SelectionLookup || expanded || (fixedBar!=null && fixedBar.expanded) ||
                source==IntPtr.Zero || source==handle || pointerDown) {
                SummonText(null,orbTap);return;
            }
            if(foreground!=source && !(orbTap && foreground==handle)) return;
            var read=early??(started?StartRead(source):null);
            if(read==null) {SummonText(null,orbTap);return;}
            if(read.IsCompleted) {
                SummonText(read.Status==TaskStatus.RanToCompletion?read.Result:null,orbTap);
                return;
            }
            Task.WhenAny(read,Task.Delay(350)).ContinueWith(done=>{
                if(Dispatcher.HasShutdownStarted) return;
                Dispatcher.BeginInvoke(new Action(delegate {
                    var current=GetForegroundWindow();
                    if(closed || ticket!=shortcutEpoch || expanded || pointerDown ||
                        (source!=current && !(orbTap && current==handle)) ||
                        (fixedBar!=null && fixedBar.expanded)) return;
                    SummonText(done.Result==read && read.Status==TaskStatus.RanToCompletion &&
                        prefs.SelectionLookup?read.Result:null,orbTap);
                }));
            });
        }
        bool pendingOcr;
        void SummonText(string text,bool orbTap=false,bool capture=false) {
            if(orbTap) Expand();else Summon();
            if(summonPending) {pendingSelection=text;pendingOcr=capture;return;}
            var target=!orbTap && fixedBar!=null && fixedBar.expanded?fixedBar:this;
            if((!capture && !prefs.SelectionLookup) || String.IsNullOrEmpty(text) || !target.expanded || target.input.Text.Length!=0 || target.live) return;
            // Selection import is an edit, never a query. The first explicit
            // Enter / search action follows the normal dictionary-first path.
            ++target.generation;
            target.pendingTabs=0;
            target.firstSearch=null;
            target.ignore=true;
            try {target.input.Text=text;target.input.SelectAll();}
            finally {target.ignore=false;}
            if(capture){
                target.HideList();target.choices.Clear();target.buttons.Clear();target.selection=-1;
                target.Morph(true);target.output.Content=target.ManualActions();
            }
        }
    }
}
