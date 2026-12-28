using System;
using QuickMenu;

internal static class FrameMonitorTests {
    static void Check(bool ok,string message){
        if(!ok)throw new Exception("FPS: "+message);
    }

    // Synthetic PIDs and elapsed milliseconds. Never poll the desktop or launch a collector.
    internal static void Run(){
        const uint first=11,second=22,menu=33;
        var start=new FrameMonitor.Reading(first);
        foreach(string line in new[]{"IDLE","FPS NaN","FPS 0","FPS -1","FPS 10000","FPS 59,5","other"})
            Check(start.Reply(first,line,100).Value.Fps==-1,"accepted "+line);
        var live=start.Reply(first,"FPS 59.500",100).Value;
        Check(live.Fps==60 && live.Target==first,"valid reading or rounding");
        Check(!live.Reply(first,null,101).HasValue && !live.Reply(first,"ERROR Initialize 1",101).HasValue,
            "EOF or collector error treated as a missed sample");
        var held=live.Reply(first,"IDLE",1899).Value;
        Check(held.Fps==60 && held.Reply(first,"bad",1900).Value.Fps==-1,
            "missed sample extended or shortened the 1800 ms grace period");
        var refreshed=live.Reply(first,"FPS 60",1500).Value;
        Check(refreshed.Reply(first,"IDLE",1900).Value.Fps==60,"same FPS failed to refresh its age");

        // A different app takes focus during the read, then the menu opens before the next poll.
        var changed=live.Reply(second,"FPS 144",200).Value;
        Check(changed.Target==second && changed.Fps==-1,"old response followed the new foreground app");
        var selected=changed.Select(FrameMonitor.SelectTarget(changed.Target,menu,menu,false));
        Check(selected.Target==second && selected.Reply(second,"IDLE",201).Value.Fps==-1,
            "menu restored a stale PID or its grace period");
        var next=selected.Reply(second,"FPS 72",202).Value;
        Check(next.Fps==72 && next.Select(first).Fps==-1,"switch before a request retained the old FPS");
        Check(next.Select(FrameMonitor.SelectTarget(next.Target,menu,menu,false)).Fps==72,
            "opening the menu discarded a live sample for the current app");

        uint shell=FrameMonitor.SelectTarget(next.Target,44,menu,true);
        var cleared=next.Reply(shell,"FPS 90",203).Value;
        Check(cleared.Target==0 && cleared.Fps==-1 && FrameMonitor.SelectTarget(cleared.Target,menu,menu,false)==0,
            "shell or menu revived an old target");
        var resumed=cleared.Select(FrameMonitor.SelectTarget(cleared.Target,first,menu,false));
        Check(resumed.Target==first && resumed.Fps==-1 && resumed.Reply(first,"FPS 30",204).Value.Fps==30,
            "could not reselect an app after the shell");
        Console.WriteLine("PASS FPS response age, stale replies and foreground changes");
    }
}
