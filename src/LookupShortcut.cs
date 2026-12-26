using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace QuickDict {
    // The low byte is the Windows virtual key, the next byte holds ModifierKeys.
    sealed class LookupShortcut : IDisposable {
        public const int Enabled=1<<16, Default=0x0150, Initial=Enabled|Default; // Alt + P
        public const string Conflict="此快捷键已被占用或受系统保留，请换一组。";
        const int HotKeyMessage=0x312, NoRepeat=0x4000;
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool RegisterHotKey(IntPtr handle,int id,int modifiers,int key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr handle,int id);
        readonly HwndSource source;
        readonly Action summon;
        int current,slot;
        readonly int firstSlot;
        public bool Active {get{return slot!=0;}}
        public LookupShortcut(Window window,int initial,Action action,int firstId=0x5144) {
            firstSlot=firstId;
            source=HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle());
            summon=action;
            source.AddHook(OnMessage);
            Apply(initial,null);
        }
        public static bool Valid(int value) {
            if((value & ~(Enabled|0xfff))!=0) return false;
            int vk=value&255,mods=(value>>8)&15;
            if(vk==13 && mods==2) return false; // reserved for forced translation
            if(vk>=112 && vk<=122) return true; // F1–F11. F12 is reserved.
            if((mods&11)==0) return false;
            return (vk>=65 && vk<=90) || (vk>=48 && vk<=57) || (vk>=96 && vk<=105) ||
                vk==32 || (vk>=33 && vk<=40) || vk==45 || vk==13 || vk==8 ||
                (vk>=186 && vk<=192) || (vk>=219 && vk<=222);
        }
        public static string Label(int value) {
            int mods=(value>>8)&15,vk=value&255;
            string key=vk>=48 && vk<=57?((char)vk).ToString():KeyInterop.KeyFromVirtualKey(vk).ToString();
            return ((mods&2)!=0?"Ctrl + ":"")+((mods&1)!=0?"Alt + ":"")+
                ((mods&4)!=0?"Shift + ":"")+((mods&8)!=0?"Win + ":"")+key;
        }
        public string Apply(int next,Func<int,bool> save) {
            if(!Valid(next)) return "请使用 Ctrl、Alt 或 Win 组合键，或 F1 至 F11。";
            if(next==current && (Active || (next&Enabled)==0)) return null;
            int fresh=0;
            if((next&Enabled)!=0) {
                // Reserve the replacement before releasing the working shortcut.
                fresh=slot==firstSlot?firstSlot+1:firstSlot;
                if(!RegisterHotKey(source.Handle,fresh,((next>>8)&15)|NoRepeat,next&255)) {
                    // On re-enable keep the editor available even when the saved key is busy.
                    // Never replace a working binding on a conflict.
                    if(!Active && (current&Enabled)==0 && save!=null && (next&~Enabled)==current) {
                        if(!save(next)) return "快捷键保存失败，原设置已保留。";
                        current=next;
                        return "此快捷键已被占用，暂未生效。请换一组或关闭后重新开启。";
                    }
                    return Conflict;
                }
            }
            if(save!=null && !save(next)) {
                if(fresh!=0) UnregisterHotKey(source.Handle,fresh);
                return "快捷键保存失败，原设置已保留。";
            }
            if(Active) UnregisterHotKey(source.Handle,slot);
            slot=fresh;current=next;
            return null;
        }
        IntPtr OnMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled) {
            if(message==HotKeyMessage && Active && w.ToInt32()==slot &&
                ((l.ToInt64()>>16)&255)==(current&255) && (l.ToInt64()&15)==((current>>8)&15)) {
                handled=true;
                summon();
            }
            return IntPtr.Zero;
        }
        public void Dispose() {
            if(!source.IsDisposed) {
                if(Active) UnregisterHotKey(source.Handle,slot);
                source.RemoveHook(OnMessage);
            }
            slot=0;
        }
    }
}
