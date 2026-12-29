using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Drawing.Imaging;
using Windows.Foundation;
using Windows.Media.Ocr;
using Windows.Data.Pdf;
using Windows.Storage.Streams;
using Windows.Graphics.Imaging;
using System.Threading;
using RectD=System.Drawing.Rectangle;
using Point=System.Drawing.Point;
using Size=System.Drawing.Size;

internal static class Reader {
    static void Finish(IAsyncInfo op) {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        while(op.Status==AsyncStatus.Started) {
            if(clock.Elapsed.TotalSeconds>120){op.Cancel();throw new TimeoutException("Windows took too long to read this page.");}
            Thread.Sleep(4);
        }
        if(op.Status==AsyncStatus.Error) throw op.ErrorCode;
        if(op.Status==AsyncStatus.Canceled) throw new OperationCanceledException();
    }
    static T Wait<T>(IAsyncOperation<T> op){Finish(op);return op.GetResults();}
    static InMemoryRandomAccessStream StreamOf(byte[] bytes){
        var ms=new InMemoryRandomAccessStream();
        using(var w=new DataWriter(ms)){
            w.WriteBytes(bytes); Wait<uint>(w.StoreAsync());w.DetachStream();
        }
        ms.Seek(0);return ms;
    }
    static byte[] Render(PdfPage page){
        using(var ms=new InMemoryRandomAccessStream()){
            var options=new PdfPageRenderOptions{DestinationWidth=(uint)Math.Max(1,Math.Round(1500*page.Size.Width/Math.Max(page.Size.Width,page.Size.Height))),DestinationHeight=(uint)Math.Max(1,Math.Round(1500*page.Size.Height/Math.Max(page.Size.Width,page.Size.Height)))};
            var op=page.RenderToStreamAsync(ms,options);Finish(op);op.GetResults();ms.Seek(0);
            using(var rd=new DataReader(ms)){
                var data=new byte[(int)ms.Size];Wait<uint>(rd.LoadAsync((uint)data.Length));rd.ReadBytes(data);return data;
            }
        }
    }
    // Document Capture writes one full-size JPEG per page inside a zlib stream.
    // Keep those exact bytes when the layout is unambiguous. Otherwise render normally.
    static List<byte[]> Originals(byte[] pdf,uint pages){
        if(pdf.Length>100000000)return null;
        var s=Encoding.GetEncoding(28591).GetString(pdf);
        if(!s.Contains("/Producer(Document Capture)")||s.Contains("/Rotate"))return null;
        var matches=Regex.Matches(s,@"/Filter\[/FlateDecode/DCTDecode\]/Height (\d+)/Length (\d+)/Name/bgimg\d+/Subtype/Image/Type/XObject/Width (\d+)>>\r?\nstream\r?\n");
        if(matches.Count!=pages)return null;
        var result=new List<byte[]>();
        try{
            foreach(Match m in matches){
                int n=int.Parse(m.Groups[2].Value);
                using(var input=new MemoryStream(pdf,m.Index+m.Length+2,n-6))
                using(var z=new DeflateStream(input,CompressionMode.Decompress))
                using(var output=new MemoryStream()){
                    var buffer=new byte[65536];int len;
                    while((len=z.Read(buffer,0,buffer.Length))>0){output.Write(buffer,0,len);if(output.Length>n*5L)return null;}
                    var a=output.ToArray();
                    if(a.Length<4||a[0]!=255||a[1]!=216)return null;
                    result.Add(a);
                }
            }
        }catch(Exception){return null;}
        return result;
    }
    public static byte[] Png(Image b){
        using(var ms=new MemoryStream()){b.Save(ms,ImageFormat.Png);return ms.ToArray();}
    }
    public static IEnumerable<byte[]> Pages(byte[] data,bool pdf){
        if(pdf){
            using(var stream=StreamOf(data)){
                var doc=Wait(PdfDocument.LoadFromStreamAsync(stream));
                var originals=Originals(data,doc.PageCount);
                for(uint i=0;i<doc.PageCount;i++){
                    if(originals!=null)yield return originals[(int)i];
                    else using(var page=doc.GetPage(i))yield return Render(page);
                }
            }
        }else{
            using(var s=new MemoryStream(data))using(var b=Image.FromStream(s)){
                if(b.RawFormat.Guid==ImageFormat.Tiff.Guid){
                    for(int i=0;i<b.GetFrameCount(FrameDimension.Page);i++){b.SelectActiveFrame(FrameDimension.Page,i);yield return Png(b);}
                }else yield return data;
            }
        }
    }
    static string Clean(string s){
        return Regex.Replace(Regex.Replace(s,@"[\p{Cc}]"," "),@"\s+"," ").Trim().Replace("’","'");
    }
    static readonly Regex TypePattern=new Regex(@"\b(Creature|Instant|Sorcery|Land|Artifact|Enchantment|Planeswalker|Battle|Kindred|Tribal|Token|Dungeon|Emblem|Conspiracy|Plane|Scheme)\b",RegexOptions.IgnoreCase);
    static Card Parse(OcrResult res,int w,int h){
        var c=new Card();
        var all=new List<string>();string foot="";
        foreach(var line in res.Lines){
            var first=line.Words.FirstOrDefault();
            if(first==null)continue;
            double y=first.BoundingRect.Top/h,x=first.BoundingRect.Left/w;
            string t=Clean(line.Text);
            all.Add(t);
            if(y<.17 && x<.40 && c.Name==""){
                var words=line.Words.TakeWhile(a=>a.BoundingRect.Left/w<.83);
                var title=Clean(string.Join(" ",words.Select(a=>a.Text))).Trim(' ','|','•','~','_');
                title=Regex.Replace(title,@"\s+[\d©®@○●]+$","").Trim();
                if(Regex.IsMatch(title,@"\p{L}{2}"))c.Name=title;
            }
            if(y>.43&&y<.72&&x<.37&&TypePattern.IsMatch(t)&&c.Type==""){
                c.Type=Regex.Replace(t,@"\s+[-–—]\s+"," — ").TrimEnd(' ','•','©','@','®','|');
            }
            if(y>.91 && x<.32)foot+=t+"\n";
        }
        c.Name=ScanEvidence.CleanTitle(c.Name);
        c.Text=string.Join("\n",all);
        ReadFooter(c,foot);
        c.Review=NeedsReview(c);
        return c;
    }
    static void ReadFooter(Card c,string foot){
        var code=Regex.Match(foot,@"(?m)^([A-Z0-9]{3,5})(?:\s|[•★·])");
        if(code.Success && Regex.IsMatch(code.Groups[1].Value,@"[A-Za-z]{2}"))c.Set=code.Groups[1].Value.ToUpperInvariant();
        var no=Regex.Match(foot,@"(?im)^(IJ|[CUMRSPL])?\s*([0-9]{3,4}[a-z]?)(?:/\d+)?\b");
        if(no.Success){
            c.Number=no.Groups[2].Value;
            var r=no.Groups[1].Value.ToUpperInvariant();
            c.Rarity=r=="C"?"Common":r=="U"||r=="IJ"?"Uncommon":r=="M"?"Mythic":r=="R"?"Rare":r=="L"?"Land":r=="S"?"Special":r=="P"?"Promo":"";
        }
    }
    static void RetryFooter(Bitmap source,OcrEngine engine,Card card){
        int top=source.Height*87/100;
        using(var crop=source.Clone(new RectD(0,top,Math.Max(1,source.Width*55/100),source.Height-top),PixelFormat.Format32bppArgb))
        using(var enlarged=new Bitmap(crop,new Size(1350,Math.Max(1,1350*crop.Height/crop.Width))))
        using(var stream=StreamOf(Png(enlarged))){
            var decoder=Wait(BitmapDecoder.CreateAsync(stream));
            using(var bmp=Wait(decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied))){
                var recovered=new Card();
                ReadFooter(recovered,string.Join("\n",Wait(engine.RecognizeAsync(bmp)).Lines.Select(l=>Clean(l.Text))));
                if(card.Set=="")card.Set=recovered.Set;
                if(card.Number=="")card.Number=recovered.Number;
                if(card.Rarity==""&&card.Number==recovered.Number)card.Rarity=recovered.Rarity;
                card.Review=NeedsReview(card);
            }
        }
    }
    public static bool NeedsReview(Card c){
        return c.Name==""||c.Type==""||c.Number==""||c.Set==""||c.Rarity==""||c.Name.Length>55;
    }
    static readonly Lazy<FooterReader> footer=new Lazy<FooterReader>(()=>{
        using(var stream=typeof(Reader).Assembly.GetManifestResourceStream("FooterGlyphs.txt"))
        using(var reader=new StreamReader(stream))return new FooterReader(reader.ReadToEnd().Split('\n').Select(s=>s.Trim()));
    });
    static Card ReadPrinting(Bitmap source,int? rotation,PrintingBook book,string batchSet,string land){
        int angle=rotation??(source.Width>source.Height?90:0);
        for(int i=0;i<(rotation.HasValue?1:2);i++,angle=(angle+180)%360){
            using(var image=new Bitmap(source)){
                image.RotateFlip((RotateFlipType)(angle/90));
                var read=footer.Value.Read(image);
                if(read==null||(!string.IsNullOrEmpty(batchSet)&&batchSet!=read.Set))continue;
                var rows=book.Local(read.Set);if(rows==null)continue;
                var key=ManaPool.Key(read.Set,read.Number);
                var found=rows.Where(p=>p.Key==key&&p.lang=="en").Take(2).ToArray();
                if(found.Length!=1||!ScanBatch.Allows(found[0],land)||(!found[0].Rarity.StartsWith(read.Rarity)&&!(read.Rarity=="L"&&ScanBatch.Allows(found[0],"Any")))||found[0].name.Contains(" // "))continue;
                return found[0].Apply(new Card{Set=read.Set,Number=read.Number,Rotation=angle,
                    Text="Cardfolio footer OCR: "+read.Rarity+" "+read.Number+"  "+read.Set+" EN\nCardfolio face OCR:\n"+FaceTextReader.Read(image)});
            }
        }
        return null;
    }
    public static Card Read(byte[] data,int? rotation,PrintingBook book=null,string batchSet=null,string land=null,string sourceFile=null){
        var card=ReadCore(data,rotation,book,batchSet,land);
        if(sourceFile!=null)card.Source=Path.GetFileName(sourceFile);return card;
    }
    static Card ReadCore(byte[] data,int? rotation,PrintingBook book,string batchSet,string land){
        using(var ms=new MemoryStream(data))using(var source=new Bitmap(ms)){
            if(book!=null){var result=ReadPrinting(source,rotation,book,batchSet,land);if(result!=null)return result;}
            var engine=OcrEngine.TryCreateFromUserProfileLanguages();
            if(engine==null&&string.IsNullOrEmpty(land)){
                int orientation=rotation??(source.Width>source.Height?90:0);
                source.RotateFlip((RotateFlipType)(orientation/90));
                return new Card{Review=true,Rotation=orientation,Text="Cardfolio face OCR:\n"+FaceTextReader.Read(source)};
            }
            int angle=rotation??(source.Width>source.Height?90:0);
            Card best=null;int bestScore=-1;
            for(int i=0;i<(rotation.HasValue?1:2);i++,angle=(angle+180)%360){
                using(var b=new Bitmap(source)){
                    b.RotateFlip((RotateFlipType)(angle/90));
                    double factor=Math.Max(950,Math.Min(1600,b.Height))/(double)b.Height;
                    factor=Math.Min(factor,3000d/b.Width);
                    using(var img=new Bitmap(b,new Size(Math.Max(1,(int)(b.Width*factor)),Math.Max(1,(int)(b.Height*factor)))))
                    using(var stream=StreamOf(Png(img))){
                        var decoder=Wait(BitmapDecoder.CreateAsync(stream));
                        using(var bmp=Wait(decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied))){
                            var c=engine==null?new Card{Review=true,Text=FaceTextReader.Read(b)}:Parse(Wait(engine.RecognizeAsync(bmp)),img.Width,img.Height);
                            int landScore=0;
                            if(!string.IsNullOrEmpty(land)){
                                var title=ScanBatch.LandChoices.Skip(1).FirstOrDefault(n=>string.Equals(n,c.Name,StringComparison.OrdinalIgnoreCase)||
                                    (c.Text??"").Split((char)10).Any(line=>string.Equals(line.Trim(),n,StringComparison.OrdinalIgnoreCase)));
                                if(title!=null){c.Name=title;landScore+=10;}
                                if(Regex.IsMatch(c.Text??"",@"\bBasic\s+(?:Snow\s+)?Land\b",RegexOptions.IgnoreCase))landScore+=8;
                            }
                            if(engine!=null&&c.Name!=""&&c.Type!=""&&(c.Set==""||c.Number==""||c.Rarity==""))RetryFooter(b,engine,c);
                            c.Rotation=angle;
                            int score=landScore+(c.Name!=""?2:0)+(c.Type!=""?4:0)+(c.Number!=""?2:0)+(c.Set!=""?1:0);
                            if(score>bestScore){best=c;bestScore=score;}
                            if(score>=6&&string.IsNullOrEmpty(land))break;
                        }
                    }
                }
            }
            if(best!=null){
                using(var oriented=new Bitmap(source)){
                    oriented.RotateFlip((RotateFlipType)(best.Rotation/90));
                    var face=FaceTextReader.Read(oriented);
                    if(face.Length>0)best.Text+="\nCardfolio face OCR:\n"+face;
                }
            }
            return best;
        }
    }
}

