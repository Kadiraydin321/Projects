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
        internal double?[] Snapshot(int slots=Capacity){
            var values=samples.ToArray();
            int count=Math.Min(ClampSlots(slots),values.Length);
            if(count==values.Length)return values;
            var result=new double?[count];
            Array.Copy(values,values.Length-count,result,0,count);
            return result;
        }
        internal static int ClampSlots(int slots)=>Math.Max(3,Math.Min(Capacity,slots));
        internal static int ZoomSlots(int slots,int direction)=>
            ClampSlots(direction>0?slots/2:slots*2);
        internal static double X(int count,int index,int slots=Capacity)=>
            (ClampSlots(slots)-count+index)/(double)(ClampSlots(slots)-1);
        internal static int PickIndex(int count,int slots,double x){
            if(count<=0||double.IsNaN(x)||x<0||x>1)return -1;
            slots=ClampSlots(slots);
            int index=(int)Math.Round(x*(slots-1),MidpointRounding.AwayFromZero)-(slots-count);
            return index>=0&&index<count?index:-1;
        }
        internal static bool IsStale(long? previous,long now,long ticksPerSecond)=>
            !previous.HasValue||now<previous.Value||(now-previous.Value)/(double)ticksPerSecond>12;
    }
}
