using System;
using System.Drawing;
using System.IO;

internal static class FoilPair {
    // Compare the brown field and blue lettering of the standard Magic back.
    // Require both cues before overriding the expected reversed loading order.
    static double Score(Bitmap sample){
        int brown=0,blue=0;
        for(int y=6;y<80;y++)for(int x=5;x<59;x++){
            var c=sample.GetPixel(x,y);
            if(c.R>c.B*1.25 && c.G>c.B*1.08 && c.R>c.G*1.05)brown++;
            if((y<28||y>69)&&c.B>c.R*1.23&&c.B>c.G*1.08&&c.B>48)blue++;
        }
        return Math.Min(brown/1500.0,blue/90.0);
    }
    static double BackScore(byte[] png){
        using(var stream=new MemoryStream(png))
        using(var source=new Bitmap(stream))
        using(var small=new Bitmap(source,64,88)){
            double upright=Score(small);
            small.RotateFlip(RotateFlipType.Rotate180FlipNone);
            return Math.Max(upright,Score(small));
        }
    }
    internal static byte[] Artwork(byte[] frontSensor,byte[] rearSensor){
        double rearBack=BackScore(rearSensor);
        return rearBack>=1 && rearBack-BackScore(frontSensor)>.4 ? frontSensor : rearSensor;
    }
}
