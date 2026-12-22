using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Threading.Tasks;
using Microsoft.Win32;

internal partial class MainApp {
    ManaPool prices=new ManaPool();
    bool priceBusy;
    event Action PricesChanged;
    DateTime nextCheck;
    void InitPrices(){
        Button("Prices").Click+=delegate{
            if((Keyboard.Modifiers&ModifierKeys.Shift)!=0){
                var pick=new OpenFileDialog{Title="Import a Mana Pool singles price export",Filter="Mana Pool JSON|*.json"};
                if(pick.ShowDialog(win)==true)LoadPrices(false,pick.FileName);
            }else LoadPrices(false);
        };
        if(root==cat.Root){
            prices=cat.Titles??new ManaPool();
        }
        nextCheck=prices.CheckedUtc.AddDays(1);
        Label("PriceDate").Text=prices.DateLabel;
    }
    void UpdateValue(int count){
        long total=0;int covered=0;
        foreach(var c in matches){
            int? unit=DisplayCents(c);if(!unit.HasValue)continue;
            int quantity=VisibleCopies(c);
            total+=(long)quantity*unit.Value;covered+=quantity;
        }
        Label("Estimate").Text=covered>0?ManaPool.Money(total):"—";
        Label("Coverage").Text="Mana Pool   ·   "+covered+" of "+count+" priced";
    }
    void CheckPrices(){
        if(root==cat.Root&&win.IsEnabled&&!priceBusy&&DateTime.UtcNow>=nextCheck)LoadPrices(true);
    }
    void RecordPrices(){
        if(!prices.Available)return;
        try{prices.Record(cat.Data,cat.Live);}
        catch(Exception err){Label("PriceDate").ToolTip="History could not be saved. "+err.Message;}
    }
    async void LoadPrices(bool auto,string path=null){
        if(priceBusy)return;
        priceBusy=true;Button("Prices").IsEnabled=false;
        Label("PriceAction").Text=path==null?"Refreshing…":"Reading prices…";
        try{
            var prior=prices;
            var feed=await Task.Run(()=>prior.Refresh(cat.Data,path));
            prices=feed;cat.Titles=feed;
            nextCheck=prices.CheckedUtc.AddDays(1);
            Label("PriceDate").Text=(path==null?"":"File · ")+prices.DateLabel;
            Label("PriceDate").ToolTip="Mana Pool singles • "+prices.AsOf.ToLocalTime().ToString("f")+"\nChecked "+prices.CheckedUtc.ToLocalTime().ToString("f");
            RecordPrices();
            if(PricesChanged!=null)PricesChanged();
            int position=page;Filter();if(position>0){page=position;Draw();}
            if(!busy&&!scanning)Status("Mana Pool prices updated. "+prices.Index.Count.ToString("N0")+" printings in the price list.");
        }catch(Exception err){
            nextCheck=DateTime.UtcNow.AddHours(1);
            string reason=err.GetBaseException().Message;
            Label("PriceDate").Text=prices.Available?"Saved · "+prices.DateLabel:"Prices unavailable";
            Label("PriceDate").ToolTip=reason;
            if(!busy&&!scanning)Status("Could not update prices. "+(prices.Available?"Showing saved prices. ":"")+reason);
            if(!auto)MessageBox.Show(win,reason+"\n\n"+(prices.Available?"Your saved prices are still available. ":"")+"Try again later, or hold Shift and click Refresh prices to import a Mana Pool singles JSON export.","Mana Pool",MessageBoxButton.OK,MessageBoxImage.Information);
        }finally{
            priceBusy=false;Button("Prices").IsEnabled=true;Label("PriceAction").Text="Refresh prices";
        }
    }
}
