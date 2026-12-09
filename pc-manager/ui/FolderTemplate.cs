using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;

namespace PCManager {
    [DataContract]
    internal sealed class FolderTemplate {
        [DataMember] internal string Name;
        [DataMember] internal FolderTemplateEntry[] Entries;
        public override string ToString()=>Name;
    }

    [DataContract]
    internal sealed class FolderTemplateEntry {
        [DataMember] internal string Relative;
        [DataMember] internal long? Bytes; // A null size is a directory, not a zero-byte file.
    }

    internal static class FolderTemplateEngine {
        internal const int EntryLimit=4000, TemplateLimit=32, TextLimit=1048576;
        const long StoreLimit=8*1024*1024;
        static readonly HashSet<string> Reserved=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
            "CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9",
            "LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9","CONIN$","CONOUT$"};
        static readonly CultureInfo Tr=CultureInfo.GetCultureInfo("tr-TR");
        internal enum State { Same, Size, Missing, Extra, Type }
        internal sealed class Row {
            internal State Status;
            internal long? ExpectedBytes, ActualBytes;
            public string Relative {get;internal set;}
            public string Result=>Status==State.Same?"Uyumlu":Status==State.Size?"Boyut farklı":
                Status==State.Missing?"Eksik":Status==State.Extra?"Fazla":"Tür farklı";
            static string Value(long? n)=>n.HasValue?n.Value.ToString("N0",Tr):"—";
            public string Expected=>Value(ExpectedBytes);
            public string Actual=>Value(ActualBytes);
            public string Difference=>ExpectedBytes.HasValue&&ActualBytes.HasValue?
                (ActualBytes.Value-ExpectedBytes.Value).ToString("+#,0;-#,0;0",Tr):"—";
        }
        static string CleanPath(string candidate){
            string value=candidate.Replace('\\','/').TrimEnd('/');
            if(value.Length==0||value.Length>230)throw new InvalidDataException("Göreli yol 1–230 karakter olmalı.");
            var parts=value.Split('/');
            if(parts.Length>24||parts.Any(p=>p.Length==0||p=="."||p==".."||p.EndsWith(" ")||p.EndsWith(".")||
                Reserved.Contains(p.Split('.')[0])||p.Any(c=>c<32||"<>:\"|?*".IndexOf(c)>=0)))
                throw new InvalidDataException("Geçersiz göreli yol: "+candidate);
            return value;
        }
        static FolderTemplateEntry[] Normalize(IEnumerable<FolderTemplateEntry> entries){
            var paths=new Dictionary<string,FolderTemplateEntry>(StringComparer.OrdinalIgnoreCase);
            foreach(var item in entries){
                if(item==null||item.Relative==null||item.Bytes<0)throw new InvalidDataException("Geçersiz dosya boyutu veya yol.");
                string name=CleanPath(item.Relative);
                if(paths.ContainsKey(name))throw new InvalidDataException("Aynı yol birden fazla kez girildi: "+name);
                paths.Add(name,new FolderTemplateEntry{Relative=name,Bytes=item.Bytes});
                CheckCount(paths.Count);
            }
            foreach(var p in paths.Keys.ToArray()){
                for(int i=p.LastIndexOf('/');i>=0;i=p.LastIndexOf('/',i-1)){
                    string parent=p.Substring(0,i);
                    if(paths.TryGetValue(parent,out var entry)){
                        if(entry.Bytes.HasValue)throw new InvalidDataException("Dosya alt klasör olamaz: "+parent);
                    }else{
                        paths[parent]=new FolderTemplateEntry{Relative=parent};CheckCount(paths.Count);
                    }
                }
            }
            return paths.Values.OrderBy(e=>e.Relative,StringComparer.OrdinalIgnoreCase).ToArray();
        }
        static void CheckCount(int count){
            if(count>EntryLimit)throw new InvalidDataException("4000 dosya ve klasör sınırı aşıldı. Daha küçük bir klasör seç.");
        }
        internal static FolderTemplate Build(string name,IEnumerable<FolderTemplateEntry> entries){
            name=(name??"").Trim();
            if(name.Length==0||name.Length>64||name.Any(char.IsControl))throw new InvalidDataException("Şablona 1–64 karakterlik bir ad ver.");
            var sorted=Normalize(entries);
            if(sorted.Length==0)throw new InvalidDataException("Şablona en az bir dosya veya klasör ekle.");
            return new FolderTemplate{Name=name,Entries=sorted};
        }
        internal static FolderTemplate Parse(string name,string text){
            if(text.Length>TextLimit)throw new InvalidDataException("Şablon metni çok uzun.");
            var entries=new List<FolderTemplateEntry>();
            using(var reader=new StringReader(text)){
                string line;int row=0;
                while((line=reader.ReadLine())!=null){
                    row++;line=line.Trim();if(line.Length==0)continue;
                    string[] parts=line.Split('|');
                    if(parts.Length==1&&(line.EndsWith("/")||line.EndsWith("\\")))
                        entries.Add(new FolderTemplateEntry{Relative=line});
                    else if(parts.Length==2&&long.TryParse(parts[1].Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out var length))
                        entries.Add(new FolderTemplateEntry{Relative=parts[0].Trim(),Bytes=length});
                    else throw new InvalidDataException(row+". satır: Dosya için yol | bayt yaz; klasör adını / ile bitir.");
                    CheckCount(entries.Count);
                }
            }
            return Build(name,entries);
        }
        internal static string Format(IEnumerable<FolderTemplateEntry> entries)=>
            string.Join(Environment.NewLine,entries.Select(e=>e.Relative+(e.Bytes.HasValue?
                " | "+e.Bytes.Value.ToString(CultureInfo.InvariantCulture):"/")));
        internal static FolderTemplateEntry[] Capture(string path,CancellationToken token){
            token.ThrowIfCancellationRequested();
            if(!Path.IsPathRooted(path.Trim()))throw new InvalidDataException("Klasörün tam yolunu yaz veya klasör seçiciyi kullan.");
            string root=Path.GetFullPath(path.Trim());
            if(root.StartsWith(@"\\",StringComparison.Ordinal)||new DriveInfo(Path.GetPathRoot(root)).DriveType==DriveType.Network)
                throw new InvalidDataException("Yerel bir diskten klasör seç.");
            var entries=new List<FolderTemplateEntry>();
            var info=new DirectoryInfo(root);
            for(var parent=info;parent!=null;parent=parent.Parent)CheckLink(parent);
            void Scan(DirectoryInfo folder,string prefix,int depth){
                if(depth>24)throw new InvalidDataException("Klasör derinliği sınırı aşıldı.");
                foreach(var item in folder.EnumerateFileSystemInfos()){
                    token.ThrowIfCancellationRequested();CheckLink(item);
                    string rel=CleanPath(prefix+item.Name);
                    if(item is DirectoryInfo dir){
                        entries.Add(new FolderTemplateEntry{Relative=rel});CheckCount(entries.Count);
                        Scan(dir,rel+"/",depth+1);
                    }else{
                        entries.Add(new FolderTemplateEntry{Relative=rel,Bytes=((FileInfo)item).Length});CheckCount(entries.Count);
                    }
                }
            }
            Scan(info,"",0);token.ThrowIfCancellationRequested();
            return Normalize(entries);
        }
        static void CheckLink(FileSystemInfo item){
            var attributes=item.Attributes;
            if((attributes&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("Bağlantı izlenmedi; tarama tamamlanmadı: "+item.Name);
        }
        internal static Row[] Compare(FolderTemplate basis,FolderTemplateEntry[] actual,CancellationToken token){
            var all=actual.ToDictionary(x=>x.Relative,StringComparer.OrdinalIgnoreCase);
            var result=new List<Row>();
            foreach(var expected in basis.Entries){
                token.ThrowIfCancellationRequested();
                all.TryGetValue(expected.Relative,out var found);all.Remove(expected.Relative);
                result.Add(new Row{Relative=expected.Relative,ExpectedBytes=expected.Bytes,ActualBytes=found?.Bytes,
                    Status=found==null?State.Missing:found.Bytes.HasValue!=expected.Bytes.HasValue?State.Type:
                        found.Bytes!=expected.Bytes?State.Size:State.Same});
            }
            foreach(var item in all.Values){
                token.ThrowIfCancellationRequested();
                result.Add(new Row{Relative=item.Relative,ActualBytes=item.Bytes,Status=State.Extra});
            }
            return result.OrderBy(r=>r.Status==State.Same?1:0).ThenBy(r=>r.Relative,StringComparer.OrdinalIgnoreCase).ToArray();
        }
        static DataContractJsonSerializer Serializer()=>new DataContractJsonSerializer(typeof(FolderTemplate[]));
        static FolderTemplate[] CheckStore(FolderTemplate[] templates){
            if(templates==null||templates.Length>TemplateLimit)throw new InvalidDataException("32 kayıtlı şablon sınırı aşıldı.");
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return templates.Select(t=>{
                if(t?.Entries==null)throw new InvalidDataException("Geçersiz kayıtlı şablon.");
                var valid=Build(t.Name,t.Entries);
                if(!names.Add(valid.Name))throw new InvalidDataException("Şablon adı zaten var.");
                return valid;
            }).ToArray();
        }
        internal static FolderTemplate[] Load(string path){
            if(!File.Exists(path))return Array.Empty<FolderTemplate>();
            using(var file=File.OpenRead(path)){
                if(file.Length>StoreLimit)throw new InvalidDataException("Şablon deposu çok büyük.");
                return CheckStore((FolderTemplate[])Serializer().ReadObject(file));
            }
        }
        internal static void Save(string path,FolderTemplate[] templates){
            var valid=CheckStore(templates);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    Serializer().WriteObject(file,valid);
                    if(file.Length>StoreLimit)throw new InvalidDataException("Şablon deposu boyut sınırını aşıyor.");
                }
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            }finally{try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }
}
