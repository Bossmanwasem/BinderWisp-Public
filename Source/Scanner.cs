using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;
using System.Text;

// The 64-bit TWAIN driver lives in a short-lived child process, separate from the catalog.
internal sealed class Scanner : IDisposable {
    [DllImport("TWAINDSM.dll",EntryPoint="DSM_Entry",ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern ushort NativeDsm(IntPtr origin,IntPtr dest,uint group,ushort data,ushort message,IntPtr payload);
    internal delegate ushort Driver(IntPtr origin,IntPtr dest,uint group,ushort data,ushort message,IntPtr payload);
    readonly Driver Dsm;
    [DllImport("user32.dll")]static extern int GetMessage(out Msg m,IntPtr window,uint min,uint max);
    [DllImport("user32.dll")]static extern bool TranslateMessage(ref Msg m);
    [DllImport("user32.dll")]static extern IntPtr DispatchMessage(ref Msg m);
    [DllImport("kernel32.dll")]static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")]static extern bool GlobalUnlock(IntPtr handle);
    [DllImport("kernel32.dll")]static extern UIntPtr GlobalSize(IntPtr handle);
    [DllImport("kernel32.dll")]static extern IntPtr GlobalFree(IntPtr handle);
    [DllImport("kernel32.dll")]static extern IntPtr GlobalAlloc(uint flags,UIntPtr size);
    [StructLayout(LayoutKind.Sequential)]struct Msg {public IntPtr hwnd;public uint message;public IntPtr wParam,lParam;public uint time;public int x,y;public uint reserved;}
    const ushort Identity=3,Parent=4,Pending=5,Ui=9,Event=2;
    const ushort Get=1,First=4,Next=5,Reset=7,OpenManager=0x301,CloseManager=0x302,OpenSource=0x401,CloseSource=0x402,Choose=0x403,Disable=0x501,Enable=0x502,ProcessEvent=0x601,EndTransfer=0x701;
    static IntPtr Buffer(){var p=Marshal.AllocHGlobal(256);Clear(p);return p;}
    static void Clear(IntPtr p){Marshal.Copy(new byte[256],0,p,256);}
    IntPtr app=Buffer(),source=Buffer(),parent=Buffer(),ui=Buffer(),evt=Buffer(),msg=Buffer(),value=Buffer();
    bool manager,opened,enabled,pending;
    void StringAt(int offset,string s){var a=Encoding.ASCII.GetBytes(s);Marshal.Copy(a,0,IntPtr.Add(app,offset),a.Length);}
    ushort Control(ushort data,ushort command,IntPtr p){return Dsm(app,data==Parent||data==Identity?IntPtr.Zero:source,1,data,command,p);}
    static void Check(int rc,string action){if(rc!=0)throw new Exception(action+" (TWAIN result "+rc+").");}
    public Scanner(IntPtr handle,Driver driver=null){
        Dsm=driver??NativeDsm;
        // Windows TW_IDENTITY, pack 2. Version, language, country, protocol and groups.
        Marshal.WriteInt16(app,4,1);Marshal.WriteInt16(app,8,13);Marshal.WriteInt16(app,10,1);StringAt(12,"1.0");
        Marshal.WriteInt16(app,46,2);Marshal.WriteInt16(app,48,4);Marshal.WriteInt32(app,50,0x20000003);
        StringAt(54,"Cardfolio");StringAt(88,"Collection");StringAt(122,"Cardfolio");
        Marshal.WriteIntPtr(parent,handle);Marshal.WriteInt16(ui,0,1);Marshal.WriteInt16(ui,2,1);Marshal.WriteIntPtr(ui,4,handle);
        Marshal.WriteIntPtr(evt,msg);
    }
    public string List(){
        Check(Control(Parent,OpenManager,parent),"Could not start the TWAIN manager");manager=true;
        var list=new StringBuilder();
        int code=Control(Identity,First,source);
        while(code==0 && list.Length<5000){
            list.AppendLine(Marshal.PtrToStringAnsi(IntPtr.Add(source,122),34).TrimEnd('\0'));
            code=Control(Identity,Next,source);
        }
        Clear(source);return list.ToString();
    }
    const ushort Capability=1,Current=2,Set=6,OneValue=5;
    const ushort Bool=6,UInt16=4,Fix32=7,Int16=1;
    const ushort Units=0x102,XRes=0x1118,YRes=0x1119,PixelType=0x101,TransferMode=0x103;
    const ushort AutoCrop=0x1150,Feeder=0x1002,Duplex=0x1013,Indicators=0x100B,AutoFeed=0x1007;
    int Dpi=600;
    // TW_CAPABILITY is packed to two bytes. TW_FIX32 stores Whole first on Windows.
    bool WriteCap(ushort id,ushort type,int item){
        var h=GlobalAlloc(0x42,new UIntPtr(6u));
        if(h==IntPtr.Zero)throw new OutOfMemoryException();
        try{
            var p=GlobalLock(h);
            if(p==IntPtr.Zero)throw new IOException("Could not prepare scanner settings.");
            try{Marshal.WriteInt16(p,0,(short)type);Marshal.WriteInt32(p,2,item);}
            finally{GlobalUnlock(h);}
            Clear(value);Marshal.WriteInt16(value,0,(short)id);Marshal.WriteInt16(value,2,(short)OneValue);Marshal.WriteIntPtr(value,4,h);
            var rc=Control(Capability,Set,value);
            if(probing)Console.WriteLine("SET {0:X4} = {1}, rc {2}",id,item,rc);
            return rc==0||rc==2;
        }finally{GlobalFree(h);}
    }
    int? ReadCap(ushort id,ushort command=Current){
        Clear(value);Marshal.WriteInt16(value,0,(short)id);Marshal.WriteInt16(value,2,-1);
        var rc=Control(Capability,command,value);
        if(rc!=0){if(probing)Console.WriteLine("GET {0:X4} rc {1}",id,rc);return null;}
        var h=Marshal.ReadIntPtr(value,4);
        if(h==IntPtr.Zero)return null;
        try{
            var p=GlobalLock(h);
            if(p==IntPtr.Zero)return null;
            try{
                if(Marshal.ReadInt16(value,2)!=OneValue||GlobalSize(h).ToUInt64()<6)return null;
                int t=Marshal.ReadInt16(p),v=Marshal.ReadInt32(p,2);
                if(t==Bool||t==UInt16)v&=65535;
                if(probing)Console.WriteLine("GET {0:X4} type {1} = {2}",id,t,v);
                return v;
            }finally{GlobalUnlock(h);}
        }finally{GlobalFree(h);}
    }
    bool foilDuplex;
    int TransferLimit { get { return foilDuplex && pageLimit>0 ? checked(pageLimit*2) : pageLimit; } }
    void Configure(){
        if(ReadCap(0x100E,Get)==0)throw new Exception("The Epson driver requires its settings window. Use Shift + Scan cards for manual scanning.");
        WriteCap(Indicators,Bool,0);
        WriteCap(Feeder,Bool,1);
        WriteCap(Duplex,Bool,foilDuplex?1:0);
        if(foilDuplex){
            // Suppressing a side would shift every subsequent front/back pair.
            const ushort discardBlank=0x1134;
            var discard=ReadCap(discardBlank);
            if(discard.HasValue&&discard.Value!=-2&&discard.Value!=65534){
                WriteCap(discardBlank,Int16,-2);
                discard=ReadCap(discardBlank);
                if(discard!=-2&&discard!=65534)throw new IOException("Could not disable blank-page skipping for paired scans.");
            }
        }
        WriteCap(AutoFeed,Bool,1);
        WriteCap(1,Int16,TransferLimit);
        WriteCap(TransferMode,UInt16,0);
        WriteCap(PixelType,UInt16,2);
        WriteCap(0x1101,Fix32,100); // ICAP_BRIGHTNESS, modest lift on the -1000..1000 TWAIN scale.
        WriteCap(Units,UInt16,0);
        WriteCap(AutoCrop,Bool,1);
        WriteCap(XRes,Fix32,Dpi);
        WriteCap(YRes,Fix32,Dpi);
        var units=ReadCap(Units);var x=ReadCap(XRes);var y=ReadCap(YRes);
        if(units!=0||x!=Dpi||y!=Dpi)throw new Exception("The scanner could not confirm 600 ├ù 600 dpi. No cards were fed. Hold Shift while clicking Scan cards to use Epson's settings.");
        if(foilDuplex&&ReadCap(Duplex)!=1)throw new IOException("The driver could not confirm two-sided scanning. No cards were fed.");
        if(!foilDuplex&&ReadCap(Duplex)==1)throw new Exception("Could not switch to single-sided scanning. Use Shift + Scan cards to check the Epson settings.");
        if(ReadCap(PixelType)!=2)throw new Exception("The scanner did not confirm color mode. Use Shift + Scan cards to check the Epson settings.");
        ReadCap(AutoCrop);ReadCap(AutoFeed);
        if(probing)Console.WriteLine("Confirmed "+Dpi+" x "+Dpi+" dpi RGB.");
    }
    int pageLimit=-1;
    bool probing,quick;
    public void Run(string target,bool manual=false,bool probe=false,string batch=null,int limit=-1,int dpi=600,bool foilDuplex=false){
        this.foilDuplex=foilDuplex;
        pageLimit=limit; Dpi=dpi; if(dpi!=300&&dpi!=600)throw new ArgumentException("Unsupported resolution.");
        probing=probe;quick=!manual;
        var available=List();
        if(string.IsNullOrWhiteSpace(available))throw new Exception("No 64-bit TWAIN scanners found.");
        ushort rc;
        if(manual&&available.Trim().Contains("\n"))rc=Control(Identity,Choose,source);
        else{
            rc=Control(Identity,First,source);
            while(rc==0 && !manual){
                var name=Marshal.PtrToStringAnsi(IntPtr.Add(source,122),34).TrimEnd('\0');
                if(name.Replace(" ","").Replace("-","").Equals("EPSONES400II",StringComparison.OrdinalIgnoreCase))break;
                rc=Control(Identity,Next,source);
            }
            if(rc!=0)throw new Exception("EPSON ES-400 II was not found. Connect the scanner or use Shift + Scan cards to choose a different source.");
        }
        if(rc==3)return;
        Check(rc,"Could not select scanner");
        rc=Control(Identity,OpenSource,source);
        if(rc!=0){
            Clear(value);
            var cc=Dsm(app,IntPtr.Zero,1,8,Get,value)==0?Marshal.ReadInt16(value): -1;
            throw new Exception("Could not open the Epson. Check the USB connection, wake the scanner, and close any other scanning software. (TWAIN "+rc+", condition "+cc+")");
        }
        opened=true;
        if(!manual){
            Marshal.WriteInt16(ui,0,0);Marshal.WriteInt16(ui,2,0);
            Configure();
        }
        if(pageLimit>0){
            if(manual||ReadCap(1)!=TransferLimit||(!foilDuplex&&ReadCap(Duplex)==1))
                throw new IOException("The driver could not confirm the section feed limit. No scan was started.");
        }
        if(probe)return;
        rc=Control(Ui,Enable,ui);if(rc==3)return;
        Check(rc,"Could not start scanning. Check that the feeder is loaded and the Epson is available");enabled=true;
        Msg m;
        while(GetMessage(out m,IntPtr.Zero,0,0)>0){
            Marshal.StructureToPtr(m,msg,false);Marshal.WriteInt16(evt,IntPtr.Size,0);
            var result=Control(Event,ProcessEvent,evt);
            if(result==4){
                switch(Marshal.ReadInt16(evt,IntPtr.Size)){
                    case 0x101: Transfer(target,batch);return;
                    case 0x102:case 0x103:return;
                }
            }else{TranslateMessage(ref m);DispatchMessage(ref m);}
        }
    }
    void Transfer(string target,string batch){
        pending=true;
        int n=0;byte[] first=null;
        while(pending){
            Clear(value);
            Check(Dsm(app,source,2,0x101,Get,value),"Could not read scan information");
            int dx=Marshal.ReadInt32(value,0),dy=Marshal.ReadInt32(value,4);
            if(quick&&((dx>0&&dx!=Dpi)||(dy>0&&dy!=Dpi)))
                throw new Exception("The driver changed the resolution during transfer. Check Epson settings with Shift + Scan cards.");
            Clear(value);
            var result=Dsm(app,source,2,0x104,Get,value);
            if(result==3){if(first!=null)throw new IOException("Only one side arrived. Rescan the last foil.");return;}
            if(result!=6)throw new Exception("Image transfer failed ("+result+").");
            var h=Marshal.ReadIntPtr(value);
            if(h==IntPtr.Zero)throw new Exception("Scanner returned an empty image.");
            try{
                var p=GlobalLock(h);
                if(p==IntPtr.Zero)throw new IOException("Could not read scanner memory.");
                try{
                    int size=checked((int)GlobalSize(h).ToUInt64());
                    var dib=new byte[size];Marshal.Copy(p,dib,0,size);
                    var image=DibToPng(dib,quick?Dpi:0);
                    if(foilDuplex&&first==null){first=image;}
                    else{
                    byte[] alternate=null;
                    if(foilDuplex){
                        var chosen=FoilPair.Artwork(first,image);
                        alternate=ReferenceEquals(chosen,first)?image:first;
                        image=chosen;first=null;
                    }
                    var file=Path.Combine(target,ScanBatch.FileName(batch,++n));
                    File.WriteAllBytes(file+".partial",image);
                    if(alternate!=null){
                        File.WriteAllBytes(file+".other.partial",alternate);
                        File.Move(file+".other.partial",file+".other");
                    }
                    File.Move(file+".partial",file);
                    }
                }finally{GlobalUnlock(h);}
            }finally{GlobalFree(h);}
            Clear(value);Check(Control(Pending,EndTransfer,value),"Could not finish transfer");pending=Marshal.ReadInt16(value)!=0;
            if(!pending&&first!=null)throw new IOException("Only one side arrived. Rescan the last foil.");
            if(pageLimit>0&&n>=pageLimit)return;
        }
    }
    public static byte[] DibToPng(byte[] dib,int resolution=0){
        int header=BitConverter.ToInt32(dib,0),bits=BitConverter.ToUInt16(dib,14),colors=BitConverter.ToInt32(dib,32);
        if(header<40||header>dib.Length||bits>32||bits<1)throw new InvalidDataException("Unsupported scanner image.");
        if(colors==0&&bits<=8)colors=1<<bits;
        int masks=header==40&&BitConverter.ToInt32(dib,16)==3?12:0;
        using(var ms=new MemoryStream())using(var bw=new BinaryWriter(ms)){
            bw.Write((ushort)0x4d42);bw.Write(14+dib.Length);bw.Write(0);bw.Write(14+header+colors*4+masks);bw.Write(dib);ms.Position=0;
            using(var bitmap=new Bitmap(ms)){
                if(resolution>0)bitmap.SetResolution(resolution,resolution);
                return Reader.Png(bitmap);
            }
        }
    }
    public void Dispose(){
        if(pending)Control(Pending,Reset,value);
        if(enabled)Control(Ui,Disable,ui);
        if(opened)Control(Identity,CloseSource,source);
        if(manager)Control(Parent,CloseManager,parent);
        foreach(var p in new[]{app,source,parent,ui,evt,msg,value})Marshal.FreeHGlobal(p);
    }
}

