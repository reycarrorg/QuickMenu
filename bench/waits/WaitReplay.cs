// No UI, application logic, foreground access or process operations.
// A queued input callback models work behind one handler on a single-thread dispatcher.
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.Collections.Concurrent;
sealed class Pump:SynchronizationContext {
    readonly BlockingCollection<Action> queue=new BlockingCollection<Action>();
    readonly int owner=Thread.CurrentThread.ManagedThreadId;
    public void Verify(){if(Thread.CurrentThread.ManagedThreadId!=owner)throw new Exception("Dispatcher lost");}
    public override void Post(SendOrPostCallback callback,object state){queue.Add(()=>callback(state));}
    public void Next(){Action action;if(!queue.TryTake(out action,8000))throw new TimeoutException();action();}
}
sealed class MockHandle:IDisposable {
    public int Closed;
    readonly int waitMs;
    readonly Stopwatch clock=Stopwatch.StartNew();
    public MockHandle(int waitMs){this.waitMs=waitMs;}
    public bool Wait(int timeout){
        if(Closed!=0)throw new Exception("early close");
        if(waitMs==-2 || (waitMs==-3 && timeout>0))throw new InvalidOperationException("mock failure");
        int due=waitMs<0?Int32.MaxValue:Math.Max(0,waitMs-(int)clock.ElapsedMilliseconds);
        if(due>0 && timeout>0)Thread.Sleep(Math.Min(due,timeout));
        if(Closed!=0)throw new Exception("close during wait");
        return due<=timeout;
    }
    public void Dispose(){if(Interlocked.Increment(ref Closed)!=1)throw new Exception("duplicate close");}
}
static partial class WaitReplay {
    static Pump pump=new Pump();
    static async Task Handler(int delay,int count) {
        for(int i=0;i<count;i++){
            pump.Verify();
            var handle=new MockHandle(delay);
            try {
                bool ok=await Complete(handle);
                if(ok!=(delay>=0) || delay==-2 || delay==-3)throw new Exception("bad result");
            }catch(InvalidOperationException){if(delay!=-2 && delay!=-3)throw;}
            pump.Verify();
            if(handle.Closed!=1)throw new Exception("leak");
        }
    }
    static void Run(string tag,int delay,int count,int repeats){
        var lags=new double[repeats];
        var totals=new double[repeats];
        for(int i=0;i<repeats;i++){
            var timer=Stopwatch.StartNew();
            double input=-1;
            pump.Post(_=>{pump.Verify();input=timer.Elapsed.TotalMilliseconds;},null);
            Task task=Handler(delay,count);
            while(!task.IsCompleted||input<0)pump.Next();
            task.GetAwaiter().GetResult();
            lags[i]=input;totals[i]=timer.Elapsed.TotalMilliseconds;
            if(delay==-1 && totals[i]<1980)throw new Exception("premature timeout");
        }
        Array.Sort(lags);Array.Sort(totals);
        if(tag!=null)Console.WriteLine("{0},{1},{2},{3},{4:F4},{5:F4},{6:F4}",tag,delay,count,repeats,
             lags[(repeats-1)/2],lags[repeats-1],totals[(repeats-1)/2]);
    }
    // Probe stale-page risk between serial actions, without issuing any action.
    static int revision;
    static async Task<bool> CrossedRevision(){
        int opened=revision;
        if(!await Complete(new MockHandle(20)))throw new Exception("unexpected result");
        pump.Verify();
        return opened!=revision;
    }
    static void Reentry(){
        int changed=0;
        for(int i=0;i<10;i++){
            int old=revision;
            pump.Post(_=>{pump.Verify();revision++;},null);
            Task<bool> trial=CrossedRevision();
            while(!trial.IsCompleted||old==revision)pump.Next();
            if(trial.GetAwaiter().GetResult())changed++;
        }
        Console.WriteLine("tests,revision_changed_before_next_step");
        Console.WriteLine("10,"+changed);
    }
    static void Main(string[] args){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        SynchronizationContext.SetSynchronizationContext(pump);
        if(args.Length!=0){Reentry();return;}
        Run(null,0,1,8);Run(null,10,1,2);Run(null,-2,1,8);Run(null,-3,1,8);CheckStoppedDispatcher();
        Console.WriteLine("scenario,mock_ms,count,repeats,lag_p50_ms,lag_max_ms,total_p50_ms");
        Run("immediate",0,1,100);
        Run("delayed",40,1,11);
        Run("long",200,1,5);
        Run("sequential",120,3,3);
        Run("timeout",-1,1,1);
    }
}
