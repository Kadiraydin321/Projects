using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using static PCManager.AdapterFirewallPlan;

namespace PCManager {
    internal static class AdapterFirewallPlatform {
        internal const string Command="--ethernet-device-access";
        internal const int AdapterMissing=10;
        static object Create(string id)=>Activator.CreateInstance(Type.GetTypeFromProgID(id,true));
        static void Release(object value){if(value!=null&&Marshal.IsComObject(value))Marshal.ReleaseComObject(value);}
        static object Property(object obj,string name,params object[] args)=>
            obj.GetType().InvokeMember(name,BindingFlags.GetProperty,null,obj,args);
        internal static string AdapterAlias(Guid id){
            var interfaces=NetworkInterface.GetAllNetworkInterfaces();
            var nic=interfaces.SingleOrDefault(n=>Guid.TryParse(n.Id,out var candidate)&&candidate==id);
            if(nic==null||!EthernetPlatform.IsEthernet(nic.NetworkInterfaceType)||!RealAlias(nic.Name)||
                interfaces.Count(n=>string.Equals(n.Name,nic.Name,StringComparison.OrdinalIgnoreCase))!=1)return null;
            return nic.Name;
        }
        internal static int Run(string[] args){
            string[] addresses=null;Guid id=Guid.Empty;
            if(args.Length==4&&args[1]=="apply"){
                if(!Guid.TryParseExact(args[2],"D",out id)||id==Guid.Empty||!DeviceFirewallPlan.Decode(args[3],out addresses))
                    return DeviceFirewall.Invalid;
            }else if(args.Length!=2||args[1]!="clear")return DeviceFirewall.Invalid;
            try{
                if(!AdminSession.IsAdministrator())return DeviceFirewall.NoAdmin;
                using(var mutex=new Mutex(false,@"Global\PCManager_Ethernet_Device_Access_A2A0D335EEF845D3AC554DE2D54C1EF4")){
                    try{if(!mutex.WaitOne(TimeSpan.FromSeconds(5)))return DeviceFirewall.Busy;}
                    catch(AbandonedMutexException){}
                    try{return Change(id,addresses);}
                    finally{mutex.ReleaseMutex();}
                }
            }catch(UnauthorizedAccessException){return DeviceFirewall.Managed;}
            catch(COMException e) when(unchecked((uint)e.HResult)==0x80070005u){return DeviceFirewall.Managed;}
            catch(AdapterGoneException){return AdapterMissing;}
            catch(RuleConflictException){return DeviceFirewall.Conflict;}
            catch(DeviceFirewallRollbackException){return DeviceFirewall.Partial;}
            catch(Exception e){Console.Error.WriteLine(e);return DeviceFirewall.Failed;}
        }
        static bool AllowsLocalRules(object policy){
            if((int)Property(policy,"LocalPolicyModifyState")!=0)return false;
            foreach(string name in new[]{"DomainProfile","PrivateProfile","PublicProfile"}){
                using(var reg=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\WindowsFirewall\"+name)){
                    if(reg?.GetValue("AllowLocalPolicyMerge") is int merge&&merge==0)return false;
                }
            }
            return true;
        }
        static int Change(Guid id,string[] addresses){
            object policy=null,rules=null;
            try{
                string alias=null;
                if(addresses!=null){
                    alias=AdapterAlias(id);
                    if(alias==null)return AdapterMissing;
                }
                policy=Create("HNetCfg.FwPolicy2");
                if(addresses!=null&&!AllowsLocalRules(policy))return DeviceFirewall.Managed;
                rules=Property(policy,"Rules");
                RejectCollisions(rules);
                if(addresses==null)RemoveManaged(rules);
                else Apply(id,alias,addresses,slot=>Read(rules,slot),(slot,snapshot)=>Write(rules,slot,snapshot));
                return DeviceFirewall.Done;
            }finally{Release(rules);Release(policy);}
        }
        static Guid OwnerId(object entry){
            dynamic rule=entry;string description=(string)rule.Description;
            if((string)rule.Grouping!=Group||description==null||!description.StartsWith(Owner,StringComparison.Ordinal)||
               !Guid.TryParseExact(description.Substring(Owner.Length),"D",out var id)||id==Guid.Empty)
                throw new RuleConflictException();
            return id;
        }
        static void RejectCollisions(object rules){
            var names=new HashSet<string>(Enumerable.Range(0,SlotCount).Select(Name),StringComparer.OrdinalIgnoreCase);
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(object entry in (IEnumerable)rules){
                try{
                    string name=(string)((dynamic)entry).Name;
                    if(!names.Contains(name))continue;
                    OwnerId(entry);if(!seen.Add(name))throw new RuleConflictException();
                }finally{Release(entry);}
            }
        }
        static object Find(object rules,int slot){
            try{return ((dynamic)rules).Item(Name(slot));}
            catch(System.IO.FileNotFoundException e) when(unchecked((uint)e.HResult)==0x80070002u){return null;}
            catch(COMException e) when(unchecked((uint)e.HResult)==0x80070002u||unchecked((uint)e.HResult)==0x80070490u){return null;}
        }
        static void RemoveManaged(object rulesObject){
            dynamic rules=rulesObject;int completed=0;
            for(int slot=0;slot<SlotCount;slot++){
                object entry=Find(rulesObject,slot);
                try{
                    if(entry==null)continue;
                    OwnerId(entry);
                    rules.Remove(Name(slot));completed++;
                    var remains=Find(rulesObject,slot);
                    try{if(remains!=null)throw new DeviceFirewallRollbackException();}
                    finally{Release(remains);}
                }catch when(completed>0){throw new DeviceFirewallRollbackException();}
                finally{Release(entry);}
            }
        }
        static bool None(string text)=>string.IsNullOrWhiteSpace(text)||text=="*"||string.Equals(text,"Any",StringComparison.OrdinalIgnoreCase);
        static AdapterFirewallRule Read(object rules,int slot){
            object entry=Find(rules,slot);if(entry==null)return null;
            try{
                Guid id=OwnerId(entry);
                dynamic rule=entry;
                string alias=SingleInterface((object)rule.Interfaces), scope=(string)rule.RemoteAddresses;
                int profiles=(int)rule.Profiles;
                if(alias==null||(int)rule.Protocol!=DeviceFirewallPlan.AnyProtocol||(profiles!=AllProfiles&&profiles!=int.MaxValue)||
                   (int)rule.Direction!=Direction(slot)||(int)rule.Action!=1||!(bool)rule.Enabled||(bool)rule.EdgeTraversal||
                   !string.IsNullOrEmpty((string)rule.ApplicationName)||!string.IsNullOrEmpty((string)rule.ServiceName)||
                   !None((string)rule.LocalAddresses))
                    throw new RuleConflictException();
                var addresses=DeviceFirewallPlan.Normalize((scope??"").Split(',').Select(x=>x.Trim().Split('/')[0]),out var rejected);
                string canonical=string.Join(",",addresses);
                if(rejected!=0||addresses.Length>DeviceFirewallPlan.Batch||!DeviceFirewallPlan.SameScope(scope,canonical))
                    throw new RuleConflictException();
                return new AdapterFirewallRule(id,alias,canonical,Direction(slot));
            }finally{Release(entry);}
        }
        static void Write(object rulesObject,int slot,AdapterFirewallRule next){
            dynamic rules=rulesObject;
            object old=Find(rulesObject,slot);
            dynamic rule=null;
            try{
                if(old!=null)OwnerId(old);
                if(next!=null){
                    // Revalidate the actual Windows ID immediately before every
                    // write; an alias reused by a different NIC must not match.
                    if(!string.Equals(AdapterAlias(next.Id),next.Alias,StringComparison.OrdinalIgnoreCase))
                        throw new AdapterGoneException();
                    rule=Create("HNetCfg.FwRule");
                    rule.Name=Name(slot);rule.Grouping=Group;rule.Description=Owner+next.Id.ToString("D");
                    rule.Profiles=AllProfiles;rule.Direction=next.Direction;rule.Action=1;rule.Protocol=DeviceFirewallPlan.AnyProtocol;
                    if(next.Direction==DeviceFirewallPlan.Inbound)rule.EdgeTraversal=false;
                    rule.RemoteAddresses=next.Scope;
                    rule.Interfaces=new object[]{next.Alias};
                    string bound=SingleInterface((object)rule.Interfaces);
                    if(!string.Equals(bound,next.Alias,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Windows did not bind the rule to the selected Ethernet adapter.");
                    rule.Enabled=true;
                }
                if(old!=null)rules.Remove(Name(slot));
                if(rule!=null)rules.Add(rule);
            }finally{Release(rule);Release(old);}
        }
        sealed class RuleConflictException : Exception {}
        sealed class AdapterGoneException : Exception {}
    }
}
