using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QuickMenu {
    // Retain native menu navigation, mnemonics, accessibility and command dispatch.
    internal static class TrayStyle {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);

        static bool LightMode() {
            try {
                return Convert.ToInt32(Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))!=0;
            } catch {return true;}
        }
        public static void Apply(ContextMenuStrip menu) {
            var font=new Font("Segoe UI",10.5f,FontStyle.Regular,GraphicsUnit.Point);
            menu.Disposed+=delegate {font.Dispose();};
            menu.Font=font;
            menu.ShowImageMargin=false;
            // WinForms on .NET Framework uses physical pixels for ToolStrip padding.
            float scale;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
            int inset=(int)Math.Round(4*scale);
            menu.Padding=new Padding(inset);
            foreach(ToolStripItem item in menu.Items)
                if(item is ToolStripMenuItem)item.Padding=new Padding(inset*2,inset+1,inset*2,inset+1);
            var light=new FlyoutRenderer(false,inset);
            var dark=new FlyoutRenderer(true,inset);
            var contrast=new ToolStripSystemRenderer();
            Action refresh=delegate {
                bool hc=SystemInformation.HighContrast;
                var flyout=LightMode()?light:dark;
                menu.BackColor=hc?SystemColors.Menu:flyout.Surface;
                menu.ForeColor=hc?SystemColors.MenuText:flyout.Text;
                menu.Renderer=hc?(ToolStripRenderer)contrast:flyout;
            };
            refresh();
            menu.Opening+=delegate {refresh();};
            menu.Opened+=delegate {
                if(Environment.OSVersion.Version.Build<22000)return;
                int corner=SystemInformation.HighContrast?0:2;
                int darkFrame=menu.Renderer==dark?1:0;
                DwmSetWindowAttribute(menu.Handle,20,ref darkFrame,sizeof(int));
                DwmSetWindowAttribute(menu.Handle,33,ref corner,sizeof(int));
            };
        }

        sealed class FlyoutRenderer:ToolStripRenderer {
            internal readonly Color Surface,Text;
            readonly Color hover,rule;
            readonly int inset;
            internal FlyoutRenderer(bool dark,int padding) {
                inset=padding;
                Surface=dark?Color.FromArgb(44,44,44):Color.FromArgb(249,249,249);
                Text=dark?Color.White:Color.FromArgb(26,26,26);
                hover=dark?Color.FromArgb(60,60,60):Color.FromArgb(235,235,235);
                rule=dark?Color.FromArgb(71,71,71):Color.FromArgb(222,222,222);
            }
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) {
                e.Graphics.Clear(Surface);
            }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
                using(var pen=new Pen(rule))e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
            }
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) {
                using(var pen=new Pen(rule))e.Graphics.DrawLine(pen,inset,e.Item.Height/2,e.Item.Width-inset,e.Item.Height/2);
            }
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
                if(!e.Item.Selected || !e.Item.Enabled)return;
                int w=e.ToolStrip.Width-2*inset-1,h=e.Item.Height-1,d=2*inset;
                if(w<d || h<d)return;
                using(var path=new GraphicsPath())
                using(var fill=new SolidBrush(hover)) {
                    path.AddArc(0,0,d,d,180,90);
                    path.AddArc(w-d,0,d,d,270,90);
                    path.AddArc(w-d,h-d,d,d,0,90);
                    path.AddArc(0,h-d,d,d,90,90);
                    path.CloseFigure();
                    var state=e.Graphics.Save();
                    try {e.Graphics.TranslateTransform(inset,0);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;e.Graphics.FillPath(fill,path);}
                    finally {e.Graphics.Restore(state);}
                }
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
                e.TextColor=e.Item.Enabled?Text:SystemColors.GrayText;
                base.OnRenderItemText(e);
            }
        }
    }
}

