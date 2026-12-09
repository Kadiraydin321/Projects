using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PCManager;
using Engine=PCManager.FolderTemplateEngine;

static class Program {
    static void Need(bool condition,string label){if(!condition)throw new Exception(label);Console.WriteLine("PASS "+label);}
    static bool Reject(Action run){try{run();return false;}catch(InvalidDataException){return true;}}
    static void Main(string[] args){
        string root=Path.Combine(Path.GetTempPath(),"pcm-template-"+Guid.NewGuid().ToString("N"));
        var target=Directory.CreateDirectory(Path.Combine(root,"Paket-02")).FullName;
        try{
            string text="Ayarlar\\cihaz.ini | 2048\nVeri/kalibrasyon.bin | 65536\nRaporlar/\nNotlar.txt | 0";
            var template=Engine.Parse("Kurulum Paketi A",text);
            Need(template.Entries.Length==6&&template.Entries.Any(x=>x.Relative=="Ayarlar"&&!x.Bytes.HasValue),"implicit parents and explicit empty directories");
            Need(Engine.Format(Engine.Parse("B",Engine.Format(template.Entries)).Entries)==Engine.Format(template.Entries),"editor round trip");
            Need(Reject(()=>Engine.Parse("A","../dosya | 12"))&&Reject(()=>Engine.Parse("A","C:/dosya | 12"))&&
                Reject(()=>Engine.Parse("A","a:b | 12"))&&Reject(()=>Engine.Parse("A","CON.txt | 0")),"relative path boundary and device names");
            Need(Reject(()=>Engine.Parse("A","a | 1\nA | 2"))&&Reject(()=>Engine.Parse("A","a | 1\na/f | 2"))&&
                Reject(()=>Engine.Parse("A","a | -1")),"reject case-insensitive duplicates, invalid parent and negative size");
            Directory.CreateDirectory(Path.Combine(target,"Ayarlar"));
            Directory.CreateDirectory(Path.Combine(target,"Veri"));
            Directory.CreateDirectory(Path.Combine(target,"Raporlar"));
            File.WriteAllBytes(Path.Combine(target,"Ayarlar","Cihaz.ini"),new byte[2304]);
            File.WriteAllBytes(Path.Combine(target,"Ek.log"),new byte[512]);
            File.WriteAllBytes(Path.Combine(target,"Notlar.txt"),Array.Empty<byte>());
            var actual=Engine.Capture(target,CancellationToken.None);
            var rows=Engine.Compare(template,actual,CancellationToken.None);
            Need(rows.Single(x=>x.Status==Engine.State.Size).Difference=="+256","signed found-minus-expected difference and case-insensitive name match");
            Need(rows.Single(x=>x.Status==Engine.State.Missing).Relative=="Veri/kalibrasyon.bin"&&
                rows.Single(x=>x.Status==Engine.State.Extra).Relative=="Ek.log","missing and extra are separate rows");
            Need(rows.Single(x=>x.Relative=="Notlar.txt").Expected=="0"&&rows.Single(x=>x.Relative=="Raporlar").Expected=="—",
                "empty file and directory are distinct");
            var mismatch=Engine.Compare(Engine.Parse("Tür","Notlar.txt/"),actual,CancellationToken.None);
            Need(mismatch.Single(r=>r.Relative=="Notlar.txt").Status==Engine.State.Type,"file/directory type conflict");
            var store=Path.Combine(root,"templates.json");
            Engine.Save(store,new[]{template,Engine.Build("Saha Paketi B",actual)});
            Need(Engine.Load(store).Length==2&&Engine.Load(store)[1].Entries.Length==actual.Length,"multiple saved templates survive reload");
            try{Engine.Capture(target,new CancellationToken(true));throw new Exception("Expected cancellation");}catch(OperationCanceledException){Console.WriteLine("PASS canceled scan");}
            if(Path.DirectorySeparatorChar=='/'){
                Directory.CreateSymbolicLink(Path.Combine(target,"link"),root);
                Need(Reject(()=>Engine.Capture(target,CancellationToken.None)),"directory link does not get followed or yield a partial result");
            }
            if(args.Length>0)File.WriteAllText(args[0],JsonSerializer.Serialize(rows));
        }finally{Directory.Delete(root,true);}
    }
}
