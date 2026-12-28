using System;
using System.Collections.Generic;
namespace QuickMenu {
    internal partial class Palette {
        // Detached regression. No WPF controls, process enumeration or profile writes.
        internal static void CheckPinReadings(){
            var left=new PinCandidate{Key="Editor",Suggested=true};
            var right=new PinCandidate{Key="editor",Suggested=true};
            var single=new PinCandidate{Key="Notes",Suggested=true};
            var exact=new PinCandidate{Key=@"C:\Known\Editor.exe",Suggested=true};
            var builtIn=new PinCandidate{Key="Steam"};
            var alias=new PinCandidate{Key="STEAM",Suggested=true};
            var choices=new List<PinCandidate>{left,right,single,exact,builtIn,alias};
            ResolvePinReadings(choices);
            if(left.Key!=null || right.Key!=null || single.Key!="Notes" ||
               exact.Key!=@"C:\Known\Editor.exe" || builtIn.Key!="Steam" ||
               alias.Key!=null || choices.Count!=6)
                throw new Exception("Ambiguous suggestion readings or lost distinct keys");
        }
    }
}
