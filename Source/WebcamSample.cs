using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// One source frame and the four corners measured on that same frame.
internal sealed class WebcamSample {
    internal byte[] Pixels;
    internal int Width,Height,Turns;
    internal Point[] Corners;
    internal bool Detected;
    internal static double Area(Point[] p){return Math.Abs(Vector.CrossProduct(p[2]-p[0],p[3]-p[1]))/2;}
    internal static bool Contains(Point[] p,Point target){
        for(int i=0;i<4;i++)if(Vector.CrossProduct(p[(i+1)%4]-p[i],target-p[i])<0)return false;
        return true;
    }
    internal double Quality(){
        double sum=0;int clipped=0;
        for(int y=1;y<=40;y++)for(int x=1;x<=32;x++){
            double u=x/33.0,v=y/41.0;
            var top=Corners[0]+(Corners[1]-Corners[0])*u;
            var bottom=Corners[3]+(Corners[2]-Corners[3])*u;
            var pt=top+(bottom-top)*v;
            int i=4*(Math.Max(1,Math.Min(Height-2,(int)pt.Y))*Width+Math.Max(1,Math.Min(Width-2,(int)pt.X)));
            int l=Pixels[i+1];
            if(l>248||l<5)clipped++;
            sum+=Math.Abs(4*l-Pixels[i-3]-Pixels[i+5]-Pixels[i-Width*4+1]-Pixels[i+Width*4+1]);
        }
        return sum/(1280+clipped*2.0);
    }
    internal BitmapSource Render(){
        var p=Corners;
        int w=Math.Max(2,(int)Math.Round(((p[1]-p[0]).Length+(p[2]-p[3]).Length)/2));
        int h=Math.Max(2,(int)Math.Round(((p[3]-p[0]).Length+(p[2]-p[1]).Length)/2));
        var residual=(p[0]-p[1])+(p[2]-p[3]);
        var a=p[1]-p[2];var b=p[3]-p[2];
        double det=Vector.CrossProduct(a,b);
        double g=Vector.CrossProduct(residual,b)/det,k=Vector.CrossProduct(a,residual)/det;
        var ax=p[1]-p[0]+g*(Vector)p[1];var ay=p[3]-p[0]+k*(Vector)p[3];
        var output=new byte[checked(w*h*4)];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            double u=(double)x/(w-1),v=(double)y/(h-1),d=1+g*u+k*v;
            double sx=Math.Max(0,Math.Min(Width-1,(p[0].X+ax.X*u+ay.X*v)/d));
            double sy=Math.Max(0,Math.Min(Height-1,(p[0].Y+ax.Y*u+ay.Y*v)/d));
            int ix=(int)sx,iy=(int)sy,i=(iy*Width+ix)*4;
            int right=ix+1<Width?4:0,down=iy+1<Height?Width*4:0;
            double fx=sx-ix,fy=sy-iy;
            for(int c=0;c<3;c++)output[(y*w+x)*4+c]=(byte)((1-fy)*((1-fx)*Pixels[i+c]+fx*Pixels[i+right+c])+fy*((1-fx)*Pixels[i+down+c]+fx*Pixels[i+down+right+c]));
        }
        BitmapSource bitmap=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,output,w*4);
        if(Turns!=0)bitmap=new TransformedBitmap(bitmap,new RotateTransform(Turns*90));
        bitmap.Freeze();return bitmap;
    }
}
