using System;
using System.Globalization;
using System.IO;
using System.Xml;

namespace PCManager {
    static class CableLossArchive {
        internal const string FolderName="Kablo Kayıpları";
        internal static bool StorageError(Exception ex)=>ex is IOException||ex is UnauthorizedAccessException||ex is System.Security.SecurityException;
        internal static string SaveAutomatic(string appDir,string userDir,CableLossReader.Point[] points,DateTime localTime){
            try{return SaveIn(appDir,points,localTime);}
            catch(Exception ex) when(StorageError(ex)&&!string.IsNullOrEmpty(userDir)&&!string.Equals(appDir,userDir,StringComparison.OrdinalIgnoreCase)){
                return SaveIn(userDir,points,localTime);
            }
        }
        static string SaveIn(string root,CableLossReader.Point[] points,DateTime localTime){
            var directory=Path.Combine(root,FolderName);
            Directory.CreateDirectory(directory);
            string stem="Kablo Kaybı - "+localTime.ToString("yyyy-MM-dd HH-mm-ss-fff",CultureInfo.InvariantCulture);
            string temp=Temporary(directory);
            try{
                WriteXml(temp,points);
                for(int index=1;index<=100;index++){
                    string name=stem+(index==1?"":" ("+index.ToString(CultureInfo.InvariantCulture)+")")+".xml";
                    string path=Path.Combine(directory,name);
                    try{File.Move(temp,path);return path;}
                    catch(IOException) when(File.Exists(path)||Directory.Exists(path)){}
                }
                throw new IOException("Aynı zaman damgasıyla çok fazla kayıt var.");
            }finally{Clean(temp);}
        }
        internal static void SaveManual(string path,CableLossReader.Point[] points){
            string temp=Temporary(Path.GetDirectoryName(path));
            try{
                WriteXml(temp,points);
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            }finally{Clean(temp);}
        }
        static string Temporary(string directory)=>Path.Combine(directory,".pcm-kayip-"+Guid.NewGuid().ToString("N")+".tmp");
        static void Clean(string path){
            try{File.Delete(path);}catch(Exception ex) when(StorageError(ex)){}
        }
        static void WriteXml(string path,CableLossReader.Point[] points){
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=XmlWriter.Create(stream,new XmlWriterSettings{Indent=true})){
                writer.WriteStartElement("Kablo_Kaybı");
                for(int i=0;i<points.Length;i++){
                    string suffix=i.ToString(CultureInfo.InvariantCulture);
                    var point=points[i];
                    writer.WriteElementString("Frekans"+suffix,point.Frequency.ToString("R",CultureInfo.InvariantCulture));
                    writer.WriteElementString("Kayıp"+suffix,point.Loss.ToString("R",CultureInfo.InvariantCulture));
                }
                writer.WriteEndElement();
            }
        }
    }
}
