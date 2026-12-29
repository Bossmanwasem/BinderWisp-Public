using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Btn=System.Windows.Controls.Button;
using Box=System.Windows.Controls.TextBox;

internal partial class MainApp {
    bool verifying,verifyAgain;
    readonly HashSet<string> deferredMatches=new HashSet<string>();
    readonly HashSet<string> failedSets=new HashSet<string>();
    async void VerifyCollection(bool requested,bool retryScans=false){
        if(verifying){verifyAgain=true;return;}
        if(cardViewOpen||comparing||(!requested&&(busy||scanning))||!win.IsVisible||!win.IsEnabled||cat.Book==null)return;
        if(requested){deferredMatches.Clear();failedSets.Clear();}
        verifying=true;Button("Verify").IsEnabled=false;
        try{
            var codes=cat.Live.Where(c=>!c.Verified).Select(c=>(c.Set??"").Trim().ToUpperInvariant()).Distinct()
                .Where(code=>SetDirectory.Valid(code)&&!failedSets.Contains(code)&&cat.Book.Local(code)==null&&
                    (requested||sets.Find(code)!=null)).ToList();
            // A restored catalog may already be verified but lack the full set checklist.
            if(SetDirectory.Valid(set)&&cat.Book.Local(set)==null&&!failedSets.Contains(set)&&
                (requested||sets.Find(set)!=null||cat.Live.Any(c=>c.Set==set&&c.Verified))){
                codes.Remove(set);
                codes.Insert(0,set);
            }
            if(requested&&(busy||scanning))codes.Clear();
            foreach(string code in codes){
                Status("Checking "+FullSet(code)+" with Scryfall…");
                try{
                    var cards=await Task.Run(()=>cat.Book.Download(code));
                    cat.Book.Use(code,cards);
                    if(set==code)UpdateCompletion();
                }catch(Exception){
                    failedSets.Add(code);
                    if(set==code)UpdateCompletion();
                    Status("Could not retrieve "+code+". Your scans are saved. Use Review matches to retry.");
                    break;
                }
                if(cardViewOpen||!win.IsVisible||!win.IsEnabled||(!requested&&(busy||scanning)))return;
                cat.Consolidate();Refresh();RecordPrices();
                Status("Verified "+cat.Live.Where(c=>c.Verified).Sum(c=>c.Quantity)+" copies with Scryfall.");
            }
            if(cardViewOpen||!win.IsVisible||!win.IsEnabled||(!requested&&(busy||scanning)))return;
            var prior=cat.Cards;
            cat.Consolidate();
            if(requested||prior!=cat.Cards)Refresh();
            Func<List<Card>> pending=()=>cat.Live.Where(c=>(retryScans?c.NeedsAttention:!c.Verified)&&!deferredMatches.Contains(c.Id)&&
                (requested||c.MatchNeeded||sets.Find(c.Set)==null)).ToList();
            var queue=pending();
            if(queue.Count>0){
                var dialog=PrintingWindow(win);
                Action advance=null;
                advance=()=>{
                    queue=pending();
                    if(queue.Count==0){dialog.DialogResult=true;return;}
                    var card=queue[0];
                    Func<Card> current=()=>cat.Live.FirstOrDefault(c=>c.Id==card.Id&&
                        c.Name==card.Name&&c.Set==card.Set&&c.Number==card.Number&&c.NeedsAttention);
                    ShowPrinting(dialog,card,queue.Count,selected=>{
                        var live=current();if(live==null){advance();return;}
                        byte[] example=null;
                        if(LocalRecognition.Ready)try{example=System.IO.File.ReadAllBytes(dialog.Resources["SelectedScanPath"] as string??cat.ImageOf(card));}catch(System.IO.IOException){}
                        cat.Replace(live,selected.Approve(live));
                        if(example!=null)Task.Run(()=>LocalRecognition.Run(cat.ScryfallFolder,example,card.Rotation,selected,new ScryfallCard[0]));
                        RecordPrices();Refresh();advance();
                    },retryScans,chosen=>{var live=current();if(live!=null){cat.Replace(live,chosen.Approve(live));RecordPrices();Refresh();}advance();});
                };
                advance();
                if(dialog.ShowDialog()!=true){
                    foreach(var entry in pending())deferredMatches.Add(entry.Id);
                    Status("Saved for later. Choose Review matches to continue.");
                }else Status("Verification complete.");
            }
        }catch(Exception ex){MessageBox.Show(win,ex.Message,"Could not verify cards");}
        finally{
            verifying=false;Button("Verify").IsEnabled=true;
            if(verifyAgain){verifyAgain=false;ScheduleComparison();}
        }
        ReviewCopies();
    }
    sealed class RetryResult {
        internal List<ScryfallCard> Choices;
        internal ScryfallCard Confident;
    }

    void RetryReviewBatch(){
        if(verifying||comparing){Status("Finish the open review before starting another.");return;}
        var targets=(selecting?selectedCards.AsEnumerable():matches.AsEnumerable()).Where(c=>c.NeedsAttention&&!c.Removed)
            .Select(c=>c.Id).Distinct().ToArray();
        if(targets.Length==0)return;
        var dialog=Popup("Retry recognition",480,225);dialog.Owner=win;
        var panel=new StackPanel{Margin=new Thickness(20)};dialog.Content=panel;
        var progress=Txt("Preparing recognition",16,"#DED5F4",true);panel.Children.Add(progress);
        var stop=new Btn{Content="Stop after current card",Margin=new Thickness(0,18,0,0)};panel.Children.Add(stop);
        bool stopping=false,done=false;
        stop.Click+=delegate{stopping=true;stop.IsEnabled=false;};
        dialog.Closing+=(sender,args)=>{if(!done){args.Cancel=true;stopping=true;stop.IsEnabled=false;}};
        int verified=0,processed=0,errors=0;
        dialog.Loaded+=async delegate{
            try{
                foreach(var id in targets){
                    if(stopping)break;
                    var card=cat.Live.FirstOrDefault(c=>c.Id==id&&c.NeedsAttention);
                    if(card==null)continue;
                    progress.Text="Reading "+(processed+1)+" of "+targets.Length+"  ·  "+card.Display;
                    try{
                        var result=await Task.Run(()=>RecognizeAgain(card,card.Name,card.Set,card.Number));
                        if(result.Confident!=null){
                            var live=cat.Live.FirstOrDefault(c=>c.Id==id&&c.NeedsAttention&&c.Name==card.Name&&c.Set==card.Set&&c.Number==card.Number);
                            if(live!=null){cat.Replace(live,result.Confident.Approve(live));verified++;}
                        }
                    }catch(Exception){errors++;}
                    processed++;
                }
            }finally{done=true;dialog.Close();}
        };
        verifying=true;
        try{dialog.ShowDialog();}finally{verifying=false;}
        if(verified>0)RecordPrices();
        Refresh();
        Status(processed+" retried. "+verified+" verified. "+(processed-verified)+" still need review."+
            (errors==0?"":" "+errors+" could not be processed."));
    }

    RetryResult RecognizeAgain(Card saved,string name,string setCode,string number,string imageOverride=null){
        bool completeNameLookup=false;
        var suggestions=new List<ScryfallCard>();
        string path=imageOverride??(string.IsNullOrWhiteSpace(saved.File)?null:cat.ImageOf(saved));
        string land=ScanBatch.Land(saved.Source??"");
        if(System.IO.File.Exists(path)){
            var bytes=System.IO.File.ReadAllBytes(path);
            var fresh=Reader.Read(bytes,null,cat.Book,setCode,land,saved.Source);
            if(fresh.Reference!=null)suggestions.Add(fresh.Reference);
            if(string.IsNullOrWhiteSpace(name))name=fresh.Name;
            if(string.IsNullOrWhiteSpace(setCode))setCode=fresh.Set;
            if(string.IsNullOrWhiteSpace(number))number=fresh.Number;
            fresh.Name=name;fresh.Set=setCode;fresh.Number=number;
            suggestions.AddRange(cat.VisualMatches(bytes,fresh,setCode,land).Select(h=>h.Print));
        }
        name=(name??"").Trim();number=(number??"").Trim();
        var key=ManaPool.Key(setCode??"",number);
        var local=cat.Book.Local(setCode??"");
        if(local!=null)suggestions.AddRange(local.Where(p=>(number!=""&&p.Key==key)||(name!=""&&SetInfo.Fold(p.name)==SetInfo.Fold(name))));
        if((name!=""||number!="")&&(string.IsNullOrWhiteSpace(saved.Set)||!suggestions.Any(p=>p.English&&number!=""&&p.Key==key&&(name==""||SetInfo.Fold(p.name)==SetInfo.Fold(name))))){
            try{suggestions.AddRange(PrintingBook.NamedPrintings(name,PrintingBook.SharedRead,number==""?null:number));completeNameLookup=name!="";}
            catch(Exception){if(suggestions.Count==0)throw;}
        }
        var choices=suggestions.Where(p=>p.English&&ScanBatch.Allows(p,land)).GroupBy(p=>p.id).Select(g=>g.First())
            .OrderByDescending(p=>number!=""&&p.Key==key)
            .ThenByDescending(p=>name!=""&&SetInfo.Fold(p.name)==SetInfo.Fold(name))
            .ThenByDescending(p=>number!=""&&p.Key==ManaPool.Key(p.set,number))
            .ThenByDescending(p=>string.Equals(p.set,setCode,StringComparison.OrdinalIgnoreCase)).ThenByDescending(ScanBatch.Priority(saved.Source)).ToList();
        var evidence=new Card{Name=name,Set=setCode,Number=number};
        var exact=choices.Where(p=>number!=""&&p.Valid(setCode)&&p.Key==key&&p.Fits(evidence)).Take(2).ToList();
        if(string.IsNullOrWhiteSpace(saved.Set)&&completeNameLookup)
            exact=choices.Where(p=>number!=""&&p.Valid(p.set)&&p.Key==ManaPool.Key(p.set,number)&&p.Fits(evidence)).Take(2).ToList();
        return new RetryResult{Choices=choices,Confident=!ScanBatch.IsWebcam(saved.Source)&&exact.Count==1?exact[0]:null};
    }
    static string ReferenceText(ScryfallCard p){
        var head=p.set_name+"   ·   #"+p.collector_number+"\n"+p.type_line+"   ·   "+p.Rarity;
        if(!string.IsNullOrEmpty(p.mana_cost))head+="   "+p.mana_cost;
        if(!string.IsNullOrEmpty(p.artist))head+="\nArt by "+p.artist;
        return head+(string.IsNullOrWhiteSpace(p.oracle_text)?"":"\n\n"+p.oracle_text);
    }
    internal static List<ScryfallCard> Candidates(List<ScryfallCard> rows,Card scan,string query){
        string title,number;SplitPrintingQuery(query,out title,out number);
        var words=SetInfo.Fold(title).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
        var key=ManaPool.Key(scan.Set,scan.Number);
        return rows.Where(p=>p.English&&(number==null||ManaPool.Key(p.set,number)==p.Key)&&
                words.All(word=>SetInfo.Fold(p.name).Contains(word)))
            .OrderBy(p=>p.Key==key?0:p.Fits(scan)?1:2).ThenByDescending(ScanBatch.Priority(scan.Source)).ToList();
    }
    internal static void SplitPrintingQuery(string query,out string title,out string number){
        var match=System.Text.RegularExpressions.Regex.Match(query.Trim(),@"(?:^|\s)(?:#([^\s]+)|((?:[A-Za-z]+-)?\d+[a-zA-Z★]*))$");
        title=match.Success?query.Trim().Substring(0,match.Index).Trim():query.Trim();
        number=match.Success?(match.Groups[1].Success?match.Groups[1].Value:match.Groups[2].Value):null;
    }
    static FrameworkElement ReviewScanViewport(System.Windows.Media.Imaging.BitmapSource source){
        var viewport=new Canvas{Background=Brushes.Transparent,ClipToBounds=true,
            ToolTip="Scroll to zoom · Drag to pan · Double-click to fit"};
        var image=new Image{Source=source,Stretch=Stretch.Fill,IsHitTestVisible=false};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        viewport.Children.Add(image);
        double zoom=1,left=0,top=0;
        Point? last=null;
        Action layout=()=>{
            double width=viewport.ActualWidth,height=viewport.ActualHeight;
            double fit=Math.Min(width/source.PixelWidth,height/source.PixelHeight);
            image.Width=source.PixelWidth*fit*zoom;
            image.Height=source.PixelHeight*fit*zoom;
            left=image.Width<=width?(width-image.Width)/2:Math.Max(width-image.Width,Math.Min(0,left));
            top=image.Height<=height?(height-image.Height)/2:Math.Max(height-image.Height,Math.Min(0,top));
            Canvas.SetLeft(image,left);Canvas.SetTop(image,top);
            viewport.Cursor=zoom>1?Cursors.Hand:Cursors.Arrow;
        };
        viewport.SizeChanged+=delegate{layout();};
        viewport.PreviewMouseWheel+=(sender,e)=>{
            var pointer=e.GetPosition(viewport);
            double next=Math.Max(1,Math.Min(12,zoom*Math.Pow(1.25,e.Delta/120.0)));
            left=pointer.X-(pointer.X-left)*next/zoom;
            top=pointer.Y-(pointer.Y-top)*next/zoom;
            zoom=next;layout();e.Handled=true;
        };
        viewport.MouseLeftButtonDown+=(sender,e)=>{
            if(e.ClickCount==2){zoom=1;layout();e.Handled=true;return;}
            if(zoom>1&&viewport.CaptureMouse()){last=e.GetPosition(viewport);e.Handled=true;}
        };
        viewport.MouseMove+=(sender,e)=>{
            if(!last.HasValue||!viewport.IsMouseCaptured)return;
            var pointer=e.GetPosition(viewport);
            left+=pointer.X-last.Value.X;top+=pointer.Y-last.Value.Y;
            last=pointer;layout();e.Handled=true;
        };
        viewport.MouseLeftButtonUp+=(sender,e)=>{
            if(viewport.IsMouseCaptured){viewport.ReleaseMouseCapture();e.Handled=true;}
        };
        viewport.LostMouseCapture+=delegate{last=null;};
        return viewport;
    }
    Window PrintingWindow(Window owner){
        var d=Popup("Binder Wisp · Match with Scryfall",1040,818);
        d.Owner=owner;d.WindowState=WindowState.Maximized;return d;
    }
    ScryfallCard PickPrinting(Window owner,Card card,Action<Window> inspect=null){
        var d=PrintingWindow(owner);
        ShowPrinting(d,card,0,chosen=>{d.Tag=chosen;d.DialogResult=true;});
        if(inspect!=null)inspect(d);
        return d.ShowDialog()==true?(ScryfallCard)d.Tag:null;
    }
    void ShowPrinting(Window d,Card card,int remaining,Action<ScryfallCard> approve,bool retryOnOpen=false,Action<ScryfallCard> autoApprove=null){
        var body=new DockPanel{Margin=new Thickness(23,19,23,19),Background=d.Background};d.Content=body;
        bool manualEntry=card.Source=="Manual entry";
        var header=Txt((manualEntry?"Choose the printing to add":"Which printing matches your scan?")+(remaining>0?"   ·   "+remaining+" remaining":""),23,"#F5F1FF",true);
        header.Margin=new Thickness(0,0,0,5);Dock(body,header,System.Windows.Controls.Dock.Top);
        var hint=Txt("Check the set and collector number on the card. Choose a result to use its official details.",14,"#BDBBD2");
        hint.Margin=new Thickness(0,0,0,16);hint.TextWrapping=TextWrapping.Wrap;Dock(body,hint,System.Windows.Controls.Dock.Top);
        var buttons=new DockPanel{Margin=new Thickness(0,14,0,0)};
        var confirm=new Btn{Name="ConfirmPrinting",Content=manualEntry?"Select this printing":"Approve this printing",Style=StyleOf("Primary"),IsEnabled=false};
        var later=new Btn{Name="Later",Content=d.Owner==win?"Review later":"Cancel",IsCancel=true,Style=StyleOf("Flat")};
        Dock(buttons,confirm,System.Windows.Controls.Dock.Right);Dock(buttons,later,System.Windows.Controls.Dock.Left);
        var retry=new Btn{Content="Retry recognition",Style=StyleOf("Flat"),Margin=new Thickness(8,0,0,0)};
        Dock(buttons,retry,System.Windows.Controls.Dock.Left);
        var note=Txt("",12,"#C4C2D8");note.Margin=new Thickness(10,0,10,0);note.TextWrapping=TextWrapping.Wrap;buttons.Children.Add(note);
        Dock(body,buttons,System.Windows.Controls.Dock.Bottom);
        var left=new DockPanel{Margin=new Thickness(0,0,10,0)};
        var scan=Txt(card.Display+"    ·    "+card.Printing,14,"#D5C8FA",true);scan.TextWrapping=TextWrapping.Wrap;scan.Margin=new Thickness(0,10,0,0);
        Dock(left,scan,System.Windows.Controls.Dock.Bottom);
        var frame=new Border{Background=Ink("#101116"),CornerRadius=new CornerRadius(10),Padding=new Thickness(9)};
        System.Windows.Media.Imaging.BitmapSource scanned=null;
        try{
            scanned=Picture(cat.ImageOf(card),card.Rotation,0);
            frame.Child=ReviewScanViewport(scanned);
        }catch{frame.Child=Txt("Scan unavailable");}

        string partner=string.IsNullOrEmpty(card.Source)||System.IO.Path.GetFileName(card.Source)!=card.Source?null:System.IO.Path.Combine(cat.Inbox,card.Source+".other");
        bool pairedScan=System.IO.File.Exists(partner),otherSide=false;
        var switchScan=new Btn{Content="View other scanned side",Style=StyleOf("Flat")};
        if(pairedScan)Dock(left,switchScan,System.Windows.Controls.Dock.Bottom);
        d.Resources.Remove("SelectedScanPath");
        var right=new DockPanel();
        var browse=new CheckBox{Name="BrowseSet",Content="Browse one set",Foreground=Ink("#DDD5F0"),Margin=new Thickness(0,0,0,8)};
        Dock(right,browse,System.Windows.Controls.Dock.Top);
        var picker=new SetPicker(this,false,card.Set);
        var setField=Field("Set",picker);setField.Visibility=Visibility.Collapsed;
        Dock(right,setField,System.Windows.Controls.Dock.Top);
        var indexButton=new Btn{Content="Index set artwork",Visibility=Visibility.Collapsed,ToolTip="Download Scryfall thumbnails for this set and save their visual signatures for offline searches."};
        Dock(right,indexButton,System.Windows.Controls.Dock.Top);
        var cancelIndex=new System.Threading.CancellationTokenSource();
        string scannedName=oracleTags.CorrectTitle(card.Name);
        var evidence=new ScanEvidence(card);
        List<ScryfallCard> suggestions=null;
        Func<List<ScryfallCard>> byRules=()=>{
            if(suggestions!=null)return suggestions;
            var known=cat.Cards.Where(c=>c.Verified).Select(c=>c.Reference);
            var local=(cat.Book.Local(card.Set)??new List<ScryfallCard>()).Concat(known);
            suggestions=local.Where(p=>p.English).GroupBy(p=>p.id).Select(g=>g.First()).Select(p=>new {p,score=evidence.Score(p)})
                .Where(x=>x.score>=2).OrderByDescending(x=>x.score).ThenByDescending(x=>x.p.Key==ManaPool.Key(card.Set,card.Number))
                .Select(x=>x.p).Take(40).ToList();
            return suggestions;
        };
        var query=new Box{Name="PrintingSearch",Text=scannedName,MaxLength=180,MinHeight=37};
        var refresh=new Btn{Content="Search",Margin=new Thickness(7,0,0,0)};
        var searchRow=new DockPanel();Dock(searchRow,refresh,System.Windows.Controls.Dock.Right);searchRow.Children.Add(query);
        Dock(right,Field("Card name or collector number",searchRow),System.Windows.Controls.Dock.Top);
        var grid=new Grid();right.Children.Add(grid);
        grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1.1,GridUnitType.Star)});
        grid.RowDefinitions.Add(new RowDefinition());
        var options=new ListBox{Name="Printings",Background=Ink("#1B2928"),BorderBrush=Ink("#404151"),Foreground=Ink("#F6F4FE"),
            ItemContainerStyle=StyleOf("PrintingItem"),Padding=new Thickness(5),IsTextSearchEnabled=false};
        var template=new FrameworkElementFactory(typeof(TextBlock));
        template.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Label"));
        template.SetValue(TextBlock.MarginProperty,new Thickness(9,7,9,7));template.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
        template.SetValue(TextBlock.ForegroundProperty,Ink("#F5F2FF"));
        var row=new FrameworkElementFactory(typeof(DockPanel));
        var symbol=new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
        symbol.SetBinding(System.Windows.Shapes.Path.DataProperty,new System.Windows.Data.Binding("Symbol"));
        symbol.SetValue(FrameworkElement.WidthProperty,22.0);symbol.SetValue(FrameworkElement.HeightProperty,22.0);
        symbol.SetValue(System.Windows.Shapes.Shape.StretchProperty,Stretch.Uniform);
        symbol.SetValue(System.Windows.Shapes.Shape.FillProperty,Ink("#CDBCF0"));
        row.AppendChild(symbol);row.AppendChild(template);
        options.ItemTemplate=new DataTemplate{VisualTree=row};
        ScrollViewer.SetHorizontalScrollBarVisibility(options,ScrollBarVisibility.Disabled);
        grid.Children.Add(options);
        var details=new StackPanel();
        var title=Txt("",17,"#93EDCE",true);title.TextWrapping=TextWrapping.Wrap;details.Children.Add(title);
        var description=Txt("",13,"#D5D5E1");description.TextWrapping=TextWrapping.Wrap;description.Margin=new Thickness(0,6,0,0);details.Children.Add(description);
        var scroll=new ScrollViewer{Content=details,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var detailPanel=new Border{CornerRadius=new CornerRadius(9),Background=Ink("#20232D"),Child=scroll,Margin=new Thickness(0,10,0,0),Padding=new Thickness(13)};
        Grid.SetRow(detailPanel,1);grid.Children.Add(detailPanel);
        Dock(left,Txt("Your scan",15,"#DED8F3",true),System.Windows.Controls.Dock.Top);
        left.Children.Add(frame);
        var official=new DockPanel{Margin=new Thickness(4,0,8,0)};
        Dock(official,Txt("Scryfall printing",15,"#DED8F3",true),System.Windows.Controls.Dock.Top);
        var flip=new Btn{Content="Switch face",Visibility=Visibility.Collapsed};
        Dock(official,flip,System.Windows.Controls.Dock.Bottom);
        var comparison=Txt("Select a printing",13,"#C8C1D6");
        comparison.TextWrapping=TextWrapping.Wrap;Dock(official,comparison,System.Windows.Controls.Dock.Bottom);
        var reference=new FinishImage(){Name="PrintingImage",Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(reference,BitmapScalingMode.HighQuality);
        official.Children.Add(reference);
        var comparisonGrid=manualEntry?Pair(official,right):Pair(Pair(left,official),right);
        comparisonGrid.ColumnDefinitions[0].Width=new GridLength(2,GridUnitType.Star);
        body.Children.Add(comparisonGrid);
        int imageVersion=0,face=0;
        Action showImage=async delegate{
            var chosen=options.SelectedItem as ScryfallCard;
            var version=++imageVersion;var side=face;
            reference.Source=null;comparison.Text=chosen==null?"Select a printing":"Loading image…";
            if(chosen==null)return;
            try{
                await Task.Delay(170);
                if(version!=imageVersion)return;
                var bitmap=await Task.Run(()=>FacePicture(cat.ScryfallFolder,chosen.id,side));
                if(version!=imageVersion)return;
                reference.Source=bitmap;
                comparison.Text=manualEntry?chosen.Label:scanned==null?"Scan unavailable":ArtworkComparison(scanned,bitmap);
            }catch(Exception){if(version==imageVersion)comparison.Text="Image unavailable. Check the set and collector number.";}
        };
        flip.Click+=delegate{face=1-face;showImage();};
        options.SelectionChanged+=delegate{
            var print=options.SelectedItem as ScryfallCard;
            bool paired=print!=null && print.name.Contains(" // ") && print.HasFaceArt!=false;
            face=paired && Catalog.Fold((card.Text??"").Split('\n')[0])==Catalog.Fold(print.name.Split(new[]{" // "},StringSplitOptions.None)[1])?1:0;
            flip.Visibility=Visible(paired);showImage();
            confirm.IsEnabled=print!=null;
            title.Text=print==null?"":print.name;
            description.Text=print==null?"":ReferenceText(print);
            scroll.ScrollToTop();
        };
        List<ScryfallCard> rows=null;
        Action filter=()=>{
            if(rows==null)return;
            var found=Candidates(rows,card,query.Text);
            options.ItemsSource=found;
            bool suggested=found.Count>0&&(query.Text.Trim()!=""||found[0].Key==ManaPool.Key(card.Set,card.Number)||found[0].Fits(card));
            if(suggested){options.SelectedIndex=0;options.ScrollIntoView(found[0]);}
            note.Text=found.Count==0?"No results. Try another name, number or set.":found.Count+(found.Count==1?" printing in ":" printings in ")+FullSet(picker.Code);
        };
        int serial=0;
        Func<bool,Task> load=async force=>{
            int version=++serial;
            string code=picker.Code;
            rows=null;options.ItemsSource=null;confirm.IsEnabled=false;
            if(browse.IsChecked!=true){
                string name=query.Text.Trim();
                if(!pairedScan && !ScanBatch.IsWebcam(card.Source) && !force && autoApprove!=null && !cat.ReviewEveryScan && name==scannedName && name!="" && !string.IsNullOrWhiteSpace(card.Number)){
                    try{
                        var prints=await Task.Run(()=>PrintingBook.NamedPrintings(name,PrintingBook.SharedRead,card.Number));
                        if(version!=serial)return;
                        var exact=prints.Where(p=>p.English&&p.Valid(p.set)&&p.Fits(card)&&p.Key==ManaPool.Key(p.set,card.Number)&&
                            (string.IsNullOrWhiteSpace(card.Set)||string.Equals(card.Set,p.set,StringComparison.OrdinalIgnoreCase))).GroupBy(p=>p.id).Select(g=>g.First()).ToList();
                        if(exact.Count==1){autoApprove(exact[0]);return;}
                    }catch(System.Net.WebException){}
                }
                if(!force && name==scannedName && card.AwaitingApproval && card.Reference!=null && card.Reference.English && card.Reference.SameDetails(card)){
                    options.ItemsSource=new[]{card.Reference};options.SelectedIndex=0;
                    note.Text="Suggested printing. Compare your scan, then approve. Choose Search to see other printings.";return;
                }
                if(!manualEntry && !force && name==scannedName){
                    note.Text="Searching indexed artwork…";
                    try{
                        var hits=await Task.Run(()=>cat.VisualMatches(System.IO.File.ReadAllBytes(cat.ImageOf(card)),card,null));
                        if(version!=serial)return;
                        if(hits.Count>0){
                            options.ItemsSource=hits.Select(h=>h.Print).ToList();options.SelectedIndex=0;
                            note.Text=ArtIndex.Explain(hits,card)+" Use Search for name results.";return;
                        }
                    }catch(System.IO.IOException){}
                }
                if(!force && name==scannedName && card.AwaitingApproval && cat.Book!=null){
                    var savedSet=cat.Book.Local(card.Set);
                    var exact=savedSet==null?null:savedSet.Where(p=>p.English&&p.Key==ManaPool.Key(card.Set,card.Number)).ToList();
                    if(exact!=null&&exact.Count>0){
                        options.ItemsSource=exact;options.SelectedIndex=0;
                        note.Text="Saved set and collector number match. Compare the scan, then approve or search for another printing.";return;
                    }
                }
                if(name==""){
                    var alternatives=byRules();options.ItemsSource=alternatives;
                    note.Text=alternatives.Count>0?"Possible matches from scanned rules text. Compare the printing before choosing.":"Enter a card name to find its printings.";return;
                }
                note.Text="Finding printings across all sets…";
                try{
                    string searchName=name,number=null;
                    if(force||name!=scannedName)SplitPrintingQuery(name,out searchName,out number);
                    var prints=await Task.Run(()=>PrintingBook.NamedPrintings(searchName,PrintingBook.SharedRead,number));
                    if(version!=serial)return;
                    if(prints.Count==0){note.Text="No English printings match this search.";return;}


                    var ordered=prints.OrderByDescending(p=>p.Key==ManaPool.Key(card.Set,card.Number))
                        .ThenByDescending(p=>string.Equals(p.set,card.Set,StringComparison.OrdinalIgnoreCase))
                        .ThenByDescending(p=>evidence.Score(p))
                        .ThenByDescending(p=>p.lang=="en").ThenByDescending(ScanBatch.Priority(card.Source)).ToList();
                    var other=number==null&&name==scannedName&&!prints.Any(p=>p.Fits(card))?byRules().Where(p=>!prints.Any(v=>v.id==p.id)).ToList():new List<ScryfallCard>();
                    options.ItemsSource=other.Concat(ordered).ToList();
                    if(options.Items.Count>0)options.SelectedIndex=0;
                    note.Text=prints.Count+" printings of "+prints[0].name+". Select yours.";
                    if(other.Count>0)note.Text="Possible rules-text matches appear first, followed by name results.";
                }catch(Exception){
                    if(version==serial){
                        var alternatives=!force&&name==scannedName?byRules():new List<ScryfallCard>();
                        if(!force && card.Verified && card.Reference.English && name==scannedName)alternatives=new[]{card.Reference}.Concat(alternatives.Where(p=>p.id!=card.Reference.id)).ToList();
                        options.ItemsSource=alternatives;
                        if(alternatives.Count>0)options.SelectedIndex=0;
                        note.Text=alternatives.Count>0?"Saved matches. Compare the artwork, set and number.":"Could not load printings. Check the name or connection, or browse one set.";
                    }
                }
                return;
            }
            if(!SetDirectory.Valid(code)){note.Text="Choose a set to find printings.";return;}
            var saved=cat.Book.Local(code);
            bool failed=false;
            if(saved==null||force){
                note.Text="Loading "+code+" from Scryfall…";
                refresh.IsEnabled=false;
                try{
                    saved=await Task.Run(()=>cat.Book.Download(code));
                    if(version!=serial)return;
                    cat.Book.Use(code,saved);failedSets.Remove(code);
                    if(set==code)UpdateCompletion();
                }catch(Exception){failed=true;}
                finally{if(version==serial)refresh.IsEnabled=true;}
            }
            if(version!=serial)return;
            rows=saved;filter();
            if(failed)note.Text=rows==null?"Could not load this set. Check your connection or choose another set.":"Using saved printings. Refresh failed.";
        };
        browse.Click+=async delegate{
            bool single=browse.IsChecked==true;
            indexButton.Visibility=Visible(single);setField.Visibility=Visible(single);refresh.IsEnabled=true;refresh.Content=single?"Refresh":"Search";
            query.Text=single?"":scannedName;await load(false);
        };
        picker.Changed+=async delegate{if(browse.IsChecked!=true)return;query.Clear();refresh.IsEnabled=true;await load(false);};
        indexButton.Click+=async delegate{
            var code=picker.Code;if(!SetDirectory.Valid(code))return;
            indexButton.IsEnabled=false;note.Text="Indexing Scryfall artwork for "+code+"…";
            try{
                var prints=cat.Book.Local(code)??await Task.Run(()=>cat.Book.Download(code));
                var count=await Task.Run(()=>cat.Artwork.IndexSet(prints,cancelIndex.Token));
                note.Text=count+" reference images added. Turn off Browse one set to search artwork.";
            }catch(OperationCanceledException){}catch(Exception){note.Text="Download interrupted. Select Index set artwork to resume.";}
            finally{indexButton.IsEnabled=true;}
        };
        refresh.Click+=async delegate{await load(true);};
        query.TextChanged+=delegate{
            if(browse.IsChecked==true){filter();return;}
            serial++;options.ItemsSource=null;confirm.IsEnabled=false;note.Text="Press Enter or Search to find printings.";
        };
        query.KeyDown+=async (o,e)=>{if(e.Key==Key.Enter&&browse.IsChecked!=true){e.Handled=true;await load(false);}};
        confirm.Click+=delegate{
            var chosen=options.SelectedItem as ScryfallCard;
            if(chosen==null||!chosen.Valid(browse.IsChecked==true?picker.Code:chosen.set))return;
            try{approve(chosen);}catch(Exception e){MessageBox.Show(d,e.Message,"Could not approve printing");}
        };
        Func<Task> reread=async ()=>{
            int version=++serial;
            retry.IsEnabled=false;rows=null;options.ItemsSource=null;
            note.Text="Retrying recognition using available scan and printing details.";
            var setHint=browse.IsChecked==true?picker.Code:card.Set;
            string nameHint,numberHint;
            SplitPrintingQuery(query.Text.Trim(),out nameHint,out numberHint);
            if(query.Text.Trim()==scannedName){nameHint=scannedName;numberHint=null;}
            try{
                var result=await Task.Run(()=>RecognizeAgain(card,otherSide?"":nameHint,otherSide?ScanBatch.SetCode(card.Source):setHint,otherSide?"":numberHint??card.Number,otherSide?partner:null));
                if(version!=serial)return;
                if(!pairedScan && result.Confident!=null && autoApprove!=null){autoApprove(result.Confident);return;}
                var matches=result.Choices;
                options.ItemsSource=matches;
                if(matches.Count>0)options.SelectedIndex=0;
                note.Text=matches.Count==0?"No printing found. Try editing the name or collector number and retry.":matches.Count+" possible printing(s). Check the image and approve the correct one.";
            }catch(Exception e){if(version==serial)note.Text="Recognition could not finish. "+e.Message;}
            finally{retry.IsEnabled=true;}
        };
        switchScan.Click+=async delegate{
            try{
                otherSide=!otherSide;
                string path=otherSide?partner:cat.ImageOf(card);
                scanned=Picture(path,otherSide?0:card.Rotation,0);
                frame.Child=ReviewScanViewport(scanned);
                d.Resources["SelectedScanPath"]=path;
                switchScan.Content=otherSide?"Back to initially selected scan":"View other scanned side";
                switchScan.IsEnabled=false;
                await reread();
            }catch(Exception e){note.Text="Could not display scan. "+e.Message;}
            finally{switchScan.IsEnabled=true;}
        };
        retry.Click+=async delegate{await reread();};
        body.Loaded+=async delegate{if(retryOnOpen)await reread();else await load(false);};
        body.Unloaded+=delegate{serial++;imageVersion++;cancelIndex.Cancel();};
    }
}