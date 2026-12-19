using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace QuickDict {
    // WPF uses a layered window. Keep the compositor backdrop on a separate,
    // non-activating surface directly behind the orb, never behind the list.
    sealed class OrbBackdrop : IDisposable {
        [StructLayout(LayoutKind.Sequential)]
        struct QueueOptions { public int Size,Thread,Apartment; }
        [ComImport,Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopInterop {
            void CreateDesktopWindowTarget(IntPtr handle,bool topmost,out IntPtr result);
        }
        [DllImport("CoreMessaging.dll")]
        static extern int CreateDispatcherQueueController(QueueOptions options,out IntPtr controller);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr CreateWindowEx(int ex,string type,string title,uint style,int x,int y,int w,int h,
            IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr handle,IntPtr after,int x,int y,int w,int h,int flags);
        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr handle,int command);
        [DllImport("user32.dll")]
        static extern bool DestroyWindow(IntPtr handle);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr handle,int attribute,ref int value,int size);

        IntPtr window,queue;
        DesktopWindowTarget target;
        Compositor compositor;
        SpriteVisual blur;
        CompositionBackdropBrush scene;
        CompositionEffectBrush frost;
        CompositionEllipseGeometry circle;
        int pixels;
        bool visible;

        public void SetPinned(bool pinned) {
            SetWindowPos(window,new IntPtr(pinned?-1:-2),0,0,0,0,0x01|0x02|0x10|0x200);
        }
        public void Initialize(bool pinned=true) {
            // WS_EX_NOACTIVATE | NOREDIRECTIONBITMAP | TOOLWINDOW | TRANSPARENT
            window=CreateWindowEx(0x082000A0|(pinned?8:0),"STATIC","",0x80000000,0,0,1,1,
                IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            if (window==IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            int enabled=1;
            Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(window,17,ref enabled,4));
            if (Windows.System.DispatcherQueue.GetForCurrentThread()==null)
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(
                    new QueueOptions {Size=12,Thread=2,Apartment=2},out queue));
            compositor=new Compositor();
            IntPtr raw;
            ((IDesktopInterop)(object)compositor).CreateDesktopWindowTarget(window,true,out raw);
            try { target=(DesktopWindowTarget)Marshal.GetObjectForIUnknown(raw); }
            finally { Marshal.Release(raw); }
            blur=compositor.CreateSpriteVisual();
            circle=compositor.CreateEllipseGeometry();
            blur.Clip=compositor.CreateGeometricClip(circle);
            scene=compositor.CreateHostBackdropBrush();
            try {
                // Uniform diffusion across the face. A narrow return to clear
                // content before the highlight suggests refraction at the lip.
                var falloff=compositor.CreateRadialGradientBrush();
                falloff.EllipseCenter=new Vector2(.5f,.5f);
                falloff.EllipseRadius=new Vector2(.5f,.5f);
                for(int i=0;i<Radii.Length;i++)
                    falloff.ColorStops.Add(compositor.CreateColorGradientStop(Radii[i],
                        Windows.UI.Color.FromArgb(Diffusion[i],255,255,255)));
                var mask=compositor.CreateEffectFactory(new BackdropMask {Name="Frost"}).CreateBrush();
                mask.SetSourceParameter("scene",scene);
                mask.SetSourceParameter("mask",falloff);
                blur.Brush=mask;
                frost=mask;
            } catch (Exception) {
                blur.Brush=scene;
                strength=Diffusion[0]/255f;
            }
            target.Root=blur;
        }
        // Replace a stale desktop texture without hiding or moving the overlay.
        public void RefreshScene() {
            var next=compositor.CreateHostBackdropBrush();
            if(frost!=null) frost.SetSourceParameter("scene",next);
            else blur.Brush=next;
            var old=scene;scene=next;
            old.Dispose();
        }
        internal static readonly float[] Radii={0,.32f,.62f,.75f,.94f,1};
        internal static readonly byte[] Diffusion={193,183,107,106,84,144};
        public void Resize(int diameter) {
            if (pixels==diameter) return;
            pixels=diameter;
            blur.Size=new Vector2(pixels,pixels);
            circle.Center=circle.Radius=blur.Size/2;
        }
        float strength=1;
        internal bool Radial {get{return strength==1;}}
        public void Place(IntPtr foreground,double x,double y,double size,double scale,double glass) {
            blur.Opacity=(float)glass*strength;
            Resize(Math.Max(1,(int)Math.Round((size-2)*scale)));
            int left=(int)Math.Round(x*scale-pixels*.5);
            int top=(int)Math.Round(y*scale-pixels*.5);
            visible=SetWindowPos(window,foreground,left,top,pixels,pixels,0x50); // show without activation
        }
        public void Hide() {
            if (visible) ShowWindow(window,0);
            visible=false;
        }
        public void Dispose() {
            if (window!=IntPtr.Zero) {DestroyWindow(window);window=IntPtr.Zero;}
            if (target!=null) {target.Dispose();target=null;}
            if (scene!=null) {scene.Dispose();scene=null;}
            if (compositor!=null) {compositor.Dispose();compositor=null;}
            if (queue!=IntPtr.Zero) {Marshal.Release(queue);queue=IntPtr.Zero;}
        }
    }
}

