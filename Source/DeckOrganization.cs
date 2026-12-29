using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public partial class Catalog {
    public Dictionary<string,Dictionary<string,List<string>>> DeckGroups=new Dictionary<string,Dictionary<string,List<string>>>();
    internal Dictionary<string,List<string>> GroupsOf(string deck){
        Dictionary<string,List<string>> groups;
        return DeckGroups.TryGetValue(deck,out groups)?groups:new Dictionary<string,List<string>>();
    }
    internal void EditGroups(string deck,Action<Dictionary<string,List<string>>> edit){
        var groups=GroupsOf(deck).ToDictionary(p=>p.Key,p=>p.Value.ToList(),StringComparer.OrdinalIgnoreCase);
        edit(groups);
        var old=DeckGroups;DeckGroups=new Dictionary<string,Dictionary<string,List<string>>>(old);
        DeckGroups[deck]=groups;
        try{Save();}catch{DeckGroups=old;throw;}
    }
    internal string RenamePhysicalDeck(string old,string title){
        var name=Storage.Deck(title);
        if(name==null)throw new ArgumentException("Enter a deck name of 1 to 80 characters.");
        if(name==old)return old;
        if(KnownLocations().Any(v=>v!=old&&string.Equals(v,name,StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("A deck with that name already exists.");
        var cards=Cards;var places=Locations;var batches=BatchLocations;var commanders=DeckCommanders;var groups=DeckGroups;
        Func<string,string> update=v=>string.Equals(v,old,StringComparison.OrdinalIgnoreCase)?name:v;
        Cards=cards.Select(c=>{if(update(c.Location)==c.Location)return c;var copy=c.Copy();copy.Location=name;return copy;}).ToList();
        Locations=places.Select(update).Concat(new[]{name}).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        BatchLocations=batches.ToDictionary(p=>p.Key,p=>update(p.Value));
        DeckCommanders=commanders.ToDictionary(p=>update(p.Key),p=>p.Value,StringComparer.OrdinalIgnoreCase);
        DeckGroups=groups.ToDictionary(p=>update(p.Key),p=>p.Value,StringComparer.OrdinalIgnoreCase);
        try{Save();}catch{Cards=cards;Locations=places;BatchLocations=batches;DeckCommanders=commanders;DeckGroups=groups;throw;}
        if(InventorySaved!=null)InventorySaved();return name;
    }
}
internal partial class MainApp {
    string EnterDeckText(string label,string value){
        var d=Popup(label,430,180);d.MinWidth=340;d.MinHeight=160;d.SizeToContent=SizeToContent.Height;
        var p=new StackPanel{Margin=new Thickness(20)};d.Content=p;p.Children.Add(Txt(label,18));
        var field=new TextBox{Text=value,MaxLength=80};p.Children.Add(field);
        var ok=new Button{Content="Save",IsDefault=true};p.Children.Add(ok);
        ok.Click+=delegate{if(field.Text.Trim().Length>0)d.DialogResult=true;};
        d.Loaded+=delegate{field.Focus();field.SelectAll();};return d.ShowDialog()==true?field.Text.Trim():null;
    }
    void RenameDeck(string deck){
        if(scanning||busy){Status("Finish the current scan or import before renaming a deck.");return;}
        string value=EnterDeckText("Rename deck",deck.Substring(5));if(value==null)return;
        var name=cat.RenamePhysicalDeck(deck,value);if(locationTab==deck)locationTab=name;Refresh();
    }
    void NameGroup(string deck,string original){
        string value=EnterDeckText(original==null?"New group":"Rename group",original??"");if(value==null)return;
        cat.EditGroups(deck,groups=>{
            if(new[]{"Commander","Ungrouped"}.Contains(value,StringComparer.OrdinalIgnoreCase)||(groups.ContainsKey(value)&&!string.Equals(value,original,StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("Choose a different group name.");
            var ids=original==null?new List<string>():groups[original];if(original!=null)groups.Remove(original);groups.Add(value,ids);
        });
        deckGroup=3;Filter();
    }
    void GroupDrop(StackPanel column,string key){
        if(key=="Commander")return;
        column.Tag=key;column.Background=Brushes.Transparent;column.MinHeight=100;
        if(key!="Ungrouped"){
            var rename=new MenuItem{Header="Rename group"};rename.Click+=delegate{Try(()=>NameGroup(locationTab,key));};
            var remove=new MenuItem{Header="Remove group"};
            remove.Click+=delegate{
                if(MessageBox.Show(win,"Remove "+key+"? Its cards will appear in Ungrouped.","Remove group",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
                Try(()=>{cat.EditGroups(locationTab,groups=>groups.Remove(key));Draw();});
            };
            column.ContextMenu=new ContextMenu();column.ContextMenu.Items.Add(rename);column.ContextMenu.Items.Add(remove);
        }
    }
    void EnableDeckDrag(Button tile,Card card){
        Point? start=null;bool dragging=false;StackPanel target=null;
        Action clear=delegate{
            if(target!=null)target.Background=Brushes.Transparent;
            target=null;start=null;dragging=false;tile.ClearValue(FrameworkElement.CursorProperty);
        };
        tile.PreviewMouseLeftButtonDown+=(s,e)=>{
            tile.Focus();if(tile.CaptureMouse()){start=e.GetPosition(win);e.Handled=true;}
        };
        tile.LostMouseCapture+=delegate{clear();};
        tile.PreviewMouseMove+=(s,e)=>{
            if(!start.HasValue)return;
            var delta=e.GetPosition(win)-start.Value;
            if(!dragging&&Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            dragging=true;tile.Cursor=Cursors.SizeAll;
            var destination=tiles.Children.OfType<StackPanel>().FirstOrDefault(col=>col.Tag is string&&new Rect(col.RenderSize).Contains(e.GetPosition(col)));
            if(destination==target)return;
            if(target!=null)target.Background=Brushes.Transparent;
            target=destination;if(target!=null)target.Background=Ink("#344D49");
        };
        tile.PreviewMouseLeftButtonUp+=(s,e)=>{
            if(!start.HasValue)return;
            bool moved=dragging;string key=target==null?null:target.Tag as string;
            bool inside=new Rect(tile.RenderSize).Contains(e.GetPosition(tile));
            e.Handled=true;clear();tile.ReleaseMouseCapture();
            if(!moved){if(inside)tile.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent,tile));return;}
            if(key!=null)Try(()=>{cat.EditGroups(locationTab,groups=>{
                foreach(var ids in groups.Values)ids.Remove(card.Id);
                if(key!="Ungrouped")groups[key].Add(card.Id);
            });Draw();});
        };
    }
    sealed class RatingFactor {
        public string Label;
        public int Found,Target,Weight;
        public double Fraction;
        public List<Card> Cards;
    }
    sealed class DeckRating {
        public string Label;
        public RatingFactor[] Factors;
        public int Score {get{return (int)Math.Round(Factors.Sum(f=>f.Weight*f.Fraction));}}
    }
    RatingFactor Factor(string label,List<Card> cards,int target,bool balanced){
        int found=cards.Sum(c=>c.Quantity);
        return new RatingFactor{Label=label,Cards=cards,Found=found,Target=target,Fraction=balanced?
            Math.Max(0,1-Math.Abs(found-target)/(double)target):Math.Min(1,found/(double)target)};
    }
    RatingFactor Weighted(RatingFactor factor,int weight){
        return new RatingFactor{Label=factor.Label,Cards=factor.Cards,Found=factor.Found,Target=factor.Target,Fraction=factor.Fraction,Weight=weight};
    }
    DeckRating[] RateDeck(List<Card> cards){
        Func<string,int,string[],RatingFactor> role=(label,target,tags)=>Factor(label,cards.Where(c=>tags.Any(t=>oracleTags.Matches(c,t))).ToList(),target,false);
        var ramp=role("Ramp",10,new[]{"ramp","mana-rock","mana-dork"});
        var draw=role("Card draw",10,new[]{"card-draw"});
        var answers=role("Answers",10,new[]{"removal","counterspell","board-wipe"});
        var wins=role("Finishers",2,new[]{"finisher","win-condition"});
        var power=new DeckRating{Label="Power",Factors=new[]{Weighted(ramp,25),Weighted(draw,25),Weighted(answers,20),Weighted(role("Tutors",3,new[]{"tutor"}),15),Weighted(wins,15)}};
        var mana=new DeckRating{Label="Mana health",Factors=new[]{Weighted(Factor("Lands",cards.Where(c=>CardTypes(c.Type??"").Contains("Land")).ToList(),36,true),70),Weighted(ramp,30)}};
        var health=new DeckRating{Label="Deck health",Factors=new[]{Weighted(Factor("Deck size",cards,100,true),25),Weighted(ramp,15),Weighted(draw,20),Weighted(answers,20),Weighted(role("Protection",3,new[]{"protection"}),10),Weighted(wins,10)}};
        var parts=new[]{power,mana,health};
        var overall=new DeckRating{Label="Overall",Factors=parts.Select(r=>new RatingFactor{Label=r.Label,Found=r.Score,Target=100,Weight=r==power?50:25,Fraction=r.Score/100.0}).ToArray()};
        return new[]{overall,power,mana,health};
    }
    void ShowDeckRatings(){
        var host=Find<WrapPanel>("DeckRatings");host.Children.Clear();host.Visibility=Visible(OpenPhysicalDeck);if(!OpenPhysicalDeck)return;
        var cards=cat.Live.Where(c=>c.Location==locationTab).ToList();
        var ratings=RateDeck(cards);string deck=locationTab;
        foreach(var rating in ratings)AddRating(host,rating.Label,rating.Score,()=>OpenRating(deck,cards,ratings,rating));
    }
    void OpenRating(string deck,List<Card> cards,DeckRating[] ratings,DeckRating selected){
        var dialog=Popup(deck.Substring(5)+" | Deck analysis",800,730);
        var root=new DockPanel{Margin=new Thickness(20)};dialog.Content=root;
        var intro=new StackPanel{Margin=new Thickness(0,0,0,14)};DockPanel.SetDock(intro,System.Windows.Controls.Dock.Top);root.Children.Add(intro);
        intro.Children.Add(Txt(deck.Substring(5),22,"#F4E9D3",true));
        var coverage=Txt("Local Commander estimate   ·   "+cards.Where(c=>oracleTags.For(c).Length>0).Sum(c=>c.Quantity)+" of "+cards.Sum(c=>c.Quantity)+" copies have role tags. Missing tags can lower scores.",13);
        coverage.TextWrapping=TextWrapping.Wrap;intro.Children.Add(coverage);
        var nav=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=new Thickness(0,0,0,14)};
        DockPanel.SetDock(nav,System.Windows.Controls.Dock.Top);root.Children.Add(nav);
        var body=new StackPanel();
        var scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};root.Children.Add(scroll);
        Action<DeckRating> show=rating=>{
            body.Children.Clear();scroll.ScrollToHome();
            foreach(Button button in nav.Children)button.Background=Ink(button.Tag==rating?"#394456":"#202C30");
            body.Children.Add(Txt(rating.Label+" breakdown",22,"#ECE8DC",true));
            foreach(var f in rating.Factors){
                string accent=f.Fraction>=.99?"#85DCBC":f.Fraction>=.6?"#A8BDF1":"#EAB578";
                var row=new StackPanel();
                var head=new DockPanel();
                var points=Txt((f.Weight*f.Fraction).ToString("0.#")+" / "+f.Weight+" pts",14,accent,true);
                Dock(head,points,System.Windows.Controls.Dock.Right);head.Children.Add(Txt(f.Label,17,"#F4E9D3",true));row.Children.Add(head);
                row.Children.Add(Txt(f.Cards==null?f.Found+" / 100 score":f.Found+" copies   ·   target "+f.Target,13,"#B3C8C4"));
                var track=new Grid{Height=5,Background=Ink("#364247"),Margin=new Thickness(0,8,0,5)};
                track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(f.Fraction,GridUnitType.Star)});
                track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1-f.Fraction,GridUnitType.Star)});
                track.Children.Add(new Border{Background=Ink(accent),CornerRadius=new CornerRadius(2)});row.Children.Add(track);
                if(f.Cards!=null&&f.Cards.Count>0){
                    var names=Txt(string.Join("\n",f.Cards.OrderBy(c=>c.Display).Select(c=>c.Quantity+" × "+c.Display)),13);
                    row.Children.Add(new Expander{Header="Cards counted",Foreground=Brushes.White,Content=names});
                }
                body.Children.Add(new Border{Child=row,Background=Ink("#202D30"),Padding=new Thickness(16,11,16,10),CornerRadius=new CornerRadius(9),Margin=new Thickness(0,7,4,0)});
            }
        };
        foreach(var rating in ratings){
            var labels=new StackPanel();labels.Children.Add(Txt(rating.Score.ToString(),28,"#A5E3D1",true));labels.Children.Add(Txt(rating.Label,13));
            var button=new Button{Content=labels,Tag=rating,Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,5,0),HorizontalContentAlignment=HorizontalAlignment.Left};
            button.Click+=delegate{show(rating);};nav.Children.Add(button);
        }
        show(selected);
        dialog.ShowDialog();
    }
    void AddRating(WrapPanel host,string label,int score,Action open){
        var panel=new StackPanel{Width=96};var dial=new Grid{Height=34,Width=66};
        for(int pass=0;pass<2;pass++){
            var line=new System.Windows.Shapes.Polyline{Stroke=Ink(pass==0?"#384540":label=="Overall"?"#A99BED":"#77D7B5"),StrokeThickness=4};
            int limit=pass==0?100:score;
            for(int i=0;i<=limit;i++){double angle=Math.PI*i/100;line.Points.Add(new Point(33-29*Math.Cos(angle),32-29*Math.Sin(angle)));}
            dial.Children.Add(line);
        }
        var value=Txt(score.ToString(),16,"#F4F0DF",true);value.HorizontalAlignment=HorizontalAlignment.Center;value.VerticalAlignment=VerticalAlignment.Bottom;dial.Children.Add(value);
        panel.Children.Add(dial);var caption=Txt(label,12);caption.HorizontalAlignment=HorizontalAlignment.Center;panel.Children.Add(caption);
        var button=new Button{Content=panel,ToolTip="View "+label+" breakdown",Style=StyleOf("Flat")};button.Click+=delegate{open();};host.Children.Add(button);
    }
}

