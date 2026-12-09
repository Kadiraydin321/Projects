using System;
using System.Threading;

namespace PCManager {
    internal static class ScpiCapacity {
        internal const int Limit=20, LegacyLimit=64;
        internal static bool CanAdd(int count)=>count>=0&&count<Limit;
        internal static int LastPage(int count)=>count<=Limit?0:(count-1)/Limit;
        internal static int NormalizePage(int count,int requested)=>Math.Max(0,Math.Min(LastPage(count),requested));
        internal static int PageOffset(int count,int requested)=>NormalizePage(count,requested)*Limit;

        // A worker owns its slot for as long as its listener is alive. A different
        // worker process cannot claim the same slot, and an exited process frees it.
        internal static IDisposable Claim(string prefix){
            for(int i=0;i<Limit;i++){
                var candidate=new Mutex(false,prefix+"_slot_"+i);
                bool taken=false;
                try{
                    try{taken=candidate.WaitOne(0);}catch(AbandonedMutexException){taken=true;}
                    if(taken)return new Lease(candidate);
                }finally{if(!taken)candidate.Dispose();}
            }
            throw new InvalidOperationException("Aynı anda en fazla "+Limit+" simülatör çalışabilir. Önce bir cihazı durdur.");
        }
        sealed class Lease:IDisposable {
            Mutex mutex;
            internal Lease(Mutex mutex){this.mutex=mutex;}
            public void Dispose(){
                var old=mutex;if(old==null)return;mutex=null;
                try{old.ReleaseMutex();}finally{old.Dispose();}
            }
        }
    }
}
