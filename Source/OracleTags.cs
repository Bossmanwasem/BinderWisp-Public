using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class OracleTags {
    internal sealed class Tagging {public string oracle_id {get;set;}}
    internal sealed class Tag {
        public string id {get;set;}
        public string slug {get;set;}
        public string[] aliases {get;set;}
        public string[] child_ids {get;set;}
        public Tagging[] taggings {get;set;}
    }
    internal sealed class Identity {public string name {get;set;} public string oracle_id {get;set;}}
    public Dictionary<string,string[]> Tags=new Dictionary<string,string[]>();
    public Dictionary<string,string> Names=new Dictionary<string,string>();
    public Dictionary<string,string> Aliases=new Dictionary<string,string>();
    Dictionary<string,string> punctuationNames;
    static string OcrKey(string s){return Catalog.Fold(s.Replace(',', 't').Replace('\'','t').Replace('\u2019','t'));}
    internal string CorrectTitle(string scan){
        scan=ScanEvidence.CleanTitle(scan);
        if(Names.Count==0||Names.ContainsKey(scan)||scan.IndexOf("t",StringComparison.OrdinalIgnoreCase)<0)return scan;
        if(punctuationNames==null){
            punctuationNames=new Dictionary<string,string>();
            foreach(var name in Names.Keys){
                var key=OcrKey(name);
                if(punctuationNames.ContainsKey(key))punctuationNames[key]=null;
                else punctuationNames.Add(key,name);
            }
        }
        string official;
        return punctuationNames.TryGetValue(OcrKey(scan),out official)&&official!=null&&
            (official.Contains(",")||official.Contains("'")||official.Contains("\u2019"))?official:scan;
    }
    static readonly string[] empty=new string[0];
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=int.MaxValue};}
    internal string[] For(Card card){
        if(!card.Verified)return empty;
        string id=card.Reference.oracle_id;
        if(string.IsNullOrEmpty(id)&&!Names.TryGetValue(card.Reference.name,out id))return empty;
        string[] values;
        return Tags.TryGetValue(id,out values)?values:empty;
    }
    internal bool Matches(Card card,string query){
        string slug=query.Trim().ToLowerInvariant().Replace(' ','-'),canonical;
        if(Aliases.TryGetValue(slug,out canonical))slug=canonical;
        return Array.BinarySearch(For(card),slug,StringComparer.Ordinal)>=0;
    }
    static IEnumerable<T> Bulk<T>(string type){
        var json=Json();
        var meta=json.Deserialize<Dictionary<string,object>>(PrintingBook.SharedRead("https://api.scryfall.com/bulk-data/"+type));
        var uri=new Uri((string)meta["jsonl_download_uri"]);
        if(uri.Scheme!="https"||uri.Host!="data.scryfall.io")throw new InvalidDataException("Unexpected Scryfall download address.");
        var request=(HttpWebRequest)WebRequest.Create(uri);
        request.UserAgent="Cardfolio/1.7 (MTG collection)";request.Accept="*/*";request.Timeout=60000;
        using(var response=request.GetResponse())
        using(var gzip=new GZipStream(response.GetResponseStream(),CompressionMode.Decompress))
        using(var reader=new StreamReader(gzip)){
            string line;
            while((line=reader.ReadLine())!=null)if(line.Length>0)yield return json.Deserialize<T>(line);
        }
    }
    internal static OracleTags Build(IEnumerable<Tag> source,IEnumerable<Identity> cards){
        var result=new OracleTags();
        var tags=source.ToDictionary(t=>t.id);
        var parents=tags.Values.SelectMany(t=>(t.child_ids??empty).Select(child=>new {child,parent=t.id})).ToLookup(x=>x.child,x=>x.parent);
        var memberships=new Dictionary<string,HashSet<string>>();
        foreach(var tag in tags.Values){
            foreach(var alias in tag.aliases??empty)result.Aliases[alias]=tag.slug;
            var inherited=new HashSet<string>();var pending=new Stack<string>();pending.Push(tag.id);
            while(pending.Count>0){
                var key=pending.Pop();
                if(!inherited.Add(tags[key].slug))continue;
                foreach(var parent in parents[key])pending.Push(parent);
            }
            foreach(var link in tag.taggings??new Tagging[0]){
                if(string.IsNullOrEmpty(link.oracle_id))continue;
                HashSet<string> names;
                if(!memberships.TryGetValue(link.oracle_id,out names))memberships[link.oracle_id]=names=new HashSet<string>();
                names.UnionWith(inherited);
            }
        }
        foreach(var c in cards)if(!string.IsNullOrEmpty(c.name)&&!string.IsNullOrEmpty(c.oracle_id))result.Names[c.name]=c.oracle_id;
        result.Tags=memberships.ToDictionary(p=>p.Key,p=>p.Value.OrderBy(t=>t,StringComparer.Ordinal).ToArray());
        if(result.Tags.Count==0||result.Names.Count==0)throw new InvalidDataException("Scryfall returned an empty tag index.");
        return result;
    }
    internal static OracleTags Read(string path){
        using(var input=File.OpenRead(path))using(var gzip=new GZipStream(input,CompressionMode.Decompress))
        using(var reader=new StreamReader(gzip))return Json().Deserialize<OracleTags>(reader.ReadToEnd());
    }
    internal static OracleTags Download(string path){
        var result=Build(Bulk<Tag>("oracle_tags"),Bulk<Identity>("oracle_cards"));
        var temp=path+".new";
        using(var output=File.Create(temp))using(var gzip=new GZipStream(output,CompressionMode.Compress))
        using(var writer=new StreamWriter(gzip))writer.Write(Json().Serialize(result));
        if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        return result;
    }
}

internal partial class MainApp {
    OracleTags oracleTags=new OracleTags();
    bool tagsBusy;
    string tagState="Loading Scryfall Tagger tags…";
    event Action OracleTagsChanged;
    async void LoadOracleTags(bool force){
        if(tagsBusy)return;
        tagsBusy=true;
        var path=Path.Combine(cat.ScryfallFolder,"oracle-tags-v1.json.gz");
        try{
            if(!force&&File.Exists(path)){
                try{oracleTags=await Task.Run(()=>OracleTags.Read(path));}catch(IOException){}catch(InvalidOperationException){}
            }
            if(force||oracleTags.Tags.Count==0||File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddDays(-7))
                oracleTags=await Task.Run(()=>OracleTags.Download(path));
            tagState="No gameplay tags listed for this card.";
        }catch(Exception ex){tagState="Tag refresh failed. "+ex.Message;Status(tagState);}
        finally{tagsBusy=false;if(OracleTagsChanged!=null)OracleTagsChanged();Filter();}
    }
}
