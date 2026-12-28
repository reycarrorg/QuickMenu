using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace QuickMenu {
    internal partial class Palette {
        sealed class InputPanel {
            internal string DeviceId;
            internal bool Updating;
            internal bool? Muted;
            internal Button Mute;
            internal Slider Volume;
            internal TextBlock Title,Status,Percent;
            internal readonly DispatcherTimer Write=new DispatcherTimer(DispatcherPriority.Input){
                Interval=TimeSpan.FromMilliseconds(40)
            };
        }
        InputPanel micPanel;
        // The preview and isolated test hosts have no connection to a live endpoint.
        readonly Audio.Level exampleInput=new Audio.Level{
            Key="example-input",Name="Microphone (Logitech PRO X Wireless)",Percent=78
        };
        bool SampleInput {get{return testing || AppData.Isolated;}}

        void ClearMicrophone(){
            var panel=micPanel;
            if(panel==null)return;
            micPanel=null;
            volumeTick.Tick-=RefreshMicrophone;
            panel.Write.Stop();
            if(panel.Volume.IsMouseCaptured)panel.Volume.ReleaseMouseCapture();
        }
        void RefreshMicrophone(object sender,EventArgs e){
            if(micPanel==null || !IsVisible || busy || dragging || askingQuit || pending!=null ||
               Mouse.Captured!=null || Mouse.LeftButton==MouseButtonState.Pressed)return;
            UpdateMicrophone(micPanel);
        }
        static FrameworkElement InputGlyph(bool muted){
            var icon=new Grid{Width=20,Height=20,IsHitTestVisible=false};
            icon.Children.Add(Glyph("mic",White,18));
            if(muted)icon.Children.Add(new System.Windows.Shapes.Line{
                X1=2,Y1=2,X2=18,Y2=18,Stroke=B(White),StrokeThickness=1.8
            });
            return icon;
        }
        static void ShowInput(InputPanel panel,string id,string name,Audio.Level level){
            bool available=level!=null;
            panel.Updating=true;
            try {
                if(id!=panel.DeviceId){
                    panel.Write.Stop();
                    if(panel.Volume.IsMouseCaptured)panel.Volume.ReleaseMouseCapture();
                }
                panel.DeviceId=id;
                panel.Title.Text=name;
                panel.Title.ToolTip=name;
                ToolTipService.SetIsEnabled(panel.Title,available);
                panel.Mute.IsEnabled=panel.Volume.IsEnabled=available;
                bool muted=available && level.Muted;
                string action=!available?"Microphone unavailable":muted?"Unmute microphone":"Mute microphone";
                string status=!available?"Unavailable":muted?"Muted":"Default input";
                panel.Status.Text=status;
                panel.Status.Foreground=B(muted?Mint:Dim);
                panel.Percent.Text=available?level.Percent+"%":"-";
                panel.Volume.Foreground=B(muted || !available?Dim:Mint);
                if(!panel.Volume.IsMouseCaptured)panel.Volume.Value=available?level.Percent:0;
                AutomationProperties.SetName(panel.Mute,action);
                AutomationProperties.SetHelpText(panel.Mute,name);
                AutomationProperties.SetHelpText(panel.Volume,name+" · "+status);
                panel.Mute.ToolTip=action;
                if(muted!=panel.Muted)panel.Mute.Content=InputGlyph(muted);
                panel.Muted=available?(bool?)muted:null;
            } finally {panel.Updating=false;}
        }
        void UpdateMicrophone(InputPanel panel,int? percent=null,bool? mute=null){
            if(panel!=micPanel || panel.Updating)return;
            bool editing=percent.HasValue || mute.HasValue;
            if(editing && (busy || askingQuit || pending!=null || panel.DeviceId==null))return;
            if(SampleInput){
                if(percent.HasValue)exampleInput.Set(percent.Value);
                if(mute.HasValue)exampleInput.Mute(mute.Value);
                ShowInput(panel,exampleInput.Key,exampleInput.Name,exampleInput);
                return;
            }
            try {
                string id=Audio.CurrentInput();
                if(String.IsNullOrWhiteSpace(id)){
                    ShowInput(panel,null,"No default input device",null);
                    return;
                }
                // Only IAudioEndpointVolume is activated. There is no input stream
                // or session enumeration. Dispose the COM references on every path.
                using(var input=new Audio.Bank(id,false)){
                    var level=input.Rows["@"];
                    if(editing){
                        // Do not carry a pending slider write across a change of default.
                        if(panel.DeviceId!=id || Audio.CurrentInput()!=id){
                            ShowInput(panel,null,"Input changed. Refreshing…",null);
                            return;
                        }
                        if(percent.HasValue)level.Set(percent.Value);
                        if(mute.HasValue)level.Mute(mute.Value);
                        level.ReadEndpoint();
                    }
                    string name=editing?panel.Title.Text:Audio.InputName(id);
                    ShowInput(panel,id,name,level);
                }
            }catch(Exception){
                ShowInput(panel,null,"Check the input device in Windows Settings",null);
            }
        }
        FrameworkElement MicrophoneControls(bool large){
            ClearMicrophone();
            var panel=micPanel=new InputPanel();
            var stack=new StackPanel();
            var device=Columns(0,-1);
            device.MinHeight=large?56:42;
            device.Margin=new Thickness(5,large?4:0,7,2);
            panel.Title=Label("",large?15:14,White,large);
            panel.Title.Margin=new Thickness(0,0,8,0);
            panel.Status=Label("",13,Dim);
            Place(device,0,panel.Title);Place(device,1,panel.Status);
            stack.Children.Add(device);

            var row=Columns(36,0,52);
            row.Height=large?54:44;
            panel.Mute=ActionButton(InputGlyph(false),"Mute microphone",delegate{
                if(panel.Muted.HasValue)UpdateMicrophone(panel,mute:!panel.Muted.Value);
                RestartTimeout();
            },Panel,Panel,iconOnly:true);
            panel.Mute.Width=panel.Mute.Height=OutputMuteSize;
            panel.Volume=TrackSlider("Input volume",0,0,1);
            panel.Percent=Label("",14,White);
            panel.Percent.HorizontalAlignment=HorizontalAlignment.Center;
            Place(row,0,panel.Mute);Place(row,1,panel.Volume);Place(row,2,panel.Percent);
            stack.Children.Add(row);

            Action commit=delegate{
                panel.Write.Stop();
                UpdateMicrophone(panel,(int)Math.Round(panel.Volume.Value));
            };
            panel.Write.Tick+=delegate{commit();};
            panel.Volume.ValueChanged+=delegate{
                if(panel!=micPanel || panel.Updating || !panel.Volume.IsEnabled)return;
                panel.Percent.Text=(int)Math.Round(panel.Volume.Value)+"%";
                if(SampleInput || !panel.Volume.IsMouseCaptured)commit();
                else if(!panel.Write.IsEnabled)panel.Write.Start();
            };
            panel.Volume.GotMouseCapture+=delegate{StopTimeout();};
            panel.Volume.LostMouseCapture+=delegate{
                if(panel!=micPanel)return;
                if(panel.Write.IsEnabled)commit();
                RestartTimeout();
            };
            UpdateMicrophone(panel);
            if(!SampleInput)volumeTick.Tick+=RefreshMicrophone;
            return stack;
        }
    }
}
