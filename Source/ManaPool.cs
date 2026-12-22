using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Net;
using System.Xml;
using System.Runtime.Serialization.Json;
using System.Collections.Generic;

internal sealed class ManaPool {
    const string Endpoint="https://manapool.com/api/v1/prices/singles";
    const string CacheName="mana-pool-v1.bin";
    static readonly CultureInfo US=CultureInfo.GetCultureInfo("en-US");
    internal static readonly string[] Conditions={"Near Mint","LP or better","Any condition"};
    internal static readonly string[] Short={"NM","LP+","Any"};
    static readonly string[] Fields={
        "price_cents_nm","price_cents_lp_plus","price_cents",
        "price_cents_nm_foil","price_cents_lp_plus_foil","price_cents_foil",
        "price_cents_nm_etched","price_cents_lp_plus_etched","price_cents_etched"
    };
    internal class Entry {
        public string Name="";
        public int[] Values=new int[9];
    }
    internal readonly Dictionary<string,Entry> Index=new Dictionary<string,Entry>(StringComparer.Ordinal);
    internal DateTime AsOf,CheckedUtc;
    internal string Tag="";
    internal bool Available {get{return Index.Count>0;}}
    internal string DateLabel {get{return Available?AsOf.ToLocalTime().ToString("MMM d, h:mm tt",US):"No price data";}}
    internal static string Key(string set,string number){
        string s=(set??"").Trim().ToUpperInvariant();
        string n=(number??"").Trim().TrimStart('#').Trim().ToUpperInvariant();
        if(s.Length==0||n.Length==0||s.Length>16||n.Length>64||s.Contains("/")||s.Contains("\t")||n.Contains("\t")||n.Contains("\n")||n.Contains("\r"))return "";
        // OCR often sees 0041 while the vendor uses 41. Retain suffixes and symbols.
        int start=0;
        while(start+1<n.Length&&n[start]=='0'&&n[start+1]>='0'&&n[start+1]<='9')start++;
        return s+"/"+n.Substring(start);
    }
    public static int Slot(string finish,string condition){
        int offset=string.IsNullOrEmpty(finish)||finish=="Nonfoil"||finish=="Unspecified"?0:finish=="Foil"?3:finish=="Etched foil"?6:-1;
        int grade=string.IsNullOrEmpty(condition)?0:Array.IndexOf(Conditions,condition);
        return offset<0||grade<0?-1:offset+grade;
    }
    public Entry Lookup(Card c){
        Entry row;
        return Index.TryGetValue(Key(c.Set,c.Number),out row)?row:null;
    }
    public int? Cents(Card c){
        int slot=Slot(c.Finish,c.Condition);
        var e=Lookup(c);
        return slot<0||e==null||e.Values[slot]<=0?(int?)null:e.Values[slot];
    }
    public static string Money(long cents){return (cents/100m).ToString("C2",US);}
    public static string Csv(long? cents){return cents.HasValue?(cents.Value/100m).ToString("F2",US):"";}
    public static string Basis(Card c){
        int i=Slot(c.Finish,c.Condition);
        if(i<0)return "Unsupported finish";
        return Short[i%3]+" · "+(i<3?"Nonfoil":i<6?"Foil":"Etched");
    }
    public string Reason(Card c){
        string k=Key(c.Set,c.Number);
        if(k=="")return "Enter the set and collector number.";
        if(Slot(c.Finish,c.Condition)<0)return "Select a supported finish and price condition.";
        if(!Available)return "Waiting for Mana Pool prices.";
        if(!Index.ContainsKey(k))return "No listing for this set and collector number.";
        if(Index[k]==null)return "Multiple printings share this code and number.";
        if(!Cents(c).HasValue)return "No listing for this finish and condition.";
        return Index[k].Name;
    }

    // Walk the JSON export in a single pass. Skip arrays and metadata unrelated to pricing.
    internal static ManaPool Parse(Stream input){
        var feed=new ManaPool();
        var quota=new XmlDictionaryReaderQuotas{MaxDepth=48,MaxStringContentLength=1024*1024,MaxBytesPerRead=65536,MaxNameTableCharCount=1048576};
        using(var r=JsonReaderWriterFactory.CreateJsonReader(input,quota)){
            r.MoveToContent();
            r.ReadStartElement("root");
            while(r.MoveToContent()==XmlNodeType.Element){
                if(r.LocalName=="meta"){
                    r.ReadStartElement();
                    while(r.MoveToContent()==XmlNodeType.Element){
                        if(r.LocalName=="as_of"){
                            DateTime asOf;
                            if(DateTime.TryParse(r.ReadElementContentAsString(),US,DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out asOf))feed.AsOf=asOf;
                        }else r.Skip();
                    }
                    r.ReadEndElement();
                }else if(r.LocalName=="data"&&r.GetAttribute("type")=="array"){
                    r.ReadStartElement();
                    while(r.MoveToContent()==XmlNodeType.Element){
                        var e=new Entry();string set="",number="";
                        r.ReadStartElement("item");
                        while(r.MoveToContent()==XmlNodeType.Element){
                            string name=r.LocalName;
                            if(name=="set_code")set=r.ReadElementContentAsString();
                            else if(name=="number")number=r.ReadElementContentAsString();
                            else if(name=="name")e.Name=r.ReadElementContentAsString();
                            else{
                                int slot=Array.IndexOf(Fields,name);
                                if(slot>=0){
                                    var value=r.ReadElementContentAsString();
                                    int price;
                                    if(int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out price)&&price>0)e.Values[slot]=price;
                                }else r.Skip();
                            }
                        }
                        r.ReadEndElement();
                        string key=Key(set,number);
                        if(key=="")continue;
                        Entry existing;
                        if(!feed.Index.TryGetValue(key,out existing))feed.Index.Add(key,e);
                        else if(existing!=null&&(!string.Equals(existing.Name,e.Name,StringComparison.OrdinalIgnoreCase)||!existing.Values.SequenceEqual(e.Values)))feed.Index[key]=null;
                    }
                    r.ReadEndElement();
                }else r.Skip();
            }
            r.ReadEndElement();
            if(r.MoveToContent()!=XmlNodeType.None)throw new InvalidDataException("Extra data after the price export.");
        }
        if(feed.AsOf==default(DateTime)||!feed.Index.Values.Any(e=>e!=null&&e.Values[0]>0))
            throw new InvalidDataException("No dated Near Mint singles prices were found in this file.");
        feed.CheckedUtc=DateTime.UtcNow;
        return feed;
    }
    static void Atomic(string path,Action<Stream> write){
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var stream=File.Create(tmp))write(stream);
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal void Store(string folder){
        Atomic(Path.Combine(folder,CacheName),stream=>{
            using(var w=new BinaryWriter(stream)){
                w.Write("Cardfolio-MP1");w.Write(AsOf.Ticks);w.Write(CheckedUtc.Ticks);w.Write(Tag);w.Write(Index.Count);
                foreach(var pair in Index){
                    w.Write(pair.Key);w.Write(pair.Value!=null);
                    if(pair.Value==null)continue;
                    w.Write(pair.Value.Name);
                    foreach(var v in pair.Value.Values)w.Write(v);
                }
            }
        });
    }
    internal static ManaPool Load(string folder){
        var path=Path.Combine(folder,CacheName);
        if(!File.Exists(path))return new ManaPool();
        using(var r=new BinaryReader(File.OpenRead(path))){
            if(r.ReadString()!="Cardfolio-MP1")throw new InvalidDataException("Unknown price cache format.");
            var feed=new ManaPool{AsOf=new DateTime(r.ReadInt64(),DateTimeKind.Utc),CheckedUtc=new DateTime(r.ReadInt64(),DateTimeKind.Utc),Tag=r.ReadString()};
            int n=r.ReadInt32();
            if(n<=0||n>2000000)throw new InvalidDataException("Invalid price cache.");
            for(int i=0;i<n;i++){
                string key=r.ReadString();
                if(!r.ReadBoolean()){feed.Index.Add(key,null);continue;}
                var entry=new Entry{Name=r.ReadString()};
                for(int j=0;j<entry.Values.Length;j++)entry.Values[j]=r.ReadInt32();
                feed.Index.Add(key,entry);
            }
            return feed;
        }
    }
    internal ManaPool Refresh(string folder,string localFile=null){
        ManaPool next;
        if(localFile!=null){
            using(var file=File.OpenRead(localFile))next=Parse(file);
        }else{
            // Older .NET Framework installations can default to TLS 1.0.
            if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var request=(HttpWebRequest)WebRequest.Create(Endpoint);
            request.Method="GET";request.Accept="application/json";request.UserAgent="Cardfolio/1.2 (Windows MTG collection)";
            request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            request.Timeout=90000;request.ReadWriteTimeout=90000;
            if(Available&&!string.IsNullOrEmpty(Tag))request.Headers[HttpRequestHeader.IfNoneMatch]=Tag;
            try{
                using(var response=(HttpWebResponse)request.GetResponse()){
                    using(var body=response.GetResponseStream())next=Parse(body);
                    next.Tag=response.Headers[HttpResponseHeader.ETag]??"";
                }
            }catch(WebException ex){
                using(var response=ex.Response as HttpWebResponse){
                    if(response==null||response.StatusCode!=HttpStatusCode.NotModified||!Available)throw;
                    next=(ManaPool)MemberwiseClone();next.CheckedUtc=DateTime.UtcNow;
                }
            }
        }
        if(Available&&next.AsOf<AsOf)throw new InvalidDataException("This export is older than your saved prices.");
        next.Store(folder);
        return next;
    }
    // Retain one quote per UTC day for each printing in the collection.
    internal void Record(string folder,IEnumerable<Card> owned){
        if(!Available)return;
        var keys=new HashSet<string>(owned.Select(c=>Key(c.Set,c.Number)));
        var dir=Path.Combine(folder,"Price history");Directory.CreateDirectory(dir);
        var path=Path.Combine(dir,AsOf.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)+".tsv");
        var rows=new Dictionary<string,string>();
        if(File.Exists(path))foreach(var line in File.ReadLines(path)){
            int i=line.IndexOf('\t');if(i>0)rows[line.Substring(0,i)]=line;
        }
        bool changed=false;
        foreach(var k in keys){
            Entry e;if(!Index.TryGetValue(k,out e)||e==null)continue;
            var line=k+"\t"+string.Join("\t",e.Values);
            string old;
            if(!rows.TryGetValue(k,out old)||line!=old){rows[k]=line;changed=true;}
        }
        if(changed)Atomic(path,stream=>{using(var writer=new StreamWriter(stream))foreach(var row in rows.Values)writer.WriteLine(row);});
    }
    internal string History(string folder,Card c){
        string dir=Path.Combine(folder,"Price history"),prefix=Key(c.Set,c.Number)+"\t";
        int slot=Slot(c.Finish,c.Condition);
        if(!Directory.Exists(dir)||slot<0)return "";
        var lines=new List<string>();int? newer=null;
        foreach(var path in Directory.GetFiles(dir,"*.tsv").OrderByDescending(x=>x).Take(30)){
            var row=File.ReadLines(path).FirstOrDefault(l=>l.StartsWith(prefix,StringComparison.Ordinal));
            if(row==null)continue;
            var parts=row.Split('\t');int price;
            if(parts.Length!=10||!int.TryParse(parts[slot+1],out price)||price<=0)continue;
            if(newer.HasValue){
                var diff=newer.Value-price;
                lines[lines.Count-1]+=diff==0?"     unchanged":"     "+(diff>0?"+":"−")+Money(Math.Abs(diff));
            }
            newer=price;lines.Add(Path.GetFileNameWithoutExtension(path)+"       "+Money(price));
        }
        return string.Join(Environment.NewLine,lines);
    }
}
