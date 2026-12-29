using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

internal partial class MainApp {
    Card activeDeckCommander;
    bool deckStacks=true;
    int deckGroup;
    bool OpenPhysicalDeck { get{return section=="Decks"&&Storage.IsDeck(locationTab);} }

    void DeckBoardTools(WrapPanel bar,string deck){
        var add=new Button{Content="Add cards"};
        add.Click+=delegate{
            var dialog=Popup("Add cards to "+deck.Substring(5),780,750);
            var body=new DockPanel{Margin=new Thickness(18)};dialog.Content=body;
            var picks=new List<Card>();
            var commit=new Button();Dock(body,commit,System.Windows.Controls.Dock.Bottom);
            var inventory=cat.Live.Where(c=>!Storage.IsDeck(c.Location)).OrderBy(c=>c.Display).ToList();
            body.Children.Add(SwapSide("Collection",inventory,picks,delegate{
                commit.IsEnabled=picks.Count>0;commit.Content="Move "+picks.Count+" copies into deck";
            }));
            commit.Click+=delegate{Try(()=>{
                cat.MoveCopies(picks.GroupBy(c=>c).ToDictionary(g=>g.Key,g=>g.Count()),deck);
                dialog.DialogResult=true;Refresh();
            });};
            dialog.ShowDialog();
        };
        bar.Children.Add(add);
        var rename=new Button{Content="Rename deck"};rename.Click+=delegate{Try(()=>RenameDeck(deck));};bar.Children.Add(rename);
        var view=new Button{Content=deckStacks?"Grid view":"Stack view"};
        view.Click+=delegate{deckStacks=!deckStacks;Filter();};bar.Children.Add(view);
        if(deckStacks){
            var groups=new ComboBox{ItemsSource=new[]{"Group by type","Group by set","Group by role","Custom groups"},SelectedIndex=deckGroup,MinWidth=130};
            groups.SelectionChanged+=delegate{deckGroup=groups.SelectedIndex;Draw();};bar.Children.Add(groups);
            var create=new Button{Content="New group"};create.Click+=delegate{Try(()=>NameGroup(deck,null));};bar.Children.Add(create);
        }
    }
    IEnumerable<string> BoardGroups(Card c){
        if(c==activeDeckCommander)return new[]{"Commander"};
        if(deckGroup==3)return new[]{cat.GroupsOf(locationTab).FirstOrDefault(p=>p.Value.Contains(c.Id)).Key??"Ungrouped"};
        if(deckGroup==1)return new[]{string.IsNullOrEmpty(c.Set)?"Unknown set":FullSet(c.Set)};
        if(deckGroup==2){
            var roles=new[]{"ramp","removal","board-wipe","card-draw","tutor","recursion","protection","counterspell","finisher"};
            var found=roles.Where(role=>oracleTags.Matches(c,role)).ToArray();
            return found.Length==0?new[]{"Other"}:found;
        }
        var types=CardTypes(c.Type??"").ToList();
        return new[]{types.FirstOrDefault()??"Other"};
    }
    void DrawDeckStacks(){
        var sidebar=Find<StackPanel>("DeckInspect");
        sidebar.Children.Clear();
        var portrait=new Image{Stretch=Stretch.Uniform,MaxHeight=310};
        var name=Txt("",17,"#F2EBDA",true);name.TextWrapping=TextWrapping.Wrap;
        var info=Txt("",13,"#B4C8C2");info.TextWrapping=TextWrapping.Wrap;
        sidebar.Children.Add(portrait);sidebar.Children.Add(name);sidebar.Children.Add(info);
        var groups=matches.SelectMany(c=>BoardGroups(c).Select(key=>new{key,card=c})).ToLookup(x=>x.key);
        IEnumerable<string> keys=groups.Select(g=>g.Key);
        if(deckGroup==3)keys=keys.Concat(cat.GroupsOf(locationTab).Keys).Concat(new[]{"Ungrouped"}).Distinct();
        bool first=true;
        foreach(var key in keys.OrderBy(k=>k=="Commander"?0:1).ThenBy(k=>k)){
            var group=groups[key];
            var column=new StackPanel{Margin=new Thickness(0,0,12,18),Width=172};
            if(deckGroup==3)GroupDrop(column,key);
            var heading=Txt(key+"   "+group.Sum(x=>x.card.Quantity),15,"#ADE4CB",true);heading.Margin=new Thickness(4,4,2,7);column.Children.Add(heading);
            var stack=new Canvas();column.Children.Add(stack);double y=0;
            foreach(var row in group){
                var c=row.card;var tile=Tile(c);tile.Width=172;tile.Height=240;tile.Margin=new Thickness(0);
                if(deckGroup==3&&c!=activeDeckCommander)EnableDeckDrag(tile,c);
                var frame=(Border)tile.Tag;frame.Height=232;
                var img=frame.Child as Image;
                Action inspect=delegate{
                    if(img!=null)portrait.SetBinding(Image.SourceProperty,new System.Windows.Data.Binding("Source"){Source=img});
                    else{System.Windows.Data.BindingOperations.ClearBinding(portrait,Image.SourceProperty);portrait.Source=null;}
                    name.Text=c.Display;info.Text=c.Printing+"   ·   "+c.Quantity+" × "+c.Finish;
                };
                tile.MouseEnter+=delegate{inspect();};tile.GotKeyboardFocus+=delegate{inspect();};
                if(first){inspect();first=false;}
                Canvas.SetTop(tile,y);stack.Children.Add(tile);y+=30;
            }
            stack.Height=y==0?42:y+210;tiles.Children.Add(column);
        }
        Find<StackPanel>("Pages").Visibility=Visibility.Collapsed;
    }
}
