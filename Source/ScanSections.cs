using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal partial class MainApp {
    // A finished PNG occupies physical space before recognition commits its card.
    readonly Dictionary<string,string> capturedLocations=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    IEnumerable<Card> PhysicalInventory(){
        return cat.Live.Concat(capturedLocations.Values.Select(address=>new Card{Location=address,Quantity=1}));
    }
    int StoredAt(string address){return PhysicalInventory().Where(c=>Storage.Address(c.Location)==address).Sum(c=>c.Quantity);}
    int BoxSpace(string box){return Storage.IsDrawerBox(box)?150-StoredAt(box):box=="A1"?int.MaxValue:750-PhysicalInventory().Where(c=>Storage.BoxOf(c.Location)==box).Sum(c=>c.Quantity);}
    string NextSection(string address){
        if(Storage.IsDrawerBox(address)){
            int number=int.Parse(address.Substring(6));
            for(char l=address[0];l<='Z';l++)for(int n=l==address[0]?number+1:1;n<=Storage.DrawerBoxes;n++){
                string dest=Storage.DrawerBox(l,n);if(BoxSpace(dest)>0)return dest;
            }
            return null;
        }
        string box=Storage.BoxOf(address);
        int first=int.Parse(address.Split('(')[1].TrimEnd(')'))+1;
        for(char letter=box[0];letter<='Z';letter++){
            for(int n=letter==box[0]?int.Parse(box.Substring(1)):1;n<=Storage.BoxesPerLetter;n++){
                string candidate=letter.ToString()+n;
                if(BoxSpace(candidate)<=0)continue;
                for(int i=candidate==box?first:1;i<=5;i++){
                    string section=candidate+"("+i+")";
                    if(Storage.Address(section)==section&&StoredAt(section)<150)return section;
                }
            }
        }
        return null;
    }
    bool Divider(string address,int total,string next,BitmapSource picture,string filename){
        var dialog=Popup("Scanner paused",510,590);dialog.MinWidth=400;dialog.MinHeight=350;
        var body=new DockPanel{Margin=new Thickness(20)};dialog.Content=body;
        var header=new TextBlock{Text=address+" · "+total+" / 150 cards",FontSize=23,FontWeight=FontWeights.Bold};
        Dock(body,header,System.Windows.Controls.Dock.Top);
        var note=new TextBlock{Text=(Storage.IsDrawerBox(address)?"This box is full.":"Place a divider after the card shown here.")+(next==null?"":" Load the next cards for "+next+" and resume when ready."),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,10)};
        Dock(body,note,System.Windows.Controls.Dock.Top);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var stop=new Button{Content="Finish batch",IsCancel=true};buttons.Children.Add(stop);
        if(next!=null){
            var resume=new Button{Content="Resume in "+next,Margin=new Thickness(10,0,0,0)};
            resume.Click+=delegate{dialog.DialogResult=true;};buttons.Children.Add(resume);
        }
        Dock(body,buttons,System.Windows.Controls.Dock.Bottom);
        Dock(body,new TextBlock{Text="Last scan: "+Path.GetFileName(filename),TextWrapping=TextWrapping.Wrap},System.Windows.Controls.Dock.Bottom);
        if(picture!=null)body.Children.Add(new FinishImage(){Source=picture,Stretch=Stretch.Uniform});
        else note.Text=note.Text.Replace("the card shown here","the last card scanned");
        return dialog.ShowDialog()==true;
    }
    async Task ScanSections(string finish,string setCode,string location,bool manual,int dpi,string land,string criteria){
        while(true){
            bool sectioned=Storage.IsDrawerBox(location)||(Storage.IsSlot(location)&&location.Contains("("));
            int initial=sectioned?StoredAt(location):0;
            int limit=sectioned?Math.Min(150-initial,BoxSpace(Storage.BoxOf(location))):-1;
            if(sectioned&&(limit<=0||manual)){
                Status(manual?"Use Scan cards without Shift for automatic section stops.":"This location is full.");return;
            }
            var batch=cat.StartBatch(finish,setCode,location,land,criteria);
            string args="--scan --batch \""+batch+"\""+(manual?" --manual":" --dpi "+dpi)+(finish=="Foil"&&rearFoilBatch&&!manual?" --foil-duplex":"")+(sectioned?" --limit "+limit:"");
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            BitmapSource last=null;
            string lastPath=null;
            int exit;
            using(var process=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,args){UseShellExecute=false,CreateNoWindow=true})){
                while(true){
                    // Read exit first so the final enumeration includes every completed transfer.
                    bool finished=process.HasExited;
                    var fresh=Directory.GetFiles(cat.Inbox,batch+" - *.png").OrderBy(f=>f)
                        .Where(f=>seen.Add(f)).ToArray();
                    if(fresh.Length>0){
                        lastPath=fresh[fresh.Length-1];
                        if(sectioned&&seen.Count==limit){
                            try{last=Picture(lastPath,0,540);}catch(IOException){}catch(NotSupportedException){}
                        }
                        foreach(var path in fresh)capturedLocations[path]=location;
                        QueueImports(fresh);
                    }
                    Status("Scanning "+(sectioned?location+"  "+(initial+seen.Count)+" / 150":finish+"  "+seen.Count+" captured")+
                        "   |   Recognition queue: "+(jobs.Count+(busy?1:0)));
                    if(finished)break;
                    await Task.Delay(250);
                }
                exit=process.ExitCode;
            }
            if(exit!=0){Status("Scanner stopped unexpectedly. "+seen.Count+" captured scans sent for recognition.");return;}
            if(!sectioned||seen.Count!=limit){
                Status("Capture finished. "+seen.Count+" scanned. "+(jobs.Count+(busy?1:0))+" awaiting recognition.");return;
            }
            string next=NextSection(location);
            if(!Divider(location,initial+seen.Count,next,last,lastPath))return;
            location=next;
        }
    }
}
