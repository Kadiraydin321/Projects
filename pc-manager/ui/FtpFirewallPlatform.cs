using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using static PCManager.FtpFirewallPlan;

namespace PCManager {
    internal static class FtpFirewallPlatform {
        internal const string Command="--device-firewall-ftp";
        // Result codes refer to settings written, not end-to-end connectivity.
        internal const int ProfileOff=9;
        static object Open(string id)=>Activator.CreateInstance(Type.GetTypeFromProgID(id,true));
        static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
        static object Property(object obj,string name,params object[] args)=>
            obj.GetType().InvokeMember(name,BindingFlags.GetProperty,null,obj,args);
        internal static Tuple<int,bool?> ReadProfile(int profile){
            object policy=null;
            try{
                policy=Open("HNetCfg.FwPolicy2");
                return Tuple.Create((int)Property(policy,"CurrentProfileTypes"),(bool?)(bool)Property(policy,"FirewallEnabled",profile));
            }catch{return Tuple.Create(0,(bool?)null);}
            finally{Release(policy);}
        }
        static bool LocalPolicyApplies(object policy,int profile,int direction){
            string registryProfile=profile==FtpFirewallPlan.Domain?"DomainProfile":profile==Private?"PrivateProfile":"PublicProfile";
            using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\WindowsFirewall\"+registryProfile))
                if(key?.GetValue("AllowLocalPolicyMerge") is int merge&&merge==0)return false;
            int active=(int)Property(policy,"CurrentProfileTypes");
            if((active&profile)!=0){
                int state=(int)Property(policy,"LocalPolicyModifyState");
                // INBOUND_BLOCKED (2) does not prevent an outbound-only exception.
                if(state!=0&&!(state==2&&direction==Outbound))return false;
            }
            return direction!=Inbound||!(bool)Property(policy,"BlockAllInboundTraffic",profile);
        }
        internal static int Run(string[] args){
            string[] addresses=Array.Empty<string>();string ports=null;int profile=0,direction=0;
            if(args.Length==7&&args[1]=="apply"){
                if(!int.TryParse(args[2],NumberStyles.None,CultureInfo.InvariantCulture,out profile)||!Profiles(profile)||
                   !int.TryParse(args[3],NumberStyles.None,CultureInfo.InvariantCulture,out direction)||!Directions(direction)||
                   !TryPorts(args[4],args[5],out ports)||!DeviceFirewallPlan.Decode(args[6],out addresses))return DeviceFirewall.Invalid;
            }else if(args.Length!=2||args[1]!="clear")return DeviceFirewall.Invalid;
            try{
                if(!AdminSession.IsAdministrator())return DeviceFirewall.NoAdmin;
                using(var mutex=new Mutex(false,@"Global\PCManager_FtpFirewall_C80790DB29DC404DACA02903E82A7137")){
                    try{if(!mutex.WaitOne(TimeSpan.FromSeconds(5)))return DeviceFirewall.Busy;}
                    catch(AbandonedMutexException){}
                    try{return Change(addresses,profile,direction,ports);}
                    finally{mutex.ReleaseMutex();}
                }
            }catch(UnauthorizedAccessException){return DeviceFirewall.Managed;}
            catch(COMException e) when(unchecked((uint)e.HResult)==0x80070005u){return DeviceFirewall.Managed;}
            catch(ConflictException){return DeviceFirewall.Conflict;}
            catch(DeviceFirewallRollbackException){return DeviceFirewall.Partial;}
            catch(Exception e){Console.Error.WriteLine(e);return DeviceFirewall.Failed;}
        }
        static int Change(string[] addresses,int profile,int direction,string ports){
            object policy=null,rules=null;
            try{
                policy=Open("HNetCfg.FwPolicy2");
                if(addresses.Length>0&&!LocalPolicyApplies(policy,profile,direction))return DeviceFirewall.Managed;
                bool enabled=addresses.Length==0||(bool)Property(policy,"FirewallEnabled",profile);
                rules=Property(policy,"Rules");
                RejectCollisions(rules);
                Apply(addresses,profile,direction,ports,slot=>Read(rules,slot),
                    (slot,rule)=>Write(rules,slot,rule));
                if(!enabled)return ProfileOff;
                return DeviceFirewall.Done;
            }finally{Release(rules);Release(policy);}
        }
        static void RejectCollisions(object rules){
            var names=new HashSet<string>(Enumerable.Range(0,DeviceFirewallPlan.Slots).Select(Name),StringComparer.OrdinalIgnoreCase);
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(object entry in (IEnumerable)rules){
                try{
                    dynamic row=entry;string name=(string)row.Name;
                    if(names.Contains(name)&&((string)row.Grouping!=Group||!seen.Add(name)))throw new ConflictException();
                }finally{Release(entry);}
            }
        }
        static object Find(object rules,int slot){
            try{return ((dynamic)rules).Item(Name(slot));}
            catch(System.IO.FileNotFoundException e) when(unchecked((uint)e.HResult)==0x80070002u){return null;}
            catch(COMException e) when(unchecked((uint)e.HResult)==0x80070002u||unchecked((uint)e.HResult)==0x80070490u){return null;}
        }
        static bool DefaultScope(string text)=>string.IsNullOrEmpty(text)||text=="*"||string.Equals(text,"Any",StringComparison.OrdinalIgnoreCase);
        static FtpFirewallRule Read(object rules,int slot){
            object entry=Find(rules,slot);
            if(entry==null)return null;
            try{
                dynamic rule=entry;
                int profile=(int)rule.Profiles,direction=(int)rule.Direction;
                if((string)rule.Grouping!=Group||!Profiles(profile)||!Directions(direction)||(int)rule.Protocol!=Tcp||
                   (int)rule.Action!=1||!(bool)rule.Enabled||(bool)rule.EdgeTraversal||
                   !string.IsNullOrEmpty((string)rule.ApplicationName)||!string.IsNullOrEmpty((string)rule.ServiceName)||
                   !DefaultScope((string)rule.LocalAddresses)||
                   !DefaultScope(direction==Inbound?(string)rule.RemotePorts:(string)rule.LocalPorts)||
                   !NormalizePorts(direction==Inbound?(string)rule.LocalPorts:(string)rule.RemotePorts,out string ports))
                    throw new ConflictException();
                string scope=(string)rule.RemoteAddresses;
                var addresses=DeviceFirewallPlan.Normalize((scope??"").Split(',').Select(s=>s.Trim().Split('/')[0]),out var rejected);
                string canonical=string.Join(",",addresses);
                if(rejected!=0||addresses.Length>DeviceFirewallPlan.Batch||!DeviceFirewallPlan.SameScope(scope,canonical))throw new ConflictException();
                return new FtpFirewallRule(profile,direction,canonical,ports);
            }finally{Release(entry);}
        }
        static void Write(object rulesObject,int slot,FtpFirewallRule next){
            dynamic rules=rulesObject;object old=Find(rulesObject,slot);
            try{
                if(old!=null){
                    if((string)((dynamic)old).Grouping!=Group)throw new ConflictException();
                    rules.Remove(Name(slot));
                }
                if(next==null)return;
                dynamic rule=Open("HNetCfg.FwRule");
                try{
                    rule.Name=Name(slot);rule.Grouping=Group;
                    rule.Description="PC Manager FTP exception: one profile, TCP service ports, listed remote IPv4 hosts only.";
                    rule.Profiles=next.Profile;rule.Direction=next.Direction;rule.Action=1;rule.Protocol=Tcp;
                    if(next.Direction==Inbound){rule.LocalPorts=next.Ports;rule.EdgeTraversal=false;}
                    else rule.RemotePorts=next.Ports;
                    rule.RemoteAddresses=next.Scope;rule.Enabled=true;
                    rules.Add(rule);
                }finally{Release(rule);}
            }finally{Release(old);}
        }
        sealed class ConflictException : Exception {}
    }
}
