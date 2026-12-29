using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Btn=System.Windows.Controls.Button;

// Keep the finish and optional set with each scan, including files picked up after a restart.
internal static class ScanBatch {
    static readonly Regex Prefix=new Regex(@"^(?:Webcam )?Scan \d{4}-\d\d-\d\d \d{6} \d{3} - (Foil|Nonfoil)(?: - ([A-Z0-9]{2,12}))?(?: - Basic (Group[0-7][0-9A-F]{2}|Any|(?:Snow-Covered )?(?:Plains|Island|Swamp|Mountain|Forest)|Wastes))?(?: - Match ([WUBRGC]+|Any) (Creature|Instant|Sorcery|Artifact|Enchantment|Land|Planeswalker|Battle|Kindred|Any))?\z",RegexOptions.CultureInvariant);
    public static string Create(string finish,string code="",string land="",string criteria=""){
        if(finish!="Foil"&&finish!="Nonfoil")throw new ArgumentException("Choose a batch finish.");
        if(code!=""&&!SetDirectory.Valid(code))throw new ArgumentException("Invalid set code.");
        if(land.Contains("+")){
            var selected=land.Split((char)43);int mask=0;
            foreach(var name in selected){int index=Array.IndexOf(LandChoices,name);if(index<1)throw new ArgumentException("Unknown basic land.");mask|=1<<(index-1);}
            land="Group"+mask.ToString("X3",CultureInfo.InvariantCulture);
        }
        return "Scan "+DateTime.Now.ToString("yyyy-MM-dd HHmmss fff",CultureInfo.InvariantCulture)+" - "+finish+(code==""?"":" - "+code)+(land==""?"":" - Basic "+land)+(criteria==""?"":" - Match "+criteria);
    }
    public static string FileName(string batch,int page){
        if(!Prefix.IsMatch(batch)||page<1)throw new ArgumentException("Invalid scanner batch.");
        return batch+" - "+page.ToString("D3",CultureInfo.InvariantCulture)+".png";
    }
    internal static string Land(string file){
        string value=Part(file,3);if(!value.StartsWith("Group",StringComparison.Ordinal))return value;
        int mask=int.Parse(value.Substring(5),NumberStyles.HexNumber,CultureInfo.InvariantCulture);
        return string.Join("+",LandChoices.Skip(1).Where((name,i)=>(mask&(1<<i))!=0));
    }
    internal static readonly string[] LandChoices={"Any","Plains","Island","Swamp","Mountain","Forest","Wastes","Snow-Covered Plains","Snow-Covered Island","Snow-Covered Swamp","Snow-Covered Mountain","Snow-Covered Forest"};
    internal static bool Allows(ScryfallCard p,string land){return string.IsNullOrEmpty(land)||(p.type_line??"").IndexOf("Basic",StringComparison.OrdinalIgnoreCase)>=0&&(p.type_line??"").IndexOf("Land",StringComparison.OrdinalIgnoreCase)>=0&&(land=="Any"||land.Split((char)43).Contains(p.name,StringComparer.OrdinalIgnoreCase));}
    internal static Func<ScryfallCard,int> Priority(string source){
        string color=Part(source??"",4),type=Part(source??"",5);
        bool wantsColor=color!=""&&color!="Any", wantsType=type!=""&&type!="Any";
        return p=>{
            bool colorMatch=wantsColor&&p.color_identity!=null&&(color=="C"?p.color_identity.Length==0:
                p.color_identity.Length==color.Length&&p.color_identity.All(c=>color.Contains(c)));
            return (colorMatch?1:0)+(wantsType&&MainApp.CardTypes(p.type_line).Contains(type)?1:0);
        };
    }
    public static string BatchId(string file){return Part(file,0);}
    internal static bool IsWebcam(string file){return (Path.GetFileName(file)??"").StartsWith("Webcam Scan ",StringComparison.Ordinal);}
    public static string Finish(string file){return Part(file,1);}
    public static string SetCode(string file){return Part(file,2);}
    static string Part(string file,int group){
        var name=Path.GetFileName(file);
        var tail=Regex.Match(name,@" - \d{3,}\.png\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(!tail.Success)return "";
        return Prefix.Match(name.Substring(0,tail.Index)).Groups[group].Value;
    }
}

internal partial class MainApp {
    Btn FinishButton(string finish){
        var face=new Border{Width=32,Height=44,CornerRadius=new CornerRadius(4),BorderThickness=new Thickness(2),
            BorderBrush=Ink(finish=="Foil"?"#D6E8FF":"#B8A9EE"),Background=Ink("#483E67")};
        if(finish=="Foil"){
            var sheen=new LinearGradientBrush{StartPoint=new Point(0,1),EndPoint=new Point(1,0)};
            sheen.GradientStops.Add(new GradientStop(Ink("#8160DF").Color,0));
            sheen.GradientStops.Add(new GradientStop(Ink("#EDA2D3").Color,.3));
            sheen.GradientStops.Add(new GradientStop(Ink("#FEF0B0").Color,.47));
            sheen.GradientStops.Add(new GradientStop(Ink("#77E6D4").Color,.7));
            sheen.GradientStops.Add(new GradientStop(Ink("#8299F4").Color,1));
            face.Background=sheen;
        }
        var star=Txt("Γ£ª",21,finish=="Foil"?"#40334F":"#C7B6FF");
        star.HorizontalAlignment=HorizontalAlignment.Center;face.Child=star;
        var content=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        content.Children.Add(face);
        var title=Txt(finish,17,"#F4F1FF",true);title.Margin=new Thickness(13,0,0,0);content.Children.Add(title);
        var button=new Btn{Content=content,Name=finish,Padding=new Thickness(12,15,12,15),Background=Ink("#252431"),BorderBrush=Ink("#4D4764")};
        System.Windows.Automation.AutomationProperties.SetName(button,finish);
        return button;
    }
    bool rearFoilBatch;
    Tuple<string,string,string,int,string,string> ChooseBatch(bool manual,Action<Window> inspect=null,bool webcam=false){
        var dialog=Popup("Binder Wisp  ┬╖  Scan cards",512,360);
        dialog.MinWidth=0;dialog.MinHeight=0;dialog.Width=512;
        dialog.ResizeMode=ResizeMode.NoResize;dialog.SizeToContent=SizeToContent.Height;
        dialog.ShowInTaskbar=false;
        var layout=new StackPanel{Margin=new Thickness(24,20,24,12),Background=dialog.Background};
        dialog.Content=layout;
        layout.Children.Add(Txt("Scan a batch",23,"#F4F0FD",true));
        var hint=Txt("Select one set or let Binder Wisp read each card in a mixed batch.",14,"#BEBDD0");
        hint.Margin=new Thickness(0,5,0,17);hint.TextWrapping=TextWrapping.Wrap;layout.Children.Add(hint);
        var picker=new SetPicker(this,true);
        layout.Children.Add(Field("Set for this batch",picker));
        var location=new LocationPicker(this,sectionTab??locationTab??cat.DefaultPlace,true);
        layout.Children.Add(Field("Storage or deck for this batch",location));
        var land=new ComboBox{Name="BasicLandChoice"};land.Items.Add("All card types");land.Items.Add("Mixed basic lands");
        land.Items.Add("Choose basic land types");
        land.SelectedIndex=0;layout.Children.Add(Field("Cards in this batch",land));
        var options=new WrapPanel{Visibility=Visibility.Collapsed};
        foreach(string name in ScanBatch.LandChoices.Skip(1))options.Children.Add(new CheckBox{Content=name,Foreground=Ink("#E2E7EA"),Margin=new Thickness(3,4,9,4)});
        layout.Children.Add(options);
        Func<string> selectedLands=()=>string.Join("+",options.Children.OfType<CheckBox>().Where(x=>x.IsChecked==true).Select(x=>(string)x.Content));
        var colors=new ComboBox();colors.Items.Add(new ComboBoxItem{Content="Any identity",Tag="Any"});
        string[] labels={"White","Blue","Black","Red","Green"};
        foreach(int mask in Enumerable.Range(1,31).OrderBy(m=>Enumerable.Range(0,5).Count(i=>(m&(1<<i))!=0))){
            var bits=Enumerable.Range(0,5).Where(i=>(mask&(1<<i))!=0).ToArray();
            colors.Items.Add(new ComboBoxItem{Content=string.Join(" / ",bits.Select(i=>labels[i])),Tag=string.Concat(bits.Select(i=>"WUBRG"[i]))});
        }
        colors.Items.Add(new ComboBoxItem{Content="Colorless",Tag="C"});colors.SelectedIndex=0;
        var cardType=new ComboBox{ItemsSource=new[]{"Any","Creature","Instant","Sorcery","Artifact","Enchantment","Land","Planeswalker","Battle","Kindred"},SelectedIndex=0};
        layout.Children.Add(Pair(Field("Preferred color identity",colors),Field("Preferred card type",cardType)));
        Func<string> criteria=()=>colors.SelectedIndex==0&&cardType.SelectedIndex==0?"":((ComboBoxItem)colors.SelectedItem).Tag+" "+cardType.SelectedItem;
        var resolution=new ComboBox{Name="Resolution",ItemsSource=new[]{300,600},SelectedIndex=1};
        if(!manual&&!webcam)layout.Children.Add(Field("Scan resolution (DPI)",resolution));
        var rear=new CheckBox{Content="Foils: load opposite to nonfoils (scan both sides and skip the Magic back)",IsChecked=true,Foreground=Ink("#E2E7EA")};
        if(!manual&&!webcam)layout.Children.Add(rear);
        var action=Txt(webcam?"Choose a finish to open webcam capture":manual?"Choose a finish to open Epson settings":"Choose a finish to start scanning",13,"#C6C3D6",true);
        action.Margin=new Thickness(0,8,0,8);layout.Children.Add(action);
        var nonfoil=FinishButton("Nonfoil");var foil=FinishButton("Foil");
        Action update=delegate{options.Visibility=Visible(land.SelectedIndex==2);nonfoil.IsEnabled=foil.IsEnabled=location.Value!=null&&(land.SelectedIndex!=2||selectedLands()!="");};
        foreach(var box in options.Children.OfType<CheckBox>()){box.Checked+=delegate{update();};box.Unchecked+=delegate{update();};}
        land.SelectionChanged+=delegate{update();};location.Changed+=update;update();
        nonfoil.Click+=delegate{dialog.Tag="Nonfoil";dialog.DialogResult=true;};
        foil.Click+=delegate{rearFoilBatch=!manual&&!webcam&&rear.IsChecked==true;dialog.Tag="Foil";dialog.DialogResult=true;};
        layout.Children.Add(Pair(nonfoil,foil));
        var cancel=new Btn{Name="Cancel",Content="Cancel",IsCancel=true,Style=StyleOf("Flat"),
            HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,8,0,0)};
        layout.Children.Add(cancel);
        if(inspect!=null)inspect(dialog);
        return dialog.ShowDialog()==true?Tuple.Create((string)dialog.Tag,picker.Code,location.Value,(int)resolution.SelectedItem,land.SelectedIndex==0?"":land.SelectedIndex==1?"Any":selectedLands(),criteria()):null;
    }
}