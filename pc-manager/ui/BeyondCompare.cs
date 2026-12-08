using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;

namespace PCManager {
    internal static class BeyondCompare {
        internal sealed class Candidate {internal string Path;internal bool Confirm;}
        static readonly string[] Versions={"4","3"};
        static readonly string[] Roots={Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)};
        static readonly Guid GenericVerify=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct TrustFile {internal uint Size;[MarshalAs(UnmanagedType.LPWStr)] internal string Path;internal IntPtr Handle,Subject;}
        [StructLayout(LayoutKind.Sequential)]
        struct TrustData {
            internal uint Size;internal IntPtr Callback,Sip;internal uint Ui,Revocation,Type;internal IntPtr File;
            internal uint StateAction;internal IntPtr State,Url;internal uint Flags,Context;
            // The original WINTRUST_DATA layout also supports unpatched Windows 7.
        }
        [DllImport("wintrust.dll",ExactSpelling=true)]
        static extern int WinVerifyTrust(IntPtr owner,ref Guid action,ref TrustData data);
        static bool ScooterSigner(string name){
            string s=name.Trim().TrimEnd('.');
            return s.Equals("Scooter Software",StringComparison.OrdinalIgnoreCase)
                ||s.Equals("Scooter Software, Inc",StringComparison.OrdinalIgnoreCase)
                ||s.Equals("Scooter Software Inc",StringComparison.OrdinalIgnoreCase);
        }
        static bool Verify(string path){
            try{
                using(var embedded=X509Certificate.CreateFromSignedFile(path))using(var cert=new X509Certificate2(embedded)){
                    if(!ScooterSigner(cert.GetNameInfo(X509NameType.SimpleName,false)))return false;
                }
                var file=new TrustFile{Size=(uint)Marshal.SizeOf(typeof(TrustFile)),Path=path};
                IntPtr p=Marshal.AllocHGlobal((int)file.Size);
                try{
                    Marshal.StructureToPtr(file,p,false);
                    var d=new TrustData{Size=(uint)Marshal.SizeOf(typeof(TrustData)),Ui=2,Type=1,File=p,
                        Flags=0x1000|0x10|0x2000};
                    var g=GenericVerify;return WinVerifyTrust(IntPtr.Zero,ref g,ref d)==0;
                }finally{Marshal.DestroyStructure(p,typeof(TrustFile));Marshal.FreeHGlobal(p);}
            }catch(Exception e) when(e is CryptographicException||e is ArgumentException||e is DllNotFoundException||e is EntryPointNotFoundException||e is IOException||e is UnauthorizedAccessException){return false;}
        }
        static bool SafeLocalPath(string path){
            if(!Path.IsPathRooted(path)||path.StartsWith(@"\\",StringComparison.Ordinal)||path.Length<3||path[1]!=':')return false;
            string root=Path.GetPathRoot(path);
            if(new DriveInfo(root).DriveType!=DriveType.Fixed)return false;
            string cur=path;
            while(!string.IsNullOrEmpty(cur)&&cur.Length>root.Length){
                if((File.GetAttributes(cur)&FileAttributes.ReparsePoint)!=0)return false;
                cur=Path.GetDirectoryName(cur);
            }
            return true;
        }
        static bool IsProtected(string p)=>Roots.Any(root=>!string.IsNullOrWhiteSpace(root)&&
            p.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));
        static Candidate Validate(string input,bool allowLegacyPrompt){
            try{
                if(string.IsNullOrWhiteSpace(input))return null;
                var path=Path.GetFullPath(Environment.ExpandEnvironmentVariables(input.Trim().Trim('"')));
                if(!Path.GetFileName(path).Equals("BCompare.exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(path)||!SafeLocalPath(path))return null;
                var version=FileVersionInfo.GetVersionInfo(path);
                if(version.FileMajorPart!=3&&version.FileMajorPart!=4&&version.ProductMajorPart!=3&&version.ProductMajorPart!=4)return null;
                bool protectedPath=IsProtected(path);
                if(Verify(path))return new Candidate{Path=path,Confirm=!protectedPath};
                if(allowLegacyPrompt&&protectedPath&&ScooterSigner(version.CompanyName??"")
                    &&(version.ProductName??"").IndexOf("Beyond Compare",StringComparison.OrdinalIgnoreCase)>=0)
                    return new Candidate{Path=path,Confirm=true};
                return null;
            }catch(Exception e) when(e is IOException||e is ArgumentException||e is NotSupportedException||e is UnauthorizedAccessException||e is System.Security.SecurityException){return null;}
        }
        static IEnumerable<string> RegistryCandidates(){
            foreach(var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})
            foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
                var hits=new List<string>();
                try{
                    using(var root=RegistryKey.OpenBaseKey(hive,view)){
                        using(var app=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\BCompare.exe")){
                            if(app?.GetValue(null) is string exe)hits.Add(exe);
                        }
                        using(var uninstall=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")){
                            foreach(string key in uninstall?.GetSubKeyNames()??new string[0]){
                                if(key.IndexOf("Beyond Compare",StringComparison.OrdinalIgnoreCase)<0)continue;
                                using(var entry=uninstall.OpenSubKey(key)){
                                    if(entry?.GetValue("InstallLocation") is string loc&&!string.IsNullOrWhiteSpace(loc))
                                        hits.Add(Path.Combine(loc.Trim().Trim('"'),"BCompare.exe"));
                                    if(entry?.GetValue("DisplayIcon") is string icon)hits.Add(icon.Split(',')[0]);
                                }
                            }
                        }
                    }
                }catch(Exception e) when(e is IOException||e is ArgumentException||e is UnauthorizedAccessException||e is System.Security.SecurityException){}
                foreach(string hit in hits)yield return hit;
            }
        }
        internal static Candidate Find(CancellationToken token,bool full=false){
            token.ThrowIfCancellationRequested();
            var cached=Validate(ToolPathCache.Read(ToolPathCache.Beyond),true);
            if(cached!=null)return cached;
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Candidate prompt=null;
            var places=Roots.Where(p=>!string.IsNullOrEmpty(p))
                .SelectMany(p=>Versions.Select(v=>Path.Combine(p,"Beyond Compare "+v,"BCompare.exe")));
            var paths=(Environment.GetEnvironmentVariable("PATH")??"").Split(';')
                .Select(p=>p.Trim().Trim('"')).Where(p=>p.Length>=3&&p[1]==':')
                .Select(p=>Path.Combine(p,"BCompare.exe"));
            foreach(string path in RegistryCandidates().Concat(places).Concat(paths)){
                token.ThrowIfCancellationRequested();
                if(!seen.Add(path))continue;
                var possible=Validate(path,true);
                if(possible==null)continue;
                if(!possible.Confirm)return possible;
                if(prompt==null)prompt=possible;
            }
            if(prompt!=null)return prompt;
            var watch=Stopwatch.StartNew();var queue=new Stack<string>();
            foreach(var d in DriveInfo.GetDrives())
                try{if(d.IsReady&&d.DriveType==DriveType.Fixed)queue.Push(d.RootDirectory.FullName);}catch(IOException){}
            int maxDirectories=10000;
            while(queue.Count>0&&(full||maxDirectories-->0&&watch.ElapsedMilliseconds<1900)){
                token.ThrowIfCancellationRequested();
                string dir=queue.Pop();
                try{
                    if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
                    string candidate=Path.Combine(dir,"BCompare.exe");
                    if(seen.Add(candidate)&&File.Exists(candidate)){
                        var got=Validate(candidate,false);
                        if(got!=null)return got;
                    }
                    foreach(string child in Directory.EnumerateDirectories(dir)){
                        token.ThrowIfCancellationRequested();
                        if(!full&&(queue.Count>=10000||watch.ElapsedMilliseconds>=1900))break;
                        queue.Push(child);
                    }
                }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException){}
            }
            return null;
        }
        internal static string LaunchArguments(string left,string right,bool hex){
            if(left.IndexOf('"')>=0||right.IndexOf('"')>=0)throw new ArgumentException("Geçersiz dosya yolu.");
            return "\""+left+"\" \""+right+"\""+(hex?" /fv=\"Hex Compare\" /ro":"");
        }
        internal static bool StillValid(Candidate candidate)=>candidate!=null&&Validate(candidate.Path,candidate.Confirm)!=null;
        internal static void Launch(Candidate candidate,string left,string right,bool hex=false){
            if(Validate(candidate.Path,candidate.Confirm)==null)
                throw new IOException("Beyond Compare dosyası değişti; yeniden ara.");
            string args=LaunchArguments(left,right,hex);
            using(var worker=Process.Start(new ProcessStartInfo(candidate.Path,args){
                UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(candidate.Path)
            })) { if(worker==null)throw new IOException("Beyond Compare başlatılamadı."); }
            ToolPathCache.Save(ToolPathCache.Beyond,candidate.Path);
        }
    }
}
