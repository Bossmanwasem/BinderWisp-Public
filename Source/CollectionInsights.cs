using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using System.Web.Script.Serialization;

internal partial class MainApp {
    readonly Dictionary<string,string[]> printingColors=new Dictionary<string,string[]>();
    bool actualColors,loadingColors,colorsRead;
    readonly string[] colorCodes={"W","U","B","R","G","C","?"};
    readonly string[] colorNames={"White","Blue","Black","Red","Green","Colorless","Unknown"};
    readonly string[] colorPaint={"#E8DDAE","#82C8ED","#B59BC6","#F18B75","#80C6A0","#A9B4B8","#79838B"};

    static StackPanel ChartPanel(Panel parent,string heading){
        var panel=new StackPanel();
        var border=new Border{Background=Ink("#1D2B29"),BorderBrush=Ink("#354945"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(12),Padding=new Thickness(20),Margin=new Thickness(0,0,0,14),Child=panel};
        parent.Children.Add(border);panel.Children.Add(Txt(heading,20,"#F4EBD8",true));return panel;
    }
    static void CountBar(Panel parent,string label,int value,int max,string paint){
        var row=new Grid{Margin=new Thickness(0,6,0,2)};
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(125)});
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(68)});
        row.Children.Add(Txt(label,14));
        var track=new Grid{Height=10,Background=Ink("#31413F"),VerticalAlignment=VerticalAlignment.Center};
        track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(value,GridUnitType.Star)});
        track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(Math.Max(0,Math.Max(1,max)-value),GridUnitType.Star)});
        track.Children.Add(new Border{Background=Ink(paint),CornerRadius=new CornerRadius(3)});
        Grid.SetColumn(track,1);row.Children.Add(track);
        var number=Txt(value.ToString("N0"),14);number.HorizontalAlignment=HorizontalAlignment.Right;
        Grid.SetColumn(number,2);row.Children.Add(number);parent.Children.Add(row);
    }
    void ShowInsights(){
        bool open=section=="Collection insights";
        Find<ScrollViewer>("InsightsPage").Visibility=Visible(open);
        if(!open)return;
        Find<DockPanel>("LibraryPage").Visibility=Visibility.Collapsed;
        var panel=Find<StackPanel>("InsightsCharts");panel.Children.Clear();
        var cards=cat.Live.ToList();
        panel.Children.Add(Txt("Collection insights",32,"#F4EBD8",true));
        int total=cards.Sum(c=>c.Quantity);
        var summary=Txt(total.ToString("N0")+" owned copies   ·   "+cards.Where(c=>c.Verified).Select(c=>c.Reference.id).Distinct().Count().ToString("N0")+" verified printings",16,"#ABCCC0");
        summary.Margin=new Thickness(0,4,0,20);panel.Children.Add(summary);
        if(total==0){panel.Children.Add(Txt("Add or scan cards to see your collection breakdown."));return;}
        var color=ChartPanel(panel,actualColors?"Card colors":"Commander color identity");
        var switcher=new Button{Content=actualColors?"Show Commander color identity":"Show printed card colors",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,8,0,6)};
        switcher.Click+=delegate{actualColors=!actualColors;ShowInsights();if(actualColors)LoadPrintingColors();};
        color.Children.Add(switcher);
        color.Children.Add(Txt("Multicolor cards count once under each of their colors.",13,"#ACBDB7"));
        int[] counts=new int[colorCodes.Length];
        foreach(var c in cards){
            string[] colors=null;
            if(c.Verified){
                colors=actualColors?c.Reference.colors:c.Reference.color_identity;
                if(actualColors&&colors==null)printingColors.TryGetValue(c.Reference.id,out colors);
            }
            for(int i=0;i<counts.Length;i++)if(colors==null?i==6:colors.Length==0?i==5:colors.Contains(colorCodes[i]))counts[i]+=c.Quantity;
        }
        for(int i=0;i<counts.Length;i++)CountBar(color,colorNames[i],counts[i],counts.Max(),colorPaint[i]);
        if(actualColors&&loadingColors)color.Children.Add(Txt("Loading printing colors from Scryfall…",13));
        var rarity=ChartPanel(panel,"Rarity distribution");
        var groups=cards.GroupBy(c=>string.IsNullOrWhiteSpace(c.Rarity)?"Unknown":c.Rarity,StringComparer.OrdinalIgnoreCase)
            .Select(g=>new {Name=g.Key,N=g.Sum(c=>c.Quantity)}).OrderByDescending(g=>g.N).ToList();
        var strip=new Grid{Height=24,Margin=new Thickness(0,12,0,8)};rarity.Children.Add(strip);
        var legend=new WrapPanel();rarity.Children.Add(legend);
        foreach(var g in groups){
            string tone;
            switch(g.Name.ToLowerInvariant()){case "common":tone="#A0AFAC";break;case "uncommon":tone="#8CC5CF";break;case "rare":tone="#E3CA77";break;case "mythic":tone="#EE9571";break;default:tone="#BAA2CF";break;}
            strip.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(g.N,GridUnitType.Star)});
            var mark=new Border{Background=Ink(tone),ToolTip=g.Name+" · "+((double)g.N/total).ToString("P1")};
            Grid.SetColumn(mark,strip.ColumnDefinitions.Count-1);strip.Children.Add(mark);
            var key=Txt(g.Name+"  "+g.N.ToString("N0"),14,tone,true);key.Margin=new Thickness(0,0,20,0);legend.Children.Add(key);
        }
        var typesChart=ChartPanel(panel,"Card types");
        var types=cards.SelectMany(c=>CardTypes(c.Type).Select(t=>new {Type=t,N=c.Quantity})).GroupBy(v=>v.Type)
            .Select(g=>new {Name=g.Key,N=g.Sum(v=>v.N)}).OrderByDescending(g=>g.N).ToList();
        foreach(var g in types)CountBar(typesChart,g.Name,g.N,types[0].N,"#82BFA9");
        var setChart=ChartPanel(panel,"Largest sets by copies");
        foreach(var g in cards.Where(c=>!string.IsNullOrWhiteSpace(c.Set)).GroupBy(c=>c.Set,StringComparer.OrdinalIgnoreCase)
            .Select(g=>new {Name=FullSet(g.Key),N=g.Sum(c=>c.Quantity)}).OrderByDescending(g=>g.N).ThenBy(g=>g.Name).Take(8)){
            var label=Txt(g.Name+"   ·   "+g.N.ToString("N0"),15);label.Margin=new Thickness(0,6,0,0);setChart.Children.Add(label);
        }
    }
    async void LoadPrintingColors(){
        if(loadingColors)return;
        loadingColors=true;
        try{
            string file=Path.Combine(cat.ScryfallFolder,"insights-colors.json");
            var json=new JavaScriptSerializer{MaxJsonLength=int.MaxValue};
            if(!colorsRead){
                if(File.Exists(file))try{foreach(var pair in json.Deserialize<Dictionary<string,string[]>>(File.ReadAllText(file)))printingColors[pair.Key]=pair.Value;}catch(ArgumentException){}
                colorsRead=true;
            }
            var missing=cat.Live.Where(c=>c.Verified&&c.Reference.colors==null&&!printingColors.ContainsKey(c.Reference.id))
                .Select(c=>c.Set).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            ShowInsights();
            foreach(string code in missing){
                if(section!="Collection insights"||!actualColors)break;
                var rows=await Task.Run(()=>PrintingBook.Fetch(code,PrintingBook.SharedRead));
                foreach(var p in rows)if(p.colors!=null)printingColors[p.id]=p.colors;
                Directory.CreateDirectory(cat.ScryfallFolder);
                string temp=file+".new";File.WriteAllText(temp,json.Serialize(printingColors));
                if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
                ShowInsights();
            }
        }catch(Exception e){if(section=="Collection insights")MessageBox.Show(win,e.Message,"Could not load all printing colors");}
        finally{loadingColors=false;ShowInsights();}
    }
}
