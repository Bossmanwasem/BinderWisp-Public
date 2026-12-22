using System;
using System.Collections.Generic;
using System.Linq;

public partial class Catalog {
    public List<string> SeparatePairs=new List<string>();
    internal ManaPool Titles;
    internal string ListedName(Card card){
        var row=Titles==null?null:Titles.Lookup(card);
        return row==null?"":row.Name??"";
    }
    internal static string Fold(string text){
        return new string((text??"").Where(c=>!char.IsPunctuation(c)&&!char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
    }
    // An OCR character in the precise position of a printed comma can look
    // like an extra letter. Never allow changes to the letters of the reference.
    internal static bool MisreadPunctuation(string text,string reference){
        string a=new string(text.Where(c=>!char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        string b=new string(reference.Where(c=>!char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        if(a.Length!=b.Length)return false;
        int errors=0;
        for(int i=0;i<a.Length;i++){
            if(a[i]==b[i])continue;
            if(!char.IsPunctuation(b[i])||++errors>1)return false;
        }
        return errors==1;
    }
    static string PairId(string a,string b){
        return string.CompareOrdinal(a,b)<0?a+"|"+b:b+"|"+a;
    }
    static IEnumerable<string> ScanIds(Card c){
        yield return c.Id;
        foreach(var scan in c.ExtraScans)yield return scan.Id;
    }
    bool Separate(Card a,Card b){
        if(SeparatePairs.Count==0)return false;
        return ScanIds(a).Any(x=>ScanIds(b).Any(y=>SeparatePairs.Contains(PairId(x,y))));
    }
    // Called only inside a group with the same printing, finish and user fields.
    string AutomaticTitle(Card a,Card b){
        if(a.MatchNeeded||b.MatchNeeded||a.Verified!=b.Verified||(a.Verified&&a.Reference.id!=b.Reference.id))return null;
        if(a.Review||b.Review||Separate(a,b))return null;
        string type=Fold(a.Type),rarity=Fold(a.Rarity);
        if(type==""||rarity==""||type!=Fold(b.Type)||rarity!=Fold(b.Rarity))return null;
        string x=Fold(a.Name),y=Fold(b.Name);
        if(x==""||y=="")return null;
        if(a.Name==b.Name)return a.Name;
        var official=ListedName(a);
        string expected=Fold(official);
        if(x==y){
            if(x==expected)return official;
            return b.Name.Count(char.IsPunctuation)>a.Name.Count(char.IsPunctuation)?b.Name:a.Name;
        }
        if((x==expected&&MisreadPunctuation(b.Name,official))||
           (y==expected&&MisreadPunctuation(a.Name,official)))return official;
        return null;
    }
    // A manually counted copy can share a scan. Preserve distinct scan IDs even
    // when they use the same file or come from a multipage document.
    static string ImageId(ScanImage scan){return scan.Id.Split('~')[0];}
    static Card Combine(Card keep,Card other){
        var result=keep.Copy();
        result.Quantity=checked(result.Quantity+other.Quantity);
        var images=new HashSet<string>(result.ExtraScans.Select(ImageId)){ImageId(result)};
        foreach(var scan in new[]{other.Snapshot()}.Concat(other.ExtraScans))
            if(!string.IsNullOrEmpty(scan.File)&&images.Add(ImageId(scan)))result.ExtraScans.Add(scan);
        return result;
    }
    internal IEnumerable<Tuple<Card,Card>> Comparisons(){
        foreach(var group in Live.GroupBy(c=>c.PrintingKey())){
            if(group.Key==null)continue;
            var entries=group.ToList();
            for(int i=0;i<entries.Count;i++)for(int j=i+1;j<entries.Count;j++){
                var a=entries[i];var b=entries[j];
                if(!a.MatchNeeded&&!b.MatchNeeded&&!Separate(a,b)&&(!a.Verified||!b.Verified||a.Reference.id==b.Reference.id))yield return Tuple.Create(a,b);
            }
        }
    }
    internal void Decide(Card a,Card b,Card keep){
        if(a==b||!Cards.Contains(a)||!Cards.Contains(b)||a.PrintingKey()==null||
            !a.PrintingKey().Equals(b.PrintingKey())||Separate(a,b))
            throw new InvalidOperationException("These entries have changed. Compare them again.");
        if(keep==null){
            string pair=PairId(a.Id,b.Id);
            SeparatePairs.Add(pair);
            try{Save();}catch{SeparatePairs.Remove(pair);throw;}
            return;
        }
        if(keep!=a&&keep!=b)throw new ArgumentException("Choose one of the two cards.");
        var combined=Combine(keep,keep==a?b:a);
        Store(Cards.Where(c=>c!=b).Select(c=>c==a?combined:c),false);
    }
}
