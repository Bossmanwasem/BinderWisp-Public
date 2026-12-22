using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

internal static class Storage {
    internal const int BoxesPerLetter=4;
    internal static bool LegacyBox(string value){return IsSlot(value)&&int.Parse(BoxOf(value).Substring(1))>BoxesPerLetter;}
    static readonly Regex slot=new Regex(@"\A([A-Z])-?(10|[1-9])(?:\(([1-5])\))?\z",RegexOptions.CultureInvariant);
    internal static bool IsDeck(string value){
        return !string.IsNullOrWhiteSpace(value)&&value.StartsWith("Deck-",StringComparison.OrdinalIgnoreCase)&&value.Substring(5).Trim()!="";
    }
    internal static string Deck(string name){
        name=(name??"").Trim();
        if(name.StartsWith("Deck-",StringComparison.OrdinalIgnoreCase))name=name.Substring(5).Trim();
        if(name==""||name.Length>80||name.Any(char.IsControl))return null;
        return "Deck-"+name;
    }
    internal static bool IsSlot(string value){return slot.IsMatch(value??"");}
    internal static string Address(string value){
        if(!IsSlot(value))return value;
        var address=value.Replace("-","");
        return address=="A1(1)"?"A1":address;
    }
    internal static string BoxOf(string value){return IsSlot(value)?Address(value).Split('(')[0]:value;}
    static Dictionary<string,long> Counts(IEnumerable<Card> cards){
        var totals=new Dictionary<string,long>();
        foreach(var c in cards.Where(c=>!c.Removed&&IsSlot(c.Location))){
            foreach(var key in new[]{BoxOf(c.Location),Address(c.Location)}.Distinct()){
                long n;totals.TryGetValue(key,out n);totals[key]=n+c.Quantity;
            }
        }
        return totals;
    }
    static long Limit(string address){return address=="A1"?long.MaxValue:address.Contains("(")?150:750;}
    internal static Func<string,bool> AvailableDestinations(IEnumerable<Card> cards){
        var counts=Counts(cards);
        return value=>{
            if(!IsSlot(value))return true;
            string address=Address(value),box=BoxOf(address);
            long used;
            return (!counts.TryGetValue(box,out used)||used<Limit(box))&&
                   (!counts.TryGetValue(address,out used)||used<Limit(address));
        };
    }
    internal static void CheckCapacity(IEnumerable<Card> before,IEnumerable<Card> after){
        var prior=Counts(before);
        foreach(var pair in Counts(after)){
            if(pair.Key=="A1")continue;
            long limit=Limit(pair.Key);
            long previous;prior.TryGetValue(pair.Key,out previous);
            if(pair.Value>limit&&pair.Value>previous)
                throw new InvalidOperationException(pair.Key+" holds up to "+limit+" cards. This change would put "+pair.Value+" there.");
        }
    }
    internal static string SortKey(string value){
        var m=slot.Match(value);
        if(m.Success)return "0"+m.Groups[1].Value+m.Groups[2].Value.PadLeft(2,'0')+m.Groups[3].Value;
        return (IsDeck(value)?"2":"1")+value;
    }
    internal static string Label(string value){return string.IsNullOrEmpty(value)?"Unassigned":value;}
    internal static IEnumerable<string> Options(IEnumerable<string> saved){
        return saved.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(SortKey,StringComparer.OrdinalIgnoreCase);
    }
    internal static string NextDrawer(IEnumerable<string> saved){
        var used=new HashSet<string>(saved.Where(IsSlot).Select(s=>s.Split('(')[0].Replace("-","")));
        for(char letter='A';letter<='Z';letter++)for(int i=1;i<=BoxesPerLetter;i++){
            var drawer=letter.ToString()+i;
            if(!used.Contains(drawer))return drawer;
        }
        return "A1";
    }
}

public partial class Catalog {
    public List<string> Locations=new List<string>();
    public Dictionary<string,string> BatchLocations=new Dictionary<string,string>();

    internal IEnumerable<string> KnownLocations(){
        return Locations.Concat(Cards.Select(c=>c.Location)).Where(v=>!string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(Storage.SortKey,StringComparer.OrdinalIgnoreCase);
    }
    internal string StartBatch(string finish,string code,string location,string land=""){
        var batch=ScanBatch.Create(finish,code,land);
        if(!string.IsNullOrEmpty(location)){
            // Keep user-entered deck names out of filenames and scanner arguments.
            var previous=BatchLocations;
            var saved=Locations;
            BatchLocations=new Dictionary<string,string>(previous){{batch,location}};
            Locations=KnownLocations().Concat(new[]{location}).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            try{Save();}catch{Locations=saved;BatchLocations=previous;throw;}
        }
        return batch;
    }
    internal void MoveCopies(IDictionary<Card,int> requested,string destination){
        if(destination==null||requested.Count==0)throw new ArgumentException("Select cards and a destination.");
        var live=new HashSet<Card>(Live);
        if(requested.Any(p=>!live.Contains(p.Key)||p.Value<1||p.Value>p.Key.Quantity))
            throw new InvalidOperationException("The selection changed. Check the cards and quantities again.");
        var next=new List<Card>();
        foreach(var item in Cards){
            int count;
            if(!requested.TryGetValue(item,out count)||item.Location==destination){next.Add(item);continue;}
            var moved=item.Copy();
            if(count<item.Quantity){
                var left=item.Copy();
                left.Quantity-=count;
                // Keep the primary scan with the original entry. Transfer distinct scans
                // first, sharing an image only when the quantity was increased by hand.
                int start=Math.Max(0,left.ExtraScans.Count-count);
                var scans=left.ExtraScans.Skip(start).ToList();
                left.ExtraScans.RemoveRange(start,scans.Count);
                moved.ExtraScans=scans.Skip(1).ToList();
                if(scans.Count>0){
                    var first=scans[0];
                    moved.Id=first.Id;moved.File=first.File;moved.Source=first.Source;
                    moved.Text=first.Text;moved.Page=first.Page;moved.Rotation=first.Rotation;moved.Added=first.Added;
                }else moved.Id=ImageId(item)+"~"+Guid.NewGuid().ToString("N");
                next.Add(left);
            }
            moved.Quantity=count;moved.Location=destination;
            next.Add(moved);
        }
        Store(next,false);
    }
}
