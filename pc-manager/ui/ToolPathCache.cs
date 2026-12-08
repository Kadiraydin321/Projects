using System;
using System.IO;
using System.Text;

namespace PCManager {
    internal static class ToolPathCache {
        static string Root=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PC Manager","AracYollari");
        static readonly object Sync=new object();
        internal const string Beyond="beyond-compare-34";
        internal const string Htra="harogic-htra-service";
        internal static string Read(string key,string root=null){
            try{
                lock(Sync){
                    var f=new FileInfo(Path.Combine(root??Root,key+".txt"));
                    if(!f.Exists||f.Length>8192)return null;
                    var value=File.ReadAllText(f.FullName,Encoding.UTF8).Trim();
                    return value.Length==0?null:value;
                }
            }catch(Exception e) when(Expected(e)){return null;}
        }
        internal static void Save(string key,string value,string root=null){
            if(string.IsNullOrWhiteSpace(value)||value.IndexOfAny(new[]{'\n','\r','\0'})>=0||Encoding.UTF8.GetByteCount(value)>8192)return;
            try {
                lock(Sync){
                    root=root??Root;Directory.CreateDirectory(root);
                    var target=Path.Combine(root,key+".txt");
                    var temp=Path.Combine(root,Guid.NewGuid().ToString("N")+".tmp");
                    try{
                        File.WriteAllText(temp,value,new UTF8Encoding(false));
                        if(File.Exists(target))File.Replace(temp,target,null);else File.Move(temp,target);
                    }finally{if(File.Exists(temp))File.Delete(temp);}
                }
            }catch(Exception e) when(Expected(e)){}
        }
        static bool Expected(Exception e)=>e is IOException||e is ArgumentException||e is UnauthorizedAccessException||e is NotSupportedException||e is System.Security.SecurityException;
    }
}
