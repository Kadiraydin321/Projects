using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.ServiceProcess;
using System.Threading;

namespace PCManager {
    internal static class HtraServer {
        internal const string Service="HTRA_SCPI";
        internal static bool ShouldStart(bool armed,string vendor,string host,string port){
            if(!armed||vendor!="Harogic")return false;
            // 5025 is the documented default. A custom endpoint may be served by
            // SAStudio4; don't start the old service for that endpoint.
            if(!int.TryParse(port,out int number)||number!=5025)return false;
            return host==""||IPAddress.TryParse(host,out var addr)&&IPAddress.IsLoopback(addr);
        }
        internal static string ImageExecutable(string value){
            if(string.IsNullOrWhiteSpace(value))return null;
            string expanded=Environment.ExpandEnvironmentVariables(value.Trim());
            int end;
            if(expanded[0]=='"'){
                end=expanded.IndexOf('"',1);
                if(end<0)return null;
                expanded=expanded.Substring(1,end-1);
            }else{
                end=expanded.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);
                if(end<0)return null;
                expanded=expanded.Substring(0,end+4);
            }
            if(expanded.Length<4||expanded[1]!=':'||(expanded[2]!='\\'&&expanded[2]!='/')||
                !expanded.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return null;
            return expanded;
        }
        static string InstalledDirectory(){
            var saved=ToolPathCache.Read(ToolPathCache.Htra);
            if(saved!=null&&Directory.Exists(saved))return saved;
            using(var service=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Service)){
                using(var parameters=service?.OpenSubKey("Parameters")){
                    string path=ImageExecutable(parameters?.GetValue("Application") as string)
                        ??ImageExecutable(service?.GetValue("ImagePath") as string);
                    if(path==null||!File.Exists(path))return null;
                    var dir=Path.GetDirectoryName(path);
                    if(!string.IsNullOrEmpty(dir))ToolPathCache.Save(ToolPathCache.Htra,dir);
                    return dir;
                }
            }
        }
        static int NativeCode(Exception e){
            for(var item=e;item!=null;item=item.InnerException)
                if(item is Win32Exception w)return w.NativeErrorCode;
            return 0;
        }
        static string ExtractedDirectory(){
            // The legacy installer copies to this vendor-documented location.
            // A folder alone is NOT permission to run an EXE or install a service.
            var system=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string drive=Path.GetPathRoot(system);
            var common=new[]{Path.Combine(drive??@"C:\","HTRA_Server"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"HTRA_Server"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"HTRA_Server")};
            foreach(var dir in common){
                if(!Path.IsPathRooted(dir)||!File.Exists(Path.Combine(dir,"install.exe")))continue;
                ToolPathCache.Save(ToolPathCache.Htra,dir);return dir;
            }
            return null;
        }
        internal static string RememberLocation(){
            try{return InstalledDirectory();}
            catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException){return null;}
        }
        internal static string EnsureStarted(CancellationToken token){
            token.ThrowIfCancellationRequested();
            try{
                foreach(var name in new[]{"SAStudio4","SAStudio"}){
                    var running=Process.GetProcessesByName(name);
                    bool any=running.Length>0;
                    foreach(var instance in running)instance.Dispose();
                    if(any)return "SAStudio açık ama yerel SCPI yanıt vermiyor. SAStudio’da SCPI’yi ve kontrol portunu kontrol et; eski HTRA hizmeti başlatılmadı.";
                }
            }catch(Win32Exception){return "SAStudio durumu kontrol edilemedi. Port çakışmasını önlemek için eski HTRA hizmeti başlatılmadı.";}
            using(var sc=new ServiceController(Service)){
                try{
                    var state=sc.Status;
                    RememberLocation();
                    if(state==ServiceControllerStatus.Running)return null;
                    if(state==ServiceControllerStatus.Stopped){token.ThrowIfCancellationRequested();sc.Start();}
                    else if(state!=ServiceControllerStatus.StartPending)
                        return "HTRA_SCPI hizmeti "+state+" durumunda. Durumu Windows Hizmetler’den kontrol et.";
                    return null;
                }catch(Exception e) when(e is InvalidOperationException||e is Win32Exception||e is System.Security.SecurityException){
                    int code=NativeCode(e);
                    if(code==1056)return null; // Another caller already started the service.
                    if(code==1060){
                        string folder=RememberLocation()??ExtractedDirectory();
                        return folder!=null
                            ?"HTRA dosyaları bulundu: "+folder+". HTRA_SCPI kurulu değil. Eski sürümse resmi kurulumu tamamla; yeni sürümse SAStudio4’te SCPI’yi aç."
                            :"HTRA_SCPI kurulu değil. SAStudio4 4.55.52 ve üstünde SCPI’yi SAStudio4 içinden aç.";
                    }
                    if(code==5||e is System.Security.SecurityException)return "Windows HTRA_SCPI hizmetini başlatma izni vermedi. Hizmeti yetkili bir hesapla başlat.";
                    if(code==1058)return "HTRA_SCPI hizmeti devre dışı. Windows Hizmetler’de başlangıç ayarını kontrol et.";
                    return "HTRA_SCPI başlatılamadı"+(code==0?".":" (Windows "+code+").")+" Windows Hizmetler’i kontrol et.";
                }
            }
        }
    }
}
