using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net;
using System.Threading;
using System.Text;
using System.Web.Script.Serialization;

// Only public printing metadata is cached. Never send images, annotations or inventory.
public sealed class ScryfallCard {
    public string oracle_id="";
    public string id="",set="",set_name="",collector_number="",name="",type_line="",rarity="",oracle_text="",artist="",mana_cost="",lang="";
    public Dictionary<string,string> image_uris;
    public string[] finishes,color_identity,colors;
    public Dictionary<string,string> legalities;
    public string layout; public bool? HasFaceArt;
    public class Face { public string[] colors; public string name; public Dictionary<string,string> image_uris; public string oracle_text="",mana_cost="",type_line=""; }
    public Face[] card_faces;
    [ScriptIgnore]public string Key {get{return ManaPool.Key(set,collector_number);}}
    [ScriptIgnore]public string Rarity {get{return string.IsNullOrEmpty(rarity)?"":char.ToUpperInvariant(rarity[0])+rarity.Substring(1);}}
    [ScriptIgnore]public string Label {get{return set_name+" ("+set.ToUpperInvariant()+")  #"+collector_number+"  ·  "+name+"  "+(lang??"").ToUpperInvariant();}}
    internal bool English {get{return string.Equals(lang,"en",StringComparison.OrdinalIgnoreCase);}}
    [ScriptIgnore]public System.Windows.Media.Geometry Symbol {get{return SetSymbols.Get((set??"").ToUpperInvariant());}}
    public override string ToString(){return Label;}
    internal bool Valid(string code){
        Guid guid;
        return Guid.TryParseExact(id,"D",out guid)&&guid!=Guid.Empty&&string.Equals(set,code,StringComparison.OrdinalIgnoreCase)&&
            !string.IsNullOrWhiteSpace(set_name)&&Key!=""&&!string.IsNullOrWhiteSpace(name)&&!string.IsNullOrWhiteSpace(type_line)&&
            !string.IsNullOrWhiteSpace(rarity);
    }
    internal bool SameDetails(Card c){
        return Key==ManaPool.Key(c.Set,c.Number)&&c.Name==name&&c.Type==type_line&&c.Rarity==Rarity;
    }
    internal Card Apply(Card source){
        var c=source.Copy();
        c.Name=name;c.Type=type_line;c.Rarity=Rarity;c.Set=set.ToUpperInvariant();
        if(ManaPool.Key(c.Set,c.Number)!=Key)c.Number=collector_number;
        c.Reference=this;c.ArtReview=null;c.MatchNeeded=false;c.Review=false;
        return c;
    }
    internal Card Approve(Card scan){
        var confirmed=Apply(scan);confirmed.AwaitingApproval=false;return confirmed;
    }
    internal bool Fits(Card c){
        var scan=Catalog.Fold(ScanEvidence.CleanTitle(c.Name));
        if(scan.Length==0)return false;
        return new[]{name}.Concat(name.Split(new[]{" // "},StringSplitOptions.None)).Any(face=>
            Catalog.Fold(face)==scan||Catalog.MisreadPunctuation(c.Name,face));
    }
    internal void Prepare(){
        if(card_faces!=null){
            if(colors==null&&card_faces.Length>0&&card_faces.All(f=>f.colors!=null))colors=card_faces.SelectMany(f=>f.colors).Distinct().ToArray();
            if(string.IsNullOrWhiteSpace(type_line)&&card_faces.Length>0&&
                card_faces.All(face=>face!=null&&!string.IsNullOrWhiteSpace(face.type_line)))
                type_line=string.Join(" // ",card_faces.Select(face=>face.type_line).Distinct());
            if(string.IsNullOrEmpty(oracle_text))oracle_text=string.Join("\n//\n",card_faces.Select(f=>f.oracle_text));
            if(string.IsNullOrEmpty(mana_cost))mana_cost=string.Join(" // ",card_faces.Select(f=>f.mana_cost));
            if(layout!=null || card_faces.Any(f=>f.image_uris!=null))HasFaceArt=card_faces.Count(f=>f.image_uris!=null)>=2;
            card_faces=null;
        }
    }
}
internal sealed class PrintingBook {
    internal sealed class Page<T> {
        public int total_cards {get;set;}
        public bool has_more {get;set;}
        public string next_page {get;set;}
        public List<T> data {get;set;}
    }
    readonly string folder;
    readonly Dictionary<string,List<ScryfallCard>> sets=new Dictionary<string,List<ScryfallCard>>(StringComparer.OrdinalIgnoreCase);
    static readonly object gate=new object();
    static DateTime nextRequest;
    internal PrintingBook(string directory){folder=directory;}
    static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=24000000};}
    string FileFor(string code){return Path.Combine(folder,"scryfall-"+code.ToUpperInvariant()+".json");}
    static void Validate(List<ScryfallCard> cards,int count,string code){
        if(cards==null||cards.Count==0||count!=cards.Count||cards.Any(c=>c==null||c.card_faces!=null&&c.card_faces.Any(f=>f==null)))
            throw new InvalidDataException("Incomplete Scryfall set.");
        foreach(var c in cards)c.Prepare();
        if(cards.Any(c=>!c.Valid(code))||
            cards.Select(c=>c.id).Distinct().Count()!=count)throw new InvalidDataException("Incomplete Scryfall set.");
    }
    internal List<ScryfallCard> Local(string code){lock(sets)return ReadLocalSet(code);}
    List<ScryfallCard> ReadLocalSet(string code){
        if(!SetDirectory.Valid(code))return null;
        List<ScryfallCard> list;
        if(!sets.TryGetValue(code,out list)){
            try{
                string path=FileFor(code);
                if(File.Exists(path)){
                    var page=Serializer().Deserialize<Page<ScryfallCard>>(File.ReadAllText(path));
                    if(!page.has_more){Validate(page.data,page.total_cards,code);list=page.data;}
                }
            }catch(Exception){list=null;}
            sets[code]=list;
        }
        return list;
    }
    internal void Use(string code,List<ScryfallCard> cards){lock(sets)sets[code]=cards;}
    internal static List<ScryfallCard> Fetch(string code,Func<string,string> read){
        if(!SetDirectory.Valid(code))throw new ArgumentException("Select a set.");
        string url="https://api.scryfall.com/cards/search?order=set&q=e%3A"+code.ToLowerInvariant()+"&unique=prints&include_extras=true&include_variations=true";
        var cards=Search<ScryfallCard>(url,read);
        Validate(cards,cards.Count,code);
        return cards;
    }
    internal static List<ScryfallCard> NamedPrintings(string title,Func<string,string> read,string number=null){
        if(title.Length==0&&number!=null)return Search<ScryfallCard>("https://api.scryfall.com/cards/search?unique=prints&include_extras=true&q="+Uri.EscapeDataString("lang:en cn:"+number),read).Where(p=>p.English&&p.Key==ManaPool.Key(p.set,number)).ToList();
        var named=Serializer().Deserialize<Dictionary<string,object>>(read(
            "https://api.scryfall.com/cards/named?fuzzy="+Uri.EscapeDataString(title.Trim())));
        object value;
        Guid identity;
        string query;
        if(named.TryGetValue("oracle_id",out value)&&Guid.TryParse(value as string,out identity))
            query="oracleid:"+identity.ToString("D");
        else if(named.TryGetValue("name",out value)&&value is string)
            query="!\""+((string)value).Replace("\"","\\\"")+"\"";
        else throw new InvalidDataException("Scryfall could not identify this card.");
        var prints=Search<ScryfallCard>("https://api.scryfall.com/cards/search?unique=prints&include_extras=true&include_variations=true&order=released&q="+Uri.EscapeDataString(query+" lang:en"),read);
        foreach(var print in prints){
            print.Prepare();
            if(!SetDirectory.Valid((print.set??"").ToUpperInvariant())||!print.Valid(print.set))throw new InvalidDataException("Incomplete Scryfall printing.");
        }
        return prints.Where(p=>p.English&&(number==null||p.Key==ManaPool.Key(p.set,number))).ToList();
    }
    internal static List<T> Search<T>(string url,Func<string,string> read){
        var all=new List<T>();var visited=new HashSet<string>();
        int count=0;
        while(true){
            Uri uri;
            if(!Uri.TryCreate(url,UriKind.Absolute,out uri)||uri.Scheme!="https"||uri.Host!="api.scryfall.com"||
                uri.AbsolutePath!="/cards/search"||!uri.IsDefaultPort||!visited.Add(url)||visited.Count>100)
                throw new InvalidDataException("Invalid Scryfall page.");
            var page=Serializer().Deserialize<Page<T>>(read(url));
            if(page==null||page.data==null||page.data.Count==0)throw new InvalidDataException("No Scryfall printings returned.");
            if(visited.Count==1)count=page.total_cards;
            all.AddRange(page.data);
            if(!page.has_more)break;
            url=page.next_page;
        }
        if(all.Count!=count)throw new InvalidDataException("Incomplete Scryfall search.");
        return all;
    }
    internal static string SharedRead(string url){
        lock(gate){
            if(nextRequest>DateTime.UtcNow.AddSeconds(1))throw new IOException("Scryfall is busy. Retry in two minutes.");
            return ReadPage(url);
        }
    }
    static string ReadPage(string url){
        int wait=(int)(nextRequest-DateTime.UtcNow).TotalMilliseconds;
        if(wait>0)Thread.Sleep(Math.Min(wait+1,1000));
        if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.UserAgent="Cardfolio/1.6 (Windows MTG collection)";req.Accept="application/json";
        req.Timeout=18000;req.ReadWriteTimeout=18000;req.AllowAutoRedirect=false;
        req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        nextRequest=DateTime.UtcNow.AddMilliseconds(600);
        try{
            using(var response=req.GetResponse())using(var reader=new StreamReader(response.GetResponseStream()))
                return reader.ReadToEnd();
        }catch(WebException e){
            using(var response=e.Response as HttpWebResponse){
                if(response!=null&&(int)response.StatusCode==429)nextRequest=DateTime.UtcNow.AddMinutes(2);
            }
            throw;
        }
    }
    internal List<ScryfallCard> Download(string code,Func<string,string> read=null){
        lock(gate){
            if(nextRequest>DateTime.UtcNow.AddSeconds(1))throw new IOException("Scryfall is busy. Retry in two minutes.");
            var cards=Fetch(code,read??ReadPage);
            Directory.CreateDirectory(folder);
            var path=FileFor(code);var tmp=path+".new";
            File.WriteAllText(tmp,Serializer().Serialize(new Page<ScryfallCard>{total_cards=cards.Count,data=cards}),new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            return cards;
        }
    }
    internal Card Check(Card c){
        if(c.Removed||c.AwaitingApproval||c.Verified||!string.IsNullOrEmpty(c.ArtReview))return c;
        if(c.Reference!=null&&c.Reference.Key==ManaPool.Key(c.Set,c.Number)&&c.Reference.name==c.Name){
            // A deliberate type/rarity edit must not be silently undone by a background check.
            var edited=c.Copy();edited.Reference=null;edited.MatchNeeded=true;edited.Review=true;
            return edited;
        }
        var code=(c.Set??"").Trim().ToUpperInvariant();
        var key=ManaPool.Key(code,c.Number);
        var rows=Local(code);if(rows!=null)rows=rows.Where(p=>p.English).ToList();
        bool uncertain=key==""||!SetDirectory.Valid(code)||rows!=null;
        if(rows!=null&&key!=""&&!c.Review){
            var matches=rows.Where(p=>p.Key==key).Take(2).ToList();
            if(matches.Count==1&&matches[0].Fits(c))return matches[0].Apply(c);
        }
        if(rows!=null&&key!=""){
            var exact=rows.Where(p=>p.Key==key).Take(2).ToArray();
            if(exact.Length==1&&c.Reference==null&&!c.MatchNeeded){
                int strength=new ScanEvidence(c).Score(exact[0]);
                if((strength>=2&&exact[0].Fits(c))||(strength>=5&&ScanEvidence.OneTitleError(c.Name,exact[0].name)))
                    return exact[0].Apply(c);
            }
        }
        if(c.Reference==null&&c.MatchNeeded==uncertain)return c;
        var changed=c.Copy();changed.Reference=null;changed.MatchNeeded=uncertain;
        return changed;
    }
}
