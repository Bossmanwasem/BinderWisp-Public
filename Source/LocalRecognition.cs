using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

internal static class LocalRecognition {
    static readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BinderWisp Public","Recognition");
    static readonly string python=Path.Combine(root,"venv","Scripts","python.exe");
    static readonly string worker=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Recognition","worker.py");
    internal static bool Ready {get{return File.Exists(Path.Combine(root,"ready")) && File.Exists(python) && File.Exists(worker);}}
    internal static void Configure(System.Windows.Window owner){
        string marker=Path.Combine(root,"ready");
        if(Ready){
            if(System.Windows.MessageBox.Show(owner,"Local recognition is enabled. Pause it for future scans? Saved examples will be kept.","Local recognition",System.Windows.MessageBoxButton.YesNo)==System.Windows.MessageBoxResult.Yes)
                File.Move(marker,marker+".paused");
            return;
        }
        if(File.Exists(marker+".paused")){File.Move(marker+".paused",marker);return;}
        if(System.Windows.MessageBox.Show(owner,"Download and set up local recognition models? Setup requires 64-bit Python 3.11 and English Tesseract OCR. Model downloads and local reference images use additional disk space.","Local recognition",System.Windows.MessageBoxButton.YesNo)!=System.Windows.MessageBoxResult.Yes)return;
        string script=Path.Combine(Path.GetDirectoryName(worker),"Setup-Recognition.cmd");
        Process.Start(new ProcessStartInfo(script){UseShellExecute=true});
    }
    static readonly object workerLock=new object();
    static Process service;
    static void ProcessRequest(string request,string reply){
        lock(workerLock){
            if(service==null||service.HasExited){
                if(service!=null)service.Dispose();
                service=Process.Start(new ProcessStartInfo(python,"\""+worker+"\" --serve"){
                    UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true});
            }
            try{
                // ASCII-escaped JSON keeps Unicode profile paths independent of console encoding.
                string message=new JavaScriptSerializer().Serialize(new[]{request,reply});
                message=System.Text.RegularExpressions.Regex.Replace(message,@"[^\u0000-\u007F]",m=>"\\u"+((int)m.Value[0]).ToString("x4"));
                service.StandardInput.WriteLine(message);service.StandardInput.Flush();
                var clock=Stopwatch.StartNew();
                while(!File.Exists(reply)){
                    if(File.Exists(reply+".error"))throw new IOException(File.ReadAllText(reply+".error"));
                    if(service.HasExited)throw new IOException("Recognition worker stopped.");
                    if(clock.ElapsedMilliseconds>=120000)throw new TimeoutException("Recognition timed out.");
                    System.Threading.Thread.Sleep(40);
                }
            }catch{
                if(!service.HasExited){service.Kill();service.WaitForExit();}
                service.Dispose();service=null;throw;
            }
        }
    }
    static object Metadata(ScryfallCard p,string path){
        return new {id=p.id,name=p.name,number=p.collector_number,set=p.set,path=path};
    }
    internal static string[] Run(string folder,byte[] image,int rotation,ScryfallCard confirmed,IEnumerable<ScryfallCard> prints,string[] allowed=null){
        if(!Ready)return new string[0];
        string temp=Path.Combine(Path.GetTempPath(),"BinderWisp-AI-"+Guid.NewGuid().ToString("N"));
        try {
            Directory.CreateDirectory(temp);
            string input=Path.Combine(temp,"scan"),request=Path.Combine(temp,"request.json"),reply=Path.Combine(temp,"reply.json");
            File.WriteAllBytes(input,image);
            var refs=new List<object>();
            foreach(var p in prints){
                Guid id;if(!Guid.TryParse(p.id,out id))continue;
                string path=Path.Combine(folder,"CardFaces",id+"-0.jpg");
                if(!File.Exists(path))path=Path.Combine(folder,"RecognitionRefs",id+".jpg");
                if(File.Exists(path))refs.Add(Metadata(p,path));
            }
            var json=new JavaScriptSerializer{MaxJsonLength=int.MaxValue};
            File.WriteAllText(request,json.Serialize(new {folder=folder,image=input,rotation=rotation,allowed=allowed,refs=refs,confirmed=confirmed==null?null:Metadata(confirmed,null)}));
            ProcessRequest(request,reply);
            return json.Deserialize<string[]>(File.ReadAllText(reply));
        }catch(Exception e){
            Trace.WriteLine(e.Message);
            try{File.WriteAllText(Path.Combine(root,"last-error.txt"),DateTime.Now+" "+e.Message);}catch(IOException){}
            return new string[0];
        }finally{try{if(Directory.Exists(temp))Directory.Delete(temp,true);}catch(IOException){}}
    }
}
