using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

internal partial class MainApp {
    void ArchidektDeckImport(string location){
        var entries=cat.Live.Where(c=>string.Equals(c.Location,location,StringComparison.OrdinalIgnoreCase)).ToList();
        var ready=entries.Where(c=>c.Verified&&!string.IsNullOrWhiteSpace(c.Reference.collector_number)).ToList();
        var lines=ready.GroupBy(c=>new {Name=c.Reference.name,Set=c.Reference.set.ToUpperInvariant(),Number=c.Reference.collector_number,Foil=string.Equals(c.Finish,"Foil",StringComparison.OrdinalIgnoreCase)})
            .OrderBy(g=>g.Key.Name).ThenBy(g=>g.Key.Set).ThenBy(g=>g.Key.Number).ThenBy(g=>g.Key.Foil)
            .Select(g=>g.Sum(c=>c.Quantity)+"x "+g.Key.Name+" ("+g.Key.Set+") "+g.Key.Number+(g.Key.Foil?" *F*":"")).ToArray();
        var dialog=Popup("Archidekt import - "+location.Substring(5),720,580);
        var body=new DockPanel{Margin=new Thickness(20)};dialog.Content=body;
        Dock(body,Txt(location.Substring(5),22),System.Windows.Controls.Dock.Top);
        var hint=Txt("Copy the list, then paste it into Import cards in your Archidekt deck.",14);
        hint.TextWrapping=TextWrapping.Wrap;Dock(body,hint,System.Windows.Controls.Dock.Top);
        var pending=entries.Except(ready).ToList();
        if(pending.Count>0){
            var warning=Txt("Excluded until verified: "+string.Join(", ",pending.Select(c=>c.Display).Distinct()),13,"#FFD18E");
            warning.TextWrapping=TextWrapping.Wrap;Dock(body,new ScrollViewer{Content=warning,MaxHeight=80,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},System.Windows.Controls.Dock.Top);
        }
        string list=string.Join(Environment.NewLine,lines);
        var copy=new Button{Content="Copy "+ready.Sum(c=>c.Quantity)+" cards for Archidekt",IsEnabled=lines.Length>0};
        Dock(body,copy,System.Windows.Controls.Dock.Bottom);
        body.Children.Add(new TextBox{Text=list,IsReadOnly=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalContentAlignment=VerticalAlignment.Top});
        copy.Click+=delegate{try{Clipboard.SetText(list);dialog.DialogResult=true;Status("Deck copied. Paste it into Archidekt's Import cards editor.");}catch(Exception e){MessageBox.Show(dialog,e.Message,"Could not copy deck");}};
        dialog.ShowDialog();
    }
}
