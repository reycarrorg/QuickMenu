using System.Threading.Tasks;
static partial class WaitReplay {
    static void CheckStoppedDispatcher(){}
    static Task<bool> Complete(MockHandle handle){
        try {return Task.FromResult(handle.Wait(2000));}
        finally {handle.Dispose();}
    }
}
