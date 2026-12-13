using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace QuickMenu {
    internal sealed class MonitorInfo {
        internal string Id, Label, Device;
        internal int X,Y,W,H,Hz;
        internal bool Primary { get { return X==0 && Y==0; } }
        internal string Detail { get {return W+" × "+H+(Hz>1?"  ·  "+Hz+" Hz":"");} }
        internal MonitorInfo Offset(int x,int y) { var m=(MonitorInfo)MemberwiseClone(); m.X-=x; m.Y-=y; return m; }
    }
    internal static class Displays {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct DisplayDevice {
            internal int Size;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] internal string Name;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] internal string Description;
            internal int Flags;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] internal string ID;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] internal string Key;
        }
        [StructLayout(LayoutKind.Explicit,Size=220)] struct Mode {
            [FieldOffset(68)]internal ushort Size;
            [FieldOffset(72)]internal int Fields;
            [FieldOffset(76)]internal int X;
            [FieldOffset(80)]internal int Y;
            [FieldOffset(172)]internal int Width;
            [FieldOffset(176)]internal int Height;
            [FieldOffset(184)]internal int Hz;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplayDevices(string name,int n,ref DisplayDevice d,int flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettingsEx(string name,int n,ref Mode m,int flags);
        static Mode ModeOf(string name) {
            var mode=new Mode{Size=220};
            if(!EnumDisplaySettingsEx(name,-1,ref mode,0)) throw new Exception("Display setup changed. Reopen the menu.");
            return mode;
        }
        static string Model(string device,string fallback) {
            string[] parts=device.Split('\\'); if(parts.Length<2) return fallback;
            string code=parts[1];
            if(code=="AOCB206") return "AOC CU34G2XP";
            if(code=="SAM772D" || code=="SAM7730" || code=="SAM7732" || code=="SAM7734" || code=="SAM773C") return "Odyssey G93SD";
            try {
                using(var k=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY\"+code)) {
                    if(k!=null) foreach(string sub in k.GetSubKeyNames()) using(var dp=k.OpenSubKey(sub+@"\Device Parameters")) {
                        byte[] b=dp==null?null:dp.GetValue("EDID") as byte[];
                        if(b!=null && b.Length>=126) for(int i=54;i<=108;i+=18)
                            if(b[i]==0 && b[i+1]==0 && b[i+3]==252)
                                return Encoding.ASCII.GetString(b,i+5,13).Trim('\0',' ','\n','\r');
                    }
                }
            } catch (Exception) { }
            return fallback;
        }
        internal static List<MonitorInfo> List() {
            var result=new List<MonitorInfo>(); int size=Marshal.SizeOf(typeof(DisplayDevice));
            for(int i=0;i<64;i++) {
                var gpu=new DisplayDevice {Size=size};
                if(!EnumDisplayDevices(null,i,ref gpu,0)) break;
                if((gpu.Flags&1)==0 || (gpu.Flags&8)!=0) continue;
                var mode=ModeOf(gpu.Name);
                var d=new DisplayDevice {Size=size}; string id="";
                for(int j=0;EnumDisplayDevices(gpu.Name,j,ref d,0);j++) if((d.Flags&1)!=0){id=d.ID??"";break;}
                var label=Model(id,"Display "+gpu.Name.Replace(@"\\.\DISPLAY",""));
                result.Add(new MonitorInfo{Id=gpu.Name,Label=label,Device=id,X=mode.X,Y=mode.Y,W=mode.Width,H=mode.Height,Hz=mode.Hz});
            }
            return result.OrderBy(m=>m.Id).ToList();
        }
        internal static List<MonitorInfo> Plan(List<MonitorInfo> list,MonitorInfo next) {
            if(list.Count(m=>m.Primary)!=1 || !list.Any(m=>m.Id==next.Id && m.Device==next.Device))
                throw new Exception("Use Windows settings for this display layout.");
            return list.Select(m=>m.Offset(next.X,next.Y)).ToList();
        }
        internal static bool Same(List<MonitorInfo> left,List<MonitorInfo> right,bool positions) {
            return left.Count==right.Count && left.All(a=>right.Any(b=>a.Id==b.Id && a.Device==b.Device &&
                a.W==b.W && a.H==b.H && a.Hz==b.Hz && (!positions || (a.X==b.X && a.Y==b.Y))));
        }
    }
}
