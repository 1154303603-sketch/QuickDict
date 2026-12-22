using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickDict {
    sealed class RimFrame {
        public BitmapSource Image;
        public System.Windows.Media.Color Reflection;
    }

    // Inverse map of a rounded glass edge. The ray displacement depends
    // only on geometry, including for black lettering on a white page.
    sealed class RimMap {
        public const double IconScale=.50;
        public readonly int Radius;
        readonly int size,side;
        readonly byte[] source,output;
        readonly byte[] incoming;
        readonly Ray[] rays;
        RimFrame previous;
        struct Ray {
            public int Target,Source,X,Y,Alpha;
        }
        static double Smooth(double t) {
            t=Math.Max(0,Math.Min(1,t));
            return t*t*(3-2*t);
        }
        public RimMap(int diameter) {
            size=diameter;
            Radius=(int)Math.Round(size*.36);
            side=2*Radius+1;
            source=new byte[side*side*4];
            incoming=new byte[source.Length];
            output=new byte[size*size*4];
            var map=new System.Collections.Generic.List<Ray>();
            double radius=size*.5;
            for(int y=0;y<size;y++) for(int x=0;x<size;x++) {
                double dx=x+.5-radius,dy=y+.5-radius;
                double distance=Math.Sqrt(dx*dx+dy*dy);
                double r=distance/radius;
                if(r<=.74 || r>=1) continue;
                double u=dx/distance,v=dy/distance;
                // Keep every sample between the symbol and the refracted
                // band. Account for the handle and off-centre search circle.
                double diagonal=(u+v)/Math.Sqrt(2);
                double minRadius=IconScale*(8.05-3.54*diagonal)/12+1.65/radius;
                double handle=Smooth((diagonal-.77)/.13);
                minRadius=Math.Max(minRadius,handle*(IconScale*14.3/12+1.5/radius));
                double t=(r-.74)/.26;
                double start=.718-.94/radius;
                double sample=start-(start-Math.Min(start,minRadius))*Smooth(t*t*1.39);
                double sx=Radius-.5+u*sample*radius,sy=Radius-.5+v*sample*radius;
                map.Add(new Ray {
                    Source=4*((int)sy*side+(int)sx),Target=4*(y*size+x),
                    X=(int)((sx-(int)sx)*256),Y=(int)((sy-(int)sy)*256),
                    Alpha=(int)(247*Smooth(t*2.4)*Smooth((1-r)*radius/1.05))
                });
            }
            rays=map.ToArray();
        }
        int Sample(int p,int x,int y) {
            int top=source[p]*(256-x)+source[p+4]*x;
            p+=side*4;
            int bottom=source[p]*(256-x)+source[p+4]*x;
            return (top*(256-y)+bottom*y+32768)>>16;
        }
        public RimFrame Project(Bitmap patch,int inset=0) {
            var data=patch.LockBits(new Rectangle(inset,inset,side,side),ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try {
                if(data.Stride==side*4) Marshal.Copy(data.Scan0,incoming,0,incoming.Length);
                else for(int row=0;row<side;row++)
                    Marshal.Copy(IntPtr.Add(data.Scan0,row*data.Stride),incoming,row*side*4,side*4);
            } finally {patch.UnlockBits(data);}
            int index=0;
            while(index<source.Length && source[index]==incoming[index]) ++index;
            if(index==source.Length) return previous;
            Buffer.BlockCopy(incoming,0,source,0,source.Length);
            bool changed=false;
            int low=255,high=0;
            long red=0,green=0,blue=0,sum=0;
            foreach(var ray in rays) {
                int p=ray.Source,x=ray.X,y=ray.Y;
                int b=Sample(p,x,y),g=Sample(p+1,x,y),r=Sample(p+2,x,y);
                int light=(54*r+183*g+19*b)>>8;
                low=Math.Min(low,light);high=Math.Max(high,light);
                int chroma=Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b));
                int weight=chroma*chroma;
                red+=r*weight;green+=g*weight;blue+=b*weight;sum+=weight;
                int a=ray.Alpha,k=ray.Target;
                b=(b*a+127)/255;g=(g*a+127)/255;r=(r*a+127)/255;
                changed|=output[k]!=b || output[k+1]!=g || output[k+2]!=r;
                output[k]=(byte)b;output[k+1]=(byte)g;output[k+2]=(byte)r;output[k+3]=(byte)a;
            }
            if(!changed && previous!=null) return previous;
            if(high-low<(previous==null?9:6) && sum<rays.Length*(previous==null?100L:64L)) return previous=null;
            var reflection=Colors.Transparent;
            if(sum>0) {
                double strength=Math.Min(1,(high-low)/90.0)*Math.Min(1,Math.Sqrt((double)sum/rays.Length)/36);
                reflection=System.Windows.Media.Color.FromArgb((byte)(strength*130),
                    (byte)(red/sum),(byte)(green/sum),(byte)(blue/sum));
            }
            var result=BitmapSource.Create(size,size,96,96,PixelFormats.Pbgra32,null,output,4*size);
            result.Freeze();
            return previous=new RimFrame {Image=result,Reflection=reflection};
        }
    }
}
