using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Media;

// Keyrune set symbols by Andrew Gioia. Attribution and terms in Keyrune-License.md.
internal static class SetSymbols {
    static readonly Dictionary<string,string> paths=new Dictionary<string,string>();
    static readonly Dictionary<string,Geometry> shapes=new Dictionary<string,Geometry>();
    static SetSymbols(){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("SetSymbols.gz"))
        using(var reader=new StreamReader(new GZipStream(stream,CompressionMode.Decompress))){
            string line;
            while((line=reader.ReadLine())!=null){
                int split=line.IndexOf('\t');
                if(split>0)paths[line.Substring(0,split)]=line.Substring(split+1);
            }
        }
    }
    internal static Geometry Get(string code){
        Geometry shape;string path;
        if(string.IsNullOrEmpty(code)||!paths.TryGetValue(code,out path))return null;
        if(!shapes.TryGetValue(code,out shape)){shape=Geometry.Parse(path);shape.Freeze();shapes.Add(code,shape);}
        return shape;
    }
}
