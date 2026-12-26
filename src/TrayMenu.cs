using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QuickDict {
    // ContextMenu uses the Windows HMENU renderer. Track it directly so a
    // left click works even when both the orb and settings window are hidden.
    static class TrayMenu {
        const uint TPM_RIGHTBUTTON=0x2, TPM_RETURNCMD=0x100, TPM_NONOTIFY=0x80;
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr owner,IntPtr parameters);
        [DllImport("user32.dll")] static extern uint GetMenuItemID(IntPtr menu,int index);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,uint message,IntPtr wParam,IntPtr lParam);

        public static ContextMenu Create(bool visible,Action toggle,Action settings,Action quit) {
            return new ContextMenu(new[] {
                new MenuItem(visible?"隐藏悬浮窗":"显示悬浮窗",delegate {toggle();}),
                new MenuItem("设置",delegate {settings();}),
                new MenuItem("-"),
                new MenuItem("退出 QuickDict",delegate {quit();})
            });
        }
        public static void Open(ContextMenu menu,Point cursor) {
            var owner=new NativeWindow();
            owner.CreateHandle(new CreateParams());
            uint command;
            try {
                SetForegroundWindow(owner.Handle);
                command=TrackPopupMenuEx(menu.Handle,TPM_RIGHTBUTTON|TPM_NONOTIFY|TPM_RETURNCMD,
                    cursor.X,cursor.Y,owner.Handle,IntPtr.Zero);
                PostMessage(owner.Handle,0,IntPtr.Zero,IntPtr.Zero);
            } finally {owner.DestroyHandle();}
            Execute(menu,command);
        }
        internal static void Execute(ContextMenu menu,uint command) {
            if(command==0 || command==uint.MaxValue) return;
            for(int i=0;i<menu.MenuItems.Count;i++) {
                if(GetMenuItemID(menu.Handle,i)!=command) continue;
                menu.MenuItems[i].PerformClick();
                return;
            }
        }
    }
}
