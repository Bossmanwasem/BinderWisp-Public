using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

// Only Cardfolio-created, single-page scans in the watched folder qualify.
// Keep the watched entry unchanged so its timestamp and import key stay valid.
internal static class ScanSharing {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateHardLink(string link,string existing,IntPtr security);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool MoveFileEx(string source,string target,int flags);
    [StructLayout(LayoutKind.Sequential)]
    struct FileInfoNative {
        public uint attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME created,accessed,written;
        public uint volume,sizeHigh,sizeLow,links,idHigh,idLow;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle file,out FileInfoNative info);
    static FileInfoNative Info(FileStream stream){
        FileInfoNative info;
        if(!GetFileInformationByHandle(stream.SafeFileHandle,out info))throw new Win32Exception(Marshal.GetLastWin32Error());
        return info;
    }
    static bool Same(FileStream a,FileStream b){
        var x=Info(a);var y=Info(b);
        return x.volume==y.volume&&x.idLow==y.idLow&&x.idHigh==y.idHigh&&x.links>1&&y.links>1;
    }
    static readonly Regex ScanName=new Regex(@"\AScan \d{4}-\d\d-\d\d \d{6} \d{3}(?: - (?:Foil|Nonfoil)(?: - [A-Z0-9]{2,12})?)? - \d{3,}\.png\z",RegexOptions.CultureInvariant);
    static readonly Regex ImageName=new Regex(@"\A[a-f0-9]{64}-1\.png\z",RegexOptions.CultureInvariant);
    static bool Plain(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;}
    static string Digest(Stream input){
        using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(input)).Replace("-","").ToLowerInvariant();
    }
    internal static bool Matches(Stream input,Stream stored,string expected){
        return Digest(input)==expected&&(stored==null||Digest(stored)==expected);
    }
    internal enum Result {Skipped,Linked,Shared}
    internal static Result Share(Catalog cat,string source,string image,bool newFile){
        string images=Path.Combine(cat.Data,"Images");
        if(!ScanName.IsMatch(Path.GetFileName(source))||!ImageName.IsMatch(Path.GetFileName(image))||
            !string.Equals(Path.GetFullPath(Path.GetDirectoryName(source)),Path.GetFullPath(cat.Inbox),StringComparison.OrdinalIgnoreCase)||
            !string.Equals(Path.GetFullPath(Path.GetDirectoryName(image)),Path.GetFullPath(images),StringComparison.OrdinalIgnoreCase)||
            !Plain(cat.Inbox)||!Plain(cat.Data)||!Plain(images)||!Plain(source)||(!newFile&&!Plain(image)))return Result.Skipped;
        var expected=Path.GetFileName(image).Substring(0,64);
        // Renaming the staged hard link needs delete sharing on the same file.
        using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
        using(var stored=newFile?null:new FileStream(image,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
            if(stored!=null){
                if(Same(input,stored))return Result.Shared;
                if(input.Length!=stored.Length||Info(stored).links>1)return Result.Skipped;
            }
            // Validate a staged link before atomically renaming it. No delete-then-create gap.
            string temp=Path.Combine(images,Guid.NewGuid().ToString("N")+".linking");
            if(!CreateHardLink(temp,source,IntPtr.Zero))throw new Win32Exception(Marshal.GetLastWin32Error());
            try{
                using(var link=File.OpenRead(temp))if(!Same(input,link))return Result.Skipped;
                if(!Matches(input,stored,expected))return Result.Skipped;
                if(!MoveFileEx(temp,image,newFile?8:9))throw new Win32Exception(Marshal.GetLastWin32Error());
                return Result.Linked;
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
    internal static bool TryNew(Catalog cat,string source,string image){
        try{return Share(cat,source,image,true)==Result.Linked;}
        catch(IOException){}catch(UnauthorizedAccessException){}catch(Win32Exception){}
        return false;
    }
    internal sealed class Report {
        internal int linked,shared,skipped;
        internal long bytes;
        internal string error;
        public override string ToString(){
            return (linked+shared)+" shared scans · "+(bytes/1048576.0).ToString("N1")+" MiB saved · "+skipped+" skipped."+
                (error==null?"":" "+error);
        }
    }
    internal static Report Optimize(Catalog cat,IEnumerable<Card> snapshot){
        var report=new Report();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var c in snapshot){
            foreach(var scan in new[]{(ScanImage)c}.Concat(c.ExtraScans)){
                if(scan.Page!=1||!ScanName.IsMatch(scan.Source??"")||!ImageName.IsMatch(scan.File??"")||!seen.Add(scan.File))continue;
                var path=Path.Combine(cat.Inbox,scan.Source);
                var image=cat.ImageOf(scan);
                try{
                    if(!File.Exists(image)||!File.Exists(path))continue;
                    var status=Share(cat,path,image,false);
                    if(status==Result.Skipped){report.skipped++;continue;}
                    if(status==Result.Linked)report.linked++;else report.shared++;
                    report.bytes+=new FileInfo(path).Length;
                }catch(Exception e){
                    if(!(e is IOException||e is UnauthorizedAccessException||e is Win32Exception))throw;
                    report.skipped++;
                    if(report.error==null)report.error=e.Message;
                }
            }
        }
        return report;
    }
}
