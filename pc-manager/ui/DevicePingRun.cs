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
}
