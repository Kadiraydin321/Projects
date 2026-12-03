using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

namespace PCManager {
    internal static class DeviceFirewallPlan {
        internal const int Limit=2000, Batch=200, Slots=Limit/Batch;
        internal const int Outbound=2, Inbound=1, Private=2, AnyProtocol=256, IcmpV4=1;
        internal const string Group="PC Manager - Device Monitor IPv4";

        internal static bool TryAddress(string value,out string exact){
            exact=null;
            var parts=(value??"").Trim().Split('.');
            if(parts.Length!=4)return false;
            var bytes=new byte[4];
            for(int i=0;i<4;i++){
                if(parts[i].Length==0||parts[i].Length>3||parts[i].Any(c=>c<'0'||c>'9')||
                   !byte.TryParse(parts[i],out bytes[i]))return false;
            }
            // Reject the zero network, loopback, multicast, reserved/broadcast.
            if(bytes[0]==0||bytes[0]==127||bytes[0]>=224)return false;
            exact=new IPAddress(bytes).ToString();
            return true;
        }
        internal static string[] Normalize(IEnumerable<string> values,out int rejected){
            rejected=0;
            var set=new SortedSet<string>(StringComparer.Ordinal);
            foreach(var entry in values){
                if(TryAddress(entry,out var ip))set.Add(ip);
                else rejected++;
            }
            return set.ToArray();
        }
        internal static string Encode(string[] addresses)=>
            Convert.ToBase64String(addresses.SelectMany(x=>IPAddress.Parse(x).GetAddressBytes()).ToArray());
        internal static bool Decode(string input,out string[] addresses){
            addresses=null;
            if(string.IsNullOrEmpty(input)||input.Length>((Limit*4+2)/3)*4||
               input.Any(c=>!(c>='A'&&c<='Z'||c>='a'&&c<='z'||c>='0'&&c<='9'||c=='+'||c=='/'||c=='=')))return false;
            try{
                byte[] bytes=Convert.FromBase64String(input);
                if(bytes.Length==0||bytes.Length%4!=0||bytes.Length>Limit*4)return false;
                var raw=new List<string>();
                for(int i=0;i<bytes.Length;i+=4)
                    raw.Add(new IPAddress(new[]{bytes[i],bytes[i+1],bytes[i+2],bytes[i+3]}).ToString());
                addresses=Normalize(raw,out var rejected);
                return rejected==0&&addresses.Length>0;
            }catch(FormatException){return false;}
        }
        internal static string Name(int direction,int slot)=>Group+(direction==Inbound?" - Ping IN ":" - Connections OUT ")+(slot+1);
        internal static bool SameScope(string actual,string expected){
            if(string.IsNullOrEmpty(actual)||string.IsNullOrEmpty(expected))return false;
            var normalized=new HashSet<string>(StringComparer.Ordinal);
            foreach(var part in actual.Split(',')){
                string[] fields=part.Trim().Split('/');
                if(fields.Length>2||(fields.Length==2&&fields[1]!="32"&&fields[1]!="255.255.255.255")||
                   !TryAddress(fields[0],out var ip))return false;
                normalized.Add(ip);
            }
            return normalized.SetEquals(expected.Split(','));
        }

        // I/O lives behind two functions so the exact write, shrink and rollback path is testable.
        internal static void Apply(string[] addresses,Func<int,int,string> read,Action<int,int,string> write){
            if(addresses.Length>Limit)throw new ArgumentException(nameof(addresses));
            var changes=new List<Tuple<int,int,string,string>>();
            var chunks=Enumerable.Range(0,(addresses.Length+Batch-1)/Batch)
                .Select(i=>string.Join(",",addresses.Skip(i*Batch).Take(Batch))).ToArray();
            foreach(int direction in new[]{Outbound,Inbound})
                for(int slot=0;slot<Slots;slot++){
                    string prior=read(direction,slot), next=slot<chunks.Length?chunks[slot]:null;
                    if((prior==null&&next==null)||SameScope(prior,next))continue;
                    changes.Add(Tuple.Create(direction,slot,prior,next));
                }
            var attempted=new Stack<Tuple<int,int,string,string>>();
            try{
                foreach(var change in changes){
                    attempted.Push(change);
                    write(change.Item1,change.Item2,change.Item4);
                    Verify(read(change.Item1,change.Item2),change.Item4);
                }
            }catch{
                bool restored=true;
                while(attempted.Count>0){
                    var change=attempted.Pop();
                    try{
                        string current=read(change.Item1,change.Item2);
                        if(!(current==null&&change.Item3==null)&&!SameScope(current,change.Item3))
                            write(change.Item1,change.Item2,change.Item3);
                        Verify(read(change.Item1,change.Item2),change.Item3);
                    }catch{restored=false;}
                }
                if(!restored)throw new DeviceFirewallRollbackException();
                throw;
            }
        }
        static void Verify(string current,string expected){
            if(expected==null?current!=null:!SameScope(current,expected))
                throw new InvalidOperationException("Firewall scope verification failed.");
        }
    }
    internal sealed class DeviceFirewallRollbackException : Exception {}
}
