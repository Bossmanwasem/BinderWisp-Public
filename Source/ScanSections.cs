using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal partial class MainApp {
    int StoredAt(string address){return cat.Live.Where(c=>Storage.Address(c.Location)==address).Sum(c=>c.Quantity);}
    int BoxSpace(string box){return box=="A1"?int.MaxValue:750-cat.Live.Where(c=>Storage.BoxOf(c.Location)==box).Sum(c=>c.Quantity);}
    string NextSection(string address){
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
        var note=new TextBlock{Text="Place a divider after the card shown here."+(next==null?"":" Load the next cards for "+next+" and resume when ready."),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,10)};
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
    async Task ScanSections(string finish,string setCode,string location,bool manual,int dpi,string land){
        while(true){
            bool sectioned=Storage.IsSlot(location)&&location.Contains("(");
            int initial=sectioned?StoredAt(location):0;
            int limit=sectioned?Math.Min(150-initial,BoxSpace(Storage.BoxOf(location))):-1;
            if(sectioned&&(limit<=0||manual)){
                Status(manual?"Use Scan cards without Shift for automatic section stops.":"This location is full.");return;
            }
            var batch=cat.StartBatch(finish,setCode,location,land);
            string args="--scan --batch \""+batch+"\""+(manual?" --manual":" --dpi "+dpi)+(sectioned?" --limit "+limit:"");
            string[] scans;
            int exit;
            using(var process=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,args){UseShellExecute=false,CreateNoWindow=true})){
                do{
                    int pages=Directory.GetFiles(cat.Inbox,batch+" - *.png").Length;
                    Status(sectioned?"Scanning "+location+" · "+(initial+pages)+" / 150 cards": "Scanning "+finish+" · "+pages+" cards");
                    await Task.Delay(250);
                }while(!process.HasExited);
                exit=process.ExitCode;
                scans=Directory.GetFiles(cat.Inbox,batch+" - *.png").OrderBy(f=>f).ToArray();
            }
            if(scans.Length==0){Status(exit==0?"No scans received.":"Scanner stopped before any cards were saved.");return;}
            bool boundary=sectioned&&scans.Length==limit&&exit==0;
            string next=boundary?NextSection(location):null;
            bool resume=false;
            if(boundary){
                BitmapSource last=null;
                try{last=Picture(scans.Last(),0,540);}catch(IOException){}catch(NotSupportedException){}
                resume=Divider(location,initial+scans.Length,next,last,scans.Last());
            }
            await ImportQueued(scans);
            if(!sectioned)return;
            if(StoredAt(location)!=initial+scans.Length){Status("Scan paused. Check imports and the section count before continuing.");return;}
            if(!resume){Status(location+" · "+StoredAt(location)+" / 150 cards. Scanner stopped.");return;}
            location=next;
        }
    }
}
