// Read-only smoke test. It never changes the default output, mute state, or volume.
using System;
using System.Linq;
using System.Runtime.InteropServices;
using QuickMenu;

internal static class AudioRefreshTests {
    static void Require(bool ok,string label) {
        if(!ok)throw new InvalidOperationException(label);
    }
    // Only this managed test double is deliberately invalidated.
    sealed class Simulated:Audio.Endpoint {
        internal bool fail;
        public void GetMasterVolumeLevelScalar(out float v){v=fail ? .31f : .47f;}
        public void GetMute(out bool v){
            if(fail)throw new COMException("simulated endpoint invalidation",unchecked((int)0x88890004));
            v=true;
        }
        public void Register(){throw new NotSupportedException();}
        public void Unregister(){throw new NotSupportedException();}
        public void Channels(){throw new NotSupportedException();}
        public void SetDb(){throw new NotSupportedException();}
        public void SetMasterVolumeLevelScalar(float v,ref Guid c){throw new NotSupportedException();}
        public void GetDb(){throw new NotSupportedException();}
        public void SetChannelDb(){throw new NotSupportedException();}
        public void SetChannelScalar(){throw new NotSupportedException();}
        public void GetChannelDb(){throw new NotSupportedException();}
        public void GetChannelScalar(){throw new NotSupportedException();}
        public void SetMute(bool v,ref Guid c){throw new NotSupportedException();}
    }
    [STAThread]
    public static int Main(){
        using(var examples=new Audio.Bank(new Audio.Level{Key="@"}))
            Require(!examples.RefreshMaster(),"Preview must keep its sample data.");
        using(var apps=new Audio.Bank(new Audio.Level{Key="@",Active=true},
            new Audio.Level{Key="c",Name="C"},new Audio.Level{Key="b",Name="B",Active=true},
            new Audio.Level{Key="a",Name="A",Active=true})){
            var all=apps.Keys;
            var rendered=apps.InlineKeys;
            Require(rendered.SequenceEqual(new[]{"a","b"}),"Inline order or master exclusion failed.");
            apps.Rows["a"].Active=false;
            apps.Rows["c"].Active=true;
            Require(apps.Keys.SequenceEqual(all),"Session keys must stay fixed in this case.");
            Require(apps.InlineKeys.SequenceEqual(new[]{"b","c"}) && !apps.InlineKeys.SequenceEqual(rendered),
                "Newly playing app must displace the idle app on refresh.");
            apps.Rows["b"].Percent=35;
            Require(apps.InlineKeys.SequenceEqual(new[]{"b","c"}),"Volume alone must not reorder apps.");
        }
        Console.WriteLine("PASS inline mixer activity change with unchanged sessions");
        string id=Audio.Current(0);
        if(String.IsNullOrEmpty(id)){Console.WriteLine("SKIP no default output");return 0;}
        if(Environment.GetEnvironmentVariable("QM_TEST_AUDIO_SESSIONS")=="1"){
            using(var sessions=new Audio.Bank(id,true))
                Require(!sessions.RefreshMaster(),"Session ownership cannot survive a master-only tick.");
            Console.WriteLine("PASS session exclusion");
        } else Console.WriteLine("SKIP optional live session inspection");
        var retained=new Audio.Bank(id,false);
        using(retained){
            for(int i=0;i<32;i++){
                Require(Audio.Current(0)==id,"Default changed externally. Rerun with a stable endpoint.");
                Require(retained.RefreshMaster(),"Read failed.");
                var level=retained.Rows["@"];
                using(var fresh=new Audio.Bank(id,false)){
                    var check=fresh.Rows["@"];
                    Require(check.Percent==level.Percent && check.Muted==level.Muted,
                        "Readings differ. Check for concurrent changes and retry.");
                }
            }
            var row=retained.Rows["@"];
            var fake=new Simulated();
            row.Output=fake;
            Require(retained.RefreshMaster() && row.Percent==47 && row.Muted,"External change lost.");
            fake.fail=true;
            Require(!retained.RefreshMaster() && row.Percent==47 && row.Muted,
                "Failure must request rebinding without applying half a reading.");
        }
        Require(!retained.RefreshMaster(),"Disposed bank reused.");
        using(var rebound=new Audio.Bank(id,false))Require(rebound.RefreshMaster(),"Fresh binding failed.");
        Console.WriteLine("PASS 32 retained vs fresh pairs plus preview, external change, read failure, disposal and rebind.");
        return 0;
    }
}
