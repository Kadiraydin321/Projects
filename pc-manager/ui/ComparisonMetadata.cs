using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace PCManager {
    internal sealed class CompareFileMetadata {
        internal string Name,Extension,FullPath,Size,Created,Modified,Accessed,Attributes;
        internal static CompareFileMetadata Read(string path){
            var info=new FileInfo(Path.GetFullPath(path));
            info.Refresh();
            var attrs=info.Attributes;
            if((attrs&FileAttributes.Directory)!=0)throw new IOException("Dosya yerine klasör seçildi.");
            if(!info.Exists)throw new FileNotFoundException("Dosya bulunamadı veya erişilemiyor.");
            var names=new[]{Tuple.Create(FileAttributes.ReadOnly,"Salt okunur"),Tuple.Create(FileAttributes.Hidden,"Gizli"),
                Tuple.Create(FileAttributes.System,"Sistem"),Tuple.Create(FileAttributes.Archive,"Arşiv"),
                Tuple.Create(FileAttributes.Compressed,"Sıkıştırılmış"),Tuple.Create(FileAttributes.Encrypted,"Şifreli"),
                Tuple.Create(FileAttributes.ReparsePoint,"Bağlantı"),Tuple.Create(FileAttributes.Offline,"Çevrimdışı"),
                Tuple.Create(FileAttributes.Temporary,"Geçici"),Tuple.Create(FileAttributes.NotContentIndexed,"İndekslenmemiş"),
                Tuple.Create(FileAttributes.SparseFile,"Seyrek")};
            var known=names.Aggregate(FileAttributes.Normal,(mask,item)=>mask|item.Item1);
            var labels=names.Where(x=>(attrs&x.Item1)!=0).Select(x=>x.Item2).ToList();
            if((attrs&~known)!=0)labels.Add((attrs&~known).ToString());
            return new CompareFileMetadata{Name=info.Name,Extension=string.IsNullOrEmpty(info.Extension)?"Uzantısız":info.Extension,
                FullPath=info.FullName,Size=info.Length.ToString("N0",CultureInfo.GetCultureInfo("tr-TR"))+" bayt",
                Created=ComparisonEngine.FormatDate(info.CreationTimeUtc),Modified=ComparisonEngine.FormatDate(info.LastWriteTimeUtc),
                Accessed=ComparisonEngine.FormatDate(info.LastAccessTimeUtc),Attributes=labels.Count==0?"Normal":string.Join(", ",labels)};
        }
    }

}
