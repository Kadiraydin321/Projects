using System;
using System.Diagnostics;

namespace PCManager {
    internal sealed class ProgressCadence {
        readonly object gate=new object();
        readonly Func<long> ticks;
        readonly long interval;
        bool sampled;
        long last;
        internal ProgressCadence():this(Stopwatch.GetTimestamp,Math.Max(1,Stopwatch.Frequency*120/1000)){}
        internal ProgressCadence(Func<long> ticks,long interval){this.ticks=ticks;this.interval=interval;}
        internal bool Allow(long done,long total){
            lock(gate){
                long now=ticks();
                if(sampled&&done<total&&now-last<interval)return false;
                sampled=true;last=now;return true;
            }
        }
    }
}
