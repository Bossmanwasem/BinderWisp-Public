using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using Forms=System.Windows.Forms;

internal partial class MainApp {
    MusicBrowser musicBrowser;
    void ShowMusicPage(bool show){
        Find<DockPanel>("LibraryPage").Visibility=Visible(!show);
        Find<DockPanel>("MusicPage").Visibility=Visible(show);
        if(!show||musicBrowser!=null)return;
        var viewport=Find<Grid>("MusicViewport");
        var host=new WindowsFormsHost();
        var panel=new Forms.Panel();host.Child=panel;viewport.Children.Add(host);
        musicBrowser=new MusicBrowser(panel,message=>{
            viewport.Children.Remove(host);
            var label=Txt(message,15);label.TextWrapping=TextWrapping.Wrap;viewport.Children.Add(label);
        });
        win.Closed+=delegate{musicBrowser.Dispose();host.Dispose();};
        musicBrowser.Start();
    }
}
// WebView2's base COM interfaces are version-stable. Only the documented slots
// needed for one child controller, bounds, navigation and shutdown are used.
[ComVisible(true),InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("4E8A3389-C9D8-4BD2-B6B5-124FEE6CC14D")]
public interface IMusicEnvironmentReady { [PreserveSig]int Invoke(int error,IntPtr environment); }
[ComVisible(true),InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("6C4819F3-C9B7-4260-8127-C9F5BDE7F68C")]
public interface IMusicControllerReady { [PreserveSig]int Invoke(int error,IntPtr controller); }
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class MusicBrowser:IMusicEnvironmentReady,IMusicControllerReady,IDisposable {
    readonly Forms.Panel panel;readonly Action<string> failed;
    IntPtr controller;bool disposed;
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadLibraryEx(string file,IntPtr reserved,uint flags);
    [DllImport("kernel32",CharSet=CharSet.Ansi,ExactSpelling=true)]static extern IntPtr GetProcAddress(IntPtr module,string name);
    delegate int CreateEnv(IntPtr browser,[MarshalAs(UnmanagedType.LPWStr)]string profile,IntPtr options,[MarshalAs(UnmanagedType.Interface)]IMusicEnvironmentReady ready);
    delegate int CreateController(IntPtr env,IntPtr parent,[MarshalAs(UnmanagedType.Interface)]IMusicControllerReady ready);
    delegate int GetCore(IntPtr ctl,out IntPtr core);
    delegate int NavigateUri(IntPtr core,[MarshalAs(UnmanagedType.LPWStr)]string url);
    delegate int Resize(IntPtr ctl,Bounds bounds);
    delegate int CloseController(IntPtr ctl);
    [StructLayout(LayoutKind.Sequential)]struct Bounds{public int Left,Top,Right,Bottom;}
    static T Slot<T>(IntPtr ptr,int index) where T:class{
        return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(ptr),index*IntPtr.Size),typeof(T)) as T;
    }
    internal MusicBrowser(Forms.Panel p,Action<string> failure){panel=p;failed=failure;panel.SizeChanged+=delegate{Fit();};}
    void Fit(){if(controller!=IntPtr.Zero)Slot<Resize>(controller,6)(controller,new Bounds{Right=panel.ClientSize.Width,Bottom=panel.ClientSize.Height});}
    internal void Start(){
        try{
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BinderWisp Public","Music");
            Directory.CreateDirectory(folder);
            byte[] bytes;using(var s=typeof(MusicBrowser).Assembly.GetManifestResourceStream("music.loader"))using(var m=new MemoryStream()){s.CopyTo(m);bytes=m.ToArray();}
            var dll=Path.Combine(folder,"WebView2Loader-"+Catalog.Hash(bytes).Substring(0,16)+".dll");
            if(!File.Exists(dll)||!File.ReadAllBytes(dll).SequenceEqual(bytes))File.WriteAllBytes(dll,bytes);
            var module=LoadLibraryEx(dll,IntPtr.Zero,0x800);
            if(module==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            var create=(CreateEnv)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module,"CreateCoreWebView2EnvironmentWithOptions"),typeof(CreateEnv));
            Marshal.ThrowExceptionForHR(create(IntPtr.Zero,Path.Combine(folder,"Profile"),IntPtr.Zero,this));
        }catch(Exception ex){Report(ex);}
    }
    void Report(Exception e){if(!disposed)failed("YouTube Music could not open in this page. "+e.Message);}
    int IMusicEnvironmentReady.Invoke(int error,IntPtr env){
        try{if(!disposed){Marshal.ThrowExceptionForHR(error);Marshal.ThrowExceptionForHR(Slot<CreateController>(env,3)(env,panel.Handle,this));}}
        catch(Exception e){Report(e);}return 0;
    }
    int IMusicControllerReady.Invoke(int error,IntPtr ctl){
        try{if(!disposed){Marshal.ThrowExceptionForHR(error);Marshal.AddRef(ctl);controller=ctl;Fit();
            IntPtr core;Marshal.ThrowExceptionForHR(Slot<GetCore>(ctl,25)(ctl,out core));
            try{Marshal.ThrowExceptionForHR(Slot<NavigateUri>(core,5)(core,"https://music.youtube.com/"));}finally{Marshal.Release(core);}
        }}catch(Exception e){Report(e);}return 0;
    }
    public void Dispose(){disposed=true;if(controller!=IntPtr.Zero){Slot<CloseController>(controller,24)(controller);Marshal.Release(controller);controller=IntPtr.Zero;}}
}
