using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace PCManager {
    internal static class UpdatePlatform {
        static readonly Assembly ThisAssembly=typeof(UpdatePlatform).Assembly;
        internal static Version Version=>UpdateCatalog.ThreeParts(ThisAssembly.GetName().Version);
        internal static string Root=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PC Manager","Guncellemeler");
        internal static bool Installed {
            get{
                var programFiles=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                var folder=Path.GetDirectoryName(ThisAssembly.Location);
                return !string.IsNullOrWhiteSpace(programFiles)&&string.Equals(Path.Combine(programFiles,"PC Manager"),folder,StringComparison.OrdinalIgnoreCase)&&
                    File.Exists(Path.Combine(folder,".pcmanager-installed"));
            }
        }
        internal static async Task<UpdatePackage> Check(CancellationToken token){
            using(var timer=CancellationTokenSource.CreateLinkedTokenSource(token)){
                timer.CancelAfter(TimeSpan.FromSeconds(35));
                using(var transfer=new UpdateTransfer()){
                    var releases=new List<UpdateRelease>();
                    for(int page=1;page<=10;page++){
                        var json=await transfer.ReleasePage(page,timer.Token).ConfigureAwait(false);
                        var parsed=new JavaScriptSerializer{MaxJsonLength=8*1024*1024,RecursionLimit=32}
                            .Deserialize<UpdateRelease[]>(json);
                        if(parsed==null)throw new IOException("GitHub sürüm listesi okunamadı.");
                        releases.AddRange(parsed);
                        if(parsed.Length<100)break;
                        if(page==10)throw new IOException("GitHub sürüm listesi beklenenden uzun.");
                    }
                    var latest=UpdateCatalog.Latest(releases);
                    if(latest==null)throw new NoUpdateReleaseException();
                    if(UpdateCatalog.IsCurrent(UpdateCatalog.StableVersion(latest.tag_name),Version))return null;
                    return UpdateCatalog.Package(latest,Installed);
                }
            }
        }
        internal static async Task<string> Download(UpdatePackage package,IProgress<int> progress,CancellationToken token){
            using(var timer=CancellationTokenSource.CreateLinkedTokenSource(token))
            using(var transfer=new UpdateTransfer()){
                timer.CancelAfter(TimeSpan.FromMinutes(4));
                return await transfer.Download(package,Root,progress,timer.Token).ConfigureAwait(false);
            }
        }
        internal static bool OtherInstancesRunning(){
            int id;using(var process=Process.GetCurrentProcess())id=process.Id;
            var others=Process.GetProcessesByName("PCManager");
            try{foreach(var process in others)if(process.Id!=id)return true;return false;}
            finally{foreach(var process in others)process.Dispose();}
        }
        internal static void LaunchSetup(string path,UpdatePackage package){
            if(!Installed||package==null||!package.Name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||
                !string.Equals(Path.GetFileName(path),package.Name,StringComparison.Ordinal))
                throw new InvalidOperationException("Bu paket kurulum olarak açılamaz.");
            // Reverify just before launch and keep a read-only handle through
            // ShellExecute, preventing the file from being replaced in between.
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                UpdateTransfer.Verify(file,package);
                using(var process=Process.Start(new ProcessStartInfo(path){UseShellExecute=true,WorkingDirectory=Environment.SystemDirectory})){
                    if(process==null)throw new IOException("Windows kurulum dosyasını açamadı.");
                }
            }
        }
    }
    internal sealed class NoUpdateReleaseException : Exception {
        internal NoUpdateReleaseException():base("GitHub’da henüz PC Manager sürümü yayımlanmamış."){}
    }
}
