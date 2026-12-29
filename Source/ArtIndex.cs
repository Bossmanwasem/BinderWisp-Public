using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

internal sealed class ArtIndex {
    internal sealed class Entry {public ScryfallCard Print; public byte[] Image; public string Source,Year;}
    internal sealed class Hit {internal ScryfallCard Print;internal double Distance,Edition;internal bool Number,Set,Language,Year,LocalAI;internal int Rules;}
    readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>();
    readonly object gate=new object();
    readonly string path;
    bool loaded;
    DateTime faceDirectoryStamp,metadataDirectoryStamp;
    internal ArtIndex(string folder){path=Path.Combine(folder,"art-index-v1.json");}
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=int.MaxValue};}
    static byte[] Signature(Bitmap original,int rotation){
        using(var b=new Bitmap(96,134)){
            using(var g=Graphics.FromImage(b)){
                g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                g.TranslateTransform(48,67);g.RotateTransform(rotation);
                bool sideways=rotation%180!=0;
                int w=sideways?134:96,h=sideways?96:134;
                g.DrawImage(original,new Rectangle(-w/2,-h/2,w,h));
            }
            var bytes=new List<byte>();
            // Gradients capture edges and their positions within the illustration.
            for(int y=19;y<69;y+=3)for(int x=11;x<84;x+=3){
                var center=b.GetPixel(x,y);
                bytes.Add(Gradient(center,b.GetPixel(x+3,y)));
                bytes.Add(Gradient(center,b.GetPixel(x,y+3)));
            }
            // Sample the set symbol, outer border, and copyright strip independently of artwork.
            foreach(var area in new[]{new Rectangle(75,71,16,8),new Rectangle(2,18,3,90),new Rectangle(38,124,52,7)}){
                for(int j=0;j<6;j++)for(int i=0;i<12;i++){
                    var color=b.GetPixel(area.X+i*area.Width/12,area.Y+j*area.Height/6);
                    bytes.Add((byte)((color.R+2*color.G+color.B)/4));
                }
            }
            return bytes.ToArray();
        }
    }
    const int ArtLength=850;
    static byte Gradient(Color a,Color b){
        int delta=(a.R+2*a.G+a.B-b.R-2*b.G-b.B)/4;
        return (byte)(128+Math.Max(-100,Math.Min(100,delta)));
    }
    static double ArtDistance(byte[] a,byte[] b){
        double dot=0,aa=0,bb=0;
        for(int i=0;i<ArtLength;i++){int x=a[i]-128,y=b[i]-128;dot+=x*y;aa+=x*x;bb+=y*y;}
        return aa<1000||bb<1000?100:100*(1-dot/Math.Sqrt(aa*bb));
    }
    static double Distance(byte[] a,byte[] b,int start,int end){
        int sum=0;for(int i=start;i<end;i++)sum+=Math.Abs(a[i]-b[i]);return (double)sum/(end-start);
    }
    void Save(){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var temp=path+".new";File.WriteAllText(temp,Json().Serialize(entries.Values));
        if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
    }
    bool AddFile(ScryfallCard print,string file,int rotation,string source,string year=null){
        var key=print.id+"/"+source;
        if(entries.ContainsKey(key)||!File.Exists(file))return false;
        try{using(var b=new Bitmap(file))entries[key]=new Entry{Print=print,Image=Signature(b,rotation),Source=source,Year=year};return true;}
        catch(ArgumentException){return false;}catch(IOException){return false;}
    }
    static string CopyrightYear(string text){
        var match=Regex.Match(text??"",@"(?:©|copyright|\(c\))[^\r\n\d]{0,12}((?:19|20)\d{2})(?:\s*[-–]\s*((?:19|20)\d{2}))?",RegexOptions.IgnoreCase);
        return match.Success?(match.Groups[2].Success?match.Groups[2].Value:match.Groups[1].Value):null;
    }
    internal void Prepare(Catalog cat){
        lock(gate){
            if(!loaded){
                if(File.Exists(path))try{
                    foreach(var e in Json().Deserialize<List<Entry>>(File.ReadAllText(path)))
                        if(e!=null&&e.Print!=null&&e.Image!=null&&e.Image.Length==ArtLength+216)entries[e.Print.id+"/"+e.Source]=e;
                }catch(ArgumentException){}catch(IOException){}catch(InvalidOperationException){}
                loaded=true;
            }
            bool changed=false;
            foreach(var c in cat.Live.Where(c=>c.Verified).GroupBy(c=>c.Reference.id).Select(g=>g.First())){
                changed|=AddFile(c.Reference,cat.ImageOf(c),c.Rotation,"scan",CopyrightYear(c.Text));
            }
            var faces=Path.Combine(cat.ScryfallFolder,"CardFaces");
            if(Directory.Exists(faces)&&(Directory.GetLastWriteTimeUtc(faces)!=faceDirectoryStamp||
                Directory.GetLastWriteTimeUtc(cat.ScryfallFolder)!=metadataDirectoryStamp)){
                var missing=Directory.GetFiles(faces,"*-0.jpg").ToDictionary(f=>Path.GetFileName(f).Substring(0,Path.GetFileName(f).Length-6),f=>f);
                foreach(var e in entries.Values.ToArray())if(missing.ContainsKey(e.Print.id)){
                    changed|=AddFile(e.Print,missing[e.Print.id],0,"scryfall");missing.Remove(e.Print.id);
                }
                if(missing.Count>0&&cat.Book!=null)foreach(var file in Directory.GetFiles(cat.ScryfallFolder,"scryfall-*.json")){
                    var code=Path.GetFileNameWithoutExtension(file).Substring(9);
                    var rows=cat.Book.Local(code);if(rows==null)continue;
                    foreach(var p in rows.Where(p=>missing.ContainsKey(p.id))){changed|=AddFile(p,missing[p.id],0,"scryfall");missing.Remove(p.id);}
                    if(missing.Count==0)break;
                }
            }
            if(changed)Save();
            if(Directory.Exists(faces))faceDirectoryStamp=Directory.GetLastWriteTimeUtc(faces);
            metadataDirectoryStamp=Directory.GetLastWriteTimeUtc(cat.ScryfallFolder);
        }
    }
    internal int IndexSet(IEnumerable<ScryfallCard> rows,CancellationToken token){
        int added=0;
        try{
            foreach(var p in rows.Where(p=>p.English)){
                token.ThrowIfCancellationRequested();
                lock(gate){if(entries.ContainsKey(p.id+"/scryfall") && (!LocalRecognition.Ready || File.Exists(Path.Combine(Path.GetDirectoryName(path),"RecognitionRefs",p.id+".jpg")) || File.Exists(Path.Combine(Path.GetDirectoryName(path),"CardFaces",p.id+"-0.jpg"))))continue;}
                Guid id;if(!Guid.TryParse(p.id,out id))continue;string key=id.ToString("D");
                string url="https://cards.scryfall.io/small/front/"+key[0]+"/"+key[1]+"/"+key+".jpg";
                var req=(HttpWebRequest)WebRequest.Create(url);req.UserAgent="Cardfolio (MTG artwork index)";req.Accept="image/*";req.Timeout=req.ReadWriteTimeout=15000;
                try{
                    using(var response=req.GetResponse())using(var input=response.GetResponseStream())using(var b=new Bitmap(input)){
                        if(LocalRecognition.Ready){
                            var folder=Path.Combine(Path.GetDirectoryName(path),"RecognitionRefs");
                            Directory.CreateDirectory(folder);
                            b.Save(Path.Combine(folder,key+".jpg"),System.Drawing.Imaging.ImageFormat.Jpeg);
                        }
                        var entry=new Entry{Print=p,Source="scryfall",Image=Signature(b,0)};
                        lock(gate){entries[p.id+"/scryfall"]=entry;if(++added%50==0)Save();}
                    }
                }catch(WebException ex){using(var response=ex.Response as HttpWebResponse){if(response==null||response.StatusCode!=HttpStatusCode.NotFound)throw;}}
                Thread.Sleep(150);
            }
        }finally{if(added>0)lock(gate)Save();}
        return added;
    }
    internal List<Hit> Search(byte[] bytes,Card c,string setHint,ISet<string> allowed=null,string land=null){
        byte[] image;using(var stream=new MemoryStream(bytes))using(var b=new Bitmap(stream))image=Signature(b,c.Rotation);
        var evidence=new ScanEvidence(c);
        var language=Regex.Match(c.Text??"",@"(?im)\b"+Regex.Escape(c.Set??"")+@"[\s★•·]+(EN|DE|FR|IT|ES|PT|JA|KO|RU|ZHS|ZHT)\b");
        string year=CopyrightYear(c.Text);
        string number=ManaPool.Key("N",c.Number);
        List<Hit> hits;
        var priority=ScanBatch.Priority(c.Source);
        lock(gate)hits=entries.Values.Where(e=>e.Print.English&&ScanBatch.Allows(e.Print,land)&&(allowed==null||allowed.Contains(e.Print.id))).Select(e=>new Hit{Print=e.Print,Distance=ArtDistance(image,e.Image),Year=year!=null&&year==e.Year,Edition=Distance(image,e.Image,ArtLength,image.Length)})
            .Where(h=>h.Distance<10).GroupBy(h=>h.Print.id).Select(g=>g.OrderBy(h=>h.Distance).First()).OrderBy(h=>h.Distance).ToList();
        if(hits.Count==0)return hits;
        double threshold=Math.Min(10,hits[0].Distance+3);
        hits.RemoveAll(h=>h.Distance>threshold);
        foreach(var h in hits){
            h.Number=number!=""&&number==ManaPool.Key("N",h.Print.collector_number);
            h.Set=string.Equals(h.Print.set,string.IsNullOrEmpty(setHint)?c.Set:setHint,StringComparison.OrdinalIgnoreCase);
            h.Language=language.Success&&string.Equals(h.Print.lang,language.Groups[1].Value,StringComparison.OrdinalIgnoreCase);
            h.Rules=evidence.Score(h.Print);
        }
        return hits.OrderByDescending(h=>h.Number&&h.Set).ThenByDescending(h=>h.Set).ThenByDescending(h=>h.Number)
            .ThenByDescending(h=>h.Language).ThenByDescending(h=>h.Year).ThenByDescending(h=>h.Rules).ThenByDescending(h=>priority(h.Print)).ThenBy(h=>h.Edition).ThenBy(h=>h.Distance).ToList();
    }
    internal List<ScryfallCard> KnownPrints(){lock(gate)return entries.Values.Select(e=>e.Print).GroupBy(p=>p.id).Select(g=>g.First()).ToList();}
    internal static string Explain(List<Hit> hits,Card c){
        int numbers=hits.Count(h=>h.Number),sets=hits.Count(h=>h.Number&&h.Set);
        return (hits.Any(h=>h.LocalAI)?"Local recognition supplied ranked suggestions. ":"")+"Artwork suggests "+hits.Count+" indexed printing"+(hits.Count==1?". ":"s. ")+
            (string.IsNullOrWhiteSpace(c.Number)?"Collector number unreadable. Compare the set symbol, border and copyright line.":
            "Collector number matches "+numbers+"; set and number match "+sets+".")+
            (hits.Any(h=>h.Language)?" Printed language also matches.":" Language unconfirmed.")+(hits.Any(h=>h.Year)?" Copyright year agrees with a verified scan.":"");
    }
}
