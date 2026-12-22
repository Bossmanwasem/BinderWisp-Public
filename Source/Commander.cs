using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Threading.Tasks;

// Name keys cover all reprints. Keep leadership separate from Commander deck
// legality: a banned commander can still be found, and a banned spell isn't a leader.
internal sealed class CommanderIndex {
    const string Cache="commander-status.json";
    internal sealed class Snapshot {
        public string date {get;set;}
        public string[] leaders {get;set;}
        public string[] banned {get;set;}
        public string[] changers {get;set;}
    }
    internal sealed class Eligibility {
        public string commander {get;set;}
    }
    internal sealed class Result {
        public string name {get;set;}
        public string type_line {get;set;}
        public string oracle_text {get;set;}
        public string power {get;set;}
        public string toughness {get;set;}
        public Eligibility legalities {get;set;}
        public bool game_changer {get;set;}
        public Result[] card_faces {get;set;}
        internal bool BannedLeader(){
            var face=card_faces!=null&&card_faces.Length>0?card_faces[0]:this;
            string type=(face.type_line??"").Split(new[]{" // "},StringSplitOptions.None)[0];
            if((face.oracle_text??"").IndexOf("can be your commander",StringComparison.OrdinalIgnoreCase)>=0)return true;
            return type.Contains("Legendary")&&(type.Contains("Creature")||type.Contains("Background")||
                (type.Contains("Artifact")&&face.power!=null&&face.toughness!=null));
        }
    }
    readonly HashSet<string> leaders,banned,changers;
    internal readonly DateTime AsOf;
    static HashSet<string> Names(string[] names,int minimum){
        if(names==null||names.Any(string.IsNullOrWhiteSpace))throw new InvalidDataException("Invalid Commander data.");
        var unique=new HashSet<string>(names,StringComparer.OrdinalIgnoreCase);
        if(unique.Count<minimum)throw new InvalidDataException("Incomplete Commander list.");
        return unique;
    }
    CommanderIndex(Snapshot data){
        AsOf=DateTime.ParseExact(data.date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal);
        leaders=Names(data.leaders,3000);banned=Names(data.banned,20);changers=Names(data.changers,10);
    }
    internal bool Leads(Card c){return c.Verified&&leaders.Contains(c.Reference.name);}
    internal bool Banned(Card c){return c.Verified&&banned.Contains(c.Reference.name);}
    internal bool Changer(Card c){return c.Verified&&changers.Contains(c.Reference.name);}
    internal static CommanderIndex Load(string folder){
        var reader=new JavaScriptSerializer();
        CommanderIndex seed;
        using(var s=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Commander.json")))
            seed=new CommanderIndex(reader.Deserialize<Snapshot>(s.ReadToEnd()));
        var file=Path.Combine(folder,Cache);
        if(File.Exists(file)){
            try{
                var saved=new CommanderIndex(reader.Deserialize<Snapshot>(File.ReadAllText(file)));
                if(saved.AsOf>=seed.AsOf&&saved.AsOf<=DateTime.UtcNow)return saved;
            }catch(Exception){ /* Keep the built-in list if a cache was interrupted. */ }
        }
        return seed;
    }
    internal static Snapshot ReadLists(Func<string,string> read){
        const string url="https://api.scryfall.com/cards/search?order=set&unique=cards&q=";
        var candidates=PrintingBook.Search<Result>(url+"is%3Acommander",read);
        var flags=PrintingBook.Search<Result>(url+"banned%3Acommander%20or%20is%3Agamechanger",read);
        if(candidates.Concat(flags).Any(c=>c==null||c.legalities==null||string.IsNullOrWhiteSpace(c.name)||
            string.IsNullOrEmpty(c.legalities.commander)))throw new InvalidDataException("Missing Commander metadata.");
        var bans=flags.Where(c=>c.legalities.commander=="banned").ToList();
        return new Snapshot{
            date=DateTime.UtcNow.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
            leaders=candidates.Where(c=>c.legalities.commander=="legal"||c.legalities.commander=="banned")
                .Concat(bans.Where(c=>c.BannedLeader())).Select(c=>c.name).Distinct().ToArray(),
            banned=bans.Select(c=>c.name).ToArray(),
            changers=flags.Where(c=>c.game_changer).Select(c=>c.name).ToArray()
        };
    }
    internal static CommanderIndex Download(string folder){
        var data=ReadLists(PrintingBook.SharedRead);
        var index=new CommanderIndex(data);
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,Cache),tmp=path+".new";
        File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(data),new UTF8Encoding(false));
        if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        return index;
    }
}
internal partial class MainApp {
    CommanderIndex commanders;
    DateTime nextCommanderCheck;
    bool commanderBusy;
    async void CheckCommanders(bool manual=false){
        if(root!=cat.Root||commanderBusy||(!manual&&DateTime.UtcNow<nextCommanderCheck))return;
        commanderBusy=true;
        Button("RefreshCommander").IsEnabled=false;
        if(manual)Status("Updating Commander data from Scryfall…");
        try{
            commanders=await Task.Run(()=>CommanderIndex.Download(cat.ScryfallFolder));
            nextCommanderCheck=DateTime.UtcNow.AddDays(7);
            int previous=page;Filter();page=previous;Draw();
            if(manual)Status("Commander data updated.");
        }catch(Exception){
            nextCommanderCheck=DateTime.UtcNow.AddHours(6);
            if(manual)Status("Could not update Commander data. Using the saved list.");
        }finally{commanderBusy=false;Button("RefreshCommander").IsEnabled=!pauperBusy;}
    }
}
