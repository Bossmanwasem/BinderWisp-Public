using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Controls;

internal sealed class PauperIndex {
    const string Cache="pauper-commanders.json";
    internal sealed class Snapshot {
        public string date {get;set;}
        public string[] leaders {get;set;}
    }
    internal sealed class Result {public string name {get;set;}}
    readonly HashSet<string> names;
    internal readonly DateTime AsOf;
    PauperIndex(Snapshot snapshot){
        AsOf=DateTime.ParseExact(snapshot.date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal);
        names=new HashSet<string>(snapshot.leaders,StringComparer.OrdinalIgnoreCase);
        if(names.Count<4000||names.Count!=snapshot.leaders.Length||names.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Incomplete Pauper EDH list.");
    }
    internal bool Includes(Card c){return c.Verified&&names.Contains(c.Reference.name);}
    internal static PauperIndex Load(string folder){
        var json=new JavaScriptSerializer();
        PauperIndex seed;
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Pauper.json")))
            seed=new PauperIndex(json.Deserialize<Snapshot>(reader.ReadToEnd()));
        var path=Path.Combine(folder,Cache);
        if(File.Exists(path)){
            try{
                var saved=new PauperIndex(json.Deserialize<Snapshot>(File.ReadAllText(path)));
                if(saved.AsOf>=seed.AsOf&&saved.AsOf<=DateTime.UtcNow)return saved;
            }catch(Exception){ /* Use the bundled list if a refresh was interrupted. */ }
        }
        return seed;
    }
    internal static PauperIndex Download(string folder,Func<string,string> read=null){
        var cards=PrintingBook.Search<Result>("https://api.scryfall.com/cards/search?order=name&unique=cards&q=is%3Apaupercommander",read??PrintingBook.SharedRead);
        var data=new Snapshot{date=DateTime.UtcNow.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),leaders=cards.Select(c=>c.name).ToArray()};
        var index=new PauperIndex(data);
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,Cache),temp=path+".new";
        File.WriteAllText(temp,new JavaScriptSerializer().Serialize(data),new UTF8Encoding(false));
        if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        return index;
    }
}

internal partial class MainApp {
    const string PauperType="Pauper EDH Commanders";
    PauperIndex pauper;
    DateTime nextPauperCheck;
    bool pauperBusy,includeOtherPauper;
    static bool UncommonCreature(Card c){
        if(!string.Equals(c.Rarity,"Uncommon",StringComparison.OrdinalIgnoreCase))return false;
        // Only the front face determines whether a double-faced card starts as a creature.
        var front=(c.Type??"").Split(new[]{" // "},StringSplitOptions.None)[0];
        var kinds=CardTypes(front);
        return kinds.Contains("Creature")&&!kinds.Contains("Token");
    }
    bool PauperCandidate(Card card){
        return UncommonCreature(card)||(includeOtherPauper&&pauper.Includes(card));
    }
    void InitPauper(){
        pauper=PauperIndex.Load(cat.ScryfallFolder);
        nextPauperCheck=pauper.AsOf.AddDays(7);
        var toggle=Find<CheckBox>("OtherPauper");
        toggle.Click+=delegate{
            includeOtherPauper=toggle.IsChecked==true;
            Filter();
            if(includeOtherPauper)CheckPauper(false);
        };
        Button("RefreshCommander").Click+=delegate{
            if((string)types.SelectedItem==PauperType)CheckPauper(true);
            else {CheckRanks(true);CheckCommanders(true);}
        };
    }
    async void CheckPauper(bool manual){
        if(root!=cat.Root||pauperBusy||(!manual&&DateTime.UtcNow<nextPauperCheck))return;
        pauperBusy=true;
        Button("RefreshCommander").IsEnabled=false;
        if(manual)Status("Updating Pauper EDH commanders from Scryfall…");
        try{
            pauper=await Task.Run(()=>PauperIndex.Download(cat.ScryfallFolder));
            nextPauperCheck=DateTime.UtcNow.AddDays(7);
            int previous=page;Filter();page=previous;Draw();
            if(manual)Status("Pauper EDH commanders updated.");
        }catch(Exception){
            nextPauperCheck=DateTime.UtcNow.AddHours(6);
            if(manual)Status("Could not update Pauper EDH commanders. Using the saved list.");
        }finally{
            pauperBusy=false;
            Button("RefreshCommander").IsEnabled=!commanderBusy;
        }
    }
}
