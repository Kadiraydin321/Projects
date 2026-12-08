using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PCManager;

internal static class Program {
    static void Need(bool yes,string label){if(!yes)throw new Exception(label);Console.WriteLine("PASS "+label);}
    static async Task Main(){
        var queue=new MeasurementWork();
        using(var entered=new ManualResetEventSlim())
        using(var finish=new ManualResetEventSlim())
        using(var active=new CancellationTokenSource()){
            var old=queue.Run(()=>{
                entered.Set();if(!finish.Wait(7000))throw new TimeoutException();
                active.Token.ThrowIfCancellationRequested();return -1;
            },active.Token);
            Need(entered.Wait(7000),"first graph job enters");
            var waiting=new List<Task<int>>();int obsoleteRan=0;
            for(int i=0;i<80;i++){
                using(var stale=new CancellationTokenSource()){
                    waiting.Add(queue.Run(()=>Interlocked.Increment(ref obsoleteRan),stale.Token));
                    stale.Cancel();
                }
            }
            active.Cancel();
            var latest=queue.Run(()=>9,default);
            using(var guard=new CancellationTokenSource(7000)){
                await Task.Delay(25,guard.Token);
                Need(!latest.IsCompleted,"cancellation does not release the slot before running work exits");
                finish.Set();
                foreach(var task in waiting){try{await task;}catch(OperationCanceledException){}}
                try{await old;}catch(OperationCanceledException){}
                Need(obsoleteRan==0&&waiting.TrueForAll(t=>t.IsCanceled),"80 obsolete requests never started work");
                Need(await latest==9,"latest request runs after prior task drains");
            }
            try{await queue.Run<int>(()=>throw new InvalidOperationException("fixture"),default);}
            catch(InvalidOperationException){}
            Need(await queue.Run(()=>11,default)==11,"failed work still releases the slot");
        }
    }
}
