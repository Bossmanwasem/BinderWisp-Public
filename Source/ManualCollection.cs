using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

public partial class Catalog {
    public string StorageLayout="Container / Section";
    public string DefaultPlace="";
    internal static string[] Levels(string layout){
        var names=(layout??"").Split('/').Select(x=>x.Trim()).ToArray();
        if(names.Length>5||names.Any(n=>n.Length==0||n.Length>32||n.Any(char.IsControl)))
            throw new ArgumentException("Choose one to five level names, separated by /.");
        return names;
    }
    internal static string CleanPath(string value){
        var parts=(value??"").Split('/').Select(x=>x.Trim()).ToArray();
        if(parts.Length>5||parts.Any(x=>x.Length==0||x.Length>60||x.Any(char.IsControl))||Storage.IsDeck(parts[0]))
            throw new ArgumentException("Enter a location with one to five nonempty levels. Deck- is reserved for decks.");
        return Storage.Address(string.Join(" / ",parts));
    }
    internal void SaveLayout(string layout,IEnumerable<string> places,string defaultPlace){
        layout=string.Join(" / ",Levels(layout));
        var list=places.Select(CleanPath).Concat(Cards.Where(c=>!string.IsNullOrWhiteSpace(c.Location)).Select(c=>c.Location))
            .Concat(KnownLocations().Where(Storage.IsDeck)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        defaultPlace=string.IsNullOrWhiteSpace(defaultPlace)?"":CleanPath(defaultPlace);
        if(defaultPlace!=""){
            defaultPlace=list.FirstOrDefault(p=>string.Equals(defaultPlace,p,StringComparison.OrdinalIgnoreCase))??defaultPlace;
            if(!list.Contains(defaultPlace))list.Add(defaultPlace);
        }
        var old=Locations;string previous=StorageLayout,priorDefault=DefaultPlace;
        Locations=list;StorageLayout=layout;DefaultPlace=defaultPlace;
        try{Save();}catch{Locations=old;StorageLayout=previous;DefaultPlace=priorDefault;throw;}
    }
    internal void AddEnteredCard(Card c){
        if(string.IsNullOrWhiteSpace(c.Name)||c.Quantity<1||c.Quantity>9999||c.Location==null)
            throw new ArgumentException("Enter a card name, a quantity from 1 to 9999, and a valid destination.");
        c.Id=Guid.NewGuid().ToString("N");c.Added=DateTime.UtcNow;c.Source="Manual entry";
        if(!c.Verified)c.RequireApproval();
        Store(Cards.Concat(new[]{c}),false);
    }
}
internal partial class MainApp {
    void StorageSetup(){
        var d=Popup("Storage settings",550,540);var body=new StackPanel{Margin=new Thickness(24)};d.Content=body;
        body.Children.Add(Txt("Physical storage",22,"#E5F7EE",true));
        var layout=new TextBox{Text=cat.StorageLayout};body.Children.Add(Field("Level names, from largest to smallest",layout));
        body.Children.Add(Txt("Examples: Binder / Page / Pocket or Cabinet / Drawer",13));
        var places=new TextBox{Text=string.Join(Environment.NewLine,cat.KnownLocations().Where(s=>!Storage.IsDeck(s))),AcceptsReturn=true,Height=145,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        body.Children.Add(Field("Locations (one path per line, such as Red binder / Page 1)",places));
        var initial=new TextBox{Text=cat.DefaultPlace};body.Children.Add(Field("Default location for new cards (optional)",initial));
        var note=Txt("Locations holding cards are kept until you move their cards.",13);note.TextWrapping=TextWrapping.Wrap;body.Children.Add(note);
        var save=new Button{Content="Save storage settings",Style=StyleOf("Primary"),Margin=new Thickness(0,12,0,0)};
        save.Click+=delegate{try{cat.SaveLayout(layout.Text,places.Text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Where(x=>x.Trim()!=""),initial.Text);d.DialogResult=true;}catch(Exception ex){note.Text=ex.Message;}};
        body.Children.Add(save);if(d.ShowDialog()==true)Refresh();
    }
    void AddByHand(){
        var d=Popup("Add a card",570,690);var body=new StackPanel{Margin=new Thickness(22)};d.Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var name=new TextBox{MaxLength=180};body.Children.Add(Field("Card name",name));
        var find=new Button{Content="Find printing on Scryfall",Style=StyleOf("Flat")};body.Children.Add(find);
        var setCode=new TextBox{MaxLength=12};var number=new TextBox{MaxLength=16};
        body.Children.Add(Pair(Field("Set code",setCode),Field("Collector number",number)));
        var qty=new TextBox{Text="1"};var finish=new ComboBox{ItemsSource=new[]{"Nonfoil","Foil","Etched foil","Other"},SelectedIndex=0};
        body.Children.Add(Pair(Field("Copies",qty),Field("Finish",finish)));
        var condition=new ComboBox{ItemsSource=ManaPool.Conditions,SelectedItem="Near Mint"};body.Children.Add(Field("Condition",condition));
        var loc=new LocationPicker(this,cat.DefaultPlace);body.Children.Add(Field("Storage or deck",loc));
        var note=Txt("Choose a printing to verify it now, or save a typed entry for later review.",13);note.TextWrapping=TextWrapping.Wrap;body.Children.Add(note);
        ScryfallCard print=null;
        TextChangedEventHandler changed=delegate{print=null;note.Text="Typed entries can be verified later.";};name.TextChanged+=changed;setCode.TextChanged+=changed;number.TextChanged+=changed;
        find.Click+=delegate{
            var chosen=PickPrinting(d,new Card{Name=name.Text.Trim(),Set=setCode.Text.Trim().ToUpperInvariant(),Number=number.Text.Trim(),Source="Manual entry"});
            if(chosen==null)return;name.Text=chosen.name;setCode.Text=chosen.set.ToUpperInvariant();number.Text=chosen.collector_number;
            print=chosen;note.Text=chosen.Label;
        };
        var add=new Button{Content="Add to collection",Style=StyleOf("Primary"),Margin=new Thickness(0,12,0,0)};
        add.Click+=delegate{try{int copies;if(!int.TryParse(qty.Text,out copies))throw new ArgumentException("Enter a whole number of copies.");
            var entry=new Card{Name=name.Text.Trim(),Set=setCode.Text.Trim().ToUpperInvariant(),Number=number.Text.Trim(),Finish=(string)finish.SelectedItem,
                Condition=(string)condition.SelectedItem,Quantity=copies,Location=loc.Value};
            cat.AddEnteredCard(print==null?entry:print.Approve(entry));d.DialogResult=true;
        }catch(Exception ex){note.Text=ex.Message;}};
        body.Children.Add(add);if(d.ShowDialog()==true){Refresh();Status("Added "+qty.Text+" × "+name.Text+" to your collection.");}
    }
}
