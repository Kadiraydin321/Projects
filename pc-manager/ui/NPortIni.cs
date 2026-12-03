using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;

namespace PCManager {
    internal static partial class NPortMapping {
        internal sealed class Discovery {
            internal readonly Result Mapping=new Result();
            internal readonly Dictionary<string,string> FileNames=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            internal int FoldersFound, FilesRead, MatchedFiles;
        }
        static readonly string[] ProductFolders={"NPortAdminSuite","NPort\\AdminSuite","NPort Administration Suite","NPort Administrator","NPortDrvManager"};
        static readonly string[] ProductDataParents={"", "Moxa"};
        static readonly HashSet<string> ConfigChildren=new HashSet<string>(
            new[]{"Config","Cfg","Configuration","Settings","Data","Mapping","Mappings","ComMapping","NPort","RealCOM","Real COM","AdminSuite","Profiles"},
            StringComparer.OrdinalIgnoreCase);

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
            if(new[]{"login","password","secret","credential","licence","license","auth"}.Any(x=>name.Contains(x)))return false;
            return true; // Only reached inside small, product-qualified folders.
        }
        static List<string> FilesUnder(IEnumerable<string> roots){
            var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var queue=new Queue<Tuple<string,int>>(roots.Take(24).Select(r=>Tuple.Create(r,0)));
            while(queue.Count>0&&visited.Count<72&&files.Count<48){
                var item=queue.Dequeue();
                if(!visited.Add(item.Item1))continue;
                try{
                    foreach(string file in Directory.EnumerateFiles(item.Item1,"*.ini",SearchOption.TopDirectoryOnly).Take(96)){
                        if(!Candidate(file))continue;
                        string path=FixedLocation(file,false);
                        if(path!=null)files.Add(path);
                        if(files.Count>=48)break;
                    }
                    if(item.Item2>=2)continue;
                    foreach(string child in Directory.EnumerateDirectories(item.Item1).Take(96)){
                        if(!ConfigChildren.Contains(Path.GetFileName(child)))continue;
                        string safe=FixedLocation(child,true);
                        if(safe!=null)queue.Enqueue(Tuple.Create(safe,item.Item2+1));
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}catch(SecurityException){}
            }
            return files.OrderBy(s=>s,StringComparer.OrdinalIgnoreCase).ToList();
        }
        internal static Discovery Discover(){
            var found=new Discovery();
            var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            RegistryRoots(roots);
            string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach(var location in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData,Environment.SpecialFolder.ApplicationData,Environment.SpecialFolder.LocalApplicationData})
                AddDirectories(roots,Environment.GetFolderPath(location));
            if(!string.IsNullOrWhiteSpace(local)){
                AddDirectories(roots,Path.Combine(local,"VirtualStore","Program Files"));
                AddDirectories(roots,Path.Combine(local,"VirtualStore","Program Files (x86)"));
            }
            found.FoldersFound=roots.Count;
            long total=0;
            foreach(string file in FilesUnder(roots)){
                try{
                    long len=new FileInfo(file).Length;
                    if(len<=0||len>Limit||total+len>3*Limit)continue;
                    total+=len;
                    Result r=Read(file);found.FilesRead++;
                    if(r.Addresses.Count==0&&r.Ambiguous.Count==0)continue;
                    found.MatchedFiles++;
                    foreach(string port in r.Ambiguous){
                        found.Mapping.Addresses.Remove(port);found.FileNames.Remove(port);found.Mapping.Ambiguous.Add(port);
                    }
                    foreach(var pair in r.Addresses){
                        Add(found.Mapping,pair.Key,pair.Value);
                        if(found.Mapping.Ambiguous.Contains(pair.Key))found.FileNames.Remove(pair.Key);
                        else if(!found.FileNames.ContainsKey(pair.Key))found.FileNames.Add(pair.Key,Path.GetFileName(file));
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}catch(SecurityException){}
                catch(ArgumentException){}
            }
            return found;
        }
    }
}
