using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Box=System.Windows.Controls.TextBox;

internal partial class MainApp {
    sealed class LocationPicker:StackPanel {
        internal event Action Changed;
        internal string Value {get;private set;}
        internal readonly ComboBox choices=new ComboBox{Name="LocationChoice"};
        internal readonly ComboBox letter=new ComboBox{Name="StorageLetter"};
        internal readonly ComboBox drawer=new ComboBox{Name="StorageNumber"};
        internal readonly ComboBox sectionNumber=new ComboBox{Name="StorageSection"};
        internal readonly Box deck=new Box{Name="DeckName",MaxLength=80};
        internal LocationPicker(MainApp app,string initial,bool scanBatch=false){
            Func<string,bool> available=scanBatch?Storage.AvailableDestinations(app.PhysicalInventory()):(Func<string,bool>)(value=>true);
            if(scanBatch&&Storage.LegacyBox(initial)||!available(initial))initial=null;
            var options=Storage.Options(app.cat.KnownLocations().Concat(new[]{initial}).Where(s=>!string.IsNullOrWhiteSpace(s))).Where(v=>!Storage.LegacyBox(v)||(!scanBatch&&v==initial)).Where(available).ToList();
            var used=new System.Collections.Generic.HashSet<string>(app.cat.KnownLocations());
            var suggested=(from l in Enumerable.Range(65,26) from n in Enumerable.Range(1,Storage.DrawerBoxes) let address=Storage.DrawerBox((char)l,n) where !used.Contains(address) select address).FirstOrDefault()??"A Box 1";
            if(initial==null)choices.Items.Add("Choose a destination…");
            int unassigned=choices.Items.Add("Unassigned");
            int create=choices.Items.Add("Start new storage");
            int customPath=choices.Items.Add("New custom location");
            int newDeck=choices.Items.Add("New deck");
            int start=choices.Items.Count;
            foreach(var value in options)choices.Items.Add(value);
            Children.Add(choices);
            var row=new Grid{Margin=new Thickness(0,9,0,0)};
            letter.ItemsSource=Enumerable.Range('A',26).Select(n=>((char)n).ToString()).ToArray();
            letter.SelectedItem=suggested.Substring(0,1);
            drawer.ItemsSource=Enumerable.Range(1,Storage.DrawerBoxes).ToArray();drawer.SelectedItem=int.Parse(suggested.Substring(6));
            sectionNumber.Items.Add("No section");foreach(int number in Enumerable.Range(1,5))sectionNumber.Items.Add(number);sectionNumber.SelectedIndex=0;
            var columns=new[]{app.Field("Drawer",letter),app.Field("Box",drawer)};
            for(int i=0;i<columns.Length;i++){
                row.ColumnDefinitions.Add(new ColumnDefinition());
                columns[i].Margin=new Thickness(i==0?0:5,0,i==2?0:5,0);
                Grid.SetColumn(columns[i],i);row.Children.Add(columns[i]);
            }
            Children.Add(row);
            var deckRow=app.Field("Deck name",deck);
            deckRow.Margin=new Thickness(0,9,0,0);Children.Add(deckRow);
            var customRow=new StackPanel();var pieces=Catalog.Levels(app.cat.StorageLayout).Select(n=>{var box=new Box{MaxLength=60};customRow.Children.Add(app.Field(n,box));return box;}).ToArray();Children.Add(customRow);
            var legacy=new Box{Text=initial??"",Margin=new Thickness(0,8,0,0)};
            bool custom=!string.IsNullOrWhiteSpace(initial)&&!Storage.IsSlot(initial)&&!Storage.IsDeck(initial);
            if(custom)Children.Add(legacy);
            var preview=Txt("",13,"#8FE4C5",true);preview.Margin=new Thickness(1,7,0,0);Children.Add(preview);
            Action update=()=>{
                int selected=choices.SelectedIndex;
                bool editLegacy=custom&&selected>=start&&options[selected-start]==initial;
                row.Visibility=Visible(selected==create);customRow.Visibility=Visible(selected==customPath);
                deckRow.Visibility=Visible(selected==newDeck);
                legacy.Visibility=Visible(editLegacy);
                preview.Visibility=Visible(selected==newDeck||selected==create);
                Value=null;
                if(selected==unassigned)Value="";
                else if(selected==create)Value=Storage.DrawerBox(letter.SelectedItem.ToString()[0],(int)drawer.SelectedItem);
                else if(selected==customPath){
                    var parts=pieces.Select(p=>p.Text.Trim()).ToList();while(parts.Count>0&&parts.Last()=="")parts.RemoveAt(parts.Count-1);
                    if(parts.Count>0&&!parts.Any(p=>p.Contains("/")))try{Value=Catalog.CleanPath(string.Join(" / ",parts));}catch(ArgumentException){}
                }
                else if(selected==newDeck)Value=Storage.Deck(deck.Text);
                else if(selected>=start)Value=editLegacy?legacy.Text.Trim():options[selected-start];
                Value=Storage.Address(Value);
                if(Value!=null)Value=options.FirstOrDefault(s=>string.Equals(s,Value,StringComparison.OrdinalIgnoreCase))??Value;
                if(Storage.LegacyBox(Value)&&Value!=initial)Value=null;
                bool full=!available(Value);if(full)Value=null;
                preview.Text=full?"This storage location is full":Value==null?"Enter a deck name":Storage.Label(Value);
                preview.ToolTip=preview.Text;
                choices.ToolTip=Value==null?null:Storage.Label(Value);
                if(Changed!=null)Changed();
            };
            var index=options.FindIndex(s=>string.Equals(s,initial,StringComparison.OrdinalIgnoreCase));
            choices.SelectedIndex=initial==null?0:index<0?unassigned:start+index;
            foreach(var combo in new[]{choices,letter,drawer,sectionNumber})combo.SelectionChanged+=delegate{update();};
            foreach(var part in pieces)part.TextChanged+=delegate{update();};
            deck.TextChanged+=delegate{update();};legacy.TextChanged+=delegate{update();};
            update();
        }
    }
}
