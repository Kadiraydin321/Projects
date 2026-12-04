using System;
using System.Collections.Generic;
using System.Linq;

namespace PCManager {
    internal static class FirewallProfilePlan {
        internal const int Domain=1, Private=2, Public=4;
        internal static readonly int[] All={Domain,Private,Public};
        internal static string Label(int profile)=>profile==Domain?"Etki alanı":profile==Private?"Özel ağ":"Ortak ağ";
        internal static string RegistryName(int profile)=>profile==Domain?"DomainProfile":profile==Private?"PrivateProfile":"PublicProfile";

        internal static void Apply(IEnumerable<int> profiles,bool enable,bool wirelessActive,Func<int,bool> read,
            Func<int,bool> editable,Action<int,bool> write){
            if(!enable&&wirelessActive)throw new FirewallWifiActiveException();
            var selected=profiles.Distinct().ToArray();
            if(selected.Length==0||selected.Any(x=>!All.Contains(x)))throw new ArgumentException(nameof(profiles));
            var prior=selected.ToDictionary(x=>x,read);
            var change=selected.Where(p=>prior[p]!=enable).ToArray();
            // Preflight all requested changes before touching the first profile.
            if(change.Any(p=>!editable(p)))throw new UnauthorizedAccessException("Windows policy manages this firewall profile.");
            var attempted=new Stack<int>();
            try{
                foreach(int profile in change){
                    attempted.Push(profile);
                    write(profile,enable);
                    if(read(profile)!=enable)throw new InvalidOperationException("Firewall profile write was not verified.");
                }
                if(selected.Any(p=>read(p)!=enable))throw new InvalidOperationException("A firewall profile did not reach the requested state.");
            }catch{
                bool restored=true;
                while(attempted.Count!=0){
                    int profile=attempted.Pop();
                    try{
                        if(read(profile)!=prior[profile])write(profile,prior[profile]);
                        if(read(profile)!=prior[profile])restored=false;
                    }catch{restored=false;}
                }
                if(!restored)throw new DeviceFirewallRollbackException();
                throw;
            }
        }
    }
    internal sealed class FirewallWifiActiveException : Exception {}
}
