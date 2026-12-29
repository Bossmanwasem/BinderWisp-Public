using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Threading.Tasks;
using Btn=System.Windows.Controls.Button;
using Box=System.Windows.Controls.TextBox;

internal partial class MainApp {
    Window Popup(string title,double width,double height){
        var d=new Window{Title=title,Owner=win,Background=Ink("#172120"),Foreground=Ink("#F2F1FA"),FontFamily=win.FontFamily,FontSize=14,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=Math.Min(width,SystemParameters.WorkArea.Width),Height=Math.Min(height,SystemParameters.WorkArea.Height),MinWidth=720,MinHeight=495,UseLayoutRounding=true};
        d.Resources.MergedDictionaries.Add(win.Resources);
        d.KeyDown+=(o,e)=>{if(e.Key==Key.Escape)d.Close();};
        return d;
    }
    void Zoom(Window owner,Card c,ScanImage scan){
        var previous=owner.Content;var view=new DockPanel{Margin=new Thickness(16)};
        var back=new Btn{Content="Back",HorizontalAlignment=HorizontalAlignment.Left};
        Dock(view,back,System.Windows.Controls.Dock.Top);view.Children.Add(ZoomContent(c,scan));
        KeyEventHandler key=null;
        Action restore=()=>{owner.PreviewKeyDown-=key;owner.Content=previous;};
        key=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;restore();}};
        back.Click+=delegate{restore();};
        owner.PreviewKeyDown+=key;owner.Content=view;back.Focus();
    }
    FrameworkElement ZoomContent(Card card,ScanImage scan){
        var image=new FinishImage(card){Source=DisplayPicture(card,scan,0),Stretch=Stretch.Uniform};
        var viewer=new ScrollViewer{Content=image,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var panel=new DockPanel();
        var slider=new Slider{Minimum=.25,Maximum=3,Value=1,Width=240,Margin=new Thickness(10),ToolTip="Zoom"};
        Dock(panel,slider,System.Windows.Controls.Dock.Top);panel.Children.Add(viewer);
        Action scale=()=>{if(image.Source==null)return;image.Width=image.Source.Width*slider.Value;image.Height=image.Source.Height*slider.Value;};
        slider.ValueChanged+=delegate{scale();};scale();if(card.Verified)ShowPrint(image,card.Reference,0,scale);return panel;
    }
    StackPanel Field(string label,FrameworkElement control){
        var row=new StackPanel{Margin=new Thickness(0,0,0,11)};
        var t=Txt(label,12,"#B8B8CA",true);t.Margin=new Thickness(0,0,0,5);
        row.Children.Add(t);row.Children.Add(control);return row;
    }
    Grid Pair(FrameworkElement left,FrameworkElement right){
        var g=new Grid();g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});g.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(right,2);g.Children.Add(left);g.Children.Add(right);return g;
    }
    bool cardViewOpen;
    void Edit(Card original,Action<Window> inspect=null){
        var c=original.Copy();
        bool embedded=inspect==null;
        var d=embedded?win:Popup(c.Display+"   ·   Card details",1040,822);
        var outer=new DockPanel{Margin=new Thickness(24,20,24,20)};if(!embedded)d.Content=outer;
        var top=new DockPanel{Margin=new Thickness(0,0,0,17)};
        var body=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        var back=new Btn{Content="Back to details",Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,12,0)};
        Dock(top,back,System.Windows.Controls.Dock.Left);
        var close=new Btn{Content="Close card",Margin=new Thickness(8,0,0,0)};
        Dock(top,close,System.Windows.Controls.Dock.Right);
        Action<bool> finishView=null;
        close.Click+=delegate{finishView(false);};
        var star=new Btn{Padding=new Thickness(13,7,13,7)};
        Action mark=()=>{star.Content=c.Star?"★   Favorite":"☆   Favorite";star.Foreground=Ink(c.Star?"#F6D78B":"#CFCCDC");};
        mark();star.Click+=delegate{c.Star=!c.Star;mark();};
        Dock(top,star,System.Windows.Controls.Dock.Right);top.Children.Add(Txt(c.Display,24,"#F5F4FC",true));Dock(outer,top,System.Windows.Controls.Dock.Top);
        var bottom=new DockPanel{Margin=new Thickness(0,18,0,0)};
        var save=new Btn{Content="Save changes",Style=StyleOf("Primary"),IsDefault=true};
        var cancel=new Btn{Content="Cancel",Margin=new Thickness(0,0,10,0),IsCancel=!embedded};
        var remove=new Btn{Content=c.Removed?"Restore card":"Remove",Foreground=Ink(c.Removed?"#9FE7C6":"#F3AAB2"),Style=StyleOf("Flat")};
        if(Trading&&c.Quantity>1)remove.Content="Remove all "+c.Quantity+" copies";
        Dock(bottom,save,System.Windows.Controls.Dock.Right);Dock(bottom,cancel,System.Windows.Controls.Dock.Right);
        Dock(bottom,remove,System.Windows.Controls.Dock.Left);
        if(original.Removed){
            var delete=new Btn{Name="DeleteCard",Content="Delete permanently",Foreground=Ink("#FFACB5"),Style=StyleOf("Flat")};
            delete.Click+=delegate{if(DeleteRemoved(d,new[]{original}))finishView(true);};
            Dock(bottom,delete,System.Windows.Controls.Dock.Left);
        }
        bottom.Children.Add(new Border());
        Dock(outer,bottom,System.Windows.Controls.Dock.Bottom);
        var grid=new Grid();outer.Children.Add(body);body.Content=grid;
        back.Click+=delegate{body.Content=grid;back.Visibility=Visibility.Collapsed;};
        Action<FrameworkElement> showPreview=view=>{body.Content=view;back.Visibility=Visibility.Visible;back.Focus();};
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.12,GridUnitType.Star)});grid.ColumnDefinitions.Add(new ColumnDefinition());
        var left=new DockPanel{Margin=new Thickness(0,0,24,0)};grid.Children.Add(left);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,10,0,0)};
        var rotate=new Btn{Content="↻   Rotate",Style=StyleOf("Flat")};var zoom=new Btn{Content=c.Verified?"View full card":"View full scan",Style=StyleOf("Flat"),Foreground=Ink("#C6B5FF")};
        var faces=new Btn{Content="View other face",Visibility=Visibility.Collapsed,Style=StyleOf("Flat")};
        actions.Children.Add(faces);
        actions.Children.Add(rotate);actions.Children.Add(zoom);Dock(left,actions,System.Windows.Controls.Dock.Bottom);
        var prev=new Btn{Name="PreviousScan",Content="‹   Previous",Style=StyleOf("Flat")};
        var next=new Btn{Name="NextScan",Content="Next   ›",Style=StyleOf("Flat")};
        var position=Txt("",13,"#DECBA7",true);position.Margin=new Thickness(12,0,12,0);
        var navigation=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,5,0,0)};
        navigation.Children.Add(prev);navigation.Children.Add(position);navigation.Children.Add(next);
        if(c.ExtraScans.Count>0)Dock(left,navigation,System.Windows.Controls.Dock.Bottom);
        int index=0;
        ScanImage scan=c;
        var photo=new FinishImage(c){Stretch=Stretch.Uniform,Cursor=Cursors.Hand,ToolTip="Click to zoom"};
        RenderOptions.SetBitmapScalingMode(photo,BitmapScalingMode.HighQuality);
        var holder=new Border{Child=photo,Background=Ink("#101116"),Padding=new Thickness(10),CornerRadius=new CornerRadius(10)};left.Children.Add(holder);
        Action enlarge=()=>showPreview(ZoomContent(c,scan));
        zoom.Click+=delegate{Try(enlarge);};photo.MouseLeftButtonUp+=delegate{Try(enlarge);};
        var form=new StackPanel{Margin=new Thickness(0,0,12,0)};
        if(!string.IsNullOrEmpty(c.ArtReview)){var uncertainty=Txt(c.ArtReview,13,"#F2C386");uncertainty.TextWrapping=TextWrapping.Wrap;form.Children.Add(uncertainty);}
        if(Trading){
            var note=Txt(VisibleCopies(original)+" available for trade out of "+original.Quantity+" in this entry. Changes apply to the full entry.",13,"#98E4C8",true);
            note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(0,0,0,12);form.Children.Add(note);
        }
        var scroll=new ScrollViewer{Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};Grid.SetColumn(scroll,1);grid.Children.Add(scroll);
        var name=new Box{Text=c.Name};var code=new SetPicker(this,false,c.Set);var num=new Box{Text=c.Number};
        var line=new Box{Text=c.Type};var qty=new Box{Text=c.Quantity.ToString()};
        var rarityBox=new ComboBox{ItemsSource=rarities.Skip(1).ToArray(),SelectedItem=c.Rarity==""?"Unknown":c.Rarity};
        var finish=new ComboBox{ItemsSource=new[]{"Unspecified","Nonfoil","Foil","Etched foil","Other"},SelectedItem=c.Finish==""?"Unspecified":c.Finish};
        var location=new LocationPicker(this,c.Location??"");
        var grade=new ComboBox{ItemsSource=ManaPool.Conditions,SelectedItem=string.IsNullOrEmpty(c.Condition)?"Near Mint":c.Condition};
        if(grade.SelectedIndex<0)grade.SelectedIndex=0;
        var unit=Txt("",19,"#80E5BE",true);
        var explanation=Txt("",12,"#B9BACE");explanation.TextWrapping=TextWrapping.Wrap;
        var pricePanel=new StackPanel();
        pricePanel.Children.Add(unit);pricePanel.Children.Add(explanation);
        var priceBox=new Border{Background=Ink("#20242C"),CornerRadius=new CornerRadius(7),Padding=new Thickness(12,9,12,10),Margin=new Thickness(0,0,0,10),Child=pricePanel};
        Func<Card> preview=()=>{
            var sample=c.Copy();
            sample.Set=code.Code;sample.Number=num.Text;sample.Finish=finish.SelectedIndex<=0?"":finish.SelectedItem as string;
            sample.Condition=(string)grade.SelectedItem;
            return sample;
        };
        var historyText=Txt("",13,"#C8CCDD");historyText.Margin=new Thickness(12,8,0,10);
        var history=new Expander{Header="Price history",Content=historyText,Foreground=Ink("#C9B7FF"),Margin=new Thickness(0,0,0,12)};
        Action updatePrice=()=>{
            var card=preview();var cents=prices.Cents(card);int count;
            string total=int.TryParse(qty.Text,out count)&&count>1&&cents.HasValue?"   ·   "+ManaPool.Money((long)count*cents.Value)+" total":"";
            unit.Text=cents.HasValue?ManaPool.Money(cents.Value)+" each"+total:"Price unavailable";
            var extra=card.Finish==""?" · Nonfoil assumed":"";
            explanation.Text=prices.Reason(card)+extra+(cents.HasValue?" · "+prices.DateLabel:"");
            history.IsExpanded=false;
        };
        history.Expanded+=delegate{
            try{
                var text=prices.History(cat.Data,preview());
                historyText.Text=text==""?"No saved prices for this selection yet.":text;
            }catch(IOException){historyText.Text="Could not read local price history.";}
        };
        code.Changed+=delegate{updatePrice();};num.TextChanged+=delegate{updatePrice();};qty.TextChanged+=delegate{updatePrice();};
        grade.SelectionChanged+=delegate{updatePrice();};finish.SelectionChanged+=delegate{updatePrice();};updatePrice();
        var notes=new Box{Text=c.Notes,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,Height=64,VerticalContentAlignment=VerticalAlignment.Top,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var status=Txt("",13,"#89E1C2",true);
        var match=new Btn{Name="MatchCard",Padding=new Thickness(11,7,11,7)};
        var strip=new DockPanel{Margin=new Thickness(0,0,0,11)};
        Dock(strip,match,System.Windows.Controls.Dock.Right);strip.Children.Add(status);
        form.Children.Add(strip);
        var formatPanel=new StackPanel();form.Children.Add(formatPanel);
        var oracleText=Txt("",13,"#CCCEDF");oracleText.TextWrapping=TextWrapping.Wrap;oracleText.Margin=new Thickness(12,8,5,10);
        var oracle=new Expander{Header="Scryfall details",Content=oracleText,Foreground=Ink("#C9B7FF"),Margin=new Thickness(0,0,0,10)};
        form.Children.Add(oracle);
        Func<Card> edited=()=>{
            var x=preview();x.Name=name.Text.Trim();x.Type=line.Text.Trim();x.Number=x.Number.Trim();
            x.Rarity=rarityBox.SelectedItem as string??"";if(x.Rarity=="Unknown")x.Rarity="";
            return x;
        };
        Action marker=()=>{
            var entry=edited();bool ok=entry.Verified;
            faces.Visibility=Visible(ok && entry.Reference.name.Contains(" // ") && entry.Reference.HasFaceArt!=false);
            formatPanel.Children.Clear();
            var tags=FormatTags(entry,true);
            if(tags.Children.Count>0){tags.Margin=new Thickness(0,0,0,10);formatPanel.Children.Add(tags);}
            if(ok){
                var tagNames=oracleTags.For(entry);
                var tagText=Txt(tagNames.Length>0?string.Join(", ",tagNames):tagState,13,"#C7BAE8");
                tagText.TextWrapping=TextWrapping.Wrap;
                var sync=new Btn{Content="Refresh tags",HorizontalAlignment=HorizontalAlignment.Left};
                sync.Click+=delegate{LoadOracleTags(true);};
                var tagPanel=new StackPanel();tagPanel.Children.Add(tagText);tagPanel.Children.Add(sync);
                var expander=new Expander{Header="Scryfall Tagger tags",Content=tagPanel,Foreground=Ink("#DECBA7")};
                formatPanel.Children.Add(expander);
            }
            status.Text=ok?"✓  Scryfall verified":"Unverified printing";
            status.Foreground=Ink(ok?"#89E1C2":"#F9C878");
            match.Content=ok?"Change match":"Match with Scryfall";
            oracle.Visibility=Visible(ok);
            oracleText.Text=ok?ReferenceText(entry.Reference):"";
        };
        faces.Click+=delegate{showPreview(FacesContent(edited(),scan));};
        name.TextChanged+=delegate{marker();};num.TextChanged+=delegate{marker();};line.TextChanged+=delegate{marker();};
        code.Changed+=marker;rarityBox.SelectionChanged+=delegate{marker();};marker();
        form.Children.Add(Field("Card name",name));
        form.Children.Add(Field("Set",code));
        var typeAndNumber=Pair(Field("Type line",line),Field("Collector number",num));
        typeAndNumber.ColumnDefinitions[2].Width=new GridLength(126);
        form.Children.Add(typeAndNumber);
        form.Children.Add(Pair(Field("Rarity",rarityBox),Field("Finish",finish)));
        form.Children.Add(Pair(Field("Price condition",grade),Field(Trading?"Total quantity in this entry":"Quantity",qty)));
        form.Children.Add(priceBox);form.Children.Add(history);
        form.Children.Add(Field("Storage or deck",location));
        location.Changed+=delegate{save.IsEnabled=location.Value!=null&&match.IsEnabled;};
        form.Children.Add(Field("Notes",notes));
        var review=new CheckBox{Content="Needs review",IsChecked=c.Review,Foreground=Ink("#DED5F4"),VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,1,0,10)};
        form.Children.Add(review);
        match.Click+=delegate{
            var selected=PickPrinting(d,edited());
            if(selected==null)return;
            var chosen=selected.Apply(edited());
            c.AwaitingApproval=false;c.Reference=selected;c.ArtReview=null;c.MatchNeeded=false;
            name.Text=chosen.Name;code.Code=chosen.Set;num.Text=chosen.Number;line.Text=chosen.Type;
            rarityBox.SelectedItem=chosen.Rarity;review.IsChecked=false;marker();updatePrice();
        };
        var source=Txt(c.Source+"    ·    Page "+c.Page,13,"#ACADC2");source.ToolTip=source.Text;form.Children.Add(source);
        var read=new Box{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Text=c.Text,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=190,Margin=new Thickness(0,9,0,0)};
        var details=new Expander{Header="Scanned text",Content=read,Foreground=Ink("#C9B7FF"),Margin=new Thickness(0,12,0,0)};form.Children.Add(details);
        details.Expanded+=delegate{d.Dispatcher.BeginInvoke(new Action(()=>scroll.ScrollToEnd()));};
        var retry=new Btn{Content="Read scan again",Margin=new Thickness(0,9,0,0),ToolTip="Replace the name, set, number, rarity and type with new OCR results."};form.Children.Add(retry);
        Action navigate=()=>{
            position.Text="Scan "+(index+1)+" of "+(1+c.ExtraScans.Count);
            prev.IsEnabled=index>0;next.IsEnabled=index<c.ExtraScans.Count;
        };
        Action reload=()=>{
            navigate();
            scan=index==0?(ScanImage)c:c.ExtraScans[index-1];
            source.ToolTip=source.Text=scan.Source+"    ·    Page "+scan.Page;
            read.Text=scan.Text;
            try{
                photo.Source=DisplayPicture(c,scan,0);holder.Child=photo;
                zoom.IsEnabled=true;rotate.IsEnabled=retry.IsEnabled=File.Exists(cat.ImageOf(scan));
            }catch{holder.Child=Txt("Scan unavailable");zoom.IsEnabled=rotate.IsEnabled=retry.IsEnabled=false;}
            ShowPrint(photo,c.Verified?c.Reference:null,0,()=>{holder.Child=photo;rotate.IsEnabled=false;});
        };
        prev.Click+=delegate{index--;reload();};next.Click+=delegate{index++;reload();};
        rotate.Click+=delegate{scan.Rotation=(scan.Rotation+90)%360;reload();};
        reload();
        retry.Click+=async delegate{
            match.IsEnabled=prev.IsEnabled=next.IsEnabled=retry.IsEnabled=rotate.IsEnabled=save.IsEnabled=false;retry.Content="Reading…";
            try{
                var r=await Task.Run(()=>{
                    var bytes=File.ReadAllBytes(cat.ImageOf(scan));var hint=ScanBatch.SetCode(scan.Source);
                    return cat.IdentifyArtwork(bytes,Reader.Read(bytes,scan.Rotation,cat.Book,hint,ScanBatch.Land(scan.Source),scan.Source),hint,ScanBatch.Land(scan.Source),false);
                });

                r.Name=oracleTags.CorrectTitle(r.Name);
                if(ScanBatch.SetCode(scan.Source)!=""&&code.Code!=""){r.Set=code.Code;r.Review=Reader.NeedsReview(r);}
                r.Source=scan.Source;r=cat.ReviewScan(r);c.ArtReview=r.ArtReview;c.Reference=r.Reference;c.MatchNeeded=r.MatchNeeded;c.AwaitingApproval=r.AwaitingApproval;
                name.Text=r.Name;code.Code=r.Set;num.Text=r.Number;line.Text=r.Type;rarityBox.SelectedItem=r.Rarity==""?"Unknown":r.Rarity;
                scan.Text=read.Text=r.Text;review.IsChecked=r.NeedsAttention;marker();scroll.ScrollToTop();
            }catch(Exception e){MessageBox.Show(d,e.Message,"Could not read scan");}
            finally{navigate();match.IsEnabled=retry.IsEnabled=rotate.IsEnabled=true;save.IsEnabled=location.Value!=null;retry.Content="Read scan again";}
        };
        Action commit=()=>{
            try{int previous=page;cat.Replace(original,c);RecordPrices();Refresh();page=previous;Draw();finishView(true);}
            catch(Exception e){MessageBox.Show(d,e.Message,"Could not save");}
        };
        remove.Click+=delegate{c=original.Copy();c.Removed=!original.Removed;commit();};
        save.Click+=delegate{
            int n;
            if(!int.TryParse(qty.Text,out n)||n<1||n>99999){MessageBox.Show(d,"Enter a quantity between 1 and 99,999.");return;}
            c.Condition=(string)grade.SelectedItem;
            c.Name=name.Text.Trim();c.Set=code.Code;c.Number=num.Text.Trim();c.Quantity=n;c.Type=line.Text.Trim();
            if(location.Value==null)return;
            c.Notes=notes.Text.Trim();c.Location=location.Value;c.Finish=finish.SelectedIndex==0?"":(string)finish.SelectedItem;
            c.Rarity=rarityBox.SelectedItem as string??"";if(c.Rarity=="Unknown")c.Rarity="";
            c.Review=review.IsChecked==true||c.Name=="";commit();
        };
        PricesChanged+=updatePrice;
        OracleTagsChanged+=marker;
        Action cleanup=()=>{PricesChanged-=updatePrice;OracleTagsChanged-=marker;};
        if(!embedded){
            finishView=ok=>d.DialogResult=ok;
            try{inspect(d);}finally{cleanup();}
            return;
        }
        cardViewOpen=true;
        var shell=(Grid)win.Content;
        var workspace=shell.Children.Cast<UIElement>().ToArray();
        var visibility=workspace.Select(x=>x.Visibility).ToArray();
        var focus=Keyboard.FocusedElement;
        var layer=new Border{Background=win.Background,Child=outer};
        Grid.SetRowSpan(layer,shell.RowDefinitions.Count);
        foreach(var item in workspace)item.Visibility=Visibility.Collapsed;
        shell.Children.Add(layer);
        KeyEventHandler keys=(s,e)=>{
            if(e.Key==Key.Escape){e.Handled=true;finishView(false);}
        };
        win.PreviewKeyDown+=keys;
        finishView=ok=>{
            cardViewOpen=false;
            cleanup();win.PreviewKeyDown-=keys;shell.Children.Remove(layer);
            for(int i=0;i<workspace.Length;i++)workspace[i].Visibility=visibility[i];
            if(focus!=null)Keyboard.Focus(focus);
            ScheduleComparison();
        };
        cancel.Click+=delegate{finishView(false);};
        close.Focus();
    }
}