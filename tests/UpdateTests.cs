using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace QuickDict {
    sealed partial class Floating {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern uint GetMenuItemID(IntPtr menu,int index);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int GetMenuItemCount(IntPtr menu);
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
        static extern IntPtr MeasureMenuRow(IntPtr window,int message,IntPtr w,ref TrayMenu.Measure data);
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
        static extern IntPtr DrawMenuRow(IntPtr window,int message,IntPtr w,ref TrayMenu.Draw data);
        static void TestTrayPalette(bool dark){
            using(var items=TrayMenu.Create(true,delegate{},delegate{},delegate{}))
            using(var owner=new TrayMenu.Owner(items,dark,false)){
                uint id=GetMenuItemID(items.Handle,0);
                var size=new TrayMenu.Measure{Type=1,Id=id};
                Tests.Check(items.MenuItems[0].OwnerDraw && MeasureMenuRow(owner.Handle,0x2c,IntPtr.Zero,ref size)!=IntPtr.Zero &&
                    size.Width>40 && size.Height>=18,"native menu measurement");
                using(var canvas=new System.Drawing.Bitmap((int)size.Width,(int)size.Height*2))
                using(var g=System.Drawing.Graphics.FromImage(canvas)){
                    for(int i=0;i<2;i++){
                        var dc=g.GetHdc();
                        try{
                            var row=new TrayMenu.Draw{Type=1,Id=id,Menu=items.Handle,Dc=dc,Right=canvas.Width,
                                Top=(int)size.Height*i,Bottom=(int)size.Height*(i+1),State=(uint)i};
                            Tests.Check(DrawMenuRow(owner.Handle,0x2b,IntPtr.Zero,ref row)!=IntPtr.Zero,"draw tray menu row offscreen");
                        }finally{g.ReleaseHdc(dc);}
                    }
                    Tests.Check(canvas.GetPixel(1,1).R==(dark?37:255) && canvas.GetPixel(1,canvas.Height-2).R==(dark?66:236),
                        "tray background and selection colors");
                    canvas.Save(".cache/tray-"+(dark?"dark":"light")+".png",System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }
        public void CheckUpdates() {
            TestTrayPalette(false);TestTrayPalette(true);
            using(var items=TrayMenu.Create(true,delegate{},delegate{},delegate{}))
            using(var owner=new TrayMenu.Owner(items,true,true))
                Tests.Check(!items.MenuItems[0].OwnerDraw,"high contrast uses system menu");
            // Stop before capture and never show a selection overlay in tests.
            Packs.Busy=true;
            try{
                foreach(bool enabled in new[]{true,false})foreach(bool gestures in new[]{true,false}){
                    prefs.OcrEnabled=enabled;prefs.OcrHold=gestures;
                    var rightClick=new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Right){RoutedEvent=UIElement.MouseRightButtonUpEvent};
                    orb.RaiseEvent(rightClick);
                    Tests.Check(rightClick.Handled==(enabled && gestures) && !capturing && !expanded,"orb OCR switches");
                }
            }finally{Packs.Busy=false;prefs.OcrEnabled=true;prefs.OcrHold=true;}
            // Never capture the desktop or open the picker during tests.
            bool visited=false;
            var cancel=PickOcrArea(shortcutEpoch,System.Threading.CancellationToken.None,delegate{
                SummonShortcut();
                visited=pickingArea && !IsVisible && !pinWatch.IsEnabled && !expanded;
                return null;
            });
            Tests.Pump(180);
            Tests.Check(cancel.IsCompleted && cancel.Result==null && visited && !pickingArea && !IsVisible &&
                prefs.ShowOrb,"cancel restores capture state without changing the orb preference");
            using(var stop=new System.Threading.CancellationTokenSource()){
                var interrupted=PickOcrArea(shortcutEpoch,stop.Token,delegate{throw new InvalidOperationException();});
                stop.Cancel();Tests.Pump(120);
                Tests.Check(interrupted.IsCanceled && !pickingArea && !IsVisible,"interruption clears capture state");
            }
            var refresh=new SceneRefresh();
            refresh.Schedule(0,350);
            Tests.Check(!refresh.Take(300) && refresh.Take(350),"wait for minimize animation");
            refresh.Schedule(380,350);refresh.Schedule(390,350);
            Tests.Check(!refresh.Take(740) && refresh.Take(750) && !refresh.Take(1200),"trailing scene refresh survives throttle");
            refresh.Schedule(int.MaxValue-50,100);
            Tests.Check(!refresh.Take(int.MaxValue) && refresh.Take(int.MinValue+50),"refresh across tick wrap");
            var gate=new RimGate();
            Tests.Check(gate.Hold(true,false,false) && !gate.Hold(true,true,false) &&
                gate.Hold(true,false,false) && !gate.Hold(true,false,false),"keep rim on transient loss");
            Tests.Check(gate.Hold(false,true,false) && !gate.Hold(false,true,true),"no delayed motion");
            Tests.Check(new Ambient{Red=90}.ChangedFrom(new Ambient{Blue=255}),"similar brightness color switch");
            var map=new RimMap(44);
            using(var sample=new System.Drawing.Bitmap(63,63))
            using(var g=System.Drawing.Graphics.FromImage(sample)) {
                g.Clear(System.Drawing.Color.White);
                g.FillRectangle(System.Drawing.Brushes.Black,0,0,31,63);
                int inset=31-map.Radius;
                var rim=map.Project(sample,inset);
                Tests.Check(Ambient.Measure(sample,26).Split && rim!=null && rim==map.Project(sample,inset),
                    "reused GDI surface and cached inset projection");
                g.Clear(System.Drawing.Color.White);
                Tests.Check(Ambient.Measure(sample,26).Uniform && map.Project(sample,inset)==null,"clear obsolete rim");
                g.Clear(System.Drawing.Color.FromArgb(12,2,38));
                g.FillEllipse(System.Drawing.Brushes.White,9,9,44,44);
                var desktop=Ambient.Measure(sample,26);
                Tests.Check(desktop.FlatField(false) && desktop.WhiteIcon(false),"ignore stale bright center after minimize");
                Tests.Check(new Ambient{Range=17}.FlatField(true) && !new Ambient{Range=17}.FlatField(false),
                    "flat field hysteresis");
                g.FillRectangle(System.Drawing.Brushes.White,0,0,31,63);
                Tests.Check(!Ambient.Measure(sample,26).FlatField(true),"restore blur on seam");
            }
            PrepareOrb();
            Tests.Check(!following && !IsVisible && Cadence(true,1000)==17 &&
                Cadence(false,40)==34 && Cadence(false,1000)==250,"motion / active / idle timing");
            ApplyLighting(new Ambient{Level=255,Uniform=true});
            Tests.Pump(350);
            Tests.Check(capsule.Symbol.Color.R==20,"white desktop");
            stage.Background=Brushes.White;
            Tests.Render(stage,Width,Height,"white-orb");
            stage.Background=null;
            flatBackdrop=true;
            capsule.UpdateLayout();
            Tests.Check(capsule.IsArrangeValid,"orb laid out");
            RefreshScene();
            Tests.Check(!capsule.IsArrangeValid,"flat scene also invalidates the outline");
            Tests.Render(stage,Width,Height,"refreshed-orb");
            Tests.Check(capsule.IsArrangeValid,"stationary orb repainted");
            flatBackdrop=false;
            var point=center;
            foreach(int percent in new[]{80,115,150,100}) {
                prefs.LookupZoom=percent;ApplyPreferences();
                Tests.Check(center==point && Math.Abs(orb.Width*zoom-prefs.Size)<.01,"constant orb");
                OpenBar();Tests.Pump(500);
                input.Text="tru";Tests.Pump(350);
                Tests.Render(stage,Width,Height,"scaled-"+percent);
                Tests.Check(results.Width==layout.Width && results.Visibility==Visibility.Visible &&
                    Math.Abs(zoom-stage.LayoutTransform.Value.M11)<.001 && layout.Up &&
                    Math.Abs(Canvas.GetLeft(results)-BarX)<.01 && results.ActualHeight>100 &&
                    listScroll.ScrollableWidth==0 && !IsVisible,"anchored scaled results "+percent);
                Fold();Tests.Pump(360);
                prefs.FixedLookup=true;
                Summon();
                var b=fixedBar;
                Tests.Check(!b.IsVisible && b.zoom==prefs.Zoom && b.results.Width==b.layout.Width &&
                    Math.Abs(b.BarX+b.layout.Width/2-b.orbX)<.01,"scaled fixed mode");
                b.Fold();prefs.FixedLookup=false;
            }
            foreach(int percent in new[]{80,150}) {
                prefs.LookupZoom=percent;
                var bounds=new Rect(-900,0,900,720);
                foreach(var corner in new[]{bounds.TopLeft,bounds.TopRight,bounds.BottomLeft,bounds.BottomRight}) {
                    center=Placement.Dock(bounds,corner,prefs.Size);
                    SetStage(OrbPlacement(bounds));
                    double x=Left+BarX*zoom,y=Top+barY*zoom;
                    Tests.Check(x>=bounds.Left-1 && x+layout.Width*zoom<=bounds.Right+1 &&
                        y>=bounds.Top-1 && y+Bar*zoom<=bounds.Bottom+1 &&
                        (layout.Up?y-(layout.Room+Placement.Gap)*zoom>=bounds.Top-1:
                        y+(Bar+layout.Room+Placement.Gap)*zoom<=bounds.Bottom+1),"scaled corners");
                }
            }
            for(int i=0;i<3;i++) {
                int selected=-1;
                using(var menu=TrayMenu.Create(i!=1,()=>selected=0,()=>selected=1,()=>selected=2)) {
                    var items=menu.MenuItems;
                    Tests.Check(GetMenuItemCount(menu.Handle)==4 && items[0].Text==(i!=1?"隐藏悬浮窗":"显示悬浮窗")
                        && items[1].Text=="设置" && items[2].Text=="-" && items[3].Text=="退出 QuickDict","native menu items");
                    TrayMenu.Execute(menu,0);
                    Tests.Check(selected==-1,"cancel native menu");
                    TrayMenu.Execute(menu,GetMenuItemID(menu.Handle,i==2?3:i));
                    Tests.Check(selected==i,"native menu command");
                }
            }
            Cleanup();Close();
            Console.WriteLine("UPDATES PASS");
        }
    }
}
