using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace QuickMenu {
    // Preserve all driver-provided path and timing bytes. Only translate the desktop origin.
    internal sealed class Layout {
        [StructLayout(LayoutKind.Explicit,Size=72)] struct PathInfo {
            [FieldOffset(0)] public int AdapterPart;
        }
        [StructLayout(LayoutKind.Explicit,Size=64)] struct ModeInfo {
            [FieldOffset(0)] public int Kind;
            [FieldOffset(16)] public int W;
            [FieldOffset(20)] public int H;
            [FieldOffset(28)] public int X;
            [FieldOffset(32)] public int Y;
        }
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags,out uint n,out uint m);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags,ref uint n,[Out] PathInfo[] paths,ref uint m,[Out] ModeInfo[] modes,IntPtr topology);
        [DllImport("user32.dll")] static extern int SetDisplayConfig(uint n,[In] PathInfo[] paths,uint m,[In] ModeInfo[] modes,uint flags);
        PathInfo[] paths; ModeInfo[] original,updated;
        uint n,m;
        const uint Active=2, Supplied=32, Validate=64, Apply=128, Save=512;
        static void Check(int r) {if(r!=0) throw new Exception("Windows rejected the display layout ("+r+").");}
        internal Layout(List<MonitorInfo> before,MonitorInfo target) {
            if(!Displays.Same(before,Displays.List(),true)) throw new Exception("Displays changed. Reopen the menu.");
            var plan=Displays.Plan(before,target);
            Check(GetDisplayConfigBufferSizes(Active,out n,out m));
            paths=new PathInfo[n]; original=new ModeInfo[m];
            Check(QueryDisplayConfig(Active,ref n,paths,ref m,original,IntPtr.Zero));
            updated=(ModeInfo[])original.Clone();
            var seen=new HashSet<string>();
            for(int i=0;i<m;i++) {
                if(original[i].Kind!=1) continue;
                var s=original[i];
                int j=before.FindIndex(a=>a.X==s.X && a.Y==s.Y && a.W==s.W && a.H==s.H);
                if(j<0 || !seen.Add(before[j].Id)) throw new Exception("Use Windows settings for this layout.");
                updated[i].X=plan[j].X;
                updated[i].Y=plan[j].Y;
            }
            if(seen.Count!=before.Count || n!=before.Count) throw new Exception("Only extended monitors can switch.");
        }
        internal void Test() { Check(SetDisplayConfig(n,paths,m,updated,Supplied|Validate)); }
        internal void Preview() { Check(SetDisplayConfig(n,paths,m,updated,Supplied|Apply)); }
        internal void Keep() { Check(SetDisplayConfig(n,paths,m,updated,Supplied|Apply|Save)); }
        internal void Revert() { Check(SetDisplayConfig(n,paths,m,original,Supplied|Apply)); }
    }
}
