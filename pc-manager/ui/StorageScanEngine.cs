using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace PCManager {
    public sealed class StorageScanRow {
        static readonly CultureInfo Turkish=CultureInfo.GetCultureInfo("tr-TR");
        public string RelativePath {get;}
        public decimal Bytes {get;}
        public string DisplaySize=>Size(Bytes);
        internal readonly bool IsDirectory;
        internal readonly DateTime CreatedUtc,ModifiedUtc;
        internal StorageScanRow(string relative,decimal bytes,bool directory,DateTime created,DateTime modified){
            RelativePath=relative;Bytes=bytes;IsDirectory=directory;CreatedUtc=created;ModifiedUtc=modified;
        }
        internal static string Size(decimal bytes){
            if(bytes<1024)return bytes.ToString("N0",Turkish)+" B";
            string[] units={"KiB","MiB","GiB","TiB","PiB","EiB"};
            decimal value=bytes/1024;int index=0;
            while(value>=1024&&index<units.Length-1){value/=1024;index++;}
            return value.ToString("N2",Turkish)+" "+units[index];
        }
    }
    internal static class StorageScanEngine {
        internal const int DefaultLimit=250000, MaxDepth=64, TopCount=50, DefaultSeconds=60;
        internal enum StopReason {Finished,EntryLimit,TimeLimit,Cancelled}
        internal sealed class Result {
            internal int Seen,Files,Folders,SkippedLinks,Errors,SkippedDepth;
            internal decimal Total;
            internal StopReason Stop;
            internal StorageScanRow[] TopFolders,TopFiles;
            internal string Root;
            internal DateTime RootCreatedUtc;
            internal readonly List<string> ErrorExamples=new List<string>();
        }
        sealed class Biggest {
            readonly SortedSet<StorageScanRow> rows=new SortedSet<StorageScanRow>(
                Comparer<StorageScanRow>.Create((a,b)=>{
                    int cmp=a.Bytes.CompareTo(b.Bytes);
                    return cmp==0?string.CompareOrdinal(b.RelativePath,a.RelativePath):cmp;
                }));
            internal bool Needs(decimal bytes)=>rows.Count<TopCount||bytes>=rows.Min.Bytes;
            internal void Add(string path,decimal bytes,bool directory,DateTime created,DateTime modified){
                if(!Needs(bytes))return;
                if(rows.Add(new StorageScanRow(path,bytes,directory,created,modified))&&rows.Count>TopCount)rows.Remove(rows.Min);
            }
            internal StorageScanRow[] ToArray()=>rows.Reverse().ToArray();
        }
        sealed class Folder : IDisposable {
            internal readonly string Relative;
            internal readonly IEnumerator<FileSystemInfo> Entries;
            internal decimal Total;
            internal readonly DateTime CreatedUtc,ModifiedUtc;
            internal Folder(string path,string relative,DateTime created=default(DateTime),DateTime modified=default(DateTime)){
                Relative=relative;CreatedUtc=created;ModifiedUtc=modified;
                Entries=new DirectoryInfo(path).EnumerateFileSystemInfos().GetEnumerator();
            }
            public void Dispose(){Entries.Dispose();}
        }
        static bool IsLink(FileAttributes attributes)=>(attributes&FileAttributes.ReparsePoint)!=0;
        static bool Expected(Exception e)=>e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException;
        static string CheckedRoot(string root){
            string full=Path.GetFullPath(root);
            var cursor=new DirectoryInfo(full);
            var ancestors=new Stack<DirectoryInfo>();
            for(var current=cursor;current!=null;current=current.Parent)ancestors.Push(current);
            while(ancestors.Count>0){
                var attributes=File.GetAttributes(ancestors.Pop().FullName);
                if(IsLink(attributes))throw new IOException("Seçilen klasör veya üst klasörü bir bağlantı. Doğrudan gerçek klasörü seç.");
                if((attributes&FileAttributes.Directory)==0)throw new IOException("Seçilen yol klasör değil.");
            }
            return cursor.FullName;
        }
        internal static Result Read(string root,CancellationToken token,int limit=DefaultLimit,TimeSpan? duration=null){
            if(limit<=0)throw new ArgumentOutOfRangeException(nameof(limit));
            token.ThrowIfCancellationRequested();
            string full=CheckedRoot(root);
            var watch=Stopwatch.StartNew();
            var budget=duration??TimeSpan.FromSeconds(DefaultSeconds);
            var result=new Result{Root=full,RootCreatedUtc=Directory.GetCreationTimeUtc(full)};
            var folders=new Biggest();
            var files=new Biggest();
            var stack=new Stack<Folder>();
            void Fault(string relative){
                result.Errors++;
                if(result.ErrorExamples.Count<8)result.ErrorExamples.Add(relative.Length==0?".":relative);
            }
            void FinishFolder(){
                var current=stack.Pop();
                current.Dispose();
                if(stack.Count==0){result.Total=current.Total;return;}
                if(stack.Count==1)folders.Add(current.Relative,current.Total,true,current.CreatedUtc,current.ModifiedUtc);
                stack.Peek().Total+=current.Total;
            }
            try{
                stack.Push(new Folder(full,""));
                while(stack.Count>0){
                    if(token.IsCancellationRequested){result.Stop=StopReason.Cancelled;break;}
                    if(watch.Elapsed>=budget){result.Stop=StopReason.TimeLimit;break;}
                    var folder=stack.Peek();
                    FileSystemInfo entry=null;
                    try{
                        if(folder.Entries.MoveNext())entry=folder.Entries.Current;
                    }catch(Exception e) when(Expected(e)){Fault(folder.Relative);}
                    if(entry==null){FinishFolder();continue;}
                    if(result.Seen==limit){result.Stop=StopReason.EntryLimit;break;}
                    result.Seen++;
                    string relative=folder.Relative.Length==0?entry.Name:Path.Combine(folder.Relative,entry.Name);
                    try{
                        FileAttributes attributes=entry.Attributes;
                        if(IsLink(attributes)){result.SkippedLinks++;continue;}
                        if((attributes&FileAttributes.Directory)!=0){
                            if(stack.Count>=MaxDepth){result.SkippedDepth++;continue;}
                            // Recheck before entering, as the selected tree may be edited during the scan.
                            if(IsLink(File.GetAttributes(entry.FullName))){result.SkippedLinks++;continue;}
                            stack.Push(stack.Count==1?
                                new Folder(entry.FullName,relative,entry.CreationTimeUtc,entry.LastWriteTimeUtc):
                                new Folder(entry.FullName,relative));
                            result.Folders++;
                        }else {
                            long bytes=((FileInfo)entry).Length;
                            result.Files++;folder.Total+=bytes;
                            if(files.Needs(bytes))files.Add(relative,bytes,false,entry.CreationTimeUtc,entry.LastWriteTimeUtc);
                        }
                    }catch(Exception e) when(Expected(e)){Fault(relative);}
                }
            }finally{
                while(stack.Count>0)FinishFolder();
            }
            result.TopFolders=folders.ToArray();
            result.TopFiles=files.ToArray();
            return result;
        }
    }
}
