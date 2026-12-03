using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using Microsoft.Win32;

namespace PCManager {
    internal static partial class NPortMapping {
        internal sealed class Discovery {
            internal readonly Result Mapping=new Result();
            internal readonly Dictionary<string,string> FileNames=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            internal readonly List<string> MatchedPaths=new List<string>();
            internal int FoldersFound, FilesRead, MatchedFiles;
            internal bool Truncated;
        }
        static readonly string[] ProductFolders={"NPortAdminSuite","NPort\\AdminSuite","NPort Administration Suite",
            "NPort Administrator","NPort Administrator Suite","NPortDrvManager","NPort","MOXA NPort"};
        static readonly string[] ProductDataParents={"","Moxa","Moxa Technologies"};
        static readonly HashSet<string> SkipDirectories=new HashSet<string>(new[]{
            "Windows","Windows.old","$Recycle.Bin","System Volume Information","Recovery","$Windows.~BT",
            ".git",".svn","node_modules",".nuget",".cache","Temp","Temporary Internet Files","Packages",
            "Cache","Credentials","Protect","Vault","Crypto","MicrosoftEdgeBackups","OneDriveTemp"
        },StringComparer.OrdinalIgnoreCase);
        static Result ParseIni(string text){
            var result=new Result();
            string section=null;
            var ports=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ips=new HashSet<string>(StringComparer.Ordinal);
            bool invalid=false;
            Action flush=()=>{
                if(!invalid&&ports.Count==1&&ips.Count==1)Add(result,ports.First(),ips.First());
                else if(ports.Count>=1&&(ips.Count>1||ports.Count>1&&ips.Count>0))
                    foreach(string port in ports){result.Addresses.Remove(port);result.Ambiguous.Add(port);}
                ports.Clear();ips.Clear();invalid=false;
            };
            foreach(string row in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
                string line=row.Trim().TrimStart('\uFEFF');
                if(line.Length==0||line.Length>8192||line[0]=='#'||line[0]==';')continue;
                if(line[0]=='['&&line[line.Length-1]==']'){
                    flush();section=line.Substring(1,line.Length-2).Trim();
                    if(PortRx.IsMatch(section))ports.Add(section);
                    continue;
                }
                if(section==null)continue;
                int split=line.IndexOf('=');
                if(split<1)continue;
                string key=Header(line.Substring(0,split));
                string value=line.Substring(split+1).Trim();
                if(value.Length>=2&&((value[0]=='"'&&value[value.Length-1]=='"')||(value[0]=='\''&&value[value.Length-1]=='\'')))
                    value=value.Substring(1,value.Length-2).Trim();
                if(PortHeader(key)){
                    if(PortRx.IsMatch(value))ports.Add(value);else invalid=true;
                }else if(AddressHeader(key)){
                    string address=Ip(value);
                    if(address!=null)ips.Add(address);else invalid=true;
                }
            }
            flush();
            return result;
        }
        static bool HasProductName(string s){
            if(string.IsNullOrWhiteSpace(s))return false;
            string[] exact={"NPort Administration Suite","NPort Administrator","NPort Windows Driver Manager","Moxa Windows Driver Manager"};
            return exact.Any(n=>s.Equals(n,StringComparison.OrdinalIgnoreCase)||s.StartsWith(n+" ",StringComparison.OrdinalIgnoreCase));
        }
        static string FixedLocation(string candidate,bool directory){
            try {
                if(string.IsNullOrWhiteSpace(candidate))return null;
                string raw=Environment.ExpandEnvironmentVariables(candidate.Trim().Trim('"'));
                if(raw.Length<3||raw[1]!=':'||!(raw[2]=='\\'||raw[2]=='/'))return null;
                string full=Path.GetFullPath(raw);
                string root=Path.GetPathRoot(full);
                if(root.Length!=3||new DriveInfo(root).DriveType!=DriveType.Fixed||string.Equals(full.TrimEnd('\\','/'),root.TrimEnd('\\','/'),StringComparison.OrdinalIgnoreCase))return null;
                var attributes=File.GetAttributes(full);
                if((attributes&FileAttributes.ReparsePoint)!=0||directory!=((attributes&FileAttributes.Directory)!=0))return null;
                for(string p=Path.GetDirectoryName(full.TrimEnd('\\','/'));!string.IsNullOrEmpty(p)&&p.Length>root.Length;p=Path.GetDirectoryName(p)){
                    if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return null;
                }
                return full.TrimEnd('\\','/');
            }catch(ArgumentException){return null;}catch(IOException){return null;}
            catch(UnauthorizedAccessException){return null;}catch(SecurityException){return null;}
            catch(NotSupportedException){return null;}
        }
        static string IconDirectory(string value){
            if(string.IsNullOrWhiteSpace(value))return null;
            string s=value.Trim();
            if(s.Length>0&&s[0]=='"'){
                int end=s.IndexOf('"',1);
                if(end<0)return null;
                s=s.Substring(1,end-1);
            }else{
                int exe=s.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);
                if(exe<0)return null;
                s=s.Substring(0,exe+4);
            }
            string trusted=FixedLocation(s,false);
            return trusted!=null&&Path.GetExtension(trusted).Equals(".exe",StringComparison.OrdinalIgnoreCase)?Path.GetDirectoryName(trusted):null;
        }
        static bool IsSystemRoot(string candidate){
            foreach(var folder in new[]{Environment.SpecialFolder.Windows,Environment.SpecialFolder.System,
                Environment.SpecialFolder.SystemX86,Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData,Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolder.UserProfile}){
                string path=Environment.GetFolderPath(folder).TrimEnd('\\','/');
                if(path.Length!=0&&string.Equals(candidate,path,StringComparison.OrdinalIgnoreCase))return true;
            }
            return false;
        }
        static void RegistryRoots(HashSet<string> roots){
            const string path=@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            foreach(var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})
                foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
                try{
                    using(var baseKey=RegistryKey.OpenBaseKey(hive,view))
                    using(var uninstall=baseKey.OpenSubKey(path,false)){
                        if(uninstall==null)continue;
                        foreach(string name in uninstall.GetSubKeyNames().Take(1024)){
                            using(var entry=uninstall.OpenSubKey(name,false)){
                                if(entry==null||!HasProductName(entry.GetValue("DisplayName") as string))continue;
                                // Product-qualified registrations only. An icon is never executed.
                                string location=FixedLocation(entry.GetValue("InstallLocation") as string,true);
                                if(location==null)location=FixedLocation(IconDirectory(entry.GetValue("DisplayIcon") as string),true);
                                string publisher=entry.GetValue("Publisher") as string??"";
                                bool named=location!=null&&ProductFolders.Any(product=>location.EndsWith("\\"+product,StringComparison.OrdinalIgnoreCase));
                                if(location!=null&&(named||publisher.IndexOf("Moxa",StringComparison.OrdinalIgnoreCase)>=0)
                                    &&!IsSystemRoot(location))roots.Add(location);
                            }
                        }
                    }
                }catch(UnauthorizedAccessException){}catch(SecurityException){}
                catch(IOException){}catch(ArgumentException){}catch(PlatformNotSupportedException){}
        }
        static void AddDirectories(HashSet<string> roots,string parent){
            if(string.IsNullOrWhiteSpace(parent))return;
            foreach(string vendor in ProductDataParents){
                foreach(string product in ProductFolders){
                    string path=FixedLocation(Path.Combine(parent,vendor,product),true);
                    if(path!=null)roots.Add(path);
                }
            }
        }
        static bool Candidate(string file){
            if(!Path.GetExtension(file).Equals(".ini",StringComparison.OrdinalIgnoreCase))return false;
            string name=Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
            return !new[]{"login","password","secret","credential","licence","license","auth"}.Any(name.Contains);
        }
        static readonly string[] ProductPathHints={"nport","moxa","realcom"};
        static bool ProductLocation(string path)=>path.Split(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)
            .Any(part=>ProductPathHints.Any(h=>part.IndexOf(h,StringComparison.OrdinalIgnoreCase)>=0));
        static bool FolderAllowed(string path,string profilesRoot){
            var name=Path.GetFileName(path.TrimEnd('\\','/'));
            if(SkipDirectories.Contains(name)||string.Equals(path,profilesRoot,StringComparison.OrdinalIgnoreCase))return false;
            return true;
        }
        static IEnumerable<string> UserAreas(){
            yield return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            yield return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var user=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if(!string.IsNullOrWhiteSpace(user)){
                yield return Path.Combine(user,"Downloads");
                yield return Path.Combine(user,"Documents");
                yield return Path.Combine(user,"Desktop");
                string userDownload=null;
                try{
                    using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders",false))
                        userDownload=key?.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
                }catch(UnauthorizedAccessException){}catch(SecurityException){}catch(IOException){}catch(PlatformNotSupportedException){}
                if(!string.IsNullOrWhiteSpace(userDownload))yield return userDownload;
            }
            yield return AppDomain.CurrentDomain.BaseDirectory;
        }
        static void MergeDiscovery(Discovery found,Result result,string path){
            if(result.Addresses.Count==0&&result.Ambiguous.Count==0&&!result.AdministratorExport)return;
            found.MatchedFiles++;found.Mapping.Skipped+=result.Skipped;
            if(found.MatchedPaths.Count<80)found.MatchedPaths.Add(path);
            foreach(string port in result.Ambiguous){
                MarkAmbiguous(found.Mapping,port);found.FileNames.Remove(port);
            }
            foreach(var pair in result.Addresses){
                result.Secondary.TryGetValue(pair.Key,out var ip2);
                result.Physical.TryGetValue(pair.Key,out var physical);
                Add(found.Mapping,pair.Key,pair.Value,ip2,physical);
                if(found.Mapping.Ambiguous.Contains(pair.Key))found.FileNames.Remove(pair.Key);
                else if(!found.FileNames.ContainsKey(pair.Key))found.FileNames.Add(pair.Key,Path.GetFileName(path));
            }
        }
        internal static Discovery Discover(bool broad,CancellationToken cancel){
            var found=new Discovery();
            var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            RegistryRoots(roots);
            string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach(var location in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData,Environment.SpecialFolder.ApplicationData,Environment.SpecialFolder.LocalApplicationData}){
                string parent=Environment.GetFolderPath(location);
                AddDirectories(roots,parent);
                if(string.IsNullOrWhiteSpace(parent))continue;
                foreach(string vendor in ProductDataParents.Where(v=>v.Length>0)){
                    string qualified=FixedLocation(Path.Combine(parent,vendor),true);
                    if(qualified!=null)roots.Add(qualified);
                }
            }
            if(!string.IsNullOrWhiteSpace(local)){
                AddDirectories(roots,Path.Combine(local,"VirtualStore","Program Files"));
                AddDirectories(roots,Path.Combine(local,"VirtualStore","Program Files (x86)"));
            }
            string user=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string profilesRoot=string.IsNullOrWhiteSpace(user)?null:Path.GetDirectoryName(user);
            var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var watch=Stopwatch.StartNew();
            int dirLimit=broad?120000:3000,fileLimit=broad?12000:1200;
            TimeSpan timeLimit=TimeSpan.FromSeconds(broad?55:12);
            long inspected=0;
            long byteLimit=(broad?128L:24L)*Limit;
            bool Cap()=>inspected>=byteLimit||visited.Count>=dirLimit||files.Count>=fileLimit||watch.Elapsed>=timeLimit;
            void Scan(IEnumerable<string> starts,int depth,bool qualified){
                var next=new Queue<Tuple<string,int>>(starts.Where(x=>!string.IsNullOrWhiteSpace(x))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Select(x=>Tuple.Create(x,0)));
                while(next.Count>0){
                    cancel.ThrowIfCancellationRequested();
                    if(Cap()){found.Truncated=true;return;}
                    var item=next.Dequeue();string folder=item.Item1;
                    if(!visited.Add(folder))continue;
                    found.FoldersFound++;
                    try{
                        foreach(string file in Directory.EnumerateFiles(folder,"*.ini",SearchOption.TopDirectoryOnly)){
                            cancel.ThrowIfCancellationRequested();
                            if(Cap()){found.Truncated=true;return;}
                            if(!Candidate(file)||!files.Add(file))continue;
                            try{
                                var attributes=File.GetAttributes(file);
                                if((attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)continue;
                                long size=new FileInfo(file).Length;
                                if(size<=0||size>Limit)continue;
                                bool requireExport=!qualified&&!ProductLocation(file);
                                inspected+=size;
                                if(inspected>byteLimit){found.Truncated=true;return;}
                                Result map=Read(file,requireExport);found.FilesRead++;
                                MergeDiscovery(found,map,file);
                            }catch(IOException){}catch(UnauthorizedAccessException){}catch(SecurityException){}catch(ArgumentException){}
                        }
                        if(item.Item2>=depth)continue;
                        foreach(string child in Directory.EnumerateDirectories(folder)){
                            cancel.ThrowIfCancellationRequested();
                            if(Cap()||next.Count>=dirLimit){found.Truncated=true;break;}
                            try{
                                if(!FolderAllowed(child,profilesRoot))continue;
                                var attrs=File.GetAttributes(child);
                                if((attrs&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)continue;
                                next.Enqueue(Tuple.Create(child,item.Item2+1));
                            }catch(IOException){}catch(UnauthorizedAccessException){}catch(SecurityException){}
                        }
                    }catch(IOException){}catch(UnauthorizedAccessException){}catch(SecurityException){}
                }
            }
            var areas=UserAreas().Select(path=>FixedLocation(path,true)).Where(p=>p!=null).ToArray();
            Scan(roots,6,true);
            Scan(areas,4,false);
            if(broad&&!Cap()){
                // Reset directory traversal so deep descendants of already-visited
                // locations are explored; file reads remain deduplicated.
                visited.Clear();
                var drives=DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady)
                    .Select(d=>d.RootDirectory.FullName).ToList();
                if(!string.IsNullOrWhiteSpace(user)){
                    var own=FixedLocation(user,true);
                    if(own!=null)drives.Insert(0,own);
                }
                Scan(drives,64,false);
            }
            return found;
        }
    }
}
