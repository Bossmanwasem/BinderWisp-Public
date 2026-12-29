using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

internal partial class MainApp {
    static bool PlainPath(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;}
    internal static string ReleaseVerified(Catalog catalog,List<Card> cards,Func<Action,bool> commit,bool download){
        var files=cards.SelectMany(c=>new[]{(ScanImage)c}.Concat(c.ExtraScans).Select(scan=>new{card=c,scan})).ToList();
        var sourceOwners=files.Where(x=>!string.IsNullOrEmpty(x.scan.Source)).ToLookup(x=>x.scan.Source,StringComparer.OrdinalIgnoreCase);
        var checkedArt=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
        var images=Path.Combine(catalog.Data,"Images");
        if(!PlainPath(catalog.Data)||!PlainPath(images)||!PlainPath(catalog.Inbox))return "Cleanup skipped redirected folders.";
        int deletedImages=0,deletedSources=0,retained=0;
        foreach(var group in files.GroupBy(x=>x.scan.File,StringComparer.OrdinalIgnoreCase)){
            var file=group.Key;
            if(!Regex.IsMatch(file??"",@"\A[a-f0-9]{64}-1\.(png|jpg|bmp)\z"))continue;
            var image=Path.Combine(images,file);
            var paths=group.Select(x=>x.scan.Source).Where(s=>!string.IsNullOrEmpty(s)&&Path.GetFileName(s)==s&&s.StartsWith("Scan ",StringComparison.Ordinal)&&
                sourceOwners[s].All(o=>string.Equals(o.scan.File,file,StringComparison.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(s=>Path.Combine(catalog.Inbox,s)).ToList();
            if(!File.Exists(image)&&!paths.Any(File.Exists))continue;
            bool ready=true;
            foreach(var owner in group.Select(x=>x.card).Distinct()){
                if(owner.Removed||owner.NeedsAttention||owner.MatchNeeded||!string.IsNullOrEmpty(owner.ArtReview)){ready=false;break;}
                var print=owner.Reference;string id=Guid.Parse(print.id).ToString("D");
                int sides=print.name.Contains(" // ")&&print.HasFaceArt!=false?2:1;
                for(int side=0;side<sides;side++){
                    string key=id+"-"+side;
                    bool usable;
                    if(!checkedArt.TryGetValue(key,out usable)){
                        var path=Path.Combine(catalog.ScryfallFolder,"CardFaces",key+".jpg");
                        try{
                            if(!File.Exists(path)&&download)FacePicture(catalog.ScryfallFolder,id,side);
                            if(File.Exists(path)&&PlainPath(path)){
                                var picture=DecodeFace(File.ReadAllBytes(path));usable=picture.PixelWidth>0&&picture.PixelHeight>0;
                            }
                        }catch(Exception){usable=false;}
                        checkedArt[key]=usable;
                    }
                    if(!usable)ready=false;
                }
            }
            if(!ready){retained++;continue;}
            foreach(var path in paths.Concat(new[]{image})){
                try{
                    if(!File.Exists(path)||!PlainPath(path))continue;
                    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                        if(!ScanSharing.Matches(stream,null,file.Substring(0,64))){retained++;continue;}
                        if(!commit(()=>{
                            if(path!=image&&File.Exists(path+".other")&&PlainPath(path+".other"))File.Delete(path+".other");
                            File.Delete(path);
                        }))return "Catalog changed. Cleanup will resume.";
                        if(path==image)deletedImages++;else deletedSources++;
                    }
                }catch(IOException){retained++;}catch(UnauthorizedAccessException){retained++;}
            }
        }
        return "Released "+deletedImages+" catalog images and "+deletedSources+" scanner originals. Retained or inaccessible: "+retained+".";
    }
    bool cleaningScans,repeatCleanup;
    async void CleanVerifiedScans(){
        if(cleaningScans){repeatCleanup=true;return;}
        cleaningScans=true;
        try{
            do{
                repeatCleanup=false;var snapshot=cat.Cards;
                var result=await Task.Run(()=>ReleaseVerified(cat,snapshot,action=>win.Dispatcher.Invoke(new Func<bool>(() =>{
                    if(!ReferenceEquals(snapshot,cat.Cards)||win.Dispatcher.HasShutdownStarted)return false;
                    action();return true;
                })),true));
                Button("Folder").ToolTip=result;
            }while(repeatCleanup);
        }catch(Exception e){Button("Folder").ToolTip="Scan cleanup paused. "+e.Message;}
        finally{cleaningScans=false;}
    }
}
