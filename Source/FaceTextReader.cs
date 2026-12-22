using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

// Offline component-based text recognition. Templates are rendered locally once.
internal static class FaceTextReader {
    sealed class Letter {internal char Value;internal ulong Shape;internal double Aspect;}
    static readonly Lazy<List<Letter>> letters=new Lazy<List<Letter>>(Train);
    static byte[] Gray(Bitmap image){
        var rect=new Rectangle(0,0,image.Width,image.Height);
        var data=image.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
        try{
            var bytes=new byte[data.Stride*image.Height];Marshal.Copy(data.Scan0,bytes,0,bytes.Length);
            var gray=new byte[image.Width*image.Height];
            for(int y=0;y<image.Height;y++)for(int x=0;x<image.Width;x++){
                int p=y*data.Stride+x*3;gray[y*image.Width+x]=(byte)((bytes[p]+2*bytes[p+1]+bytes[p+2])/4);
            }
            return gray;
        }finally{image.UnlockBits(data);}
    }
    static ulong Shape(byte[] mask,int width,Rectangle box){
        ulong shape=0;
        for(int y=0;y<8;y++)for(int x=0;x<8;x++)
            if(mask[(box.Y+(2*y+1)*box.Height/16)*width+box.X+(2*x+1)*box.Width/16]!=0)shape|=1UL<<(y*8+x);
        return shape;
    }
    static List<Letter> Train(){
        var result=new List<Letter>();
        foreach(string family in new[]{"Georgia","Times New Roman","Arial","Cambria"})
        foreach(FontStyle style in new[]{FontStyle.Regular,FontStyle.Italic,FontStyle.Bold})
        using(var font=new Font(family,30,style,GraphicsUnit.Pixel))
        using(var b=new Bitmap(54,54))using(var g=Graphics.FromImage(b)){
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            foreach(char c in "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.,:;!?'-/+()"){
                g.Clear(Color.White);g.DrawString(c.ToString(),font,Brushes.Black,2,1);
                var pixels=Gray(b);int l=54,t=54,r=-1,d=-1;
                for(int i=0;i<pixels.Length;i++){pixels[i]=(byte)(pixels[i]<152?1:0);if(pixels[i]==0)continue;
                    int x=i%54,y=i/54;l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);d=Math.Max(d,y);}
                if(r<l)continue;
                var box=Rectangle.FromLTRB(l,t,r+1,d+1);
                result.Add(new Letter{Value=c,Shape=Shape(pixels,54,box),Aspect=(double)box.Width/box.Height});
            }
        }
        return result;
    }
    static int Distance(ulong a,ulong b){
        ulong v=a^b;v-=((v>>1)&0x5555555555555555UL);
        v=(v&0x3333333333333333UL)+((v>>2)&0x3333333333333333UL);
        return (int)(unchecked((((v+(v>>4))&0x0F0F0F0F0F0F0F0FUL)*0x0101010101010101UL))>>56);
    }
    internal static string Read(Bitmap source){
        using(var b=new Bitmap(source,900,1260)){
            int w=b.Width,h=b.Height;
            var gray=Gray(b);var sum=new int[(w+1)*(h+1)];
            for(int y=0;y<h;y++){int row=0;for(int x=0;x<w;x++){row+=gray[y*w+x];sum[(y+1)*(w+1)+x+1]=sum[y*(w+1)+x+1]+row;}}
            var lines=new SortedDictionary<int,string>();
            foreach(int polarity in new[]{1,-1}){
                var mask=new byte[w*h];var counts=new int[h];
                for(int y=16;y<h-16;y++)for(int x=72;x<w-76;x++){
                    int a=(y-12)*(w+1),z=(y+13)*(w+1);
                    int avg=(sum[z+x+13]-sum[z+x-12]-sum[a+x+13]+sum[a+x-12])/625;
                    if((avg-gray[y*w+x])*polarity>39){mask[y*w+x]=1;counts[y]++;}
                }
                for(int y=16;y<h-16;y++){
                    if(counts[y]<12)continue;int top=y;
                    while(y<h-16&&counts[y]>=12)y++;
                    int height=y-top;if(height<6||height>43)continue;
                    var line=new StringBuilder();int last=0,good=0,total=0;
                    for(int x=72;x<w-76;x++){
                        int start=x,low=y,high=top-1;
                        for(;x<w-76;x++){bool ink=false;for(int j=top;j<y;j++)if(mask[j*w+x]!=0){ink=true;low=Math.Min(low,j);high=Math.Max(high,j);}if(!ink)break;}
                        if(x==start||high<low)continue;
                        var box=new Rectangle(start,low,x-start,high-low+1);
                        if(box.Width>height*2)continue;
                        var shape=Shape(mask,w,box);double ratio=(double)box.Width/box.Height;
                        double best=100;char hit='?';
                        foreach(var letter in letters.Value){
                            double score=Distance(shape,letter.Shape)+9*Math.Abs(ratio-letter.Aspect);
                            if(score<best){best=score;hit=letter.Value;}
                        }
                        if(last>0&&start-last>height*.23)line.Append(' ');
                        total++;if(best<=14)good++;
                        line.Append(best<=18?hit:'?');last=x;
                    }
                    if(total>=2&&good>=total*.72&&line.ToString().Count(char.IsLetterOrDigit)>=total*.65)lines[top]=line.ToString();
                }
            }
            return string.Join("\n",lines.Values);
        }
    }
}
