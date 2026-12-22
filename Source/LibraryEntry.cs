using System;using System.Linq;
internal partial class MainApp{
    sealed class TradingPanel{
        public sealed class Entry {
            public string id,key,name,number,set,code,finish,condition,rules,type,rarity;public string[] tags,types;public int? rank;
            public string ImageUri {get{return string.IsNullOrEmpty(id)||id.Length<2?null:"https://cards.scryfall.io/normal/front/"+id[0]+"/"+id[1]+"/"+id+".jpg";}}
            public string Label {get{return ToString();}}
            public int qty;public int? cents;
            public override string ToString(){return name+" · "+set+" #"+number+" · "+finish+" · "+condition+" · "+(cents.HasValue?(cents.Value/100m).ToString("C"):"—")+" · "+qty+" available";}
        }
}
    void Test(){if(cat.Live.Any()||Button("BinderPdf")==null||win.FindName("SyncBinder")!=null)throw new Exception("Public collection isolation check failed");if(Button("AddByHand")==null||Button("StorageSetup")==null)throw new Exception("Public setup controls missing");
        cat.SaveLayout("Binder / Page",new[]{"Blue / 1","Blue / 2"},"Blue / 1");
        var picker=new LocationPicker(this,cat.DefaultPlace);
        if(picker.Value!="Blue / 1"||!picker.choices.Items.Contains("Blue / 2"))throw new Exception("Empty location or default unavailable");
        cat.AddEnteredCard(new Card{Name="Forest",Quantity=2,Location=picker.Value});
        var print=new ScryfallCard{name="Island",id=Guid.NewGuid().ToString(),set="abc",set_name="Test set",collector_number="1",lang="en",rarity="common",type_line="Basic Land — Island"};
        cat.AddEnteredCard(print.Approve(new Card{Quantity=3,Location="Blue / 2",Finish="Nonfoil"}));
        var check=Catalog.Load(cat.Root);
        if(check.StorageLayout!="Binder / Page"||check.DefaultPlace!="Blue / 1"||check.Live.Sum(c=>c.Quantity)!=5||!check.Live.Single(c=>c.Name=="Island").Verified||!check.Live.Single(c=>c.Name=="Forest").AwaitingApproval)throw new Exception("Storage or scannerless entry did not persist");
        Console.WriteLine("PASS new library, custom locations, default, offline entry, selected printing and saved quantities");}
}