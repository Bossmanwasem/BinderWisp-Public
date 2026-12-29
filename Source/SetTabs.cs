using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Btn=System.Windows.Controls.Button;

internal partial class MainApp {
    static readonly string[] tabOrder={"All types","Commander",PauperType,"Creature","Artifact","Enchantment","Instant","Sorcery","Land","Planeswalker","Battle","Kindred","Token","Other"};
    static readonly Regex typeWords=new Regex(@"\b(Artifact|Battle|Creature|Enchantment|Instant|Land|Planeswalker|Sorcery|Kindred|Tribal|Token)\b",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
    internal static IEnumerable<string> CardTypes(string line){
        // Subtypes such as Land's "Island" must not create extra type matches.
        var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var face in (line??"").Split(new[]{" // "},StringSplitOptions.None)){
            var header=face.Split(new[]{"—","–"," - "},StringSplitOptions.None)[0];
            foreach(Match match in typeWords.Matches(header))
                found.Add(match.Value.Equals("Tribal",StringComparison.OrdinalIgnoreCase)?"Kindred":match.Value);
        }
        if(found.Count==0)found.Add("Other");
        return found;
    }
    bool HasType(Card card,string type){
        if(type=="All types")return true;
        if(type=="Commander")return commanders.Leads(card);
        if(type==PauperType)return PauperCandidate(card);
        return CardTypes(card.Type).Contains(type,StringComparer.OrdinalIgnoreCase);
    }
    bool SearchCard(Card c,string query){
        switch(query.Trim().ToLowerInvariant()){
            case "banned":case "is:banned":return commanders.Banned(c);
            case "game changer":case "is:gamechanger":return commanders.Changer(c);
            case "is:commander":return commanders.Leads(c);
            case "is:pdh":case "is:paupercommander":return PauperCandidate(c);
            default:return c.Matches(query,sets.NameOf(c.Set));
        }
    }
    void SizeSearch(){
        Find<Grid>("SearchHost").Width=Math.Max(205,Math.Floor(Find<WrapPanel>("Tools").ActualWidth)-319-(set==""?types.Width+10:0));
    }
    void UpdateSetTabs(IEnumerable<Card> scope,string selected){
        var host=Find<WrapPanel>("SetTabs");
        host.Visibility=Visible(set!="");types.Visibility=Visible(set=="");
        if(selected=="Commander")CheckRanks();
        bool pdh=selected==PauperType;
        types.Width=pdh?229:145;
        SizeSearch();
        var info=Find<DockPanel>("CommanderInfo");
        info.Visibility=Visible(selected=="Commander"||pdh);
        Find<CheckBox>("OtherPauper").Visibility=Visible(pdh);
        var refresh=Button("RefreshCommander");
        refresh.Visibility=Visible(!pdh||includeOtherPauper);
        refresh.ToolTip=pdh?"Update Pauper EDH commanders from Scryfall":"Update Commander eligibility, bans and Game Changers from Scryfall";
        if(pdh)Label("CommanderNote").Text=includeOtherPauper?
            "Uncommon creatures and verified Pauper EDH commanders   ·   "+pauper.AsOf.ToString("MMM d, yyyy"):
            "All uncommon creatures, including nonlegendary cards.";
        if(selected=="Commander")Label("CommanderNote").Text="Verified candidates include banned commanders and cards that require a partner.   ·   Scryfall "+commanders.AsOf.ToString("MMM d, yyyy");
        host.Children.Clear();
        if(set=="")return;
        var counts=tabOrder.ToDictionary(k=>k,k=>0,StringComparer.OrdinalIgnoreCase);
        foreach(var card in scope){
            counts["All types"]+=card.Quantity;
            if(commanders.Leads(card))counts["Commander"]+=card.Quantity;
            if(PauperCandidate(card))counts[PauperType]+=card.Quantity;
            foreach(string type in CardTypes(card.Type))counts[type]+=card.Quantity;
        }
        foreach(string type in tabOrder){
            bool active=type==selected;
            if(type=="Other"&&!active&&counts[type]==0)continue;
            var caption=type=="All types"?"All":type;
            var contents=new StackPanel{Orientation=Orientation.Horizontal};
            string foreground=active?"#E5D8FF":counts[type]==0?"#9A9BAC":"#D3D2E0";
            var name=Txt(caption,13,foreground,true);contents.Children.Add(name);
            var total=Txt(counts[type].ToString(),12,active?"#DFCBFF":"#ABADC0",true);
            total.Margin=new Thickness(6,0,0,0);contents.Children.Add(total);
            var tab=new Btn{Tag=type,Content=contents,BorderThickness=new Thickness(0,0,0,2),BorderBrush=Ink(active?"#BEA5FF":"#31323F"),
                Background=Ink(active?"#332B48":"#191A22"),Padding=new Thickness(9,8,9,8),Margin=new Thickness(0,0,5,6)};
            tab.ToolTip=caption+"   ·   "+counts[type]+(counts[type]==1?" copy":" copies");
            System.Windows.Automation.AutomationProperties.SetName(tab,tab.ToolTip+(active?" selected":""));
            tab.Click+=delegate{
                types.SelectedItem=type;
                if(tab.IsKeyboardFocusWithin){
                    var current=host.Children.OfType<Btn>().FirstOrDefault(b=>(string)b.Tag==type);
                    if(current!=null)current.Focus();
                }
            };
            host.Children.Add(tab);
        }
    }
    WrapPanel FormatTags(Card c,bool includeRole){
        var tags=new WrapPanel();
        if(includeRole&&commanders.Leads(c))tags.Children.Add(FormatTag("Commander","#322A49","#DDCBFF","Commander candidate. Some cards need a compatible partner."));
        if(includeRole&&(UncommonCreature(c)||pauper.Includes(c))){
            var tag=FormatTag("Pauper EDH","#1B403B","#ACF1DA","Pauper EDH commander candidate");
            tag.ToolTip=UncommonCreature(c)?"Uncommon creature · Pauper EDH candidate":"Pauper EDH commander · Scryfall "+pauper.AsOf.ToString("MMM d, yyyy");
            tags.Children.Add(tag);
        }
        if(commanders.Banned(c))tags.Children.Add(FormatTag("Banned","#662734","#FFE2E6","Banned in Commander"));
        if(commanders.Changer(c))tags.Children.Add(FormatTag("Game Changer","#583B17","#FFE197","Commander Game Changer"));
        return tags;
    }
    Border FormatTag(string label,string bg,string fg,string hint){
        return new Border{Child=Txt(label,12,fg,true),Background=Ink(bg),CornerRadius=new CornerRadius(5),Padding=new Thickness(8,3,8,4),
            Margin=new Thickness(0,0,5,0),ToolTip=hint+"  ·  Scryfall "+commanders.AsOf.ToString("MMM d, yyyy")};
    }
}
