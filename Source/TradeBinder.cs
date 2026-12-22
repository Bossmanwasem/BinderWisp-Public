using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Controls;

public partial class Catalog {
    // Keep inventory references intact. Only the quantity displayed in the binder changes.
    internal Dictionary<Card,int> TradeCopies(bool includeLands){
        var extras=new Dictionary<Card,int>();
        var eligible=Live.Where(c=>c.Quantity>0&&!c.NeedsAttention&&!c.MatchNeeded&&(includeLands||!System.Text.RegularExpressions.Regex.IsMatch(c.Reference.type_line??c.Type??"", @"\bLand\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase)));
        foreach(var group in eligible.GroupBy(c=>c.Reference.id+"|"+(string.IsNullOrWhiteSpace(c.Finish)?"Nonfoil":c.Finish),
            StringComparer.OrdinalIgnoreCase)){
            // A deck already holds a copy. Otherwise favor a starred or foil copy,
            // then keep the earliest acquisition. Price updates never change the choice.
            var keep=group.OrderByDescending(c=>Storage.IsDeck(c.Location)).ThenByDescending(c=>c.Star)
                .ThenByDescending(c=>c.Finish=="Foil"||c.Finish=="Etched foil").ThenBy(c=>c.Added)
                .ThenBy(c=>c.Id,StringComparer.Ordinal).First();
            foreach(var c in group){
                if(Storage.IsDeck(c.Location))continue;
                int count=c.Quantity-(c==keep?1:0);
                if(count>0)extras[c]=count;
            }
        }
        return extras;
    }

    // A list suitable for sharing with friends, without private notes, paths or locations.
    internal static void ExportTrades(string path,IEnumerable<Card> cards,Dictionary<Card,int> available,ManaPool prices){
        using(var writer=new StreamWriter(path,false,new UTF8Encoding(true))){
            writer.WriteLine("Name,Set,Collector number,Finish,Condition,Available,Mana Pool unit USD,Mana Pool total USD,Set name");
            foreach(var c in cards){
                int count=available[c];
                var unit=prices.Cents(c);
                writer.WriteLine(string.Join(",",new[]{c.Name,c.Set,c.Number,c.Finish,c.Condition??"Near Mint",count.ToString(),
                    ManaPool.Csv(unit),ManaPool.Csv((long?)unit*count),c.Reference.set_name}.Select(Quote)));
            }
        }
    }
}

internal partial class MainApp {
    const string Binder="Trade Binder";
    Dictionary<Card,int> tradeCopies=new Dictionary<Card,int>();
    bool Trading {get{return section==Binder;}}
    int VisibleCopies(Card c){return Trading&&friendRows==null?tradeCopies[c]:c.Quantity;}
    void InitBinder(){
        Find<CheckBox>("TradeLands").Click+=delegate{Refresh();};
        Find<CheckBox>("TradeNames").Click+=delegate{Filter();search.Focus();};
    }
    void RefreshBinder(){
        bool includeLands=Find<CheckBox>("TradeLands").IsChecked==true;
        tradeCopies=cat.TradeCopies(includeLands);
        Nav(Binder,"\uE8AB",tradeCopies.Values.Sum());
        Find<Border>("TradeBar").Visibility=Visible(Trading);
        Label("TradeRule").Text="One kept per printing and finish";
        Button("Export").ToolTip=Trading?"Export available copies without locations, notes or file paths":"Export the filtered results";
        if(Trading)selectedCards.IntersectWith(tradeCopies.Keys);
    }
    IEnumerable<Card> SearchResults(IEnumerable<Card> cards,string query){
        bool namesOnly=Trading&&Find<CheckBox>("TradeNames").IsChecked==true;
        Label("Hint").Text=namesOnly?"Search trade cards by name…":"Search cards, rules, sets, notes…";
        search.ToolTip="Search gameplay tags with tag:cost-reducer or otag:cost-reducer.";
        if(string.IsNullOrWhiteSpace(query))return cards;
        string tagQuery=query.Trim();
        int prefix=tagQuery.StartsWith("otag:",StringComparison.OrdinalIgnoreCase)?5:tagQuery.StartsWith("tag:",StringComparison.OrdinalIgnoreCase)?4:0;
        if(friendRows!=null&&(!namesOnly||prefix>0))return cards.Where(c=>prefix>0?(friendRows[c].tags??new string[0]).Contains(tagQuery.Substring(prefix),StringComparer.OrdinalIgnoreCase):c.Matches(query,friendRows[c].set)|| (friendRows[c].tags??new string[0]).Any(t=>t.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0));
        if(prefix>0)return cards.Where(c=>oracleTags.Matches(c,tagQuery.Substring(prefix)));
        if(!namesOnly)return cards.Where(c=>SearchCard(c,query)||oracleTags.Matches(c,query));
        var words=SetInfo.Fold(query).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
        return cards.Where(c=>{
            var name=SetInfo.Fold(c.Name);
            return words.All(word=>name.Contains(word));
        });
    }
}
