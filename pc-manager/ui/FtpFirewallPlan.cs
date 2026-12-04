using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PCManager {
    internal sealed class FtpFirewallRule {
        internal readonly int Profile, Direction;
        internal readonly string Scope, Ports;
        internal FtpFirewallRule(int profile,int direction,string scope,string ports){
            Profile=profile;Direction=direction;Scope=scope;Ports=ports;
        }
    }
    internal static class FtpFirewallPlan {
        internal const int Domain=1, Private=2, Public=4, Tcp=6, Inbound=1, Outbound=2;
        internal const string Group="PC Manager - Device Monitor FTP";
        internal const int MaxPassivePorts=1024;
        internal static bool Profiles(int profile)=>profile==Domain||profile==Private||profile==Public;
        internal static bool Directions(int direction)=>direction==Inbound||direction==Outbound;
        internal static string ProfileLabel(int profile)=>profile==Domain?"Etki alanı":profile==Private?"Özel ağ":"Ortak ağ";
        internal static string Name(int slot)=>Group+" "+(slot+1).ToString(CultureInfo.InvariantCulture);
        static bool Port(string value,out int port){
            port=0;
            return value.Length>0&&value.Length<=5&&value.All(c=>c>='0'&&c<='9')&&
                int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out port)&&port>0&&port<=65535;
        }
        internal static bool ControlPort(string value)=>Port((value??"").Trim(),out _);
        internal static bool TryPorts(string control,string passive,out string ports){
            ports=null;
            if(!Port((control??"").Trim(),out var main))return false;
            passive=(passive??"").Trim();
            if(passive.Length>12)return false;
            if(passive.Length==0){ports=main.ToString(CultureInfo.InvariantCulture);return true;}
            var fields=passive.Split('-');
            if(fields.Length>2||!Port(fields[0].Trim(),out var low)||low<1024)return false;
            int high=low;
            if(fields.Length==2&&!Port(fields[1].Trim(),out high))return false;
            if(high<low||high-low+1>MaxPassivePorts)return false;
            return NormalizePorts(main.ToString(CultureInfo.InvariantCulture)+","+low.ToString(CultureInfo.InvariantCulture)+
                "-"+high.ToString(CultureInfo.InvariantCulture),out ports);
        }
        // Readback may rearrange ports, combine consecutive ports, or represent a
        // single port as a range of one. Never accept a special keyword or wildcard.
        internal static bool NormalizePorts(string value,out string normalized){
            normalized=null;
            if(string.IsNullOrWhiteSpace(value)||value.Length>64)return false;
            var ports=new SortedSet<int>();
            foreach(string piece in value.Split(',')){
                var range=piece.Trim().Split('-');
                if(range.Length>2||!Port(range[0].Trim(),out int low))return false;
                int high=low;
                if(range.Length==2&&!Port(range[1].Trim(),out high))return false;
                if(high<low||high-low+1>MaxPassivePorts+1)return false;
                for(int n=low;n<=high;n++)ports.Add(n);
                if(ports.Count>MaxPassivePorts+1)return false;
            }
            var formatted=new List<string>();
            int start=-1,end=-1;
            void Flush(){
                if(start<0)return;
                string a=start.ToString(CultureInfo.InvariantCulture);
                formatted.Add(start==end?a:a+"-"+end.ToString(CultureInfo.InvariantCulture));
            }
            foreach(int port in ports){
                if(port==end+1){end=port;continue;}
                Flush();start=end=port;
            }
            Flush();normalized=string.Join(",",formatted);
            return true;
        }
        internal static bool Same(FtpFirewallRule a,FtpFirewallRule b)=>
            a==null||b==null?a==b:a.Profile==b.Profile&&a.Direction==b.Direction&&a.Ports==b.Ports&&
                DeviceFirewallPlan.SameScope(a.Scope,b.Scope);
        internal static void Apply(string[] addresses,int profile,int direction,string ports,
            Func<int,FtpFirewallRule> read,Action<int,FtpFirewallRule> write){
            if(addresses==null||addresses.Length>DeviceFirewallPlan.Limit||(addresses.Length>0&&
                (!Profiles(profile)||!Directions(direction)||!NormalizePorts(ports,out var canonical)||canonical!=ports||
                 addresses.Any(a=>!DeviceFirewallPlan.TryAddress(a,out string host)||host!=a))))
                throw new ArgumentException("Invalid FTP scope.");
            var changes=new List<Tuple<int,FtpFirewallRule,FtpFirewallRule>>();
            for(int slot=0;slot<DeviceFirewallPlan.Slots;slot++){
                var prior=read(slot);
                var batch=addresses.Skip(slot*DeviceFirewallPlan.Batch).Take(DeviceFirewallPlan.Batch).ToArray();
                var next=batch.Length==0?null:new FtpFirewallRule(profile,direction,string.Join(",",batch),ports);
                if(!Same(prior,next))changes.Add(Tuple.Create(slot,prior,next));
            }
            var attempted=new Stack<Tuple<int,FtpFirewallRule,FtpFirewallRule>>();
            try{
                foreach(var change in changes){
                    attempted.Push(change);write(change.Item1,change.Item3);
                    if(!Same(read(change.Item1),change.Item3))throw new InvalidOperationException("FTP rule verification failed.");
                }
            }catch{
                bool restored=true;
                while(attempted.Count>0){
                    var change=attempted.Pop();
                    try{
                        if(!Same(read(change.Item1),change.Item2))write(change.Item1,change.Item2);
                        if(!Same(read(change.Item1),change.Item2))restored=false;
                    }catch{restored=false;}
                }
                if(!restored)throw new DeviceFirewallRollbackException();
                throw;
            }
        }
    }
}
