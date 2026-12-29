using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

internal partial class MainApp {
    static string SwapLabel(Card c){return c.Display+"   "+c.Set+" #"+c.Number+"   "+c.Finish;}
    FrameworkElement SwapTile(Card card,string caption,int width){
        var tile=new StackPanel{Width=width,Margin=new Thickness(3),ToolTip=SwapLabel(card)+"\n"+caption};
        var art=new FinishImage(card){Width=width,Height=width*1.395,Stretch=System.Windows.Media.Stretch.Uniform};
        string key=card.Verified?"scryfall-"+card.Reference.id:card.File+card.Rotation;
        try{
            if(!cache.ContainsKey(key)){if(cache.Count>=160)cache.Clear();cache[key]=DisplayPicture(card,card,340);}
            art.Source=cache[key];
        }catch(System.IO.IOException){}catch(NotSupportedException){}catch(ArgumentException){}
        if(card.Verified&&(art.Source==null||!System.IO.File.Exists(System.IO.Path.Combine(cat.ScryfallFolder,"CardFaces",card.Reference.id+"-0.jpg"))))
            ShowPrint(art,card.Reference,0,()=>cache.Remove(key));
        tile.Children.Add(art);
        var name=Txt(card.Display,13,"#EEEAF6",true);name.TextTrimming=TextTrimming.CharacterEllipsis;tile.Children.Add(name);
        var label=Txt(caption,12,"#CFC9DA");label.TextWrapping=TextWrapping.Wrap;tile.Children.Add(label);
        return tile;
    }
    static ListBox SwapGallery(){
        var list=new ListBox{SelectionMode=SelectionMode.Extended,Background=Ink("#192324"),
            ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)))};
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        return list;
    }
    FrameworkElement SwapSide(string title,List<Card> inventory,List<Card> picks,Action changed){
        var pane=new DockPanel{Margin=new Thickness(8)};
        Dock(pane,Txt(title,19),System.Windows.Controls.Dock.Top);
        var query=new TextBox{Margin=new Thickness(0,6,0,6),ToolTip="Search cards, rules, sets or locations"};
        Dock(pane,query,System.Windows.Controls.Dock.Top);
        var mode=new CheckBox{Content="List search (one name per line)",Foreground=Ink("#DCD7E8")};
        Dock(pane,mode,System.Windows.Controls.Dock.Top);
        var available=SwapGallery();var chosen=SwapGallery();chosen.Height=166;
        int pageIndex=0;const int pageSize=18;
        var paging=new StackPanel{Orientation=Orientation.Horizontal};
        var previous=new Button{Content="Previous"};var following=new Button{Content="Next"};var pageLabel=Txt("",13);
        paging.Children.Add(previous);paging.Children.Add(pageLabel);paging.Children.Add(following);
        Dock(pane,paging,System.Windows.Controls.Dock.Top);
        var remove=new Button{Content="Remove selected picks"};
        Dock(pane,remove,System.Windows.Controls.Dock.Bottom);Dock(pane,chosen,System.Windows.Controls.Dock.Bottom);
        var add=new Button{Content="Add selected copies",Margin=new Thickness(0,5,0,5)};
        Dock(pane,add,System.Windows.Controls.Dock.Bottom);pane.Children.Add(available);
        Action refresh=delegate{
            var names=ParseList(query.Text);
            IEnumerable<Card> rows=inventory;
            if(mode.IsChecked==true&&names.Count>0)rows=rows.Where(c=>names.Contains(ListName(c.Name))||(c.Name??"").Split(new[]{"//"},StringSplitOptions.None).Any(f=>names.Contains(ListName(f))));
            else if(!string.IsNullOrWhiteSpace(query.Text))rows=SearchResults(rows,query.Text);
            var used=picks.GroupBy(c=>c).ToDictionary(g=>g.Key,g=>g.Count());
            var results=rows.Where(c=>!used.ContainsKey(c)||used[c]<c.Quantity).ToList();
            int pages=Math.Max(1,(results.Count+pageSize-1)/pageSize);
            pageIndex=Math.Min(pageIndex,pages-1);
            pageLabel.Text="   "+(pageIndex+1)+" / "+pages+"   ";
            previous.IsEnabled=pageIndex>0;following.IsEnabled=pageIndex+1<pages;
            available.Items.Clear();
            foreach(var c in results.Skip(pageIndex*pageSize).Take(pageSize)){
                int usedCount;used.TryGetValue(c,out usedCount);
                available.Items.Add(new ListBoxItem{Tag=c,Content=SwapTile(c,Storage.Label(c.Location)+" · "+(c.Quantity-usedCount)+" available",122)});
            }
            chosen.Items.Clear();
            for(int i=0;i<picks.Count;i++)chosen.Items.Add(new ListBoxItem{Tag=i,Content=SwapTile(picks[i],"Pick "+(i+1)+" · "+Storage.Label(picks[i].Location),73)});
            changed();
        };
        previous.Click+=delegate{pageIndex--;refresh();};following.Click+=delegate{pageIndex++;refresh();};
        query.TextChanged+=delegate{pageIndex=0;refresh();};
        RoutedEventHandler toggle=delegate{query.AcceptsReturn=mode.IsChecked==true;query.Height=query.AcceptsReturn?84:36;query.VerticalScrollBarVisibility=query.AcceptsReturn?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden;refresh();};
        mode.Checked+=toggle;mode.Unchecked+=toggle;
        add.Click+=delegate{picks.AddRange(available.SelectedItems.Cast<ListBoxItem>().Select(p=>(Card)p.Tag));refresh();};
        remove.Click+=delegate{foreach(var i in chosen.SelectedItems.Cast<ListBoxItem>().Select(p=>(int)p.Tag).OrderByDescending(i=>i).ToArray())picks.RemoveAt(i);refresh();};
        refresh();return pane;
    }
    void ShowDeckSwap(string deck){
        var dialog=Popup("Swap cards - "+deck.Substring(5),1100,780);dialog.WindowState=WindowState.Maximized;
        var body=new DockPanel{Margin=new Thickness(20)};dialog.Content=body;
        var left=new List<Card>();var right=new List<Card>();
        var next=new Button{Content="Review swap"};Dock(body,next,System.Windows.Controls.Dock.Bottom);
        var counts=Txt("",14);Dock(body,counts,System.Windows.Controls.Dock.Bottom);
        Action update=delegate{counts.Text=left.Count+" leaving deck   /   "+right.Count+" entering deck. Picks are paired by their list number.";next.IsEnabled=left.Count>0&&left.Count==right.Count;};
        var inventory=cat.Live.OrderBy(c=>c.Display).ThenBy(c=>c.Location).ToList();
        Func<Card,bool> inDeck=c=>string.Equals(c.Location,deck,StringComparison.OrdinalIgnoreCase);
        body.Children.Add(Pair(SwapSide(deck.Substring(5),inventory.Where(inDeck).ToList(),left,update),SwapSide("Inventory",inventory.Where(c=>!inDeck(c)).ToList(),right,update)));
        next.Click+=delegate{
            var receipt=new DockPanel{Margin=new Thickness(24)};
            var title=Txt("Review "+left.Count+" paired swaps",22);Dock(receipt,title,System.Windows.Controls.Dock.Top);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal};Dock(receipt,buttons,System.Windows.Controls.Dock.Bottom);
            var back=new Button{Content="Back to selection"};var apply=new Button{Content="Confirm swap"};
            buttons.Children.Add(back);buttons.Children.Add(apply);
            var gallery=new WrapPanel();
            for(int i=0;i<left.Count;i++){
                string from=Storage.Label(right[i].Location);
                var pair=new StackPanel{Background=Ink("#202C2C"),Margin=new Thickness(5)};
                pair.Children.Add(Txt("Swap "+(i+1),15,"#ECE8F6",true));
                var cards=new StackPanel{Orientation=Orientation.Horizontal};
                cards.Children.Add(SwapTile(left[i],deck.Substring(5)+" → "+from,144));
                cards.Children.Add(SwapTile(right[i],from+" → "+deck.Substring(5),144));
                pair.Children.Add(cards);gallery.Children.Add(pair);
            }
            receipt.Children.Add(new ScrollViewer{Content=gallery,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            dialog.Content=receipt;back.Click+=delegate{dialog.Content=body;};
            apply.Click+=delegate{
                try{cat.SwapCopies(deck,left,right);}catch(Exception e){MessageBox.Show(dialog,e.Message,"Swap could not be saved");return;}
                apply.IsEnabled=false;buttons.Children.Clear();var done=new Button{Content="Done"};buttons.Children.Add(done);
                title.Text="Swap complete · "+(left.Count+right.Count)+" copies moved";done.Click+=delegate{dialog.Close();};Refresh();
            };
        };
        dialog.ShowDialog();
    }
}
