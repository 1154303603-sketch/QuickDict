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
        // Keep native positioning, keyboard handling and dismissal. HMENU does
        // not inherit the WPF theme, so draw the rows with the selected palette.
        [StructLayout(LayoutKind.Sequential)]
        struct MenuInfo {
            internal uint Size,Mask,Style,Height;
            internal IntPtr Background;
            internal uint Help;
            internal IntPtr Data;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Measure {
            internal uint Type,Control,Id,Width,Height;
            internal IntPtr Data;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Draw {
            internal uint Type,Control,Id,Action,State;
            internal IntPtr Menu,Dc;
            internal int Left,Top,Right,Bottom;
            internal IntPtr Data;
        }
        [DllImport("user32.dll")] static extern bool SetMenuInfo(IntPtr menu,ref MenuInfo info);
        [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(int rgb);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        internal sealed class Owner : NativeWindow,IDisposable {
            const int MeasureItem=0x2c,DrawItem=0x2b;
            readonly ContextMenu menu;
            readonly Font font;
            readonly Color background,ink,hover,line;
            readonly int padding,height,width;
            IntPtr brush;
            internal Owner(ContextMenu items,bool dark,bool highContrast){
                menu=items;
                CreateHandle(new CreateParams());
                if(highContrast)return;
                background=dark?Color.FromArgb(37,37,38):Color.White;
                ink=dark?Color.FromArgb(246,246,246):Color.FromArgb(27,27,29);
                hover=dark?Color.FromArgb(66,66,68):Color.FromArgb(236,236,238);
                line=dark?Color.FromArgb(80,80,82):Color.FromArgb(227,227,230);
                font=SystemFonts.MenuFont;
                padding=Math.Max(8,font.Height/2);
                height=Math.Max(SystemInformation.MenuHeight,font.Height+padding);
                foreach(MenuItem item in menu.MenuItems){
                    item.OwnerDraw=true;
                    width=Math.Max(width,TextRenderer.MeasureText(item.Text,font).Width+padding*2);
                }
                brush=CreateSolidBrush(ColorTranslator.ToWin32(background));
                SetBackground(brush);
            }
            void SetBackground(IntPtr value){
                var info=new MenuInfo{Size=(uint)Marshal.SizeOf(typeof(MenuInfo)),Mask=2,Background=value};
                SetMenuInfo(menu.Handle,ref info);
            }
            MenuItem Find(uint id){
                for(int i=0;i<menu.MenuItems.Count;i++)
                    if(GetMenuItemID(menu.Handle,i)==id)return menu.MenuItems[i];
                return null;
            }
            protected override void WndProc(ref Message m){
                if(font!=null && m.WParam==IntPtr.Zero && m.LParam!=IntPtr.Zero){
                    if(m.Msg==MeasureItem){
                        var size=(Measure)Marshal.PtrToStructure(m.LParam,typeof(Measure));
                        var item=size.Type==1?Find(size.Id):null;
                        if(item!=null){
                            size.Width=(uint)width;
                            size.Height=(uint)(item.Text=="-"?padding:height);
                            Marshal.StructureToPtr(size,m.LParam,false);
                            m.Result=new IntPtr(1);return;
                        }
                    }else if(m.Msg==DrawItem){
                        var row=(Draw)Marshal.PtrToStructure(m.LParam,typeof(Draw));
                        var item=row.Type==1 && row.Menu==menu.Handle?Find(row.Id):null;
                        if(item!=null){
                            var r=Rectangle.FromLTRB(row.Left,row.Top,row.Right,row.Bottom);
                            using(var g=Graphics.FromHdc(row.Dc)){
                                bool divider=item.Text=="-";
                                using(var fill=new SolidBrush(!divider && (row.State&1)!=0?hover:background))
                                    g.FillRectangle(fill,r);
                                if(divider){
                                    int y=r.Top+r.Height/2;
                                    using(var pen=new Pen(line))g.DrawLine(pen,r.Left+padding,y,r.Right-padding,y);
                                }else{
                                    r.Inflate(-padding,0);
                                    TextRenderer.DrawText(g,item.Text,font,r,ink,TextFormatFlags.Left |
                                        TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                                }
                            }
                            m.Result=new IntPtr(1);return;
                        }
                    }
                }
                base.WndProc(ref m);
            }
            public void Dispose(){
                if(brush!=IntPtr.Zero){SetBackground(IntPtr.Zero);DeleteObject(brush);brush=IntPtr.Zero;}
                if(font!=null)font.Dispose();
                DestroyHandle();
            }
        }
        public static void Open(ContextMenu menu,Point cursor) {
            uint command;
            using(var owner=new Owner(menu,UI.Dark,SystemInformation.HighContrast)){
                SetForegroundWindow(owner.Handle);
                command=TrackPopupMenuEx(menu.Handle,TPM_RIGHTBUTTON|TPM_NONOTIFY|TPM_RETURNCMD,
                    cursor.X,cursor.Y,owner.Handle,IntPtr.Zero);
                PostMessage(owner.Handle,0,IntPtr.Zero,IntPtr.Zero);
            }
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
