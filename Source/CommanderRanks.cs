using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal partial class MainApp {
    sealed class RankRow {public string name {get;set;} public int? rank {get;set;} public string label {get;set;}}
    class RankPage {public RankRow[] cardviews {get;set;} public string more {get;set;}}
    sealed class RankLists {public RankPage[] cardlists {get;set;}}
    sealed class RankContainer {public RankLists json_dict {get;set;}}
    sealed class RankFeed : RankPage {public RankContainer container {get;set;}}
    internal static Dictionary<string,int> BundledRanks(){
        using(var stream=typeof(MainApp).Assembly.GetManifestResourceStream("EdhrecRanks.json"))
        using(var reader=new StreamReader(stream))
            return new Dictionary<string,int>(DeckJson().Deserialize<Dictionary<string,int>>(reader.ReadToEnd()),StringComparer.OrdinalIgnoreCase);
    }
    Dictionary<string,int> edhRanks=BundledRanks();
    bool rankBusy,rankCacheRead;
    DateTime nextRankCheck;
    string rankInfo="Not listed";
    static Dictionary<string,int> ReadRanks(Func<string,string> read){
        const string pages="https://json.edhrec.com/pages/";
        var json=new JavaScriptSerializer{MaxJsonLength=32000000};
        var root=json.Deserialize<RankFeed>(read(pages+"commanders/year.json"));
        RankPage page=root;
        if(page.cardviews==null)page=root.container.json_dict.cardlists.First(p=>p.cardviews!=null&&p.cardviews.Length>0);
        var seen=new HashSet<string>();var ranks=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        while(true){
            foreach(var row in page.cardviews){
                int rank=row.rank.GetValueOrDefault();
                if(rank<=0)int.TryParse(Regex.Match(row.label??"",@"\bRank\s*#?\s*([\d,]+)",RegexOptions.IgnoreCase).Groups[1].Value.Replace(",",""),out rank);
                if(rank>0&&!string.IsNullOrWhiteSpace(row.name))ranks[row.name]=rank;
            }
            if(string.IsNullOrWhiteSpace(page.more))break;
            var next=new Uri(new Uri(pages),page.more);
            if(next.Scheme!="https"||next.Host!="json.edhrec.com"||!seen.Add(next.AbsoluteUri))throw new InvalidDataException();
            page=json.Deserialize<RankPage>(read(next.AbsoluteUri));
        }
        if(ranks.Count==0)throw new InvalidDataException("Commander rankings unavailable.");
        return ranks;
    }
    static Dictionary<string,int> ReadRankExport(string csv){
        var ranks=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        var values=new Regex("^\x22(\\d+)\x22,\x22[^\x22]*\x22,\x22[^\x22]*\x22,\x22((?:[^\x22]|\x22\x22)*)\x22,");
        using(var reader=new StringReader(csv)){
            string line;
            while((line=reader.ReadLine())!=null){
                var m=values.Match(line);int rank;
                if(!m.Success||!int.TryParse(m.Groups[1].Value,out rank)||rank<=0)continue;
                string name=m.Groups[2].Value.Replace("\"\"","\"");
                if(!ranks.ContainsKey(name))ranks[name]=rank;
            }
        }
        return ranks;
    }
    int? CommanderRank(Card card){
        string name=card.Verified?card.Reference.name:card.Name;
        int rank;
        if(edhRanks.TryGetValue(name,out rank))return rank;
        int split=name.IndexOf(" // ",StringComparison.Ordinal);
        return split>=0&&edhRanks.TryGetValue(name.Substring(0,split),out rank)?(int?)rank:null;
    }
    async void CheckRanks(bool manual=false){
        if(root!=cat.Root||rankBusy)return;
        var path=Path.Combine(cat.ScryfallFolder,"edhrec-commanders.json");
        if(!rankCacheRead){
            rankCacheRead=true;
            if(File.Exists(path))try{
                var saved=DeckJson().Deserialize<Dictionary<string,int>>(File.ReadAllText(path));
                if(saved!=null&&saved.Count>=1000){edhRanks=new Dictionary<string,int>(saved,StringComparer.OrdinalIgnoreCase);nextRankCheck=File.GetLastWriteTimeUtc(path).AddDays(7);rankInfo="Not listed";}
            }catch(Exception){ }
        }
        if(!manual&&DateTime.UtcNow<nextRankCheck)return;
        rankBusy=true;
        try{
            edhRanks=await Task.Run(()=>{
                Func<string,string> download=url=>{
                    System.Net.ServicePointManager.SecurityProtocol|=System.Net.SecurityProtocolType.Tls12;
                    var req=(System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                    req.UserAgent="BinderWisp (Windows card collection)";req.Timeout=req.ReadWriteTimeout=18000;
                    req.AutomaticDecompression=System.Net.DecompressionMethods.GZip|System.Net.DecompressionMethods.Deflate;
                    using(var resp=req.GetResponse())using(var reader=new StreamReader(resp.GetResponseStream()))return reader.ReadToEnd();
                };
                Dictionary<string,int> ranks;
                try{
                    ranks=ReadRanks(url=>{System.Threading.Thread.Sleep(200);return download(url);});
                    if(ranks.Count<1000)throw new InvalidDataException("Incomplete EDHREC rankings.");
                }catch(Exception){
                    var csv=download("https://edhrandomizer.github.io/data/top_commanders_2year.csv");
                    ranks=ReadRankExport(csv);
                    if(ranks.Count<1000)throw new InvalidDataException("Incomplete EDHREC ranking export.");
                }                Directory.CreateDirectory(cat.ScryfallFolder);SaveLinked(path,System.Text.Encoding.UTF8.GetBytes(DeckJson().Serialize(ranks)));return ranks;
            });
            rankInfo="Not listed";nextRankCheck=DateTime.UtcNow.AddDays(7);
        }catch(Exception){rankInfo="Not listed";nextRankCheck=DateTime.UtcNow.AddHours(1);}
        finally{rankBusy=false;if((string)types.SelectedItem=="Commander"){if(sort.SelectedIndex>=10)Filter(true);else Draw();}}
    }
}
