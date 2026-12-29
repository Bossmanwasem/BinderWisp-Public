using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

public class ScanImage {
    public string Id="",File="",Source="",Text="";
    public int Page,Rotation;
    public DateTime Added;
    public ScanImage Snapshot(){
        return new ScanImage{Id=Id,File=File,Source=Source,Text=Text,Page=Page,Rotation=Rotation,Added=Added};
    }
}
public class Card : ScanImage {
    public string Condition="Near Mint";
    public string Name="",Set="",Number="",Rarity="",Type="",Notes="",Finish="",Location="";
    public int Quantity=1;
    public bool Review,Star,Removed;
    public ScryfallCard Reference;
    public bool MatchNeeded,AwaitingApproval;
    internal void RequireApproval(){AwaitingApproval=true;MatchNeeded=true;Review=true;}
    public string ArtReview;
    [ScriptIgnore]public bool Verified {get{return !AwaitingApproval&&Reference!=null&&Reference.Valid(Set)&&Reference.SameDetails(this);}}
    [ScriptIgnore]public bool NeedsAttention {get{return Review||!Verified;}}
    public List<ScanImage> ExtraScans=new List<ScanImage>();
    public Card Copy(){
        var copy=(Card)MemberwiseClone();
        copy.ExtraScans=ExtraScans.Select(s=>s.Snapshot()).ToList();
        return copy;
    }
    internal object PrintingKey(){
        if(Removed||AwaitingApproval||!string.IsNullOrEmpty(ArtReview))return null;
        var printing=ManaPool.Key(Set,Number);
        if(printing=="")return null;
        return new {printing,Finish,Condition,Location,Notes,Star};
    }
    [ScriptIgnore]public string Display {get{return Name==""?"Untitled scan":Name;}}
    [ScriptIgnore]public int OwnedCount {get{return Quantity;}}
    [ScriptIgnore]public string Printing {get{return (Set==""?"—":Set)+(Number==""?"":"   #"+Number);}}
    public bool Matches(string query,string setName=""){
        if(string.IsNullOrWhiteSpace(query))return true;
        var value=string.Join(" ",Name,Type,Set,setName,Number,Rarity,Text,Location,Notes,Finish,Source).Replace("’","'");
        if(ExtraScans.Count>0)value+=" "+string.Join(" ",ExtraScans.Select(s=>s.Source+" "+s.Text)).Replace("’","'");
        if(Verified)value+=" "+string.Join(" ",Reference.set_name,Reference.oracle_text,Reference.mana_cost,Reference.artist,Reference.collector_number).Replace("’","'");
        return Regex.Split(query.Trim().Replace("’","'"),@"\s+").All(word=>{
            if(word.StartsWith("#"))return Number!=""&&ManaPool.Key("N",word)==ManaPool.Key("N",Number);
            if(value.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0)return true;
            string token=Catalog.Fold(word);
            return token.Length>1&&Catalog.Fold(Name).Contains(token);
        });
    }
}
public partial class Catalog {
    internal PrintingBook Book;
    public List<Card> Cards=new List<Card>();
    public List<string> Imported=new List<string>();
    public bool Auto=true;
    public Dictionary<string,string> Watched=new Dictionary<string,string>();
    [ScriptIgnore]public string Root;
    [ScriptIgnore]public string Inbox {get{return Path.Combine(Root,"Scanned Cards");}}
    [ScriptIgnore]public string Data {get{return Path.Combine(Root,"Collection");}}
    internal string ScryfallFolder {get{return Path.Combine(Data,"Scryfall");}}
    internal void PrepareScryfall(){
        Directory.CreateDirectory(ScryfallFolder);
        // Older installs kept the offline lists alongside catalog.json.
        foreach(string path in Directory.EnumerateFiles(Data)){
            var name=Path.GetFileName(path);
            if(!Regex.IsMatch(name,@"\A(?:scryfall-sets\.tsv|scryfall-[A-Z0-9]{2,12}\.json|commander-status\.json)\z",
                RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))continue;
            var target=Path.Combine(ScryfallFolder,name);
            try{
                if(!File.Exists(target)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)
                    File.Move(path,target);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    [ScriptIgnore]public string Db {get{return Path.Combine(Data,"catalog.json");}}
    [ScriptIgnore]public IEnumerable<Card> Live {get{return Cards.Where(c=>!c.Removed);}}
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=int.MaxValue};}
    public static Catalog Load(string root){
        var db=Path.Combine(root,"Collection","catalog.json");
        var cat=File.Exists(db)?Json().Deserialize<Catalog>(File.ReadAllText(db)):new Catalog();
        cat.Root=root;
        foreach(var c in cat.Cards)c.Location=Storage.Address(c.Location);
        cat.Locations=cat.Locations.Select(Storage.Address).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach(var key in cat.BatchLocations.Keys.ToList())cat.BatchLocations[key]=Storage.Address(cat.BatchLocations[key]);
        Directory.CreateDirectory(cat.Inbox);Directory.CreateDirectory(Path.Combine(cat.Data,"Images"));
        return cat;
    }
    internal event Action Saved;
    public void Save(){
        var tmp=Db+".new";
        File.WriteAllText(tmp,Json().Serialize(this),new UTF8Encoding(false));
        if(File.Exists(Db))File.Replace(tmp,Db,Db+".bak");else File.Move(tmp,Db);
        if(Saved!=null)Saved();
    }
    public string ImageOf(ScanImage c){return Path.Combine(Data,"Images",Path.GetFileName(c.File));}
    public static string Hash(byte[] b){
        using(var h=SHA256.Create()){return BitConverter.ToString(h.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
    public static bool Supported(string file){return Regex.IsMatch(file,@"\.(pdf|png|jpg|jpeg|bmp|tif|tiff)$",RegexOptions.IgnoreCase);}
    ArtIndex art;
    internal ArtIndex Artwork {get{lock(this){return art??(art=new ArtIndex(ScryfallFolder));}}}
    internal List<ArtIndex.Hit> VisualMatches(byte[] bytes,Card c,string setHint,string land=null){
        Artwork.Prepare(this);
        var hits=Artwork.Search(bytes,c,setHint,null,land);
        if(!LocalRecognition.Ready)return hits;
        var priority=ScanBatch.Priority(c.Source);
        var known=Artwork.KnownPrints().Concat(Live.Where(x=>x.Verified).Select(x=>x.Reference))
            .Where(p=>p!=null && p.English&&ScanBatch.Allows(p,land)).GroupBy(p=>p.id).ToDictionary(g=>g.Key,g=>g.First());
        var ranked=LocalRecognition.Run(ScryfallFolder,bytes,c.Rotation,null,known.Values,known.Keys.ToArray());
        var rank=ranked.Select((id,i)=>new {id,i}).ToDictionary(x=>x.id,x=>x.i);
        hits=hits.OrderByDescending(h=>h.Number&&h.Set).ThenByDescending(h=>h.Set)
            .ThenByDescending(h=>h.Number).ThenByDescending(h=>h.Language).ThenByDescending(h=>h.Year)
            .ThenByDescending(h=>h.Rules).ThenBy(h=>rank.ContainsKey(h.Print.id)?rank[h.Print.id]:int.MaxValue).ToList();
        foreach(string id in ranked.Where(known.ContainsKey).OrderByDescending(id=>priority(known[id]))){
            ScryfallCard print;
            if(!known.TryGetValue(id,out print)||!ScanBatch.Allows(print,land)||hits.Any(h=>h.Print.id==id))continue;
            hits.Add(new ArtIndex.Hit{Print=print,Distance=100,LocalAI=true});
        }
        return hits;
    }
    internal Card IdentifyArtwork(byte[] bytes,Card scan,string batchSet,string land=null,bool autoRotate=true){

        var code=string.IsNullOrEmpty(batchSet)?scan.Set:batchSet;
        if(scan.Reference==null&&Book!=null&&SetDirectory.Valid(code??"")&&!string.IsNullOrWhiteSpace(scan.Number)){
            var rows=Book.Local(code);
            if(rows!=null){
                var exact=rows.Where(p=>p.English&&ScanBatch.Allows(p,land)&&p.Key==ManaPool.Key(code,scan.Number)&&p.Fits(scan)).Take(2).ToList();
                if(exact.Count==1)return exact[0].Apply(scan);
            }
        }
        var hits=VisualMatches(bytes,scan,batchSet,land);
        if(!string.IsNullOrEmpty(land)&&autoRotate&&!scan.Verified){
            var flipped=scan.Copy();flipped.Rotation=(scan.Rotation+180)%360;
            var opposite=VisualMatches(bytes,flipped,batchSet,land);
            if(opposite.Count>0&&(hits.Count==0||opposite.Min(h=>h.Distance)+3<hits.Min(h=>h.Distance))){
                var reread=Reader.Read(bytes,flipped.Rotation,Book,batchSet,land,scan.Source);
                return IdentifyArtwork(bytes,reread,batchSet,land,false);
            }
        }
        if(hits.Count==0){
            if(!string.IsNullOrEmpty(land)&&!scan.Verified){scan.MatchNeeded=scan.Review=true;scan.ArtReview="Basic land batch. Confirm the printing.";if(string.IsNullOrWhiteSpace(scan.Name)&&land!="Any"&&!land.Contains("+"))scan.Name=land;}
            return scan;
        }
        var best=hits[0];
        var named=hits.Where(h=>h.Number&&h.Print.English&&h.Print.Fits(scan)&&
            (string.IsNullOrEmpty(code)||string.Equals(code,h.Print.set,StringComparison.OrdinalIgnoreCase))).GroupBy(h=>h.Print.id).ToList();
        if(scan.Reference==null&&named.Count==1)return named[0].First().Print.Apply(scan);
        if(hits.Count(h=>h.Number&&h.Set&&h.Language)==1&&best.Number&&best.Set&&best.Language&&
            (string.IsNullOrEmpty(batchSet)||string.Equals(scan.Set,batchSet,StringComparison.OrdinalIgnoreCase))&&
            (!scan.Verified||scan.Reference.id==best.Print.id))return best.Print.Apply(scan);
        scan.Reference=null;scan.MatchNeeded=scan.Review=true;scan.ArtReview=ArtIndex.Explain(hits,scan);
        return scan;
    }
    internal event Action InventorySaved;
    public bool ReviewEveryScan;
    internal Card ReviewScan(Card scan){
        if(Book!=null)scan=Book.Check(scan);
        if(ScanBatch.IsWebcam(scan.Source)||ReviewEveryScan||scan.NeedsAttention||scan.MatchNeeded||!string.IsNullOrEmpty(scan.ArtReview))scan.RequireApproval();
        return scan;
    }
    public List<Card> Import(string path,Action<string> status){
        var data=File.ReadAllBytes(path);
        var key=Hash(data);
        if(Imported.Contains(key))return new List<Card>();
        string batchFinish=ScanBatch.Finish(path);
        string batchSet=ScanBatch.SetCode(path);
        string location;
        BatchLocations.TryGetValue(ScanBatch.BatchId(path),out location);
        var add=new List<Card>();
        int n=0;
        foreach(var bytes in Reader.Pages(data,Path.GetExtension(path).ToLowerInvariant()==".pdf")){
            n++;status("Reading "+Path.GetFileName(path)+"   /   Page "+n);
            Card c;
            try{c=Reader.Read(bytes,null,Book,batchSet,ScanBatch.Land(path),path);}
            catch(Exception e){c=new Card{Review=true,Text="OCR unavailable. "+e.Message};}
            if(Book!=null)try{c=IdentifyArtwork(bytes,c,batchSet,ScanBatch.Land(path));}catch(IOException){status("Artwork index unavailable. Using scan text.");}
            c.Id=key+"-"+n;c.Source=Path.GetFileName(path);c.Page=n;c.Added=DateTime.UtcNow;
            if(batchFinish!="")c.Finish=batchFinish;
            if(location!=null)c.Location=location;
            if(batchSet!=""){c.Set=batchSet;c.Review=c.ArtReview!=null||Reader.NeedsReview(c);}
            string ext=bytes[0]==255?".jpg":bytes[0]==137?".png":".bmp";
            c.File=c.Id+ext;
            var dest=ImageOf(c);
            if(!File.Exists(dest)&&!(bytes==data&&ScanSharing.TryNew(this,path,dest))){
                File.WriteAllBytes(dest+".new",bytes);File.Move(dest+".new",dest);
            }
            add.Add(c);
        }
        if(add.Count==0)throw new Exception("No pages were found.");
        return add;
    }
    // Build a replacement list without mutating live entries. A failed save can
    // restore the original list and an open editor cannot overwrite a new scan.
    int Store(IEnumerable<Card> input,bool onlyIfMerged){
        var next=new List<Card>();
        var targets=new Dictionary<object,List<int>>();
        int merged=0;bool changed=false;
        foreach(var original in input){
            var card=Book==null?original:Book.Check(original);
            if(Book!=null&&!ScanBatch.IsWebcam(original.Source)&&!ReviewEveryScan&&!original.Removed&&original.AwaitingApproval&&original.Reference==null&&!string.IsNullOrEmpty(original.ArtReview)&&!string.IsNullOrWhiteSpace(original.Number)){
                var rows=Book.Local(original.Set??"");
                if(rows!=null){
                    var matches=rows.Where(p=>p.English&&p.Key==ManaPool.Key(original.Set,original.Number)&&p.Fits(original)).Take(2).ToList();
                    if(matches.Count==1)card=matches[0].Approve(original);
                }
            }
            if(card!=original)changed=true;
            var key=card.PrintingKey();
            if(key!=null){
                List<int> indices;
                if(!targets.TryGetValue(key,out indices))targets[key]=indices=new List<int>();
                bool matched=false;
                foreach(int index in indices){
                    string title=AutomaticTitle(next[index],card);
                    if(title==null)continue;
                    var combined=Combine(next[index],card);
                    combined.Name=title;
                    next[index]=combined;
                    merged++;matched=true;break;
                }
                if(matched)continue;
                indices.Add(next.Count);
            }
            next.Add(card);
        }
        if(onlyIfMerged&&merged==0&&!changed)return 0;
        Storage.CheckCapacity(Cards,next);
        var old=Cards;var oldLocations=Locations;
        Locations=KnownLocations().Concat(next.Select(c=>c.Location)).Where(v=>!string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Cards=next;
        try{Save();}catch{Cards=old;Locations=oldLocations;throw;}
        if(InventorySaved!=null)InventorySaved();
        return merged;
    }
    public int Consolidate(){return Store(Cards,true);}
    public int Commit(List<Card> add,string stamp=null){
        if(add.Count==0)return 0;
        var key=add[0].Id.Split('-')[0];
        if(Imported.Contains(key))return 0;
        string source=add[0].Source,previous;
        bool tracked=Watched.TryGetValue(source,out previous);
        Imported.Add(key);
        if(stamp!=null)Watched[source]=stamp;
        try{return Store(Cards.Concat(add),false);}
        catch{
            if(stamp!=null){if(tracked)Watched[source]=previous;else Watched.Remove(source);}
            Imported.Remove(key);throw;
        }
    }
    public void Replace(Card old,Card updated){
        int i=Cards.IndexOf(old);if(i<0)throw new Exception("Card was changed. Reopen it to edit.");
        Store(Cards.Select((c,index)=>index==i?updated:c),false);
    }
    static string Quote(string s){
        if(Regex.IsMatch(s,@"^\s*[-+=@]"))s="'"+s;
        return "\""+s.Replace("\"","\"\"")+"\"";
    }
    internal void Export(string path,IEnumerable<Card> cards,ManaPool prices=null){
        prices=prices??new ManaPool();
        using(var writer=new StreamWriter(path,false,new UTF8Encoding(true))){
            writer.WriteLine("Name,Set,Collector number,Type,Rarity,Finish,Quantity,Location,Notes,Favorite,Review,Source,Page,Scan,Price condition,Priced finish,Mana Pool unit USD,Mana Pool total USD,Price date UTC,Scryfall verified,Scryfall ID,Set name");
            foreach(var c in cards){
                var unit=prices.Cents(c);
                writer.WriteLine(string.Join(",",new[]{c.Name,c.Set,c.Number,c.Type,c.Rarity,c.Finish,c.Quantity.ToString(),c.Location,c.Notes,c.Star.ToString(),c.NeedsAttention.ToString(),c.Source,c.Page.ToString(),ImageOf(c),c.Condition??"Near Mint",string.IsNullOrEmpty(c.Finish)?"Nonfoil":c.Finish,ManaPool.Csv(unit),ManaPool.Csv((long?)unit*c.Quantity),unit.HasValue?prices.AsOf.ToString("u"):"",c.Verified.ToString(),c.Verified?c.Reference.id:"",c.Verified?c.Reference.set_name:""}.Select(Quote)));
            }
        }
    }
}


