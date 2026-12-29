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
        if(decks){
            host.Visibility=Visible(!DeckLibrary);
            if(!DeckLibrary){
                var back=new Btn{Content="All decks"};
                back.Click+=delegate{Navigate("Decks","");};tabs.Children.Add(back);
            }
        }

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
        }
        if(decks&&friendRows==null&&Storage.IsDeck(locationTab)){
            var selectedDeck=locationTab;
            DeckBoardTools(tabs,selectedDeck);
            var swap=new Btn{Content="Swap cards",ToolTip="Exchange cards between this deck and inventory"};
            swap.Click+=delegate{ShowDeckSwap(selectedDeck);};tabs.Children.Add(swap);
            var export=new Btn{Content="Import into Archidekt...",ToolTip="Copy the full deck with exact printings and quantities"};
            export.Click+=delegate{ArchidektDeckImport(selectedDeck);};tabs.Children.Add(export);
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
        AttachLocationMenu(tab,key,subsection,letter);
        tab.Click+=delegate{if(letter){letterTab=key;locationTab=key==""?"":null;sectionTab=null;}else if(subsection)sectionTab=key;else{locationTab=key;sectionTab=null;}Filter();};
        Find<WrapPanel>(subsection?"SectionTabs":letter||section=="Decks"?"LocationTabs":"BoxTabs").Children.Add(tab);
    }
    void AttachLocationMenu(Btn tab,string key,bool subsection,bool letter){
        bool deck=section=="Decks"&&Storage.IsDeck(key);
        if((section=="Storage"||deck)&&friendRows==null&&!string.IsNullOrEmpty(key)&&
            !(letter&&key=="Other locations")&&!(subsection&&key==Storage.BoxOf(key))){
            string label=deck?key.Substring(5):key;
            string kind=deck?"deck":letter?"folder":subsection?"section":Storage.IsSlot(key)?"box":"location";
            var item=new MenuItem{Header="Delete "+kind+" "+label+"..."};
            tab.ContextMenu=new ContextMenu();tab.ContextMenu.Items.Add(item);
            if(!deck&&!letter&&!subsection&&Storage.IsSlot(key)&&!Storage.IsDrawerBox(key)&&cat.KnownLocations().Any(v=>Storage.BoxOf(v)==key&&v.Contains("("))){
                var transfer=new MenuItem{Header="Transfer sections to drawer boxes..."};tab.ContextMenu.Items.Insert(0,transfer);
                transfer.Click+=delegate{Try(()=>{
                    if(scanning||busy||jobs.Count>0){Status("Finish scanning and recognition before transferring sections.");return;}
                    var dialog=Popup("Transfer "+key+" sections",480,390);
                    var panel=new StackPanel{Margin=new Thickness(18)};dialog.Content=panel;
                    int suggested=Math.Max(0,cat.FirstTransferBox());
                    var drawer=new ComboBox{ItemsSource=Enumerable.Range(65,26).Select(l=>((char)l).ToString()).ToArray(),SelectedItem=((char)(65+suggested/Storage.DrawerBoxes)).ToString()};
                    var number=new ComboBox{ItemsSource=Enumerable.Range(1,Storage.DrawerBoxes).ToArray(),SelectedItem=1+suggested%Storage.DrawerBoxes};
                    panel.Children.Add(Field("Destination drawer",drawer));panel.Children.Add(Field("First box",number));
                    var preview=Txt("",14);panel.Children.Add(preview);
                    Action update=()=>preview.Text=string.Join("\n",Enumerable.Range(1,5).Select(n=>{
                        var src=key+"("+n+")";var dest=Catalog.TransferBox(drawer.SelectedItem.ToString()[0],(int)number.SelectedItem,n-1)??"Past Z Box 24";
                        return src+"  →  "+dest+"    ("+cat.Live.Where(c=>Storage.Address(c.Location)==src).Sum(c=>c.Quantity)+" copies)";
                    }));
                    drawer.SelectionChanged+=delegate{update();};number.SelectionChanged+=delegate{update();};update();
                    var apply=new Btn{Content="Transfer these sections"};panel.Children.Add(apply);
                    apply.Click+=delegate{Try(()=>{cat.TransferSections(key,drawer.SelectedItem.ToString()[0],(int)number.SelectedItem);dialog.DialogResult=true;});};
                    if(dialog.ShowDialog()==true){letterTab=drawer.SelectedItem.ToString();locationTab=sectionTab=null;Refresh();}
                });};
            }
            if(deck){var rename=new MenuItem{Header="Rename deck"};rename.Click+=delegate{Try(()=>RenameDeck(key));};tab.ContextMenu.Items.Insert(0,rename);}
            item.Click+=delegate{Try(()=>{
                if(scanning||busy){Status("Finish the current scan or import before deleting storage.");return;}
                Func<string,bool> scope=v=>string.Equals(letter?StorageGroup(Storage.BoxOf(v)):subsection?v:Storage.BoxOf(v),key,StringComparison.OrdinalIgnoreCase);
                int copies=cat.Live.Where(c=>!string.IsNullOrWhiteSpace(c.Location)&&Storage.IsDeck(c.Location)==deck&&scope(c.Location)).Sum(c=>c.Quantity);
                string prompt="Delete "+kind+" "+label+(letter?" and all storage inside it":!subsection&&Storage.IsSlot(key)?" and its sections":"")+"?\n\n"+copies+
                    (copies==1?" collection copy will":" collection copies will")+" move to Unassigned. You can give them a new location later.";
                if(MessageBox.Show(win,prompt,deck?"Delete deck":"Delete storage",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                cat.DeleteStorage(scope,subsection?Storage.BoxOf(key):null,deck);
                letterTab=locationTab=sectionTab=null;SetSelecting(false);Refresh();
                Status("Deleted "+label+". "+copies+" copies moved to Unassigned.");
            });};
        }
    }
    void InitStorage(){
        Button("SelectCards").Click+=delegate{SetSelecting(!selecting);};
        Button("ClearSelection").Click+=delegate{selectedCards.Clear();UpdateSelection();};
        Button("SelectResults").Click+=delegate{selectedCards.UnionWith(matches);UpdateSelection();};
        Button("MoveCards").Click+=delegate{Try(()=>MoveSelected());};
        Button("RemoveSelected").Click+=delegate{Try(()=>ConfirmRemoval(win,selectedCards,false));};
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
            "Select cards for bulk actions. You can also Ctrl-click a card.";
        Button("SelectCards").Content=selecting?"Cancel selection":"Select cards";
        Find<Border>("SelectionBar").Visibility=Visible(selecting);
        var count=selectedCards.Count;
        int pendingSelected=selectedCards.Count(c=>c.NeedsAttention&&!c.Removed);
        Button("RetryReview").Content=selecting?"Retry selected ("+pendingSelected+")":"Retry recognition";
        Button("RetryReview").IsEnabled=!selecting||pendingSelected>0;
        var hidden=count-matches.Count(c=>selectedCards.Contains(c));
        Label("SelectionCount").Text=count+" selected"+(hidden>0?"  ·  "+hidden+" outside filter":"");
        Label("SelectionCount").ToolTip="All selected cards stay selected across searches and pages.";
        Button("ClearSelection").IsEnabled=count>0;
        Button("MoveCards").Visibility=Visible(!removed);
        Button("MoveCards").IsEnabled=!removed&&count>0;
        Button("RemoveSelected").Visibility=Visible(!removed&&!Trading&&friendRows==null);
        Button("RemoveSelected").IsEnabled=count>0;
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
