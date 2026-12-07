using System;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace PCManager {
    internal static class RuntimeCompatibility {
        // Official minimum Release REG_DWORD; later 4.x versions are in-place upgrades.
        internal const int MinimumRelease=461808;
        internal const int UnsupportedRuntime=3;
        internal const int DetectionFailed=4;
        internal const string Downloads="https://dotnet.microsoft.com/download/dotnet-framework";
        const string Key=@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full";

        internal static int Classify(object release){
            if(release==null)return UnsupportedRuntime;
            return release is int value&&value>=0
                ?(value>=MinimumRelease?0:UnsupportedRuntime):DetectionFailed;
        }

        internal static bool OlderWindows10(Version windows)=>
            windows!=null&&windows.Major==10&&(windows.Build==10240||windows.Build==10586);

        internal static int Check(){
            if(!Environment.Is64BitOperatingSystem)return UnsupportedRuntime;
            try{
                using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))
                using(var key=root.OpenSubKey(Key,false))
                    return Classify(key?.GetValue("Release"));
            }catch(SecurityException){return DetectionFailed;}
             catch(UnauthorizedAccessException){return DetectionFailed;}
             catch(System.IO.IOException){return DetectionFailed;}
        }

        [DllImport("user32.dll",EntryPoint="MessageBoxW",CharSet=CharSet.Unicode)]
        static extern int Message(IntPtr owner,string text,string caption,uint type);

        internal static void ShowProblem(int status){
            string text;
            if(status==DetectionFailed)
                text="Kurulu .NET Framework sürümü doğrulanamadı. Windows ayarlarını veya kurum BT yöneticini kontrol et.";
            else if(!Environment.Is64BitOperatingSystem)
                text="PC Manager bu pakette 64 bit Windows gerektirir.";
            else if(OlderWindows10(Environment.OSVersion.Version))
                text="Bu eski Windows 10 sürümü .NET Framework 4.7.2’yi desteklemiyor. Önce Windows’u güncelle veya daha yeni bir bilgisayar kullan.";
            else text="PC Manager için .NET Framework 4.7.2 veya daha yenisi gerekli. Microsoft’un çevrimdışı çalışma zamanı paketini kurup uygulamayı yeniden aç.\r\n\r\n"+Downloads;
            Message(IntPtr.Zero,text,"PC Manager · Uyumluluk",0x30u);
        }
    }
}
