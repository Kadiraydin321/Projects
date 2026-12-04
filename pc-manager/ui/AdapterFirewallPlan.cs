using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PCManager {
    internal sealed class AdapterFirewallRule {
        internal readonly Guid Id;
        internal readonly string Alias, Scope;
        internal readonly int Direction;
        internal AdapterFirewallRule(Guid id,string alias,string scope,int direction){
            Id=id;Alias=alias;Scope=scope;Direction=direction;
        }
    }
    internal static class AdapterFirewallPlan {
        internal const string Group="PC Manager - Ethernet Device Access";
        internal const string Owner="PC Manager Ethernet scope v1: ";
        internal const int AllProfiles=1|2|4;
        internal const int SlotCount=DeviceFirewallPlan.Slots*2;
        internal static int Direction(int slot)=>slot<DeviceFirewallPlan.Slots?DeviceFirewallPlan.Outbound:DeviceFirewallPlan.Inbound;
        internal static string Name(int slot)=>Group+" "+(Direction(slot)==DeviceFirewallPlan.Outbound?"OUT ":"IN ")+
            ((slot%DeviceFirewallPlan.Slots)+1).ToString(CultureInfo.InvariantCulture);
        internal static bool RealAlias(string alias)=>!string.IsNullOrWhiteSpace(alias)&&alias.Length<=256&&
            !alias.Any(c=>char.IsControl(c)||c=='*'||c=='?')&&!string.Equals(alias,"Any",StringComparison.OrdinalIgnoreCase);
        internal static bool Same(AdapterFirewallRule a,AdapterFirewallRule b)=>a==null||b==null?a==b:
            a.Id==b.Id&&a.Direction==b.Direction&&string.Equals(a.Alias,b.Alias,StringComparison.OrdinalIgnoreCase)&&
            DeviceFirewallPlan.SameScope(a.Scope,b.Scope);
        internal static string SingleInterface(object comValue){
            // INetFwRule Interfaces is a VARIANT containing a one-dimensional array.
            if(!(comValue is Array values)||values.Rank!=1||values.Length!=1)return null;
            var alias=values.GetValue(values.GetLowerBound(0)) as string;
            return RealAlias(alias)?alias:null;
        }
        internal static void Apply(Guid adapter,string alias,string[] addresses,Func<int,AdapterFirewallRule> read,Action<int,AdapterFirewallRule> write){
            if(adapter==Guid.Empty||!RealAlias(alias)||addresses==null||addresses.Length==0||
               addresses.Length>DeviceFirewallPlan.Limit||addresses.Any(x=>!DeviceFirewallPlan.TryAddress(x,out var y)||x!=y))
                throw new ArgumentException("Invalid Ethernet firewall scope.");
            var changes=new List<Tuple<int,AdapterFirewallRule,AdapterFirewallRule>>();
            for(int slot=0;slot<SlotCount;slot++){
                var before=read(slot);
                var hosts=addresses.Skip((slot%DeviceFirewallPlan.Slots)*DeviceFirewallPlan.Batch).Take(DeviceFirewallPlan.Batch).ToArray();
                var after=hosts.Length==0?null:new AdapterFirewallRule(adapter,alias,string.Join(",",hosts),Direction(slot));
                if(!Same(before,after))changes.Add(Tuple.Create(slot,before,after));
            }
            var attempted=new Stack<Tuple<int,AdapterFirewallRule,AdapterFirewallRule>>();
            try{
                foreach(var change in changes){
                    attempted.Push(change);
                    write(change.Item1,change.Item3);
                    if(!Same(read(change.Item1),change.Item3))throw new InvalidOperationException("Ethernet firewall readback mismatch.");
                }
            }catch{
                bool restored=true;
                while(attempted.Count!=0){
                    var change=attempted.Pop();
                    try{
                        // If readback is invalid, the writer may still safely remove
                        // the owned rule. It must independently re-check ownership.
                        AdapterFirewallRule current=null;bool known=false;
                        try{current=read(change.Item1);known=true;}catch{}
                        if(!known||!Same(current,change.Item2))write(change.Item1,change.Item2);
                        if(!Same(read(change.Item1),change.Item2))restored=false;
                    }catch{restored=false;}
                }
                if(!restored)throw new DeviceFirewallRollbackException();
                throw;
            }
        }
    }
}
