using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading.Tasks;

// Source: Scryfall GET /sets (https://scryfall.com/docs/api/sets/all).
internal sealed class SetInfo {
    public System.Windows.Media.Geometry Symbol {get{return SetSymbols.Get(Code);}}
    public string Code {get;set;}
    public string Name {get;set;}
    public string Date {get;set;}
    public bool Digital {get;set;}
    public string Year {get{return Date!=null&&Date.Length>=4?Date.Substring(0,4):"";}}
    public string Label {get{return Code==""?Name:Code+"   ·   "+Name;}}
    public string Detail {get{return Year+(Digital?"  •  Digital":"");}}
    public override string ToString(){return Label;}
    internal string Terms,Title;
    internal static string Fold(string s){
        var b=new StringBuilder();
        foreach(char ch in (s??"").ToUpperInvariant().Normalize(NormalizationForm.FormD)){
            if(char.IsLetterOrDigit(ch))b.Append(ch);
            else if(CharUnicodeInfo.GetUnicodeCategory(ch)!=UnicodeCategory.NonSpacingMark&&ch!='\''&&ch!='’')b.Append(' ');
        }
        return b.ToString().Trim();
    }
}
internal sealed class SetDirectory {
    const string Endpoint="https://api.scryfall.com/sets";
    const string Cache="scryfall-sets.tsv";
    internal static bool Valid(string code){return code!=null&&Regex.IsMatch(code,@"\A[A-Z0-9]{2,12}\z");}
    readonly Dictionary<string,SetInfo> byCode=new Dictionary<string,SetInfo>(StringComparer.OrdinalIgnoreCase);
    internal int Count {get{return byCode.Count;}}
    internal SetInfo Find(string code){SetInfo row;return byCode.TryGetValue(code??"",out row)?row:null;}
    internal string NameOf(string code){var info=Find(code);return info==null?"":info.Name;}
    void Add(string code,string name,string date,bool digital){
        code=(code??"").Trim().ToUpperInvariant();name=(name??"").Trim();date=date??"";
        if(!Valid(code)||name==""||name.IndexOfAny(new[]{'\t','\n','\r'})>=0||!Regex.IsMatch(date,@"\A(?:\d{4}-\d\d-\d\d)?\z"))
            throw new InvalidDataException("Invalid set record.");
        var item=new SetInfo{Code=code,Name=name,Date=date,Digital=digital,Title=SetInfo.Fold(name)};
        item.Terms=code+" "+item.Title+" "+item.Year;
        byCode.Add(code,item);
    }
    internal IEnumerable<SetInfo> Search(string query){
        string q=SetInfo.Fold(query);
        var words=q.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
        return byCode.Values.Where(x=>words.All(w=>x.Terms.Contains(w)))
            .OrderBy(x=>q==""?0:x.Code==q?0:x.Title==q?1:x.Code.StartsWith(q,StringComparison.Ordinal)?2:x.Title.StartsWith(q,StringComparison.Ordinal)?3:4)
            .ThenBy(x=>x.Digital).ThenBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ThenByDescending(x=>x.Date);
    }
    static SetDirectory Read(Stream input){
        var result=new SetDirectory();
        using(var reader=new StreamReader(input,Encoding.UTF8)){
            string line;
            while((line=reader.ReadLine())!=null){
                if(String.IsNullOrWhiteSpace(line))continue;
                var cols=line.Split('\t');
                if(cols.Length!=4)throw new InvalidDataException("Invalid set list.");
                result.Add(cols[0],cols[1],cols[2],cols[3]=="1");
            }
        }
        return result;
    }
    internal static SetDirectory BuiltIn(){
        return Read(Assembly.GetExecutingAssembly().GetManifestResourceStream("Sets.tsv"));
    }
    internal static SetDirectory Load(string folder){
        var seed=BuiltIn();
        var file=Path.Combine(folder,Cache);
        if(File.Exists(file)){
            try{var saved=Read(File.OpenRead(file));if(saved.Count>=seed.Count)return saved;}
            catch(Exception){ /* A damaged download must not prevent starting Cardfolio. */ }
        }
        return seed;
    }
    internal static SetDirectory Parse(string json){
        var doc=new JavaScriptSerializer{MaxJsonLength=16000000}.DeserializeObject(json) as Dictionary<string,object>;
        if(doc==null||!doc.ContainsKey("data")||!(doc["data"] is object[])||
            (doc.ContainsKey("has_more")&&Convert.ToBoolean(doc["has_more"])))throw new InvalidDataException("Incomplete Scryfall set list.");
        var result=new SetDirectory();
        foreach(Dictionary<string,object> row in (object[])doc["data"]){
            result.Add((string)row["code"],(string)row["name"],row.ContainsKey("released_at")?(string)row["released_at"]:"",
                row.ContainsKey("digital")&&Convert.ToBoolean(row["digital"]));
        }
        if(result.Count==0)throw new InvalidDataException("No sets returned.");
        return result;
    }
    internal void Save(string folder){
        Directory.CreateDirectory(folder);
        var path=Path.Combine(folder,Cache);
        var tmp=path+".new";
        using(var w=new StreamWriter(tmp,false,new UTF8Encoding(false))){
            foreach(var s in byCode.Values)w.WriteLine(string.Join("\t",s.Code,s.Name,s.Date,s.Digital?"1":"0"));
        }
        if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
    }
    internal static DateTime NextCheck(string folder){
        return File.GetLastWriteTimeUtc(Path.Combine(folder,Cache)).AddDays(7);
    }
    internal SetDirectory Download(string folder){
        if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var req=(HttpWebRequest)WebRequest.Create(Endpoint);
        req.UserAgent="Cardfolio/1.3 (Windows MTG collection)";
        req.Accept="application/json";req.Timeout=20000;req.ReadWriteTimeout=20000;
        req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        using(var response=req.GetResponse())using(var reader=new StreamReader(response.GetResponseStream())){
            var update=Parse(reader.ReadToEnd());
            if(update.Count<Count)throw new InvalidDataException("Set list was incomplete.");
            update.Save(folder);
            return update;
        }
    }
}
internal partial class MainApp {
    SetDirectory sets;
    DateTime nextSets;
    bool fetchingSets;
    event Action SetListChanged;
    async void CheckSets(){
        if(root!=cat.Root||fetchingSets||DateTime.UtcNow<nextSets)return;
        fetchingSets=true;
        try{
            var current=sets;
            sets=await Task.Run(()=>current.Download(cat.ScryfallFolder));
            nextSets=DateTime.UtcNow.AddDays(7);
            if(SetListChanged!=null)SetListChanged();
        }catch(Exception){nextSets=DateTime.UtcNow.AddHours(6);}
        finally{fetchingSets=false;}
    }
}
