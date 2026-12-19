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
        public void CheckUpdates() {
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
            }
            PrepareOrb();
            Tests.Check(!following && !IsVisible && Cadence(true,1000)==17 &&
                Cadence(false,40)==34 && Cadence(false,1000)==250,"motion / active / idle timing");
            ApplyLighting(new Ambient{Level=255,Uniform=true});
            Tests.Pump(350);
            Tests.Check(bright && capsule.Symbol.Color.R==46,"white desktop");
            stage.Background=Brushes.White;
            Tests.Render(stage,Width,Height,"white-orb");
            stage.Background=null;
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
