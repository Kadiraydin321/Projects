using System.Collections.Generic;
using System.Diagnostics;
using System.Net;

namespace PCManager {
    // Unpaired requests can only ask for consent, never authorize a write.
    // A small global/per-source budget bounds unsolicited dialogs on a local subnet.
    internal sealed class LanShareOfferLimit {
        readonly object gate=new object();
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Dictionary<IPAddress,int> sources=new Dictionary<IPAddress,int>();
        long window=-1;
        int total;
        internal bool Allow(IPAddress address)=>Allow(address,clock.ElapsedMilliseconds/60000);
        internal void MarkApproved(IPAddress address){
            lock(gate){
                if(!sources.TryGetValue(address,out int count))return;
                if(count==1)sources.Remove(address);else sources[address]=count-1;
                total--;
            }
        }
        internal bool Allow(IPAddress address,long minute){
            lock(gate){
                if(minute<window)return false;
                if(minute>window){window=minute;total=0;sources.Clear();}
                sources.TryGetValue(address,out int count);
                if(total>=12||count>=3)return false;
                sources[address]=count+1;total++;return true;
            }
        }
    }
}
