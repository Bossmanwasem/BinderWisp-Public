using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;

internal sealed class FooterReader {
    internal sealed class Footer {
        internal string Set,Number,Rarity;
        internal int Rotation;
    }
    struct Run {
        internal int Start,End;
        internal int Size {get{return End-Start;}}
    }
    sealed class Glyph {
        internal Run X;internal byte[] Shape;
    }
    sealed class Lines {internal Glyph[] Number,Set;}
    readonly Dictionary<char,List<byte[]>> alphabet=new Dictionary<char,List<byte[]>>();
    static readonly int[] bits=Enumerable.Range(0,256).Select(v=>Convert.ToString(v,2).Count(c=>c=='1')).ToArray();
    internal FooterReader(IEnumerable<string> templates){
        foreach(var line in templates){
            if(string.IsNullOrWhiteSpace(line))continue;
            var data=Convert.FromBase64String(line.Substring(2));
            if(!alphabet.ContainsKey(line[0]))alphabet[line[0]]=new List<byte[]>();
            alphabet[line[0]].Add(data);
        }
    }
    static IEnumerable<Run> Runs(int from,int to,Func<int,bool> active){
        int start=-1;
        for(int i=from;i<=to;i++){
            if(i<to&&active(i)){if(start<0)start=i;}
            else if(start>=0){yield return new Run{Start=start,End=i};start=-1;}
        }
    }
    const int Width=340,Height=130;
    static IEnumerable<Lines> Extract(Bitmap source){
        if(source.Width>=source.Height)return new Lines[0];
        byte[] pixels;
        using(var crop=new Bitmap(Width,Height,PixelFormat.Format24bppRgb)){
            // Normalize to a 1400-pixel-wide card, extracting only the lower-left footer.
            float scale=source.Width/1400f;
            using(var graphics=Graphics.FromImage(crop)){
                graphics.InterpolationMode=InterpolationMode.HighQualityBilinear;
                graphics.DrawImage(source,new Rectangle(0,0,Width,Height),new RectangleF(42*scale,source.Height*.91f,Width*scale,Height*scale),GraphicsUnit.Pixel);
            }
            var data=crop.LockBits(new Rectangle(0,0,Width,Height),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            try{pixels=new byte[data.Stride*Height];Marshal.Copy(data.Scan0,pixels,0,pixels.Length);}
            finally{crop.UnlockBits(data);}
        }
        var ink=new bool[Width*Height];
        for(int i=0;i<ink.Length;i++)ink[i]=(pixels[3*i]+2*pixels[3*i+1]+pixels[3*i+2])>560;
        var bands=Runs(0,Height,y=>{
            int count=0;for(int x=64;x<168;x++)if(ink[y*Width+x])count++;
            return count>=2;
        }).Where(r=>r.Size>=10&&r.Size<=30).ToArray();
        var found=new List<Lines>();
        for(int i=1;i<bands.Length;i++){
            var upper=bands[i-1];var lower=bands[i];
            if(lower.Start-upper.End>22)continue;
            var numbers=Glyphs(ink,upper);var set=Glyphs(ink,lower);
            if(numbers.Length!=5||set.Length<6||Math.Abs(numbers[0].X.Start-set[0].X.Start)>7)continue;
            if(numbers[1].X.Start-numbers[0].X.End<7)continue;
            found.Add(new Lines{Number=numbers,Set=set});
        }
        return found;
    }
    static Glyph[] Glyphs(bool[] ink,Run band){
        var glyphs=new List<Glyph>();
        foreach(var x in Runs(0,Width,col=>{
            for(int y=band.Start;y<band.End;y++)if(ink[y*Width+col])return true;
            return false;
        })){
            if(x.Size<2)continue;
            var rows=Runs(band.Start,band.End,y=>{
                for(int col=x.Start;col<x.End;col++)if(ink[y*Width+col])return true;
                return false;
            }).ToArray();
            int top=rows.First().Start,h=rows.Last().End-top;
            if(h<7)continue;
            var shape=new byte[24];
            for(int j=0;j<16;j++)for(int k=0;k<12;k++){
                int row=top+(2*j+1)*h/32,col=x.Start+(2*k+1)*x.Size/24;
                int bit=j*12+k;if(ink[row*Width+col])shape[bit/8]|=(byte)(1<<(bit%8));
            }
            glyphs.Add(new Glyph{X=x,Shape=shape});
        }
        return glyphs.ToArray();
    }
    internal static string[] TrainingSample(Bitmap source,string set,string number,string rarity){
        if(set.Length!=3||number.Length!=4||!number.All(char.IsDigit)||string.IsNullOrEmpty(rarity))return new string[0];
        var lines=Extract(source).FirstOrDefault();if(lines==null)return new string[0];
        var symbols=lines.Number.Concat(lines.Set.Take(3)).Concat(lines.Set.Skip(4).Take(2)).ToArray();
        string labels=rarity.ToUpperInvariant()[0]+number+set+"EN";
        return symbols.Select((g,i)=>labels[i]+" "+Convert.ToBase64String(g.Shape)).ToArray();
    }
    char ReadGlyph(Glyph glyph,string allowed){
        var scores=new List<KeyValuePair<char,int>>();
        foreach(char c in allowed){
            List<byte[]> examples;if(!alphabet.TryGetValue(c,out examples))continue;
            int best=192;
            foreach(var example in examples){
                int dist=0;for(int i=0;i<24;i++)dist+=bits[example[i]^glyph.Shape[i]];
                best=Math.Min(best,dist);
            }
            scores.Add(new KeyValuePair<char,int>(c,best));
        }
        var ordered=scores.OrderBy(p=>p.Value).ToArray();
        return ordered.Length>0&&ordered[0].Value<=38&&(ordered.Length==1||ordered[1].Value-ordered[0].Value>=6)?ordered[0].Key:'?';
    }
    internal Footer Read(Bitmap source){
        foreach(var line in Extract(source)){
            char rarity=ReadGlyph(line.Number[0],"CURML");
            string number=new string(line.Number.Skip(1).Select(g=>ReadGlyph(g,"0123456789")).ToArray());
            const string codes="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            string set=new string(line.Set.Take(3).Select(g=>ReadGlyph(g,codes)).ToArray());
            if(rarity=='?'||number.Contains("?")||set.Contains("?"))continue;
            if(ReadGlyph(line.Set[4],codes)!='E'||ReadGlyph(line.Set[5],codes)!='N')continue;
            return new Footer{Set=set,Number=number,Rarity=rarity.ToString()};
        }
        return null;
    }
}
