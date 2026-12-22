using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Automation;
using Btn=System.Windows.Controls.Button;

internal partial class MainApp {
    string letterTab, locationTab, sectionTab;
    bool selecting;
    readonly HashSet<Card> selectedCards=new HashSet<Card>();
    readonly List<Action> selectionMarks=new List<Action>();

    IEnumerable<Card> FilterLocations(IEnumerable<Card> source){
        var host=Find<ScrollViewer>("LocationHost");
        bool decks=section=="Decks";
        var tabs=Find<WrapPanel>("LocationTabs");
        tabs.Children.Clear();
        Find<WrapPanel>("BoxTabs").Children.Clear();
        Find<WrapPanel>("SectionTabs").Children.Clear();
        host.Visibility=Visible(decks||section=="Storage");
        if(host.Visibility!=Visibility.Visible)return source;
        var counts=source.Where(c=>Storage.IsDeck(c.Location)==decks)
            .GroupBy(c=>c.Location??"",StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g=>g.Key,g=>g.Sum(c=>c.Quantity),StringComparer.OrdinalIgnoreCase);
        int unassigned;counts.TryGetValue("",out unassigned);
        if(decks)AddLocationTab(null,"All decks",counts.Values.Sum()-unassigned);

        var places=cat.KnownLocations().Where(v=>Storage.IsDeck(v)==decks).ToList();
        if(!decks){
            var boxes=places.Select(Storage.BoxOf).Distinct().GroupBy(StorageGroup).ToList();
            var totals=counts.Where(p=>p.Key.Length>0).GroupBy(p=>Storage.BoxOf(p.Key))
                .ToDictionary(g=>g.Key,g=>g.Sum(p=>p.Value));
            AddLocationTab(null,"All storage",totals.Values.Sum(),letter:true);
            foreach(var group in boxes){
                AddLocationTab(group.Key,group.Key,group.Sum(box=>totals.ContainsKey(box)?totals[box]:0),letter:true);
                if(group.Key==letterTab)foreach(var box in group)
                    AddLocationTab(box,box,totals.ContainsKey(box)?totals[box]:0);
            }
            AddLocationTab("","Unassigned",unassigned,letter:true);
            if(letterTab!=null&&locationTab==null)
                return source.Where(c=>!string.IsNullOrEmpty(c.Location)&&!Storage.IsDeck(c.Location)&&StorageGroup(Storage.BoxOf(c.Location))==letterTab);
            if(!string.IsNullOrEmpty(locationTab)){
                var sections=places.Where(v=>Storage.BoxOf(v)==locationTab).ToList();
                if(sections.Any(v=>v!=locationTab)){
                    AddLocationTab(null,"All sections",counts.Where(p=>Storage.BoxOf(p.Key)==locationTab).Sum(p=>p.Value),true);
                    foreach(var address in sections){
                        int count;counts.TryGetValue(address,out count);
                        AddLocationTab(address,address==locationTab?"Box only":"Section "+address.Split('(')[1].TrimEnd(')'),count,true);
                    }
                }
                return source.Where(c=>Storage.BoxOf(c.Location)==locationTab&&(sectionTab==null||c.Location==sectionTab));
            }
        }else foreach(var place in places){
            int count;counts.TryGetValue(place,out count);
            AddLocationTab(place,decks?place.Substring(5):place,count);
        }
        if(locationTab!=null)return source.Where(c=>string.Equals(c.Location??"",locationTab,StringComparison.OrdinalIgnoreCase));
        return source.Where(c=>!string.IsNullOrEmpty(c.Location)&&Storage.IsDeck(c.Location)==decks);
    }
    static string StorageGroup(string box){return Storage.IsSlot(box)?box.Substring(0,1):box.Contains(" / ")?box.Substring(0,box.IndexOf(" / ",StringComparison.Ordinal)):"Other locations";}
    void AddLocationTab(string key,string caption,int count,bool subsection=false,bool letter=false){
        bool active=key==(letter?(locationTab==""?"":letterTab):subsection?sectionTab:locationTab);
        var row=new DockPanel();
        var number=Txt(count.ToString(),12,active?"#E4D8FF":"#ABADC0",true);
        number.Margin=new Thickness(9,0,0,0);Dock(row,number,System.Windows.Controls.Dock.Right);
        row.Children.Add(Txt(caption,13,active?"#E6D9FF":"#D5D4E4",true));
        var tab=new Btn{Content=row,Tag=key,MaxWidth=270,Padding=new Thickness(12,8,12,8),
            BorderThickness=new Thickness(0,0,0,2),BorderBrush=Ink(active?"#BEA5FF":"#31323F"),
            Background=Ink(active?"#332B48":"#1B2928"),Margin=new Thickness(0,0,6,6),
            ToolTip=caption+"  ·  "+count+(count==1?" copy":" copies")};
        AutomationProperties.SetName(tab,tab.ToolTip+(active?" selected":""));
        tab.Click+=delegate{if(letter){letterTab=key;locationTab=key==""?"":null;sectionTab=null;}else if(subsection)sectionTab=key;else{locationTab=key;sectionTab=null;}Filter();};
        Find<WrapPanel>(subsection?"SectionTabs":letter||section=="Decks"?"LocationTabs":"BoxTabs").Children.Add(tab);
    }
    void InitStorage(){
        Button("SelectCards").Click+=delegate{SetSelecting(!selecting);};
        Button("ClearSelection").Click+=delegate{selectedCards.Clear();UpdateSelection();};
        Button("SelectResults").Click+=delegate{selectedCards.UnionWith(matches);UpdateSelection();};
        Button("MoveCards").Click+=delegate{Try(()=>MoveSelected());};
        Button("DeleteSelected").Click+=delegate{Try(()=>DeleteRemoved(win,selectedCards));};
    }
    void SetSelecting(bool enabled){
        selecting=enabled;
        if(!selecting)selectedCards.Clear();
        UpdateSelection();
    }
    void UpdateSelection(){
        bool removed=section=="Removed";
        if(selectedCards.Count>0)selectedCards.IntersectWith(cat.Cards.Where(c=>c.Removed==removed));
        Button("SelectCards").ToolTip=removed?"Select removed entries for permanent deletion. You can also Ctrl-click a card.":
            "Select cards to move them to storage or a deck. You can also Ctrl-click a card.";
        Button("SelectCards").Content=selecting?"Cancel selection":"Select cards";
        Find<Border>("SelectionBar").Visibility=Visible(selecting);
        var count=selectedCards.Count;
        var hidden=count-matches.Count(c=>selectedCards.Contains(c));
        Label("SelectionCount").Text=count+" selected"+(hidden>0?"  ·  "+hidden+" outside filter":"");
        Label("SelectionCount").ToolTip="All selected cards stay selected across searches and pages.";
        Button("ClearSelection").IsEnabled=count>0;
        Button("MoveCards").Visibility=Visible(!removed);
        Button("MoveCards").IsEnabled=!removed&&count>0;
        Button("DeleteSelected").Visibility=Visible(removed);
        Button("DeleteSelected").IsEnabled=removed&&count>0;
        Button("SelectResults").IsEnabled=matches.Any(c=>!selectedCards.Contains(c));
        foreach(var update in selectionMarks)update();
    }
    void BindSelection(Btn tile,Grid preview,Card card){
        var check=Txt("✓",16,"#1B122B",true);check.HorizontalAlignment=HorizontalAlignment.Center;
        var badge=new Border{Child=check,Width=28,Height=28,CornerRadius=new CornerRadius(7),BorderThickness=new Thickness(2),
            Margin=new Thickness(7),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top};
        preview.Children.Add(badge);
        Action paint=()=>{
            bool chosen=selectedCards.Contains(card);
            badge.Visibility=Visible(selecting);check.Visibility=Visible(chosen);
            badge.Background=Ink(chosen?"#BFA6FF":"#DC171821");badge.BorderBrush=Ink(chosen?"#E6DCFF":"#CAC7E1");
            tile.BorderBrush=Ink(chosen?"#C6AEFF":"#374847");tile.Background=Ink(chosen?"#342A4E":"#202C2C");
            AutomationProperties.SetName(tile,card.Display+", "+Storage.Label(card.Location)+(Trading?", "+VisibleCopies(card)+" available":"")+(selecting?chosen?", selected":", unselected":""));
        };
        selectionMarks.Add(paint);paint();
        tile.Click+=delegate{
            if(selecting||(Keyboard.Modifiers&ModifierKeys.Control)!=0){
                selecting=true;
                if(!selectedCards.Add(card))selectedCards.Remove(card);
                UpdateSelection();
            }else{Try(()=>Edit(card));ScheduleComparison();}
        };
    }
}
