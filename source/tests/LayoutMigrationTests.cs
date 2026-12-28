using System;
using System.Linq;

namespace QuickMenu {
    internal partial class Palette {
        // Exercise the real decoder without creating a window or touching a profile.
        internal static void CheckLayoutMigration(){
            var available=builtInActions.Select(a=>LauncherId(a.Target)).Concat(new[]{110,111}).ToArray();
            const string prefix="0,1:0,1,2,3,4,5:2::1:0:";
            // Downloads, the retired folder and custom 100 pinned. Custom 101 leads the drawer.
            const string old=prefix+"4,5,100:6,0:110,14,1,15,6,5,3,2,4:111,17,15,20,10,21,19,18,24,22,14,110,4";
            const string expected=prefix+"4,100:6,0:110,14,1,6,5,3,2,4:111,17,20,10,21,19,18,24,22,14,110,4";
            var tab=TabLayout.Decode(old,available,true);
            if(tab==null || tab.Encode()!=expected)throw new Exception("Lost surviving pins or order during upgrade.");
            var next=TabLayout.Decode(tab.Encode(),available,true);
            if(next==null || next.Encode()!=expected)throw new Exception("Reopening changed the migrated layout.");
            if(TabLayout.Decode(old+",15",available,true)!=null)throw new Exception("Accepted a duplicate launcher.");
            if(TabLayout.Decode(old.Replace("10,21,19","10,19"),available,true)!=null)
                throw new Exception("Accepted a drawer missing Settings.");
        }
    }
}

internal static class LayoutMigrationTests {
    [STAThread]
    public static void Main(){
        QuickMenu.Palette.CheckLayoutMigration();
        Console.WriteLine("PASS 4 isolated layout migration checks");
    }
}
