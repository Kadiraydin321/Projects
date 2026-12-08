using System;
using System.Collections.Generic;

namespace PCManager {
    // Read failures occupy a slot; they must never turn into an invented trend segment.
    internal sealed class DashboardTrendHistory {
        internal const int Capacity=24;
        readonly Queue<double?> samples=new Queue<double?>(Capacity);
        internal void Add(double? value,bool reset){
            if(reset)samples.Clear();
            if(value.HasValue&&(double.IsNaN(value.Value)||double.IsInfinity(value.Value)||value.Value<0||value.Value>100))value=null;
            if(samples.Count==Capacity)samples.Dequeue();
            samples.Enqueue(value);
        }
        internal double?[] Snapshot()=>samples.ToArray();
        internal static double X(int count,int index)=>(Capacity-count+index)/(double)(Capacity-1);
        internal static bool IsStale(long? previous,long now,long ticksPerSecond)=>
            !previous.HasValue||now<previous.Value||(now-previous.Value)/(double)ticksPerSecond>12;
    }
}
