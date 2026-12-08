using System;
using System.Threading;
using System.Threading.Tasks;

namespace PCManager {
    // Canceling a request never releases the slot while its running work is still unwinding.
    internal sealed class MeasurementWork {
        readonly SemaphoreSlim slot=new SemaphoreSlim(1,1);
        sealed class Lease : IDisposable {
            SemaphoreSlim owner;
            internal Lease(SemaphoreSlim owner){this.owner=owner;}
            public void Dispose(){Interlocked.Exchange(ref owner,null)?.Release();}
        }
        internal async Task<IDisposable> Enter(CancellationToken token){
            await slot.WaitAsync(token).ConfigureAwait(false);
            return new Lease(slot);
        }
        internal async Task<T> Run<T>(Func<T> action,CancellationToken token){
            using(await Enter(token).ConfigureAwait(false)){
                token.ThrowIfCancellationRequested();
                return await Task.Run(action,token).ConfigureAwait(false);
            }
        }
    }
}
