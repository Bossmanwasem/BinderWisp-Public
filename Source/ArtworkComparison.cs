using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal partial class MainApp {
    // Compare broad color and texture patterns in the illustration area.
    // The collector number and user choice still distinguish same-art reprints.
    static byte[] ArtSample(BitmapSource image){
        var reduced=new TransformedBitmap(image,new ScaleTransform(32.0/image.PixelWidth,44.0/image.PixelHeight));
        var rgb=new FormatConvertedBitmap(reduced,PixelFormats.Bgr24,null,0);
        var pixels=new byte[24*15*3];
        rgb.CopyPixels(new System.Windows.Int32Rect(4,6,24,15),pixels,24*3,0);
        return pixels;
    }
    static string ArtworkComparison(BitmapSource scan,BitmapSource printing){
        var a=ArtSample(scan);var b=ArtSample(printing);
        double error=0;
        for(int i=0;i<a.Length;i++)error+=Math.Abs(a[i]-b[i]);
        return error/a.Length<35?"Artwork looks similar. Check the set and number.":"Compare the artwork, set symbol and collector number.";
    }
}
