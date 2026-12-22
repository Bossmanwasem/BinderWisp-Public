using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal partial class MainApp {
    FrameworkElement FacesContent(Card card,ScanImage scan){
        var printing=card.Reference;
        var layout=new DockPanel{Margin=new Thickness(14)};
        var names=printing.name.Split(new[]{" // "},StringSplitOptions.None);
        var title=Catalog.Fold((scan.Text??"").Split('\n').First());
        int opposite=title!="" && Catalog.Fold(names[1])==title?0:1;
        var select=new ComboBox{ItemsSource=names,SelectedIndex=opposite};
        var note=Txt("",14,"#DECBA7");
        Dock(layout,note,System.Windows.Controls.Dock.Bottom);
        var right=new DockPanel();
        Dock(right,select,System.Windows.Controls.Dock.Top);
        var reference=new FinishImage(card){Stretch=Stretch.Uniform};right.Children.Add(reference);
        var left=new DockPanel();
        Dock(left,Txt(names[1-opposite],14,"#DECBA7"),System.Windows.Controls.Dock.Top);
        var first=new FinishImage(card){Stretch=Stretch.Uniform};left.Children.Add(first);
        try{first.Source=Picture(cat.ImageOf(scan),scan.Rotation,0);}
        catch(IOException){}
        catch(FileFormatException){}
        ShowPrint(first,printing,1-opposite);
        layout.Children.Add(Pair(left,right));
        int request=0;
        Action load=async delegate{
            int current=++request,index=select.SelectedIndex;
            reference.Source=null;note.Text="Loading Scryfall image...";
            try{
                var picture=await Task.Run(()=>FacePicture(cat.ScryfallFolder,printing.id,index));
                if(current==request){reference.Source=picture;note.Text="Reference image from Scryfall";}
            }catch(Exception ex){if(current==request)note.Text=ex is InvalidDataException?ex.Message:"Could not load the Scryfall image. Reopen this view to retry.";}
        };
        select.SelectionChanged+=delegate{load();};
        layout.Loaded+=delegate{load();};layout.Unloaded+=delegate{request++;};
        return layout;
    }
    static BitmapImage FacePicture(string folder,string printing,int index){
        string id=Guid.Parse(printing).ToString("D");
        var cache=Path.Combine(folder,"CardFaces");
        Directory.CreateDirectory(cache);
        var path=Path.Combine(cache,id+"-"+index+".jpg");
        if(File.Exists(path)){
            try{return DecodeFace(File.ReadAllBytes(path));}
            catch(FileFormatException){File.Delete(path);}
        }
        var json=PrintingBook.SharedRead("https://api.scryfall.com/cards/"+id);
        var card=new JavaScriptSerializer().Deserialize<ScryfallCard>(json);
        string url;
        var images=card.card_faces!=null && index<card.card_faces.Length?card.card_faces[index].image_uris:null;
        if(images==null && index==0)images=card.image_uris;
        if(card.id!=id || images==null || !images.TryGetValue("normal",out url))
            throw new InvalidDataException("Scryfall has no image for this face.");
        var uri=new Uri(url);
        if(uri.Scheme!="https" || uri.Host!="cards.scryfall.io")throw new InvalidDataException("Unrecognized Scryfall image address.");
        var request=(HttpWebRequest)WebRequest.Create(uri);
        request.UserAgent="Cardfolio (Windows card collection)";request.Accept="image/*";request.Timeout=request.ReadWriteTimeout=18000;
        byte[] bytes;
        using(var response=request.GetResponse())using(var stream=response.GetResponseStream())using(var buffer=new MemoryStream()){
            stream.CopyTo(buffer);bytes=buffer.ToArray();
        }
        var result=DecodeFace(bytes);
        var temp=path+"."+Guid.NewGuid().ToString("N");
        try{File.WriteAllBytes(temp,bytes);if(!File.Exists(path))File.Move(temp,path);}
        catch(IOException){/* The image is already available for this session. */}
        finally{if(File.Exists(temp))File.Delete(temp);}
        return result;
    }
    static BitmapImage DecodeFace(byte[] bytes){
        using(var stream=new MemoryStream(bytes)){
            var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
            image.StreamSource=stream;image.EndInit();image.Freeze();return image;
        }
    }
}
