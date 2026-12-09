using System;
using System.IO;
using System.Linq;
using System.Threading;
using PCManager;
static class Program {
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS "+message);}
    static bool Rejected(Action action){try{action();return false;}catch(IOException){return true;}}
    static void Main(){
        string parent=Path.Combine(Path.GetTempPath(),"pcm-storage-"+Guid.NewGuid().ToString("N"));
        string root=Path.Combine(parent,"selected");
        string outside=Path.Combine(parent,"outside");
        Directory.CreateDirectory(Path.Combine(root,"B","nested"));
        Directory.CreateDirectory(Path.Combine(root,"C"));
        Directory.CreateDirectory(outside);
        try{
            File.WriteAllBytes(Path.Combine(root,"loose"),new byte[10]);
            File.WriteAllBytes(Path.Combine(root,"B","nested","big"),new byte[100]);
            File.WriteAllBytes(Path.Combine(root,"B","smaller"),new byte[20]);
            File.WriteAllBytes(Path.Combine(root,"C","medium"),new byte[50]);
            File.WriteAllBytes(Path.Combine(outside,"not-included"),new byte[4000]);
            bool hasLinks=false;
            try{
                Directory.CreateSymbolicLink(Path.Combine(root,"link"),outside);
                File.CreateSymbolicLink(Path.Combine(root,"filelink"),Path.Combine(outside,"not-included"));
                Directory.CreateSymbolicLink(Path.Combine(outside,"rootlink"),root);
                hasLinks=true;
            }catch(UnauthorizedAccessException) when(Environment.OSVersion.Platform==PlatformID.Win32NT){}
            catch(IOException) when(Environment.OSVersion.Platform==PlatformID.Win32NT){}
            var result=StorageScanEngine.Read(root,CancellationToken.None);
            Check(result.Total==180&&result.Files==4&&result.Folders==3&&result.Errors==0&&result.Stop==StorageScanEngine.StopReason.Finished,
                "totals cover only real entries in the chosen tree");
            Check(result.TopFolders.Select(x=>x.RelativePath).SequenceEqual(new[]{"B","C"})&&result.TopFolders[0].Bytes==120,
                "breakdown sums descendants for immediate subfolders without double counting");
            Check(result.TopFiles.First().RelativePath==Path.Combine("B","nested","big")&&result.TopFiles.Last().RelativePath=="loose",
                "largest files are sorted and identified by relative paths");
            if(hasLinks){
                Check(result.SkippedLinks==2,"nested links are excluded with explicit count");
                bool rejected=false;
                try{StorageScanEngine.Read(Path.Combine(outside,"rootlink","B"),CancellationToken.None);}catch(IOException){rejected=true;}
                Check(rejected,"chosen root cannot lie below a symbolic ancestor");
            }
            var limited=StorageScanEngine.Read(root,CancellationToken.None,2);
            Check(limited.Seen==2&&limited.Stop==StorageScanEngine.StopReason.EntryLimit&&limited.Total<=result.Total,
                "entry limit returns a labelled partial result");
            Check(StorageScanEngine.Read(root,CancellationToken.None,duration:TimeSpan.Zero).Stop==StorageScanEngine.StopReason.TimeLimit,
                "duration budget is enforced");
            bool cancelled=false;
            try{StorageScanEngine.Read(root,new CancellationToken(true));}catch(OperationCanceledException){cancelled=true;}
            Check(cancelled,"pre-cancelled work reads nothing");
            Check(new FileInfo(Path.Combine(root,"B","nested","big")).Length==100,"scan did not modify any data");

            var pickedFolder=result.TopFolders[0];
            var pickedFile=result.TopFiles[0];
            Check(StorageScanSelection.Check(result,pickedFile,false,CancellationToken.None)==Path.Combine(root,"B","nested","big"),
                "the selected real file is a strict child of the scan");
            Check(StorageScanSelection.Check(result,pickedFolder,true,CancellationToken.None)==Path.Combine(root,"B"),
                "a regular selected folder passes bounded tree validation");
            var unfamiliar=new StorageScanRow(pickedFile.RelativePath,pickedFile.Bytes,false,pickedFile.CreatedUtc,pickedFile.ModifiedUtc);
            Check(Rejected(()=>StorageScanSelection.Check(result,unfamiliar,false,CancellationToken.None)),
                "a row from outside the captured result is rejected");
            var original=result.TopFiles;
            try{
                var traversal=new StorageScanRow(Path.Combine("..","outside","not-included"),4000,false,pickedFile.CreatedUtc,pickedFile.ModifiedUtc);
                result.TopFiles=new[]{traversal};
                Check(Rejected(()=>StorageScanSelection.Check(result,traversal,false,CancellationToken.None)),
                    "a traversal segment cannot reach outside the scan");
                var rootEntry=new StorageScanRow(".",0,true,result.RootCreatedUtc,Directory.GetLastWriteTimeUtc(root));
                var savedFolders=result.TopFolders;
                try{
                    result.TopFolders=new[]{rootEntry};
                    Check(Rejected(()=>StorageScanSelection.Check(result,rootEntry,false,CancellationToken.None)),
                        "even an injected folder row cannot address the scan root");
                }finally{result.TopFolders=savedFolders;}
            }finally{result.TopFiles=original;}
            File.AppendAllText(Path.Combine(root,"B","nested","big"),"changed");
            Check(Rejected(()=>StorageScanSelection.Check(result,pickedFile,false,CancellationToken.None)),
                "metadata and length changes make a file selection stale");
            if(hasLinks){
                Directory.CreateSymbolicLink(Path.Combine(root,"B","outside-link"),outside);
                var fresh=StorageScanEngine.Read(root,CancellationToken.None);
                var linked=fresh.TopFolders.Single(row=>row.RelativePath=="B");
                Check(Rejected(()=>StorageScanSelection.Check(fresh,linked,true,CancellationToken.None)),
                    "a folder containing a redirected descendant is not recursively operated on");
                Check(File.Exists(Path.Combine(outside,"not-included")),"outside synthetic sentinel remains untouched");
            }
            bool actionCancelled=false;
            try{StorageScanSelection.Check(result,pickedFile,true,new CancellationToken(true));}
            catch(OperationCanceledException){actionCancelled=true;}
            Check(actionCancelled,"selection preflight honors cancellation before reading paths");

            string cap=Path.Combine(parent,"cap");Directory.CreateDirectory(cap);
            for(int i=0;i<80;i++)File.WriteAllBytes(Path.Combine(cap,i.ToString("00")),new byte[i]);
            var edges=StorageScanEngine.Read(cap,CancellationToken.None,80);
            Check(edges.Stop==StorageScanEngine.StopReason.Finished,"exact entry limit is complete if no entries remain");
            Check(edges.TopFiles.Length==50&&edges.TopFiles[0].Bytes==79&&edges.TopFiles[49].Bytes==30,
                "largest fifty retained in bounded order");
        }finally{Directory.Delete(parent,true);}
    }
}
