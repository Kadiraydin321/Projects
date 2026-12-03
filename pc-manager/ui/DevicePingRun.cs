using System.Collections.Generic;
using System.Linq;

namespace PCManager {
    // Used on the UI dispatcher. Each run has its own generation so a Stop/Start
    // cannot authorize the remainder or results of an earlier ping operation.
    internal sealed class DevicePingRun<T> {
        readonly LinkedList<T> waiting=new LinkedList<T>();
        readonly HashSet<T> scheduled=new HashSet<T>();
        internal bool Running{get;private set;}
        internal int Generation{get;private set;}
        internal int Pending=>waiting.Count;
        internal void SetRunning(bool running){
            if(Running==running)return;
            Running=running;Generation++;
            if(!running){waiting.Clear();scheduled.Clear();}
        }
        internal bool Allows(int generation)=>Running&&Generation==generation;
        internal void Queue(IEnumerable<T> devices,bool priority=false){
            if(!Running)return;
            foreach(var device in priority?devices.Reverse():devices){
                if(!scheduled.Add(device))continue;
                if(priority)waiting.AddFirst(device);else waiting.AddLast(device);
            }
        }
        internal bool TryTake(int generation,out T device){
            device=default(T);
            if(!Allows(generation)||waiting.Count==0)return false;
            device=waiting.First.Value;waiting.RemoveFirst();scheduled.Remove(device);return true;
        }
    }
    // Manual measurement owns its selected rows for one batch regardless of the
    // automatic runner's state. The automatic runner may still probe other rows.
    internal sealed class DeviceManualPing<T> {
        readonly HashSet<T> reserved=new HashSet<T>();
        internal bool Active{get;private set;}
        internal bool Allows(T device)=>Active&&reserved.Contains(device);
        internal T[] Begin(IEnumerable<T> selected){
            if(Active)return new T[0];
            var list=selected.Where(x=>reserved.Add(x)).ToArray();
            Active=list.Length>0;
            return list;
        }
        internal void End(){reserved.Clear();Active=false;}
    }
}
