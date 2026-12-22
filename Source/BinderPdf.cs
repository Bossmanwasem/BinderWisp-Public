using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

internal partial class MainApp {
    async void ExportBinderPdf(){
        var rows=cat.TradeCopies(Find<CheckBox>("TradeLands").IsChecked==true)
            .GroupBy(p=>new {p.Key.Reference.id,p.Key.Finish,p.Key.Condition})
            .Select(g=>new BinderPocket{Card=g.First().Key.Reference,Finish=g.Key.Finish,Condition=g.Key.Condition,Quantity=g.Sum(p=>p.Value)})
            .OrderBy(r=>r.Card.name).ThenBy(r=>r.Card.set).ThenBy(r=>r.Card.collector_number).ThenBy(r=>r.Finish).ThenBy(r=>r.Condition).ToArray();
        var pick=new SaveFileDialog{Title="Export trade binder",Filter="PDF document|*.pdf",FileName="Trade Binder "+DateTime.Today.ToString("yyyy-MM-dd")+".pdf"};
        if(pick.ShowDialog(win)!=true)return;
        var button=Button("BinderPdf");button.IsEnabled=false;
        try{
            Status("Creating trade binder PDF...");
            await Task.Run(()=>BinderPdf.Write(pick.FileName,rows,p=>{
                var encoder=new JpegBitmapEncoder{QualityLevel=86};
                encoder.Frames.Add(BitmapFrame.Create(FacePicture(cat.ScryfallFolder,p.id,0)));
                using(var buffer=new MemoryStream()){encoder.Save(buffer);return buffer.ToArray();}
            }));
            Status("Saved trade binder PDF: "+pick.FileName);
        }catch(Exception ex){Status("PDF export failed: "+ex.GetBaseException().Message);}
        finally{button.IsEnabled=true;}
    }
}
internal sealed class BinderPocket {internal ScryfallCard Card;internal string Finish,Condition;internal int Quantity;}

internal sealed class BinderPdf {
    readonly Stream output;
    readonly List<long> offsets=new List<long>{0};
    readonly List<int> pages=new List<int>();
    readonly Dictionary<string,int> pictures=new Dictionary<string,int>();
    static readonly Encoding encoding=Encoding.GetEncoding(1252);
    BinderPdf(Stream stream){output=stream;}
    void Emit(string text){var bytes=encoding.GetBytes(text);output.Write(bytes,0,bytes.Length);}
    int Reserve(){offsets.Add(0);return offsets.Count-1;}
    void Begin(int id){offsets[id]=output.Position;Emit(id+" 0 obj\n");}
    int Object(string value){int id=Reserve();Begin(id);Emit(value+"\nendobj\n");return id;}
    int Blob(string attrs,byte[] bytes){int id=Reserve();Begin(id);Emit("<< "+attrs+" /Length "+bytes.Length+" >>\nstream\n");output.Write(bytes,0,bytes.Length);Emit("\nendstream\nendobj\n");return id;}
    static string Escape(string s){return (s??"").Replace("\\","\\\\").Replace("(","\\(").Replace(")","\\)").Replace("\r"," ").Replace("\n"," ");}
    static string Text(int x,int y,int size,string text,bool bold=false){return "BT /"+(bold?"B":"F")+" "+size+" Tf 1 0 0 1 "+x+" "+y+" Tm ("+Escape(text)+") Tj ET\n";}
    void Page(string drawing,string images,string annotations){
        int content=Blob("",encoding.GetBytes(drawing));
        pages.Add(Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 900] /Resources << /Font << /F 3 0 R /B 4 0 R >> /XObject << "+images+" >> >> /Contents "+content+" 0 R /Annots ["+annotations+"] >>"));
    }
    void Render(BinderPocket[] rows,Func<ScryfallCard,byte[]> image){
        Emit("%PDF-1.4\n%âãÏÓ\n");Reserve();Reserve();
        Object("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        Object("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        const string cream=".98 .96 .89 rg\n",mint=".47 .91 .72 rg\n";
        string cover=".035 .20 .17 rg 0 0 612 900 re f\n.025 .145 .13 rg 0 0 38 900 re f\n.39 .65 .50 RG 1 w 51 24 537 852 re S\n";
        cover+=mint+Text(76,819,18,"BinderWisp",true);
        cover+=".09 .32 .26 rg 83 470 164 207 re f\n"+cream+"101 457 164 200 re f\n.035 .20 .17 rg 101 586 164 5 re f\n"+mint+
            "183 566 m 149 615 219 616 210 668 c 250 624 196 607 183 566 c f\n";
        cover+=cream+Text(73,329,57,"Trade Binder",true)+mint+Text(77,290,15,rows.Length+" entries    /    "+rows.Sum(r=>(long)r.Quantity)+" available copies");
        cover+=".39 .65 .50 RG 76 119 m 559 119 l S\n"+cream+Text(77,92,12,DateTime.Today.ToString("MMMM d, yyyy",CultureInfo.InvariantCulture));
        Page(cover,"","");
        for(int start=0;start<rows.Length;start+=20){
            var draw=new StringBuilder(".075 .12 .115 rg 0 0 612 900 re f\n.045 .085 .08 rg 0 0 24 900 re f\n");
            draw.Append(cream+Text(42,863,19,"Trade Binder",true)+mint+Text(489,865,11,"BinderWisp"));
            var resources=new StringBuilder();var links=new StringBuilder();
            for(int slot=0;slot<20;slot++){
                int x=39+slot%4*137,y=669-slot/4*161;
                draw.Append(".15 .21 .19 rg "+x+" "+y+" 132 157 re f\n.23 .33 .29 RG .7 w "+x+" "+y+" 132 157 re S\n");
                if(start+slot>=rows.Length)continue;
                var r=rows[start+slot];var p=r.Card;int id;
                if(!pictures.TryGetValue(p.id,out id)){
                    var bytes=image(p);
                    using(var ms=new MemoryStream(bytes))using(var bitmap=new System.Drawing.Bitmap(ms)){
                        id=Blob("/Type /XObject /Subtype /Image /Width "+bitmap.Width+" /Height "+bitmap.Height+" /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode",bytes);
                    }
                    pictures[p.id]=id;
                }
                int ix=x+17,iy=y+17;
                resources.Append("/I"+slot+" "+id+" 0 R ");
                draw.Append("q 98 0 0 137 "+ix+" "+iy+" cm /I"+slot+" Do Q\n");
                var caption=r.Quantity+"x  "+(r.Finish??"Nonfoil")+"  "+(r.Condition??"Near Mint");
                draw.Append(cream+Text(x+5,y+5,8,caption));
                var url="https://scryfall.com/card/"+Uri.EscapeDataString(p.set)+"/"+Uri.EscapeDataString(p.collector_number);
                links.Append(Object("<< /Type /Annot /Subtype /Link /Rect ["+ix+" "+iy+" "+(ix+98)+" "+(iy+137)+"] /Border [0 0 0] /A << /S /URI /URI ("+Escape(url)+") >> >>")+" 0 R ");
            }
            draw.Append(mint+Text(42,18,9,"Select a card to open its Scryfall printing.")+Text(522,18,9,(start/20+1)+" / "+((rows.Length+19)/20)));
            Page(draw.ToString(),resources.ToString(),links.ToString());
        }
        Begin(1);Emit("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");Begin(2);
        Emit("<< /Type /Pages /Count "+pages.Count+" /Kids ["+string.Join(" ",pages.Select(i=>i+" 0 R"))+"] >>\nendobj\n");
        long xref=output.Position;Emit("xref\n0 "+offsets.Count+"\n0000000000 65535 f \n");
        foreach(long offset in offsets.Skip(1))Emit(offset.ToString("0000000000",CultureInfo.InvariantCulture)+" 00000 n \n");
        Emit("trailer\n<< /Size "+offsets.Count+" /Root 1 0 R >>\nstartxref\n"+xref+"\n%%EOF\n");
    }
    internal static void Write(string path,BinderPocket[] rows,Func<ScryfallCard,byte[]> image){
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))new BinderPdf(file).Render(rows,image);
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
