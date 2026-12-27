using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace QuickMenu {
    // One compositor setup shared by the palette and the live preview host.
    internal static class NativeBackdrop {
        const int ImmersiveDarkMode=20, CornerPreference=33, SystemBackdropType=38;
        const int None=1, Mica=2, Round=2;
        [StructLayout(LayoutKind.Sequential)]
        struct Margins {internal int Left,Right,Top,Bottom;}
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int key,ref int value,int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int key,out int value,int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins margins);
        static bool Set(IntPtr hwnd,int key,int value) {return DwmSetWindowAttribute(hwnd,key,ref value,4)==0;}
        internal static bool Enabled {
            get {
                if(SystemParameters.HighContrast || Environment.OSVersion.Version.Build<22621)return false;
                try {return Convert.ToInt32(Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","EnableTransparency",1))!=0;}
                catch{return false;}
            }
        }
        internal static bool Apply(Window window,bool light) {
            if(window.AllowsTransparency || Environment.OSVersion.Version.Build<22621)return false;
            var hwnd=new WindowInteropHelper(window).Handle;
            var source=hwnd==IntPtr.Zero?null:HwndSource.FromHwnd(hwnd);
            if(source==null || source.CompositionTarget==null)return false;
            Set(hwnd,ImmersiveDarkMode,light?0:1);
            Set(hwnd,CornerPreference,Round);
            var margins=new Margins{Left=-1,Right=-1,Top=-1,Bottom=-1};
            int actual;
            if(Enabled && DwmExtendFrameIntoClientArea(hwnd,ref margins)==0 && Set(hwnd,SystemBackdropType,Mica)
                && (DwmGetWindowAttribute(hwnd,SystemBackdropType,out actual,4)!=0 || actual==Mica)){
                source.CompositionTarget.BackgroundColor=Colors.Transparent;
                window.Background=Brushes.Transparent;
                return true;
            }
            Set(hwnd,SystemBackdropType,None);
            var zero=new Margins();
            DwmExtendFrameIntoClientArea(hwnd,ref zero);
            source.CompositionTarget.BackgroundColor=SystemParameters.HighContrast?SystemColors.WindowColor:
                light?Color.FromRgb(243,243,243):Color.FromRgb(32,32,32);
            return false;
        }
    }
}
