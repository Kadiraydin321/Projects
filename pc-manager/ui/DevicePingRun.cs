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
    // Independent due times let responsive rows refresh without waiting for
    // an entire round of slower devices. The caller bounds in-flight work.
    internal sealed class DevicePingSchedule<T> {
        readonly Dictionary<T,long> due=new Dictionary<T,long>();
        internal void Clear()=>due.Clear();
        internal void Sync(IEnumerable<T> devices,long now){
            var known=new HashSet<T>(devices);
            foreach(var old in due.Keys.Where(x=>!known.Contains(x)).ToArray())due.Remove(old);
            foreach(var item in known)if(!due.ContainsKey(item))due.Add(item,now);
        }
        internal void Prioritize(IEnumerable<T> devices,long now){
            foreach(var item in devices)due[item]=now;
        }
        internal T[] Take(long now,long interval,int capacity,System.Func<T,bool> eligible){
            if(capacity<=0)return new T[0];
            var ready=due.Where(x=>x.Value<=now&&eligible(x.Key)).OrderBy(x=>x.Value)
                .Take(capacity).Select(x=>x.Key).ToArray();
            foreach(var item in ready)due[item]=now+interval;
            return ready;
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
