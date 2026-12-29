using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

internal partial class MainApp {
    bool DeckLibrary {get{return section=="Decks"&&locationTab==null;}}
    void DrawDeckLibrary(){
        var groups=cat.Live.Where(c=>Storage.IsDeck(c.Location)).ToLookup(c=>c.Location,StringComparer.OrdinalIgnoreCase);
        foreach(string deck in cat.KnownLocations().Where(Storage.IsDeck)){
            var cards=groups[deck].ToList();
            var commander=cat.AssignedCommander(deck,cards);
            var cover=commander??cards.OrderByDescending(c=>c.Star).ThenByDescending(c=>(c.Type??"").Contains("Legendary")&&(c.Type??"").Contains("Creature"))
                .ThenByDescending(c=>c.Verified).ThenBy(c=>c.Display).FirstOrDefault();
            var content=new StackPanel();var banner=new Grid{Height=148,ClipToBounds=true,Background=Ink("#273C38")};
            if(cover!=null){
                var art=new Image();
                try{art.Source=DisplayPicture(cover,cover,460);}catch(IOException){}catch(NotSupportedException){}catch(ArgumentException){}
                var brush=new ImageBrush{Stretch=Stretch.UniformToFill,ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Viewbox=new Rect(.09,.15,.82,.38)};
                System.Windows.Data.BindingOperations.SetBinding(brush,ImageBrush.ImageSourceProperty,new System.Windows.Data.Binding("Source"){Source=art});
                banner.Children.Add(new Border{Background=brush});
                if(cover.Verified&&!File.Exists(Path.Combine(cat.ScryfallFolder,"CardFaces",cover.Reference.id+"-0.jpg")))ShowPrint(art,cover.Reference);
            }
            content.Children.Add(banner);
            var caption=new StackPanel{Margin=new Thickness(14,10,14,12)};
            var title=Txt(deck.Substring(5),18,"#F4E9D3",true);title.TextWrapping=TextWrapping.Wrap;caption.Children.Add(title);
            if(commander!=null)caption.Children.Add(Txt(commander.Display,14,"#C7B78A"));
            int count=cards.Sum(c=>c.Quantity);long value=0;int priced=0;
            foreach(var c in cards){var cents=DisplayCents(c);if(cents.HasValue){value+=(long)cents.Value*c.Quantity;priced+=c.Quantity;}}
            caption.Children.Add(Txt(count+" cards"+(priced>0?"   ·   "+ManaPool.Money(value)+(priced<count?" priced":""):""),13,"#A8CABD"));
            content.Children.Add(caption);
            var button=new Button{Tag=deck,Content=content,Padding=new Thickness(0),Margin=new Thickness(0,0,14,16),
                Background=Ink("#1C2B2A"),BorderBrush=Ink("#3A504A"),VerticalContentAlignment=VerticalAlignment.Top,HorizontalContentAlignment=HorizontalAlignment.Stretch};
            AttachLocationMenu(button,deck,false,false);
            button.Click+=delegate{locationTab=deck;SetSelecting(false);Reset();Refresh();};
            var tile=new Grid{Margin=button.Margin};button.Margin=new Thickness(0);tile.Children.Add(button);
            var artLayer=new Grid{Height=banner.Height,VerticalAlignment=VerticalAlignment.Top};
            var cluster=new StackPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,7,5)};
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            var ratings=RateDeck(cards);
            foreach(var rating in ratings){
                bool overall=rating.Label=="Overall";
                var target=overall?cluster:row;
                var badge=CoverGauge(rating,overall);
                badge.Click+=delegate{OpenRating(deck,cards,ratings,rating);};target.Children.Add(badge);
            }
            cluster.Children.Add(row);artLayer.Children.Add(cluster);tile.Children.Add(artLayer);
            tiles.Children.Add(tile);
        }
        Find<StackPanel>("Pages").Visibility=Visibility.Collapsed;
        Find<StackPanel>("Empty").Visibility=Visible(tiles.Children.Count==0&&SavedDecks().Count==0);
        Label("EmptyTitle").Text="Your deck library is empty";
        Label("EmptyBody").Text="Move collection cards to a new deck to start building.";
        Label("Stats").Text=DeckCount()+" decks   ·   "+groups.SelectMany(g=>g).Sum(c=>c.Quantity)+" assigned cards";
        SizeTiles();
    }
    Button CoverGauge(DeckRating rating,bool overall){
        double radius=overall?20:15;
        var color=Ink(overall?"#76C8FF":rating.Label=="Power"?"#95ACFF":"#77E4AC");
        var gauge=new Grid{Width=2*radius+6,Height=radius+8};
        for(int pass=0;pass<2;pass++){
            var arc=new System.Windows.Shapes.Polyline{Stroke=pass==0?Ink("#BA20262A"):color,StrokeThickness=overall?3.5:3,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
            int end=pass==0?100:rating.Score;
            for(int step=0;step<=end;step++){
                double angle=Math.PI*step/100;
                arc.Points.Add(new Point(3+radius-radius*Math.Cos(angle),3+radius-radius*Math.Sin(angle)));
            }
            gauge.Children.Add(arc);
        }
        var number=Txt(rating.Score.ToString(),overall?17:13,"#FFFFFF",true);
        number.HorizontalAlignment=HorizontalAlignment.Center;number.VerticalAlignment=VerticalAlignment.Bottom;gauge.Children.Add(number);
        var panel=new StackPanel{Width=overall?64:55,Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=3,ShadowDepth=1,Opacity=1}};
        panel.Children.Add(gauge);
        var label=Txt(rating.Label,10,"#FFFFFF",true);label.HorizontalAlignment=HorizontalAlignment.Center;panel.Children.Add(label);
        var template=new ControlTemplate(typeof(Button));
        var hit=new FrameworkElementFactory(typeof(Border));hit.SetValue(Border.BackgroundProperty,Brushes.Transparent);
        hit.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));template.VisualTree=hit;
        var button=new Button{Content=panel,Template=template,HorizontalAlignment=HorizontalAlignment.Center,Padding=new Thickness(0),Margin=new Thickness(0),
            ToolTip=rating.Label+" · "+rating.Score+" / 100",Cursor=System.Windows.Input.Cursors.Hand};
        System.Windows.Automation.AutomationProperties.SetName(button,rating.Label+" "+rating.Score+", show breakdown");
        return button;
    }
}
