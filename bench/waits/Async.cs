using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
static partial class WaitReplay {
    static async Task<bool> Complete(MockHandle handle){
        try{
            if(handle.Wait(0))return true;
            var budget=Stopwatch.StartNew();
            return await Task.Run(delegate {
                int left=(int)Math.Max(0L,2000L-budget.ElapsedMilliseconds);
                return handle.Wait(left);
            }).ConfigureAwait(false);
        }finally{
            // Never rely on dispatcher resumption to release a pending completion.
            handle.Dispose();
        }
    }
    static void CheckStoppedDispatcher(){
        var h=new MockHandle(40);
        Task<bool> done=Complete(h);
        // Deliberately do not service the queue while a completion is outstanding.
        if(!done.Wait(3000)||!done.Result||h.Closed!=1)throw new Exception("cleanup requires UI");
    }
}
