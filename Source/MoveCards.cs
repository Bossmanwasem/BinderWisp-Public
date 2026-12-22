using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Btn=System.Windows.Controls.Button;
using Box=System.Windows.Controls.TextBox;

internal partial class MainApp {
    void MoveSelected(Action<Window> inspect=null){
        if(selectedCards.Count==0)return;
        var cards=selectedCards.OrderBy(c=>c.Display).ThenBy(c=>c.Printing).ThenBy(c=>c.Location).ToList();
        var limits=cards.ToDictionary(c=>c,VisibleCopies);
        var dialog=Popup("Binder Wisp  ·  Move cards",610,Math.Min(720,432+cards.Count*63));
        dialog.MinWidth=500;dialog.MinHeight=475;dialog.ShowInTaskbar=false;
        var layout=new DockPanel{Margin=new Thickness(24,20,24,20)};dialog.Content=layout;
        var head=Txt(Trading?"Move available copies":"Move cards",23,"#F5F1FF",true);head.Margin=new Thickness(0,0,0,14);
        Dock(layout,head,System.Windows.Controls.Dock.Top);
        var picker=new LocationPicker(this,null);
        Dock(layout,Field("Destination",picker),System.Windows.Controls.Dock.Top);
        var footer=new DockPanel{Margin=new Thickness(0,16,0,0)};
        var confirm=new Btn{Name="ConfirmMove",Content="Move cards",Style=StyleOf("Primary")};
        var cancel=new Btn{Name="CancelMove",Content="Cancel",Style=StyleOf("Flat"),IsCancel=true,Margin=new Thickness(0,0,8,0)};
        Dock(footer,confirm,System.Windows.Controls.Dock.Right);Dock(footer,cancel,System.Windows.Controls.Dock.Right);
        var summary=Txt("",13,"#8CE3C0",true);summary.TextWrapping=TextWrapping.Wrap;
        footer.Children.Add(summary);Dock(layout,footer,System.Windows.Controls.Dock.Bottom);
        var tools=new DockPanel{Margin=new Thickness(0,1,0,8)};
        var all=new Btn{Name="AllCopies",Content="All copies",Padding=new Thickness(10,6,10,6)};
        var each=new Btn{Name="OneEach",Content="One of each",Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,0,7,0)};
        all.Visibility=each.Visibility=Visible(cards.Any(c=>limits[c]>1));
        if(Trading)all.Content="All available";
        Dock(tools,all,System.Windows.Controls.Dock.Right);Dock(tools,each,System.Windows.Controls.Dock.Right);
        tools.Children.Add(Txt(cards.Count+" selected",14,"#D7CAFF",true));
        Dock(layout,tools,System.Windows.Controls.Dock.Top);
        var rows=new StackPanel();
        layout.Children.Add(new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        var boxes=new Dictionary<Card,Box>();
        var transfer=new Dictionary<Card,int>();
        bool adjusting=false;
        Action update=()=>{
            if(adjusting)return;
            transfer.Clear();int total=0;bool valid=true;
            foreach(var c in cards){
                int qty=limits[c];
                bool same=string.Equals(c.Location??"",picker.Value,StringComparison.OrdinalIgnoreCase);
                Box box;
                if(boxes.TryGetValue(c,out box)){
                    box.IsEnabled=!same;
                    bool ok=same||int.TryParse(box.Text,out qty)&&qty>0&&qty<=limits[c];
                    box.BorderBrush=Ink(ok?"#383945":"#FB878F");valid&=ok;
                }
                if(!same){transfer.Add(c,qty);total+=qty;}
            }
            confirm.IsEnabled=valid&&picker.Value!=null&&total>0;
            summary.Text=!valid?"Check the highlighted quantities.":picker.Value==null?"Choose a destination":total==0?"Already at this location":
                total+(total==1?" copy":" copies")+" to move"+(transfer.Count==cards.Count?"":"  ·  "+(cards.Count-transfer.Count)+" already there");
            summary.Foreground=Ink(valid?"#8CE3C0":"#FFABAD");
        };
        foreach(var c in cards){
            var row=new DockPanel{Margin=new Thickness(12,9,12,9)};
            var count=Txt(limits[c]==1?"1 copy":"of "+limits[c],13,"#BFBDD0");
            count.Width=62;count.Margin=new Thickness(8,0,0,0);Dock(row,count,System.Windows.Controls.Dock.Right);
            if(limits[c]>1){
                var input=new Box{Text=limits[c].ToString(),Name="MoveQuantity",Tag=c,Width=69,VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center};
                System.Windows.Automation.AutomationProperties.SetName(input,"Copies of "+c.Display+" to move");
                boxes.Add(c,input);input.TextChanged+=delegate{update();};Dock(row,input,System.Windows.Controls.Dock.Right);
            }
            var description=new StackPanel{Margin=new Thickness(0,0,12,0)};
            description.Children.Add(Txt(c.Display,14,"#F1EEFF",true));
            string details=c.Printing+"  ·  "+(c.Finish==""?"Unspecified":c.Finish)+"  ·  "+Storage.Label(c.Location);
            var sub=Txt(details,12,"#BAB6CC");sub.Margin=new Thickness(0,4,0,0);description.Children.Add(sub);
            row.ToolTip=c.Display+"\n"+details+"\n"+c.Condition+"  "+c.Notes;row.Children.Add(description);
            rows.Children.Add(new Border{Child=row,Background=Ink("#20212B"),CornerRadius=new CornerRadius(7),Margin=new Thickness(0,0,6,5)});
        }
        Action<bool> fill=one=>{
            adjusting=true;
            foreach(var pair in boxes)pair.Value.Text=one?"1":limits[pair.Key].ToString();
            adjusting=false;update();
        };
        each.Click+=delegate{fill(true);};all.Click+=delegate{fill(false);};
        picker.Changed+=update;update();
        confirm.Click+=delegate{
            if(!confirm.IsEnabled)return;
            try{cat.MoveCopies(transfer,picker.Value);dialog.DialogResult=true;}
            catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Could not move cards");}
        };
        if(inspect!=null)inspect(dialog);
        if(dialog.ShowDialog()!=true)return;
        int moved=transfer.Values.Sum();
        selectedCards.Clear();selecting=false;Refresh();
        Status("Moved "+moved+(moved==1?" copy":" copies")+" to "+Storage.Label(picker.Value)+".");
        ScheduleComparison();
    }
}
