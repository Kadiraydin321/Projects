using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using static PCManager.DeviceFirewallPlan;

namespace PCManager {
    internal static class DeviceFirewall {
        internal const string Command="--device-firewall-private";
        internal const int Done=0, Invalid=2, NoAdmin=3, Managed=4, Failed=5, Partial=6, Busy=7, Conflict=8;

        internal static int Run(string[] args){
            string[] addresses=Array.Empty<string>();
            if(args.Length==3&&args[1]=="apply"){
                if(!Decode(args[2],out addresses))return Invalid;
            }else if(args.Length!=2||args[1]!="clear")return Invalid;
            try{
                if(!AdminSession.IsAdministrator())return NoAdmin;
                using(var mutex=new Mutex(false,@"Global\PCManager_DeviceFirewall_671346BC61F349C6918417A81C0ECC4D")){
                    try{if(!mutex.WaitOne(TimeSpan.FromSeconds(5)))return Busy;}
                    catch(AbandonedMutexException){}
                    try{return Change(addresses);}
                    finally{mutex.ReleaseMutex();}
                }
            }catch(UnauthorizedAccessException){return Managed;}
            catch{return Failed;}
        }

        static int Change(string[] addresses){
            dynamic policy=null,rules=null;
            try{
                policy=Create("HNetCfg.FwPolicy2");
                if(addresses.Length>0){
                    using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\WindowsFirewall\PrivateProfile")){
                        if(key?.GetValue("AllowLocalPolicyMerge") is int merge&&merge==0)return Managed;
                    }
                    if(((int)policy.CurrentProfileTypes&Private)!=0&&(int)policy.LocalPolicyModifyState!=0)return Managed;
                    // Detect a Private profile configured to ignore all inbound exceptions,
                    // even while another profile is active.
                    object p=policy;
                    if((bool)p.GetType().InvokeMember("BlockAllInboundTraffic",BindingFlags.GetProperty,null,p,
                        new object[]{Private}))return Managed;
                }
                rules=policy.Rules;
                object rulesObject=rules;
                RejectCollisions(rulesObject);
                Apply(addresses,(direction,slot)=>Read(rulesObject,direction,slot),
                    (direction,slot,scope)=>Write(rulesObject,direction,slot,scope));
                return Done;
            }catch(DeviceFirewallRollbackException){return Partial;}
            catch(OwnedRuleConflictException){return Conflict;}
            catch(COMException e) when(unchecked((uint)e.HResult)==0x80070005u){return Managed;}
            finally{Release(rules);Release(policy);}
        }
        static object Create(string id)=>Activator.CreateInstance(Type.GetTypeFromProgID(id,true));
        static void Release(object value){
            if(value!=null&&Marshal.IsComObject(value))Marshal.ReleaseComObject(value);
        }
        static void RejectCollisions(object rulesObject){
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for(int slot=0;slot<Slots;slot++){
                names.Add(Name(Inbound,slot));names.Add(Name(Outbound,slot));
            }
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(object item in (IEnumerable)rulesObject){
                try{
                    string name=(string)((dynamic)item).Name;
                    if(!names.Contains(name))continue;
                    CheckOwner(item);
                    if(!seen.Add(name))throw new OwnedRuleConflictException();
                }finally{Release(item);}
            }
        }
        static object Find(object rulesObject,int direction,int slot){
            dynamic rules=rulesObject;
            try{return rules.Item(Name(direction,slot));}
            catch(System.IO.FileNotFoundException e) when(unchecked((uint)e.HResult)==0x80070002u){return null;}
            catch(COMException e) when(unchecked((uint)e.HResult)==0x80070002u||
                                      unchecked((uint)e.HResult)==0x80070490u){return null;}
        }
        static void CheckOwner(object ruleObject){
            dynamic rule=ruleObject;
            if(!string.Equals((string)rule.Grouping,Group,StringComparison.Ordinal))throw new OwnedRuleConflictException();
        }
        static string Read(object rulesObject,int direction,int slot){
            object found=Find(rulesObject,direction,slot);
            if(found==null)return null;
            try{
                CheckOwner(found);
                dynamic rule=found;
                if((int)rule.Profiles!=Private||(int)rule.Direction!=direction||(int)rule.Action!=1||
                   (int)rule.Protocol!=(direction==Inbound?IcmpV4:AnyProtocol)||!(bool)rule.Enabled||
                   (bool)rule.EdgeTraversal||(direction==Inbound&&(string)rule.IcmpTypesAndCodes!="8:*"))
                    throw new OwnedRuleConflictException();
                string scope=(string)rule.RemoteAddresses;
                // Never restore a non-host scope on rollback.
                var hosts=(scope??"").Split(',').Select(x=>x.Trim().Split('/')[0]).ToArray();
                var normalized=Normalize(hosts,out int rejected);
                string packed=string.Join(",",normalized);
                if(rejected!=0||!SameScope(scope,packed))throw new OwnedRuleConflictException();
                return packed;
            }finally{Release(found);}
        }
        static void Write(object rulesObject,int direction,int slot,string scope){
            dynamic rules=rulesObject;
            object found=Find(rulesObject,direction,slot);
            try{
                if(found!=null)CheckOwner(found);
                if(scope==null){
                    if(found!=null)rules.Remove(Name(direction,slot));
                    return;
                }
                if(found!=null){
                    ((dynamic)found).RemoteAddresses=scope;
                    return;
                }
                dynamic rule=Create("HNetCfg.FwRule");
                try{
                    rule.Name=Name(direction,slot);
                    rule.Description="Managed from PC Manager Device Monitor. Private profile; individual IPv4 hosts only.";
                    rule.Grouping=Group;
                    rule.Profiles=Private;
                    rule.Direction=direction;
                    rule.Action=1;
                    rule.Protocol=direction==Inbound?IcmpV4:AnyProtocol;
                    if(direction==Inbound)rule.IcmpTypesAndCodes="8:*";
                    rule.RemoteAddresses=scope;
                    rule.EdgeTraversal=false;
                    rule.Enabled=true;
                    rules.Add(rule);
                }finally{Release(rule);}
            }finally{Release(found);}
        }
        sealed class OwnedRuleConflictException : Exception {}
    }
}
