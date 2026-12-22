using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

internal partial class MainApp {
    readonly SemaphoreSlim imageDownloads=new SemaphoreSlim(2);
    readonly Dictionary<string,Task<BitmapImage>> loadingPrints=new Dictionary<string,Task<BitmapImage>>();
    readonly Dictionary<string,DateTime> retryPrint=new Dictionary<string,DateTime>();
    async Task<BitmapImage> LoadPrint(string id,int side){
        await imageDownloads.WaitAsync();
        try{return await Task.Run(()=>FacePicture(cat.ScryfallFolder,id,side));}
        finally{imageDownloads.Release();}
    }
    BitmapImage DisplayPicture(Card c,ScanImage scan,int width){
        if(c.Verified){
            var reference=Path.Combine(cat.ScryfallFolder,"CardFaces",c.Reference.id+"-0.jpg");
            if(File.Exists(reference))try{return Picture(reference,0,width);}catch(IOException){}catch(NotSupportedException){}
        }
        if(c.Verified&&string.IsNullOrEmpty(scan.File))return null;
        return Picture(cat.ImageOf(scan),scan.Rotation,width);
    }
    async void ShowPrint(Image image,ScryfallCard print,int side=0,Action ready=null){
        var token=new object();image.Tag=token;
        if(print==null)return;
        string key=print.id+"-"+side;
        DateTime retry;if(retryPrint.TryGetValue(key,out retry)&&retry>DateTime.UtcNow)return;
        if(cat.Root!=root&&!File.Exists(Path.Combine(cat.ScryfallFolder,"CardFaces",key+".jpg")))return;
        Task<BitmapImage> task;
        if(!loadingPrints.TryGetValue(key,out task))loadingPrints[key]=task=LoadPrint(print.id,side);
        try{
            var art=await task;
            if(image.Tag==token){image.Source=art;if(ready!=null)ready();}
        }catch(Exception){retryPrint[key]=DateTime.UtcNow.AddMinutes(5);}
        finally{Task<BitmapImage> active;if(loadingPrints.TryGetValue(key,out active)&&active==task)loadingPrints.Remove(key);}
    }
}
