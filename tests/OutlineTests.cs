using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickDict;

class OutlineTests {
    // Sample the actual WPF output on both sides of a light/dark switch.
    // Use no sampled reflection: it is legitimately absent on a flat desktop.
    internal static void Run(){
        var sheet=new DrawingVisual();
        int worst=255,weakest=255;
        using(var dc=sheet.RenderOpen()){
            int col=0;
            foreach(bool dark in new[]{false,true}){
                UI.Theme(dark?2:1);Tests.Pump(220);
                var face=new FloatingSurface{Glass=1,CornerRadius=new CornerRadius(22),
                    Face=new Rect(10,10,44,44),RimOpacity=0};
                face.Measure(new Size(64,64));face.Arrange(new Rect(0,0,64,64));
                for(int step=0;step<2;step++){
                    face.LightX=step==0?.32:.67;
                    face.RimOpacity=step;
                    foreach(double dpi in new[]{1,1.25,1.5,2,3}){
                    int side=(int)(64*dpi);
                    var target=new RenderTargetBitmap(side,side,96*dpi,96*dpi,PixelFormats.Pbgra32);
                    face.InvalidateVisual();face.UpdateLayout();target.Render(face);
                    var pixels=new byte[side*side*4];target.CopyPixels(pixels,side*4,0);
                    int row=0;
                    foreach(byte level in new byte[]{255,232,160,112,24,0}){
                        var rect=new Rect(col*64,row++*64,64,64);
                        if(dpi==3)dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(level,level,level)),null,rect);
                        if(dpi==3)dc.DrawImage(target,rect);
                        int minimum=255;
                        for(int degree=0;degree<360;degree+=2){
                            double a=degree*Math.PI/180;
                            int peak=0;
                            for(double r=19.5*dpi;r<=22.5*dpi;r+=.125){
                                int x=(int)(side/2+r*Math.Cos(a)),y=(int)(side/2+r*Math.Sin(a));
                                int i=4*(side*y+x);
                                int delta=Math.Abs(pixels[i+1]-level*pixels[i+3]/255);
                                peak=Math.Max(peak,delta);
                            }
                            minimum=Math.Min(minimum,peak);
                        }
                        if(dpi==3)worst=Math.Min(worst,minimum);
                        if(minimum<weakest) {
                            weakest=minimum;
                            Console.WriteLine("scale="+dpi+" dark="+dark+" bg="+level+" min="+minimum);
                        }
                    }
                    }
                    col++;
                }
            }
        }
        var result=new RenderTargetBitmap(512,768,192,192,PixelFormats.Pbgra32);result.Render(sheet);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(result));
        using(var file=File.Create(".cache/outline.png"))png.Save(file);
        Console.WriteLine("Minimum contrast: "+worst);
        Tests.Check(worst>=20 && weakest>=8,"orb edge disappears");
    }
}
