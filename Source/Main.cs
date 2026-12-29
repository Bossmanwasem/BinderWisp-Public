using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Input;
using System.Windows.Threading;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Threading;
using Microsoft.Win32;
using System.Reflection;
using System.Text.RegularExpressions;
using Path=System.IO.Path;
using Image=System.Windows.Controls.Image;
using Btn=System.Windows.Controls.Button;
using Box=System.Windows.Controls.TextBox;

internal partial class MainApp {
    static string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BinderWisp Public","Library");
    [STAThread] static int Main(string[] args){
        try{
            if(args.Contains("--sources")){using(var s=new Scanner(IntPtr.Zero)){Console.Write(s.List());return 0;}}
            if(args.Contains("--scan")||args.Contains("--probe")){
                int i=Array.IndexOf(args,"--batch");
                string batch=i>=0&&i+1<args.Length?args[i+1]:null;
                if(!args.Contains("--probe"))ScanBatch.FileName(batch??"",1);
                int dpi=600,di=Array.IndexOf(args,"--dpi");
                if(di>=0&&(di+1>=args.Length||!int.TryParse(args[di+1],out dpi)||(dpi!=300&&dpi!=600)))throw new ArgumentException("Choose 300 or 600 DPI.");
                int limit=-1,li=Array.IndexOf(args,"--limit");
                if(li>=0&&(li+1>=args.Length||!int.TryParse(args[li+1],out limit)||limit<1||limit>750))throw new ArgumentException("Invalid section limit.");
                using(var f=new System.Windows.Forms.Form{ShowInTaskbar=false,Text="Binder Wisp"}){
                    using(var s=new Scanner(f.Handle))s.Run(Path.Combine(root,"Scanned Cards"),args.Contains("--manual"),args.Contains("--probe"),batch,limit,dpi,args.Contains("--foil-duplex"));
                }
                return 0;
            }
            bool test=args.Contains("--test");
            using(var guard=new Mutex(false,@"Local\Cardfolio_"+Catalog.Hash(System.Text.Encoding.UTF8.GetBytes(root.ToUpperInvariant())).Substring(0,16))){
                bool owns=false;
                if(!test)try{owns=guard.WaitOne(0);}catch(AbandonedMutexException){owns=true;}
                if(!test&&!owns){
                    if(args.Contains("--release-verified")){Console.WriteLine("Close Binder Wisp before cleanup.");return 2;}
                    if(args.Contains("--share-scans")){Console.WriteLine("Binder Wisp is open. Scan sharing runs on next launch.");return 2;}
                    if(args.Contains("--consolidate")){Console.WriteLine("Binder Wisp is open. Consolidation will run at next launch.");return 2;}
                    MessageBox.Show("Binder Wisp is already open.","Binder Wisp");return 0;
                }
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                bool interactive=!test&&!args.Any(a=>a=="--share-scans"||a=="--release-verified"||a=="--consolidate");
                
                var catalog=Catalog.Load(test?Path.Combine(Path.GetTempPath(),"BinderWisp-Public-Test-"+Guid.NewGuid().ToString("N")):root);
                if(!test&&args.Contains("--share-scans")){
                    var report=ScanSharing.Optimize(catalog,catalog.Cards);
                    Console.WriteLine(report);guard.ReleaseMutex();return report.skipped==0?0:3;
                }
                if(args.Contains("--release-verified")){Console.WriteLine(ReleaseVerified(catalog,catalog.Cards,a=>{a();return true;},false));return 0;}
                catalog.PrepareScryfall();
                if(!test){
                    if(catalog.ReviewEveryScan)foreach(var pending in catalog.Live.Where(c=>!c.Verified))pending.RequireApproval();
                    catalog.Book=new PrintingBook(catalog.ScryfallFolder);
                    try{catalog.Titles=ManaPool.Load(catalog.Data);}
                    catch(Exception){catalog.Titles=new ManaPool();}
                }
                int merged=test?0:catalog.Consolidate();
                if(!test&&args.Contains("--consolidate")){Console.WriteLine("Entries combined: "+merged+"   Verified: "+catalog.Live.Count(c=>c.Verified));guard.ReleaseMutex();return 0;}

                var main=new MainApp(catalog);
                if(test){main.Test();return 0;}
                try{app.MainWindow=main.win;app.ShutdownMode=ShutdownMode.OnMainWindowClose;main.win.WindowState=WindowState.Maximized;app.Run(main.win);}finally{guard.ReleaseMutex();}
            }
            return 0;
        }catch(Exception e){
            if(args.Contains("--probe")||args.Contains("--test")||args.Contains("--sources")||args.Contains("--consolidate")||args.Contains("--share-scans"))Console.WriteLine(e.ToString());
            else MessageBox.Show(e.Message+(args.Contains("--scan")?"\n\nYou can also save PDF or JPEG scans into Scanned Cards from Epson Scan 2.":""),"Binder Wisp",MessageBoxButton.OK,MessageBoxImage.Warning);
            return 1;
        }
    }

    Window win;
    Catalog cat;
    T Find<T>(string n) where T:FrameworkElement{return (T)win.FindName(n);}
    Btn Button(string n){return Find<Btn>(n);}
    TextBlock Label(string n){return Find<TextBlock>(n);}
    Style StyleOf(string key){return (Style)win.Resources[key];}
    static SolidColorBrush Ink(string hex){var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);b.Freeze();return b;}
    static TextBlock Txt(string text,int size=14,string color="#EDEDF6",bool bold=false){
        return new TextBlock{Text=text,Foreground=Ink(color),FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    static void Dock(DockPanel panel,UIElement child,Dock side){DockPanel.SetDock(child,side);panel.Children.Add(child);}
    static Visibility Visible(bool value){return value?Visibility.Visible:Visibility.Collapsed;}
    static BitmapImage Picture(string file,int rotation,int width){
        var image=new BitmapImage();image.BeginInit();
        image.CacheOption=BitmapCacheOption.OnLoad;
        if(width>0)image.DecodePixelWidth=width;
        image.Rotation=(Rotation)(rotation/90);
        using(var s=File.OpenRead(file)){image.StreamSource=s;image.EndInit();}
        image.Freeze();return image;
    }
    string section="All cards",set="";
    int page=0;const int limit=60;
    List<Card> matches=new List<Card>();
    WrapPanel tiles;
    ComboBox types,rarity,sort;
    Box search;
    string activeImport="";
    bool busy,scanning,resetting;
    DispatcherTimer watch=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
    Dictionary<string,string> known=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    Dictionary<string,BitmapImage> cache=new Dictionary<string,BitmapImage>();
    Queue<string> jobs=new Queue<string>();
    static string[] typesList={"All types","Artifact","Battle","Creature","Enchantment","Instant","Land","Planeswalker","Sorcery","Token","Kindred","Other","Commander",PauperType};
    static string[] rarities={"All rarities","Common","Uncommon","Rare","Mythic","Special","Promo","Land","Bonus","Unknown"};
    readonly DispatcherTimer searchDelay=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(160) };
    public MainApp(Catalog catalog){
        cat=catalog;
        commanders=CommanderIndex.Load(cat.ScryfallFolder);nextCommanderCheck=commanders.AsOf.AddDays(7);
        sets=SetDirectory.Load(cat.ScryfallFolder);nextSets=SetDirectory.NextCheck(cat.ScryfallFolder);
        foreach(var kv in cat.Watched)known[Path.Combine(cat.Inbox,kv.Key)]=kv.Value;
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Shell.xaml"))win=(Window)XamlReader.Load(s);
        win.Width=Math.Min(win.Width,SystemParameters.WorkArea.Width);
        win.Height=Math.Min(win.Height,SystemParameters.WorkArea.Height);
        search=Find<Box>("Search");tiles=Find<WrapPanel>("Tiles");
        types=Find<ComboBox>("Types");rarity=Find<ComboBox>("Rarity");sort=Find<ComboBox>("Sort");
        types.ItemsSource=typesList;rarity.ItemsSource=rarities;foreach(var option in new[]{"Name   A-Z","Name   Z-A","Recently added","Set & number","Card type","Rarity","Most copies","Highest price","Lowest price","Highest value"})sort.Items.Add(option);
        types.SelectedIndex=rarity.SelectedIndex=sort.SelectedIndex=0;
        foreach(var box in new[]{types,rarity,sort})box.SelectionChanged+=delegate{Filter();};
        searchDelay.Tick+=delegate{Filter(true);};
        search.TextChanged+=delegate{
            searchDelay.Stop();
            if(search.IsKeyboardFocusWithin && search.Text.Length>0)searchDelay.Start();
            else Filter(true);
        };
        win.Closed+=delegate{searchDelay.Stop();};
        Button("SearchList").Click+=delegate{EditSearchList();};
        DataObject.AddPastingHandler(search,(sender,e)=>{
            if(!SupportsListSearch()||!e.DataObject.GetDataPresent(DataFormats.UnicodeText))return;
            var text=e.DataObject.GetData(DataFormats.UnicodeText) as string;
            if(text!=null&&text.TrimEnd().IndexOfAny(new[]{'\r','\n'})>=0){e.CancelCommand();ApplyList(text);}
        });
        Button("Clear").Click+=delegate{ApplyList("");search.Focus();};
        Button("Reset").Click+=delegate{Reset();};
        Button("Prev").Click+=delegate{page--;Draw();};
        Button("Next").Click+=delegate{page++;Draw();};
        Button("Bin").Click+=delegate{Navigate("Removed","");};
        Button("Compare").Click+=delegate{deferredPairs.Clear();ReviewCopies();};
        Button("RetryReview").Click+=delegate{RetryReviewBatch();};
        Button("Verify").Click+=delegate{VerifyCollection(true);};
        SetListChanged+=delegate{Refresh();};
        Button("Import").Click+=delegate{
            var dialog=new OpenFileDialog{Title="Import scans",Multiselect=true,Filter="Scans|*.pdf;*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff",InitialDirectory=cat.Inbox};
            if(dialog.ShowDialog(win)==true)QueueImports(dialog.FileNames);
        };
        
        win.PreviewKeyDown+=(sender,e)=>{if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){search.Focus();search.SelectAll();e.Handled=true;}};
        Button("Folder").ToolTip=cat.Inbox;
        Button("Folder").Click+=delegate{Try(()=>Process.Start("explorer.exe","\""+cat.Inbox+"\""));};
        Button("Toggle").Click+=delegate{Try(()=>{cat.Auto=!cat.Auto;cat.Save();Refresh();CheckInbox();});};
        Button("Export").Click+=delegate{
            var dialog=new SaveFileDialog{Filter="CSV file|*.csv",FileName=(Trading?"Trade Binder ":"Binder Wisp ")+DateTime.Today.ToString("yyyy-MM-dd")+".csv"};
            if(dialog.ShowDialog(win)==true)Try(()=>{
                if(Trading)Catalog.ExportTrades(dialog.FileName,matches,tradeCopies,prices);
                else cat.Export(dialog.FileName,matches,prices);
                Status("Exported "+matches.Count+" entries.");
            });
        };
        Button("Webcam").Click+=delegate{Scan(true);};
        Button("Scan").Click+=delegate{Scan();};
        win.PreviewDragOver+=(o,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        win.PreviewDrop+=(o,e)=>{var paths=e.Data.GetData(DataFormats.FileDrop) as string[];if(paths!=null)QueueImports(paths);e.Handled=true;};
        win.PreviewKeyDown+=(o,e)=>{
            if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){search.Focus();search.SelectAll();e.Handled=true;}
            if(e.Key==Key.Escape){if(selecting)SetSelecting(false);else Reset();}
        };
        Find<WrapPanel>("Tools").SizeChanged+=delegate{SizeSearch();};
        InitPauper();
        Find<ScrollViewer>("Scroll").SizeChanged+=delegate{SizeTiles();};
        var approval=Find<CheckBox>("ReviewEveryScan");
        approval.IsChecked=cat.ReviewEveryScan;
        approval.Click+=delegate{
            bool previous=cat.ReviewEveryScan;
            cat.ReviewEveryScan=approval.IsChecked==true;
            try{cat.Save();}catch(Exception e){cat.ReviewEveryScan=previous;approval.IsChecked=previous;Status("Could not save scan preference. "+e.Message);}
        };
        Button("AddByHand").Click+=delegate{Try(AddByHand);};
        Button("StorageSetup").Click+=delegate{Try(StorageSetup);};
        InitStorage();
        Button("RecognitionSetup").Click+=delegate{Try(()=>LocalRecognition.Configure(win));};
        InitMusic();
        if(cat.Root==root) win.Loaded+=delegate{ReleaseUpdates.Check(win);};
        InitBinder();
        Button("BinderPdf").Click+=delegate{ExportBinderPdf();};

        InitCompletion();
        InitPrices();
        win.Loaded+=delegate{SizeTiles();CheckInbox();watch.Start();CheckPrices();CheckSets();CheckCommanders();};
        win.ContentRendered+=delegate{ScheduleComparison();if(cat.Root==root){cat.InventorySaved+=CleanVerifiedScans;CleanVerifiedScans();LoadOracleTags(false);}};
        watch.Tick+=delegate{CheckInbox();CheckPrices();CheckSets();CheckCommanders();};
        win.Closing+=(o,e)=>{if(busy||scanning){e.Cancel=true;Status("Finish the current scan or import before closing.");}else watch.Stop();};
        Refresh();Status("Drop a PDF or image here to add cards.");
    }
    async void ShareExistingScans(){
        var snapshot=cat.Cards.ToArray();
        try{
            var report=await Task.Run(()=>ScanSharing.Optimize(cat,snapshot));
            Button("Folder").ToolTip="Open Scanned Cards\nLast startup check · "+report+"\nEditing a shared image in place affects both folders.";
            if((report.linked>0||report.skipped>0)&&!busy&&!scanning)Status(report.ToString());
        }catch(Exception e){Button("Folder").ToolTip="Scan sharing unavailable. "+e.Message;}
    }
    void Try(Action action){try{action();}catch(Exception e){MessageBox.Show(win,e.Message,"Binder Wisp",MessageBoxButton.OK,MessageBoxImage.Warning);}}
    void Status(string msg){Label("Status").Text=msg;Label("Status").ToolTip=msg;}
    static string Stamp(string path){var f=new FileInfo(path);return f.Length+"-"+f.LastWriteTimeUtc.Ticks;}
    void CheckInbox(){
        if(!cat.Auto||busy||scanning||(!win.IsEnabled&&!verifying))return;
        try{
            var paths=Directory.GetFiles(cat.Inbox).Where(Catalog.Supported).Where(p=>!known.ContainsKey(p)||known[p]!=Stamp(p))
                .Where(p=>DateTime.UtcNow-File.GetLastWriteTimeUtc(p)>TimeSpan.FromSeconds(2)).OrderBy(p=>p).ToList();
            var ready=new List<string>();
            foreach(var p in paths){try{using(File.Open(p,FileMode.Open,FileAccess.Read,FileShare.None))ready.Add(p);}catch(IOException){}}
            if(ready.Count>0)QueueImports(ready,true);
        }catch(Exception e){Status("Folder unavailable. "+e.Message);}
    }
    async void QueueImports(IEnumerable<string> paths,bool automatic=false){await ImportQueued(paths,automatic);}
    async Task ImportQueued(IEnumerable<string> paths,bool automatic=false){
        foreach(var p in paths.Where(Catalog.Supported))if(!string.Equals(p,activeImport,StringComparison.OrdinalIgnoreCase)&&!jobs.Contains(p))jobs.Enqueue(p);
        if(busy)return;
        if(jobs.Count==0){Status("Choose a PDF, JPEG, PNG, BMP or TIFF.");return;}
        busy=true;int count=0,skipped=0,merged=0;var failures=new List<string>();
        while(jobs.Count>0){
            var path=jobs.Dequeue();activeImport=path;
            try{
                known[path]=Stamp(path);
                var added=await Task.Run(()=>cat.Import(path,msg=>win.Dispatcher.BeginInvoke(new Action(()=>Status(msg)))));
                if(added.Count==0){skipped++;capturedLocations.Remove(path);continue;}
                foreach(var entry in added){
                    entry.Name=oracleTags.CorrectTitle(entry.Name);

                }
                merged+=cat.Commit(added.Select(cat.ReviewScan).ToList(),string.Equals(Path.GetDirectoryName(path),cat.Inbox,StringComparison.OrdinalIgnoreCase)?known[path]:null);count+=added.Count;capturedLocations.Remove(path);
                Refresh();
            }catch(Exception e){failures.Add(Path.GetFileName(path)+"  "+e.Message);}
        }
        activeImport="";busy=false;
        if(count>0)RecordPrices();
        if(failures.Count>0){Status("Import failed. "+string.Join("\n",failures));if(!automatic)MessageBox.Show(win,string.Join("\n",failures),"Check these scans");}
        else if(count>0||!automatic)Status((count>0?"Added "+count+" "+(count==1?"card":"cards")+".  ":"")+
            (merged>0?merged+(merged==1?" copy":" copies")+" added to existing quantities.  ":"")+(skipped>0?skipped+" already imported.":""));
        if(count>0)ScheduleComparison();
    }
    async void Scan(bool webcam=false){
        if(scanning)return;
        if(busy&&(!capturedLocations.ContainsKey(activeImport)||jobs.Any(p=>!capturedLocations.ContainsKey(p)))){Status("Finish the current file import before starting a scan.");return;}
        bool manual=!webcam&&(Keyboard.Modifiers & ModifierKeys.Shift)!=0;
        scanning=true;Button("Scan").IsEnabled=false;
        try{
            var choice=ChooseBatch(manual,null,webcam);
            if(choice==null)return;
            if(webcam){WebcamBatch(choice);return;}
            await ScanSections(choice.Item1,choice.Item2,choice.Item3,manual,choice.Item4,choice.Item5,choice.Item6);
        }catch(Exception e){Status(e.Message);}
        finally{scanning=false;Button("Scan").IsEnabled=true;ScheduleComparison();}
    }
    Dictionary<Card,TradingPanel.Entry> friendRows;
    string friendName;
    void BrowseFriend(string name,TradingPanel.Entry[] entries,bool collection){
        var rows=new Dictionary<Card,TradingPanel.Entry>();
        foreach(var e in entries){
            var p=new ScryfallCard{id=e.id,set=e.code??"",set_name=e.set,collector_number=e.number,name=e.name,type_line=e.type,rarity=e.rarity,oracle_text=e.rules};
            var c=new Card{Name=e.name??"",Set=e.code??"",Number=e.number??"",Rarity=p.Rarity,Type=e.type??"",Finish=e.finish??"",Condition=e.condition,Quantity=e.qty,Reference=p,Text=e.rules??""};
            rows.Add(c,e);
        }
        selecting=false;selectedCards.Clear();friendRows=rows;friendName=name;section=collection?"All cards":Binder;set="";sectionTab=null;locationTab=null;letterTab=null;
        Reset();Refresh();
    }
    int? DisplayCents(Card c){return friendRows==null?prices.Cents(c):friendRows[c].cents;}
    void Navigate(string target,string code){
        friendRows=null;friendName=null;
        if(set!=code)completionPinned=false;
        sectionTab=null;locationTab=null;letterTab=null;Find<ScrollViewer>("LocationHost").ScrollToTop();
        if(target=="Storage"&&!cat.KnownLocations().Any(v=>!Storage.IsDeck(v)))locationTab="";
        if(section=="Removed"||target=="Removed"||Trading!=(target==Binder)){selecting=false;selectedCards.Clear();}
        if(!busy&&!scanning){
            if(target=="Removed")Status("Open a card to restore or permanently delete it. Use Select cards to delete several at once.");
            else if(section=="Removed")Status("Drop a PDF or image here to add cards.");
        }
        section=target;set=code;Reset();Refresh();
        if(Trading)search.Focus();
        if(set!=""&&cat.Book!=null&&cat.Book.Local(set)==null)ScheduleComparison();
    }
    void Reset(){listNames.Clear();listText="";resetting=true;search.Clear();types.SelectedIndex=rarity.SelectedIndex=0;resetting=false;Filter();}
    string FullSet(string code){
        var title=sets.NameOf(code);
        if(!string.IsNullOrEmpty(title))return title;
        var entry=cat.Live.FirstOrDefault(c=>c.Set==code&&c.Verified);
        return entry==null?code:entry.Reference.set_name;
    }
    void Nav(string name,string glyph,int count,string code=""){
        var active=section==name&&set==code;
        string color=active?"#F2D9A6":"#C6C6D3";
        var row=new DockPanel();
        var symbol=Txt(glyph,16,color);symbol.FontFamily=new FontFamily("Segoe MDL2 Assets");symbol.Margin=new Thickness(0,0,12,0);
        Dock(row,symbol,System.Windows.Controls.Dock.Left);
        if(count>=0)Dock(row,Txt(count.ToString(),13,active?"#DFC89D":"#9C9CAE"),System.Windows.Controls.Dock.Right);
        var label=Txt(code==""?name:FullSet(code),14,color,true);
        label.TextWrapping=TextWrapping.Wrap;label.Margin=new Thickness(0,0,6,0);
        row.Children.Add(label);
        var button=new Btn{Content=row,Style=StyleOf("Flat"),Margin=new Thickness(0,0,0,3),Background=Ink(active?"#31463E":"#0017181F")};
        if(code!="")button.ToolTip=FullSet(code)+"  ·  "+code;
        button.Click+=delegate{Navigate(name,code);};
        Find<StackPanel>(code!=""?"Sets":name==Binder||name=="Decks"||name=="YouTube"?"Nav":"CollectionNav").Children.Add(button);
    }
    void Refresh(){
        ShowDeckRatings();
        Find<StackPanel>("ArchPanel").Visibility=Visible(section=="Decks");
        if(DeckLibrary)RefreshDeckShelf();else Find<StackPanel>("ArchPanel").Visibility=Visibility.Collapsed;
        Button("Compare").Visibility=Visible(cat.Comparisons().Any());
        Button("RetryReview").Visibility=Visible(friendRows==null&&section=="Needs review"&&cat.Live.Any(c=>c.NeedsAttention));
        Button("Verify").Visibility=Visible(cat.Live.Any(c=>!c.Verified));
        Find<StackPanel>("CollectionNav").Children.Clear();Find<StackPanel>("Nav").Children.Clear();Find<StackPanel>("Sets").Children.Clear();
        Nav("All cards","\uE80A",cat.Live.Sum(c=>c.Quantity));
        Nav("Favorites","\uE734",cat.Live.Where(c=>c.Star).Sum(c=>c.Quantity));
        RefreshBinder();
        Nav("Storage","\uE7B8",cat.Live.Where(c=>!string.IsNullOrEmpty(c.Location)&&!Storage.IsDeck(c.Location)).Sum(c=>c.Quantity));
        Nav("Decks","\uE8F1",DeckCount());
        Nav("YouTube","\uE189",-1);
        ShowMusicPage(section=="YouTube");
        Nav("Collection insights","\uE9D9",-1);
        ShowInsights();
        Nav("Verified","\uE73E",cat.Live.Where(c=>c.Verified).Sum(c=>c.Quantity));
        Nav("Needs review","\uE7BA",cat.Live.Where(c=>c.NeedsAttention).Sum(c=>c.Quantity));
        foreach(var g in cat.Live.Where(c=>c.Set!="").GroupBy(c=>c.Set,StringComparer.OrdinalIgnoreCase).OrderByDescending(g=>g.Sum(c=>c.Quantity)).ThenBy(g=>FullSet(g.Key)))Nav("Set","\uE8F1",g.Sum(c=>c.Quantity),g.Key);
        Label("AutoText").Text=cat.Auto?"Auto-import on":"Auto-import off";
        Find<System.Windows.Shapes.Ellipse>("Lamp").Fill=Ink(cat.Auto?"#72DCB8":"#A5A4B1");
        Label("Heading").Text=(friendRows==null?"":friendName+"  /  ")+(set==""?section:FullSet(set));
        if(section=="Decks")Label("Heading").Text=DeckLibrary?"My decks":locationTab.Substring(5);
        Find<WrapPanel>("Tools").Visibility=Visible(!DeckLibrary);
        foreach(var action in new[]{"SelectCards","Import","Scan","Export","AddByHand"})Button(action).Visibility=Visible(friendRows==null&&section!="YouTube");
        if(DeckLibrary)Button("SelectCards").Visibility=Visibility.Collapsed;
        Find<CheckBox>("TradeLands").Visibility=Visible(friendRows==null);win.AllowDrop=friendRows==null&&section!="YouTube";
        win.Title="Binder Wisp  ·  "+Label("Heading").Text;
        Button("Bin").Background=Ink(section=="Removed"?"#31463E":"#0017181F");
        UpdateCompletion();
        Filter();
    }
    void Filter(bool searchOnly=false){
        if(resetting)return;
        searchDelay.Stop();
        var query=search.Text;
        bool listActive=SupportsListSearch()&&listNames.Count>0;
        Button("SearchList").Visibility=Visible(SupportsListSearch());
        Button("SearchList").Content=listActive?"Edit list ("+listNames.Count+")":"Search list";
        Label("Hint").Visibility=Visible(query.Length==0);
        Button("Clear").Visibility=Visible(query.Length>0||listActive);
        Button("Reset").Visibility=Visible(listActive||query.Length>0||types.SelectedIndex>0||rarity.SelectedIndex>0);
        var list=(friendRows==null?cat.Cards.AsEnumerable():friendRows.Keys.AsEnumerable()).Where(c=>c.Removed==(section=="Removed")&&(section!="Favorites"||c.Star)&&(section!="Verified"||c.Verified)&&(section!="Needs review"||c.NeedsAttention)&&(set==""||set==c.Set));
        if(Trading&&friendRows==null)list=list.Where(tradeCopies.ContainsKey);
        list=FilterLocations(list);
        var type=types.SelectedItem as string??"All types";
        if(type=="Commander" && sort.Items.Count==10){
            sort.Items.Add("Most popular commander");sort.Items.Add("Least popular commander");
        }else if(type!="Commander" && sort.Items.Count>10){
            resetting=true;
            try{
                if(sort.SelectedIndex>=10)sort.SelectedIndex=0;
                sort.Items.RemoveAt(11);sort.Items.RemoveAt(10);
            }finally{resetting=false;}
        }
        if(!searchOnly)UpdateSetTabs(list,type);
        if(listActive)list=list.Where(InSearchList);
        list=SearchResults(list,query);
        if(types.SelectedIndex>0)list=list.Where(c=>friendRows!=null&&(friendRows[c].types??new string[0]).Contains(type)||HasType(c,type));
        if(rarity.SelectedIndex>0)list=list.Where(c=>(c.Rarity==""?"Unknown":c.Rarity)==(string)rarity.SelectedItem);
        var sorted=list.OrderBy(c=>c.Display);
        switch(sort.SelectedIndex){
            case 1:sorted=list.OrderByDescending(c=>c.Display);break;
            case 2:sorted=list.OrderByDescending(c=>c.ExtraScans.Select(scan=>scan.Added).Concat(new[]{c.Added}).Max());break;
            case 3:sorted=list.OrderBy(c=>c.Set).ThenBy(c=>c.Number.PadLeft(6,'0'));break;
            case 4:sorted=list.OrderBy(c=>c.Type).ThenBy(c=>c.Name);break;
            case 5:sorted=list.OrderBy(c=>Array.IndexOf(rarities,c.Rarity)).ThenBy(c=>c.Name);break;
            case 6:sorted=list.OrderByDescending(VisibleCopies).ThenBy(c=>c.Name);break;
            case 7:sorted=list.OrderByDescending(c=>DisplayCents(c)).ThenBy(c=>c.Name);break;
            case 8:sorted=list.OrderBy(c=>DisplayCents(c)??int.MaxValue).ThenBy(c=>c.Name);break;
            case 10:sorted=list.OrderBy(c=>CommanderRank(c)??int.MaxValue).ThenBy(c=>c.Display);break;
            case 11:sorted=list.OrderByDescending(c=>CommanderRank(c)??0).ThenBy(c=>c.Display);break;
            case 9:sorted=list.OrderByDescending(c=>(long?)DisplayCents(c)*VisibleCopies(c)).ThenBy(c=>c.Name);break;
        }
        matches=sorted.ToList();
        int n=matches.Sum(c=>VisibleCopies(c)),u=matches.Where(c=>c.Name!="").Select(c=>c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count(),s=matches.Where(c=>c.Set!="").Select(c=>c.Set).Distinct().Count();
        Label("Stats").Text=n+(n==1?" card":" cards")+"    ·    "+u+(u==1?" unique name":" unique names")+
            (set==""?"    ·    "+s+(s==1?" set":" sets"):"");
        if(Trading)Label("Stats").Text=n+" available    ·    "+u+(u==1?" card name":" card names");
        UpdateValue(n);
        page=0;Draw();
    }
    void SizeTiles(){
        if(OpenPhysicalDeck&&deckStacks)return;
        var width=Find<ScrollViewer>("Scroll").ActualWidth-19;
        if(width<50)return;
        int cols=Math.Max(1,(int)Math.Round(width/(DeckLibrary?330.0:section=="Decks"?180.0:225.0)));
        double size=Math.Floor(width/cols);
        foreach(FrameworkElement t in tiles.Children){
            t.Width=size-14;
            if(DeckLibrary)continue;
            var frame=t.Tag as Border;if(frame==null)continue;frame.Height=Math.Round((size-34)*1.39);
        }
    }
    void Draw(){
        activeDeckCommander=OpenPhysicalDeck?cat.AssignedCommander(locationTab,cat.Live):null;
        selectionMarks.Clear();
        tiles.Children.Clear();Find<ScrollViewer>("Scroll").ScrollToTop();
        int pages=Math.Max(1,(matches.Count+limit-1)/limit);
        page=Math.Max(0,Math.Min(pages-1,page));
        Find<StackPanel>("Pages").Visibility=Visible(pages>1);
        Button("Prev").IsEnabled=page>0;Button("Next").IsEnabled=page<pages-1;
        Label("PageLabel").Text=(page+1)+" / "+pages;
        Find<StackPanel>("Empty").Visibility=Visible(matches.Count==0);
        Label("EmptyTitle").Text=friendRows!=null?"No matching cards":!cat.Cards.Any()?"Start your collection":section=="Needs review"?"No scans to review":"No cards here";
        Label("EmptyBody").Text=friendRows!=null?"Try changing your filters.":!cat.Cards.Any()?"Scan a card or drop a file here. Use one card front per page.":"Try another search or collection view.";
        Button("Export").IsEnabled=matches.Any();
        if(section=="Removed"){
            bool filtered=cat.Cards.Any(c=>c.Removed);
            Label("EmptyTitle").Text=filtered?"No matching cards":"Removed is empty";
            Label("EmptyBody").Text=filtered?"Try clearing your filters.":"Cards you remove can be restored or permanently deleted here.";
        }
        if(Trading&&friendRows==null){
            Label("EmptyTitle").Text=tradeCopies.Count==0?"No extras yet":"No matching extras";
            Label("EmptyBody").Text=tradeCopies.Count==0?"Verified duplicates outside decks appear here automatically.":"Try a shorter name or clear your filters.";
        }
        UpdateSelection();
        if(section=="Storage"||section=="Decks"){
            Label("EmptyTitle").Text=locationTab==""?"No unassigned cards":section=="Decks"?"No deck cards here":"No stored cards here";
            Label("EmptyBody").Text=search.Text!=""||types.SelectedIndex>0||rarity.SelectedIndex>0?"Try clearing your filters.":locationTab==""?"Cards without a location appear here.":"Choose a destination when scanning, or use Select cards in All cards.";
        }
        var deckInspect=Find<StackPanel>("DeckInspect");
        deckInspect.Visibility=Visible(OpenPhysicalDeck&&deckStacks&&matches.Count>0);
        if(OpenPhysicalDeck&&deckStacks){DrawDeckStacks();return;}
        deckInspect.Children.Clear();
        if(DeckLibrary){DrawDeckLibrary();return;}
        foreach(var card in matches.Skip(page*limit).Take(limit))tiles.Children.Add(Tile(card));
        SizeTiles();
    }
    static Btn GalleryButton(StackPanel layout){return new Btn{Content=layout,HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,0,14,16),Background=Ink("#202C2C"),BorderBrush=Ink("#374847"),Padding=new Thickness(9)};}
    Btn Tile(Card c){
        var layout=new StackPanel();
        var frame=new Border{CornerRadius=new CornerRadius(8),Background=Ink("#0D0E13")};
        if(friendRows!=null){
            var uri=friendRows[c].ImageUri;
            if(uri!=null)frame.Child=new FinishImage(c){Source=new BitmapImage(new Uri(uri)),Stretch=Stretch.Uniform};
            else frame.Child=Txt("Image unavailable",13);
        }else         try{
            var key=c.Verified?"scryfall-"+c.Reference.id:c.File+c.Rotation;
            if(!cache.ContainsKey(key)){if(cache.Count>=160)cache.Clear();cache[key]=DisplayPicture(c,c,340);}
            var img=new FinishImage(c){Source=cache[key],Stretch=Stretch.Uniform};
            if(c.Verified&&!File.Exists(Path.Combine(cat.ScryfallFolder,"CardFaces",c.Reference.id+"-0.jpg")))ShowPrint(img,c.Reference,0,()=>cache.Remove(key));
            RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);
            frame.Child=img;
        }catch{if(c.Verified){var img=new FinishImage(c){Stretch=Stretch.Uniform};frame.Child=img;ShowPrint(img,c.Reference);}else frame.Child=Txt("Scan unavailable");}
        var preview=new Grid();preview.Children.Add(frame);
        if(section=="Decks"){
            layout.Children.Add(preview);
            var compact=GalleryButton(layout);compact.Padding=new Thickness(2);compact.Tag=frame;
            compact.ToolTip=c.Display+"   "+c.Printing+"   ("+c.Quantity+")";
            System.Windows.Automation.AutomationProperties.SetName(compact,c.Display);
            BindSelection(compact,preview,c);
            bool designated=c==activeDeckCommander;
            var command=new MenuItem{Header=designated?"Clear commander":"Set as commander"};
            compact.ContextMenu=new ContextMenu();compact.ContextMenu.Items.Add(command);
            command.Click+=delegate{Try(()=>{cat.SetDeckCommander(locationTab,designated?null:c);Refresh();});};
            return compact;
        }
        var flags=FormatTags(c,false);
        if(flags.Children.Count>0){
            flags.VerticalAlignment=VerticalAlignment.Center;flags.HorizontalAlignment=HorizontalAlignment.Left;
            preview.Children.Add(flags);
        }
        layout.Children.Add(preview);
        var title=new DockPanel{Margin=new Thickness(3,10,2,0)};
        var badge=Txt(c.Verified?"✓":c.MatchNeeded?"?":"…",13,c.Verified?"#88F1CC":"#F9C878",true);
        badge.HorizontalAlignment=HorizontalAlignment.Center;
        var tag=new Border{CornerRadius=new CornerRadius(10),Width=20,Height=20,Child=badge,Background=Ink(c.Verified?"#1E423E":"#4A392A"),
            Margin=new Thickness(4,0,0,0),ToolTip=c.Verified?"Verified with Scryfall":c.MatchNeeded?"Review Scryfall match":"Waiting for Scryfall"};
        System.Windows.Automation.AutomationProperties.SetName(tag,(string)tag.ToolTip);
        Dock(title,tag,System.Windows.Controls.Dock.Right);
        title.Children.Add(Txt((c.Star?"★  ":"")+c.Display,15,"#F6F5FC",true));layout.Children.Add(title);
        var info=new DockPanel{Margin=new Thickness(3,6,3,3)};
        var qty=Txt(Trading?VisibleCopies(c)+" available":"×"+c.Quantity,13,Trading?"#91EAC8":"#DECBA7",true);
        if(Trading)qty.ToolTip=VisibleCopies(c)+" available from "+c.Quantity+" copies in this entry.";
        if(!Trading)Dock(info,qty,System.Windows.Controls.Dock.Right);
        var r=Txt(c.Review?"Check":c.Rarity,12,c.Review?"#FFBF86":c.Rarity=="Rare"?"#F0C876":c.Rarity=="Mythic"?"#F6865E":c.Rarity=="Uncommon"?"#91CADA":"#B7B8C8");
        r.Margin=new Thickness(0,0,8,0);Dock(info,r,System.Windows.Controls.Dock.Right);
        info.Children.Add(Txt(c.Printing,12,"#A9AABA"));
        layout.Children.Add(info);
        if((string)types.SelectedItem=="Commander"){
            var rank=friendRows==null?CommanderRank(c):friendRows[c].rank;
            var rating=Txt("EDHREC  "+(rank.HasValue?"#"+rank.Value.ToString("N0"):rankInfo),13,"#D7C39E",true);
            rating.ToolTip="Commander popularity on EDHREC. A lower number is more popular.";
            layout.Children.Add(rating);
        }
        var unit=DisplayCents(c);
        var priceLine=new DockPanel{Margin=new Thickness(3,6,3,2),ToolTip=prices.Reason(c)};
        var amount=Txt(unit.HasValue?ManaPool.Money(unit.Value):"—",15,unit.HasValue?"#80E5BE":"#ACBBB5",true);
        Dock(priceLine,amount,System.Windows.Controls.Dock.Right);
        priceLine.Children.Add(Txt(ManaPool.Basis(c),12,"#B9BAD0"));
        layout.Children.Add(priceLine);
        bool assigned=!string.IsNullOrEmpty(c.Location);
        var place=Txt(Storage.Label(c.Location),13,assigned?"#D7C39E":"#999BAD",assigned);
        var locationLine=new DockPanel{Margin=new Thickness(3,5,3,2)};
        if(Trading){
            qty.Margin=new Thickness(6,0,0,0);
            Dock(locationLine,qty,System.Windows.Controls.Dock.Right);
        }
        if(friendRows!=null)place.Text=c.Condition;place.ToolTip=place.Text;locationLine.Children.Add(place);layout.Children.Add(locationLine);
        var btn=GalleryButton(layout);btn.Tag=frame;btn.ToolTip=c.Display+"\n"+c.Type+"\n"+Storage.Label(c.Location)+"\n"+c.Source+"   ·   Page "+c.Page;
        if(friendRows==null)BindSelection(btn,preview,c);
        else{
            btn.ToolTip=c.Display+"  ·  "+c.Printing;
            btn.Click+=delegate{
                var d=Popup(c.Display,860,620);var panel=new DockPanel{Margin=new Thickness(24)};
                var uri=friendRows[c].ImageUri;if(uri!=null)Dock(panel,new FinishImage(c){Source=new BitmapImage(new Uri(uri)),Width=300,Stretch=Stretch.Uniform,Margin=new Thickness(0,0,24,0)},System.Windows.Controls.Dock.Left);
                var details=new StackPanel();details.Children.Add(Txt(c.Display,23,"#F6F5FC",true));
                foreach(var line in new[]{c.Type,friendRows[c].set+"  "+c.Printing,c.Finish+"  ·  "+c.Condition,c.Text}){var text=Txt(line??"",15);text.TextWrapping=TextWrapping.Wrap;text.Margin=new Thickness(0,8,0,0);details.Children.Add(text);}
                panel.Children.Add(new ScrollViewer{Content=details,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});d.Content=panel;d.ShowDialog();
            };
        }
        return btn;
    }
}
