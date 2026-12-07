using System;
using System.IO;
using System.Windows;

namespace PCManager {
    internal static class StartupReport {
        internal static string Record(string phase,Exception error){
            try{
                var directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PC Manager");
                Directory.CreateDirectory(directory);
                var path=Path.Combine(directory,"acilis-hatasi.txt");
                var version=typeof(StartupReport).Assembly.GetName().Version;
                // No workbook contents, device addresses, or exception messages are logged.
                using(var writer=new StreamWriter(path,false)){
                    writer.WriteLine(DateTime.UtcNow.ToString("o")+" · "+version+" · "+phase);
                    for(var cause=error;cause!=null;cause=cause.InnerException){
                        writer.WriteLine(cause.GetType().FullName+" · 0x"+cause.HResult.ToString("X8"));
                        var frames=new System.Diagnostics.StackTrace(cause,false);
                        writer.WriteLine(frames.ToString());
                    }
                }
                return path;
            }catch(Exception){return null;}
        }
        internal static void Show(Exception error){
            var path=Record("startup",error);
            MessageBox.Show("PC Manager başlatılamadı. Hata kodu: 0x"+error.HResult.ToString("X8")+
                (path==null?"":"\nTanı dosyası: "+path),"PC Manager",MessageBoxButton.OK,MessageBoxImage.Error);
        }
    }
}
