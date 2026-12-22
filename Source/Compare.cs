using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Btn=System.Windows.Controls.Button;

internal partial class MainApp {
    bool comparing,comparisonScheduled;
    readonly HashSet<string> deferredPairs=new HashSet<string>();
    void ScheduleComparison(){
        if(comparing||comparisonScheduled||cat.Root!=root||!win.IsVisible)return;
        comparisonScheduled=true;
        win.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
            comparisonScheduled=false;
            VerifyCollection(false);
        }));
    }
    void ReviewCopies(){
        if(comparing||verifying||busy||scanning||!win.IsEnabled||!win.IsVisible)return;
        comparing=true;
        try{
            while(true){
                var pair=cat.Comparisons().FirstOrDefault(p=>!deferredPairs.Contains(p.Item1.Id+"|"+p.Item2.Id));
                if(pair==null)break;
                var a=pair.Item1;var b=pair.Item2;
                var answer=CompareScans(a,b);
                if(answer=="Later"){
                    deferredPairs.Add(a.Id+"|"+b.Id);
                    Status("Kept both entries. Choose Compare scans to review them later.");
                    break;
                }
                Card keep=answer=="Left"?a:answer=="Right"?b:null;
                cat.Decide(a,b,keep);
                int position=page;Refresh();page=position;Draw();
                Status(keep==null?"Kept both entries separate.":keep.Display+"   ·   Combined quantity "+(a.Quantity+b.Quantity)+". Both scans saved.");
            }
        }catch(Exception ex){MessageBox.Show(win,ex.Message,"Could not compare scans");}
        finally{comparing=false;}
    }
    FrameworkElement ComparisonSide(Window dialog,Card c,RadioButton pick){
        var body=new DockPanel();
        var footer=new StackPanel{Margin=new Thickness(2,10,2,0)};
        var label=Txt(c.Display,17,"#F6F3FF",true);label.ToolTip=c.Display;label.TextWrapping=TextWrapping.Wrap;
        footer.Children.Add(label);
        var info=Txt((c.Rarity==""?"Unknown rarity":c.Rarity)+"   ·   "+(c.Type==""?"Unknown type":c.Type),13,"#C3C2D5");
        info.ToolTip=info.Text;info.TextWrapping=TextWrapping.Wrap;info.Margin=new Thickness(0,3,0,6);footer.Children.Add(info);
        var row=new DockPanel();
        Dock(row,Txt("×"+c.Quantity,14,"#CCB4FF",true),System.Windows.Controls.Dock.Right);
        row.Children.Add(pick);footer.Children.Add(row);
        Dock(body,footer,System.Windows.Controls.Dock.Bottom);
        try{
            var preview=new FinishImage(c){Source=System.IO.File.Exists(cat.ImageOf(c))?Picture(cat.ImageOf(c),c.Rotation,840):DisplayPicture(c,c,840),Stretch=Stretch.Uniform,
                Cursor=Cursors.Hand,ToolTip=System.IO.File.Exists(cat.ImageOf(c))?"Click to zoom in on this scan":"Scryfall reference image"};
            RenderOptions.SetBitmapScalingMode(preview,BitmapScalingMode.HighQuality);
            preview.MouseLeftButtonUp+=delegate{Try(()=>Zoom(dialog,c,c));};
            body.Children.Add(preview);
        }catch{body.Children.Add(Txt("Scan unavailable",15,"#FFC388",true));}
        var frame=new Border{Background=Ink("#23302F"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),
            BorderBrush=Ink("#393A4A"),Padding=new Thickness(13),Child=body};
        pick.Checked+=delegate{frame.BorderBrush=Ink("#C4A9FF");};
        pick.Unchecked+=delegate{frame.BorderBrush=Ink("#393A4A");};
        return frame;
    }
    string CompareScans(Card a,Card b,Action<Window> inspect=null){
        var d=Popup("Binder Wisp   ·   Compare scans",920,850);
        var panel=new DockPanel{Margin=new Thickness(24,18,24,20),Background=d.Background};d.Content=panel;
        var header=new StackPanel{Margin=new Thickness(0,0,0,14)};
        header.Children.Add(Txt("Are these the same card?",24,"#F4F1FF",true));
        var common=Txt(a.Printing+"   ·   "+(a.Finish==""?"Finish unspecified":a.Finish)+"   ·   "+a.Condition,14,"#CBB7FF",true);
        common.Margin=new Thickness(0,5,0,6);header.Children.Add(common);
        var note=Txt("Click a scan to zoom. If you merge, choose which details to keep. Both images will stay available.",14,"#C2C2D2");
        note.TextWrapping=TextWrapping.Wrap;header.Children.Add(note);
        Dock(panel,header,System.Windows.Controls.Dock.Top);
        var controls=new DockPanel{Margin=new Thickness(0,16,0,0)};
        var later=new Btn{Name="Later",Content="Review later",Style=StyleOf("Flat"),IsCancel=true};
        var no=new Btn{Name="Separate",Content="No, keep separate",Margin=new Thickness(0,0,10,0)};
        var yes=new Btn{Name="Merge",Content="Yes, merge  ·  ×"+((long)a.Quantity+b.Quantity),Style=StyleOf("Primary")};
        Dock(controls,yes,System.Windows.Controls.Dock.Right);Dock(controls,no,System.Windows.Controls.Dock.Right);
        Dock(controls,later,System.Windows.Controls.Dock.Left);controls.Children.Add(new Border());
        Dock(panel,controls,System.Windows.Controls.Dock.Bottom);
        var left=new RadioButton{Name="LeftDetails",GroupName="Details",Content="Use left details",Foreground=Ink("#DBCFFF"),VerticalContentAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand};
        var right=new RadioButton{Name="RightDetails",GroupName="Details",Content="Use right details",Foreground=Ink("#DBCFFF"),VerticalContentAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand};
        panel.Children.Add(Pair(ComparisonSide(d,a,left),ComparisonSide(d,b,right)));
        string reference=cat.ListedName(a);
        if((a.Review&&!b.Review)||(a.Review==b.Review&&reference!=""&&string.Equals(b.Name,reference,StringComparison.OrdinalIgnoreCase)&&
            !string.Equals(a.Name,reference,StringComparison.OrdinalIgnoreCase)))right.IsChecked=true;
        else left.IsChecked=true;
        no.Click+=delegate{d.Tag="Separate";d.DialogResult=true;};
        yes.Click+=delegate{d.Tag=right.IsChecked==true?"Right":"Left";d.DialogResult=true;};
        if(inspect!=null)inspect(d);
        return d.ShowDialog()==true?(string)d.Tag:"Later";
    }
}
