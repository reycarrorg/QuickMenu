// Direct desktop check, only visible eligibility and timing leave this process.
// This measures actual Win32 calls with a per-PID window finder and a per-desktop index.
// The real process table and path checks belong to CheckNativePicker, outside this probe.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
namespace QuickMenu {
    internal static class WindowOnly {
        static HashSet<uint> Snapshot(out int total, out int owned, out int minimized, out Dictionary<uint,IntPtr> visible) {
            int num=0,child=0,iconic=0;
            var pids=new HashSet<uint>();
            var found=new Dictionary<uint,IntPtr>();
            if(!Native.EnumWindows(delegate(IntPtr h, IntPtr unused){
                uint id;num++;
                if(Native.GetWindowThreadProcessId(h,out id)==0)return true;
                pids.Add(id);
                if(!Native.IsWindowVisible(h))return true;
                if(Native.GetWindow(h,4)!=IntPtr.Zero)child++;
                else{
                    if(Native.IsIconic(h))iconic++;
                    if(!found.ContainsKey(id))found.Add(id,h);
                }
                return true;
            },IntPtr.Zero))throw new InvalidOperationException();
            total=num; owned=child; minimized=iconic; visible=found;return pids;
        }
        static IntPtr First(uint pid){
            IntPtr first=IntPtr.Zero;
            bool complete=Native.EnumWindows(delegate(IntPtr h, IntPtr unused){
                uint id;
                if(Native.GetWindowThreadProcessId(h,out id)!=0 && id==pid &&
                   Native.GetWindow(h,4)==IntPtr.Zero && Native.IsWindowVisible(h)){
                    first=h;return false;
                }
                return true;
            },IntPtr.Zero);
            if(!complete && first==IntPtr.Zero)throw new InvalidOperationException();
            return first;
        }
        internal sealed class Process {
            internal int Id;
            internal IntPtr MainWindowHandle {get{return First((uint)Id);}}
        }
        static HashSet<uint> Measure(bool indexed,Process[] rows,out double us) {
            long start=Stopwatch.GetTimestamp();
            var set=new HashSet<uint>();
            if(indexed){
                var visible=VisibleProcesses();
                if(visible==null)throw new InvalidOperationException();
                foreach(var p in rows)if(HasWindow(p,visible))set.Add((uint)p.Id);
            }else{
                foreach(var p in rows)if(p.MainWindowHandle!=IntPtr.Zero)set.Add((uint)p.Id);
            }
            us=(Stopwatch.GetTimestamp()-start)*1e6/Stopwatch.Frequency;
            return set;
        }
        static int Main(){
            CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
            int failed=0;
            Console.WriteLine("trial,windows,groups,visible_groups,owned,minimized,per_group_us,index_us,churn,stable_mismatch,matched");
            try {
                for(int i=-3;i<48;i++){
                    Dictionary<uint,IntPtr> l,r;
                    int total,owned,minimized,a,b,c;
                    var left=Snapshot(out total,out owned,out minimized,out l);
                    var rows=left.Select(pid=>new Process{Id=(int)pid}).ToArray();
                    double oldUs,newUs;
                    HashSet<uint> before,after;
                    if(i%2==0){before=Measure(false,rows,out oldUs);after=Measure(true,rows,out newUs);}
                    else{after=Measure(true,rows,out newUs);before=Measure(false,rows,out oldUs);}
                    var right=Snapshot(out a,out b,out c,out r);
                    int churn=0,diff=0;
                    foreach(var id in left.Union(right)) {
                        IntPtr start,end;
                        if(!left.Contains(id)||!right.Contains(id)||l.TryGetValue(id,out start)!=r.TryGetValue(id,out end)||start!=end){churn++;continue;}
                        if(before.Contains(id)!=after.Contains(id))diff++;
                    }
                    if(i<0)continue;
                    if(diff!=0)failed++;
                    Console.WriteLine("{0},{1},{2},{3},{4},{5},{6:F3},{7:F3},{8},{9},{10}",i,total,left.Count,l.Count,owned,minimized,oldUs,newUs,churn,diff,before.SetEquals(after));
                    Thread.Sleep(12);
                }
                return failed==0?0:1;
            }catch{Console.Error.WriteLine("Window-only comparison unavailable");return 2;}
        }
        // WINDOW_METHODS
    }
}
