using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace PCManager {
    internal static class StorageScanSelection {
        static readonly char[] InvalidSegment={'*','?',':','"','|','<','>','\0'};
        static bool IsLink(FileAttributes attributes)=>(attributes&FileAttributes.ReparsePoint)!=0;
        static bool IsDirectory(FileAttributes attributes)=>(attributes&FileAttributes.Directory)!=0;

        // Resolve only rows of the committed scan; reject path transformations,
        // altered entries, and links in every visited component before use.
        internal static string Check(StorageScanEngine.Result scan,StorageScanRow row,bool includeTree,CancellationToken token){
            token.ThrowIfCancellationRequested();
            if(scan==null||row==null)throw new IOException("Önce bir tarama sonucu seç.");
            var ownRows=row.IsDirectory?scan.TopFolders:scan.TopFiles;
            if(Array.IndexOf(ownRows,row)<0)throw new IOException("Seçim bu taramaya ait değil.");
            string full=Path.GetFullPath(scan.Root);
            var parents=new Stack<DirectoryInfo>();
            for(var current=new DirectoryInfo(full);current!=null;current=current.Parent)parents.Push(current);
            while(parents.Count>0){
                token.ThrowIfCancellationRequested();
                var state=File.GetAttributes(parents.Pop().FullName);
                if(!IsDirectory(state)||IsLink(state))throw new IOException("Taranan klasörün yolu değişmiş veya bağlantı içeriyor.");
            }
            if(Directory.GetCreationTimeUtc(full)!=scan.RootCreatedUtc)throw Changed();
            string[] parts=row.RelativePath.Split(new[]{'/','\\'},StringSplitOptions.None);
            string path=full;
            for(int i=0;i<parts.Length;i++){
                token.ThrowIfCancellationRequested();
                var part=parts[i];
                if(part.Length==0||part=="."||part==".."||part.IndexOfAny(InvalidSegment)>=0||
                    part.EndsWith(".",StringComparison.Ordinal)||part.EndsWith(" ",StringComparison.Ordinal))
                    throw new IOException("Geçersiz bir dosya yolu bulundu.");
                path=Path.Combine(path,part);
                var state=File.GetAttributes(path);
                if(IsLink(state))throw new IOException("Bağlantı veya yeniden yönlendirilmiş öğe işlenmez.");
                if(IsDirectory(state)!=(i<parts.Length-1||row.IsDirectory))throw Changed();
            }
            var prefix=full.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
            path=Path.GetFullPath(path);
            if(!path.StartsWith(prefix,StringComparison.Ordinal)||path.Length<=prefix.Length)
                throw new IOException("İşlem yalnız taranan klasörün altındaki öğelerde yapılabilir.");
            VerifyItem(path,row);
            if(includeTree&&row.IsDirectory){
                CheckTree(path,token);
                VerifyItem(path,row);
            }
            token.ThrowIfCancellationRequested();
            return path;
        }
        static IOException Changed()=>new IOException("Öğe taramadan sonra değişmiş. Yeniden tara ve tekrar seç.");
        static void VerifyItem(string path,StorageScanRow row){
            var state=File.GetAttributes(path);
            if(IsLink(state)||IsDirectory(state)!=row.IsDirectory)throw Changed();
            FileSystemInfo info=row.IsDirectory?(FileSystemInfo)new DirectoryInfo(path):new FileInfo(path);
            if(info.CreationTimeUtc!=row.CreatedUtc||info.LastWriteTimeUtc!=row.ModifiedUtc||
                !row.IsDirectory&&((FileInfo)info).Length!=row.Bytes)throw Changed();
        }
        static void CheckTree(string path,CancellationToken token){
            var stack=new Stack<IEnumerator<FileSystemInfo>>();
            var elapsed=Stopwatch.StartNew();
            int seen=0;
            try{
                stack.Push(new DirectoryInfo(path).EnumerateFileSystemInfos().GetEnumerator());
                while(stack.Count>0){
                    token.ThrowIfCancellationRequested();
                    if(elapsed.Elapsed>=TimeSpan.FromSeconds(StorageScanEngine.DefaultSeconds))throw TooLarge();
                    var entries=stack.Peek();
                    if(!entries.MoveNext()){stack.Pop().Dispose();continue;}
                    if(++seen>StorageScanEngine.DefaultLimit)throw TooLarge();
                    var item=entries.Current;
                    var state=File.GetAttributes(item.FullName);
                    if(IsLink(state))throw new IOException("Alt öğelerde bağlantı bulundu; klasörün tamamına işlem uygulanmadı.");
                    if(!IsDirectory(state))continue;
                    if(stack.Count>=StorageScanEngine.MaxDepth)throw TooLarge();
                    stack.Push(new DirectoryInfo(item.FullName).EnumerateFileSystemInfos().GetEnumerator());
                }
            }finally{
                while(stack.Count>0)stack.Pop().Dispose();
            }
        }
        static IOException TooLarge()=>new IOException("Klasör güvenli işlem denetiminin sınırını aşıyor. Daha küçük bir alt klasör seç.");
    }
}
