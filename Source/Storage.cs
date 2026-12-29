using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

internal static class Storage {
    internal const int BoxesPerLetter=4;
    internal const int DrawerBoxes=24;
    internal static readonly Regex DrawerAddress=new Regex(@"\A([A-Z]) Box ([1-9]|1[0-9]|2[0-4])\z");
    internal static string DrawerBox(char letter,int number){return letter+" Box "+number;}
    internal static bool IsDrawerBox(string value){return DrawerAddress.IsMatch(value??"");}
    internal static bool LegacyBox(string value){return !IsDrawerBox(value)&&IsSlot(value)&&int.Parse(BoxOf(value).Substring(1))>BoxesPerLetter;}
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
    internal static bool IsSlot(string value){return IsDrawerBox(value)||slot.IsMatch(value??"");}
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
    static long Limit(string address){return IsDrawerBox(address)?150:address=="A1"?long.MaxValue:address.Contains("(")?150:750;}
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
        var drawer=DrawerAddress.Match(value);if(drawer.Success)return "0"+drawer.Groups[1].Value+"~"+drawer.Groups[2].Value.PadLeft(2,'0');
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
    internal void DeleteStorage(Func<string,bool> inScope,string keepBox,bool deck=false){
        Func<string,bool> affected=v=>!string.IsNullOrWhiteSpace(v)&&Storage.IsDeck(v)==deck&&inScope(v);
        var oldCards=Cards;var oldLocations=Locations;var oldBatches=BatchLocations;
        var places=KnownLocations().Where(v=>!affected(v)).ToList();
        if(!string.IsNullOrEmpty(keepBox)&&!places.Any(v=>Storage.BoxOf(v)==keepBox))places.Add(keepBox);
        var next=Cards.Select(c=>{
            if(!affected(c.Location))return c;
            var copy=c.Copy();copy.Location="";return copy;
        }).ToList();
        var batches=BatchLocations.Where(b=>!affected(b.Value)).ToDictionary(b=>b.Key,b=>b.Value);
        var previousCommanders=DeckCommanders;
        var previousGroups=DeckGroups;
        if(deck)DeckGroups=DeckGroups.Where(p=>!affected(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
        if(deck)DeckCommanders=previousCommanders.Where(pair=>!affected(pair.Key)).ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.OrdinalIgnoreCase);
        Cards=next;Locations=places;BatchLocations=batches;
        try{Save();}catch{DeckGroups=previousGroups;DeckCommanders=previousCommanders;Cards=oldCards;Locations=oldLocations;BatchLocations=oldBatches;throw;}
        if(InventorySaved!=null)InventorySaved();
    }
    internal static string TransferBox(char drawer,int first,int offset){
        int index=(drawer-'A')*Storage.DrawerBoxes+first-1+offset;
        if(drawer<'A'||drawer>'Z'||first<1||first>Storage.DrawerBoxes||index>=26*Storage.DrawerBoxes)return null;
        return Storage.DrawerBox((char)('A'+index/Storage.DrawerBoxes),1+index%Storage.DrawerBoxes);
    }
    internal int FirstTransferBox(){
        var occupied=new HashSet<string>(Live.Select(c=>c.Location).Concat(Locations).Where(Storage.IsDrawerBox));
        for(int i=0;i<=26*Storage.DrawerBoxes-5;i++)
            if(Enumerable.Range(0,5).All(n=>!occupied.Contains(TransferBox('A',1,i+n))))return i;
        return -1;
    }
    internal void TransferSections(string box,char drawer,int first){
        if(TransferBox(drawer,first,4)==null)throw new ArgumentException("The transfer extends past Z Box 24.");
        var map=Enumerable.Range(1,5).ToDictionary(n=>box+"("+n+")",n=>TransferBox(drawer,first,n-1));
        Func<string,string> route=v=>v!=null&&map.ContainsKey(Storage.Address(v))?map[Storage.Address(v)]:v;
        var old=Cards;var places=Locations;var batches=BatchLocations;
        var next=Cards.Select(c=>{var to=route(c.Location);if(to==c.Location)return c;var copy=c.Copy();copy.Location=to;return copy;}).ToList();
        Storage.CheckCapacity(old,next);
        var destinations=Locations.Select(route).Concat(map.Values).Distinct().ToList();
        var updated=batches.ToDictionary(p=>p.Key,p=>route(p.Value));
        Cards=next;Locations=destinations;BatchLocations=updated;
        try{Save();}catch{Cards=old;Locations=places;BatchLocations=batches;throw;}
        if(InventorySaved!=null)InventorySaved();
    }
    internal string StartBatch(string finish,string code,string location,string land="",string criteria="",bool webcam=false){
        var batch=(webcam?"Webcam ":"")+ScanBatch.Create(finish,code,land,criteria);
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
    static Card SplitMove(Card item,int count,string destination,out Card remainder){
        remainder=null;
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
                remainder=left;
            }
            moved.Quantity=count;moved.Location=destination;
            return moved;
    }
    internal void SwapCopies(string deck,IList<Card> outgoing,IList<Card> incoming){
        if(!Storage.IsDeck(deck)||outgoing.Count==0||outgoing.Count!=incoming.Count)
            throw new InvalidOperationException("Choose the same number of copies on each side.");
        var live=new HashSet<Card>(Live);
        var routes=new Dictionary<Card,List<string>>();
        for(int i=0;i<incoming.Count;i++){
            var a=outgoing[i];var b=incoming[i];
            if(!live.Contains(a)||!live.Contains(b)||!string.Equals(a.Location,deck,StringComparison.OrdinalIgnoreCase)||string.Equals(b.Location,deck,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Inventory changed. Reopen the swap and select the cards again.");
            if(!routes.ContainsKey(a))routes[a]=new List<string>();
            if(!routes.ContainsKey(b))routes[b]=new List<string>();
            routes[a].Add(b.Location??"");routes[b].Add(deck);
        }
        var next=new List<Card>();
        foreach(var card in Cards){
            List<string> stops;
            if(!routes.TryGetValue(card,out stops)){next.Add(card);continue;}
            if(stops.Count>card.Quantity)throw new InvalidOperationException("Selected more copies than available.");
            var remainder=card;
            foreach(var group in stops.GroupBy(v=>v)){
                Card left;next.Add(SplitMove(remainder,group.Count(),group.Key,out left));remainder=left;
            }
            if(remainder!=null)next.Add(remainder);
        }
        Store(next,false);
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
            Card left;var moved=SplitMove(item,count,destination,out left);
            if(left!=null)next.Add(left);
            next.Add(moved);
        }
        Store(next,false);
    }
}
