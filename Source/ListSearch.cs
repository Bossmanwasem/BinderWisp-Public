using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

internal partial class MainApp {
    string listText="";
    HashSet<string> listNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static string ListName(string name){
        return Regex.Replace((name??"").Replace('\u2019','\'').Trim(),@"\s+"," ");
    }
    static HashSet<string> ParseList(string input){
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string row in input.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
            var name=Regex.Replace(row.Trim(),@"^\d+[xX]?\s+","");
            name=Regex.Replace(name,@"\s+\([A-Za-z0-9]{2,8}\)(?:\s+\S+)?(?:\s+\*F\*)?$","");
            name=ListName(name);
            if(name.Length>0)names.Add(name);
        }
        return names;
    }
    bool SupportsListSearch(){return Trading||(section=="All cards"&&string.IsNullOrEmpty(set));}
    bool InSearchList(Card c){
        string name=ListName(c.Name);
        return listNames.Contains(name)||(name.Contains("//")&&name.Split(new[]{"//"},StringSplitOptions.None).Any(face=>listNames.Contains(ListName(face))));
    }
    void ApplyList(string value){
        listText=value;listNames=ParseList(value);search.Clear();Filter();
    }
    void EditSearchList(){
        var dialog=Popup("Search a card list",560,480);
        var body=new DockPanel{Margin=new Thickness(18)};dialog.Content=body;
        Dock(body,Txt("Paste one card name per line. Quantities are optional.",14),System.Windows.Controls.Dock.Top);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new Button{Content="Cancel",IsCancel=true};
        var apply=new Button{Content="Search list"};
        buttons.Children.Add(cancel);buttons.Children.Add(apply);Dock(body,buttons,System.Windows.Controls.Dock.Bottom);
        var input=new TextBox{Text=listText,AcceptsReturn=true,VerticalContentAlignment=VerticalAlignment.Top,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,10,0,10)};
        body.Children.Add(input);dialog.Loaded+=delegate{input.Focus();};
        apply.Click+=delegate{dialog.DialogResult=true;};
        if(dialog.ShowDialog()==true)ApplyList(input.Text);
    }
}
