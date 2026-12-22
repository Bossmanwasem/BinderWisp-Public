using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

internal partial class MainApp {
    sealed class LinkedCard {public string Name,Group,Printing;public int Count;public bool Included;}
    sealed class LinkedDeck {public string Name;public long Id;public List<LinkedCard> Cards=new List<LinkedCard>();}
    sealed class OldDeck {public string Name;public OldSlot[] Cards;}
    sealed class OldSlot {public string Name,Category,CardId;}
    static JavaScriptSerializer DeckJson(){return new JavaScriptSerializer{MaxJsonLength=32000000};}
    string DeckFolder {get{return Path.Combine(cat.Data,"Archidekt");}}
    static void SaveLinked(string path,byte[] bytes){
        var temp=path+"."+Guid.NewGuid().ToString("N");try{
            File.WriteAllBytes(temp,bytes);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    List<LinkedDeck> savedDecks;
    int skippedDecks;
    List<LinkedDeck> SavedDecks(){
        if(savedDecks!=null)return savedDecks;
        var decks=new List<LinkedDeck>();
        int skipped=0;
        foreach(string dir in new[]{DeckFolder,Path.Combine(cat.Data,"Decklists")}){
            if(!Directory.Exists(dir))continue;
            foreach(var file in Directory.GetFiles(dir,"*.json"))try{
                string data=File.ReadAllText(file);
                if(dir==DeckFolder)decks.Add(DeckJson().Deserialize<LinkedDeck>(data));
                else{
                    var old=DeckJson().Deserialize<OldDeck>(data);var d=new LinkedDeck{Name=old.Name};
                    foreach(var g in (old.Cards??new OldSlot[0]).GroupBy(x=>new{x.Name,x.Category}))d.Cards.Add(new LinkedCard{Name=g.Key.Name,Group=g.Key.Category,Count=g.Count(),Included=true});
                    decks.Add(d);
                }
            }catch(Exception){skipped++;}
        }
        skippedDecks=skipped;
        return savedDecks=decks.Where(x=>x!=null&&x.Cards!=null&&!string.IsNullOrWhiteSpace(x.Name)).OrderBy(x=>x.Name).ToList();
    }
    int DeckCount(){
        var decks=SavedDecks();
        var names=new HashSet<string>(decks.Select(d=>d.Name),StringComparer.OrdinalIgnoreCase);
        return decks.Count+cat.KnownLocations().Where(Storage.IsDeck).Select(v=>v.Substring(5)).Distinct(StringComparer.OrdinalIgnoreCase).Count(n=>!names.Contains(n));
    }
    void RefreshDeckShelf(){
        var shelf=Find<StackPanel>("ArchShelf");shelf.Children.Clear();
        foreach(var d in SavedDecks()){
            var leader=d.Cards.FirstOrDefault(x=>x.Group=="Command zone");
            var row=new DockPanel();var icon=new Grid{Width=72,Height=54,Margin=new Thickness(0,0,10,0),Background=Ink("#39455A")};
            var initials=Txt(leader==null?"◇":string.Concat(leader.Name.Split(' ').Take(2).Select(x=>x.FirstOrDefault())),18);
            initials.HorizontalAlignment=HorizontalAlignment.Center;initials.VerticalAlignment=VerticalAlignment.Center;icon.Children.Add(initials);
            if(leader!=null)try{
                Guid id;var owned=cat.Live.FirstOrDefault(x=>string.Equals(x.Name,leader.Name,StringComparison.OrdinalIgnoreCase));
                var cached=Guid.TryParse(leader.Printing,out id)?Path.Combine(DeckFolder,id.ToString("D")+".jpg"):null;
                if(File.Exists(cached)||owned!=null){var img=new FinishImage(){Source=File.Exists(cached)?Picture(cached,0,180):DisplayPicture(owned,owned,180),Stretch=Stretch.UniformToFill};icon.Children.Add(img);if(!File.Exists(cached)&&owned.Verified)ShowPrint(img,owned.Reference);}
            }catch(Exception){ }
            Dock(row,icon,System.Windows.Controls.Dock.Left);
            var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center};words.Children.Add(Txt(d.Name,15,"#F3F4FB",true));
            words.Children.Add(Txt(leader==null?"No commander listed":string.Join(" + ",d.Cards.Where(c=>c.Group=="Command zone").Select(c=>c.Name).Distinct()),12,"#C6B7ED"));
            row.Children.Add(words);
            var card=new Button{Content=row,Margin=new Thickness(0,0,8,3),ToolTip="Open "+d.Name};card.Click+=delegate{ShowLinkedDeck(d);};shelf.Children.Add(card);
        }
        Find<StackPanel>("ArchPanel").Visibility=Visible(shelf.Children.Count>0||skippedDecks>0);
        if(skippedDecks>0)Label("ArchStatus").Text="Could not read "+skippedDecks+" saved deck file(s).";
    }
    void ShowLinkedDeck(LinkedDeck deck){
        var dialog=Popup(deck.Name,760,750);var panel=new DockPanel{Margin=new Thickness(20)};dialog.Content=panel;
        Dock(panel,Txt(deck.Name,24,"#F4F1FC",true),System.Windows.Controls.Dock.Top);
        Dock(panel,Txt(deck.Cards.Where(c=>c.Included).Sum(c=>c.Count)+" cards in deck",14,"#BCA9E5"),System.Windows.Controls.Dock.Top);
        var rows=new StackPanel();panel.Children.Add(new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        foreach(var g in deck.Cards.GroupBy(c=>c.Group).OrderBy(g=>g.Key=="Command zone"?0:1).ThenBy(g=>g.Key)){
            var label=Txt(g.Key+"   "+g.Sum(c=>c.Count),16,"#D9C9FC",true);label.Margin=new Thickness(0,14,0,5);rows.Children.Add(label);
            foreach(var c in g.OrderBy(c=>c.Name))rows.Children.Add(Txt(c.Count+" ×  "+c.Name));
        }
        dialog.ShowDialog();
    }
}
