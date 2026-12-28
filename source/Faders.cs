using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Threading;

namespace QuickMenu {
    internal partial class Palette {

        int mixerPage;
        string[] mixerDevices=new string[0];
        List<Output> MixerOutputs() {
            if(!ExampleMode)return AudioChoices();
            return new List<Output>{
                new Output{Id="example-speakers",Name="Speakers",Adapter="Realtek Audio"},
                new Output{Id="example-headset",Name="Headphones",Adapter="Wireless headset"}
            };
        }
        void BindAudio(string id,bool sessions) {
            mixDevice=id;
            if(ExampleMode) {bank=ExampleAudio();mixerAvailable=true;return;}
            if(id==null){mixerAvailable=false;knownStreams=0;hasProbed=false;return;}
            bool inspect=sessions||!hasProbed;
            try {bank=new Audio.Bank(id,inspect);}
            catch {
                mixerAvailable=false;knownStreams=0;hasProbed=false;
                if(inspect)try {bank=new Audio.Bank(id,false);}catch{}
                return;
            }
            if(inspect) {
                hasProbed=true;mixerAvailable=true;knownStreams=Math.Max(0,bank.Rows.Count-1);
                if(!testing)Health(Master.Read());
            }
        }
        void TickAudio() {
            if(testing||!IsVisible||busy||dragging||askingQuit||(!home && !showMixer)||Mouse.Captured!=null||Mouse.LeftButton==MouseButtonState.Pressed)return;
            if((home && compact!=Compact.Full) || pendingSlider!=null || syncing)return;
            if(home){RefreshPower();if(!HasControls || !PanelVisible(PanelKind.Sound))return;}
            if(showMixer && !MixerOutputs().Select(x=>x.Id).SequenceEqual(mixerDevices)){
                MixerPage(mixDevice,mixerPage);return;
            }
            string id=showMixer?mixDevice:DefaultId(0);
            if(id!=mixDevice){Home();return;}
            if(id==null)return;
            Audio.Bank next=null;
            try {
                bool miniMix=home && inlineMixer;
                bool inspect=showMixer || miniMix || bank==null;
                // Reuse the endpoint on plain Sound only. A failed read retries a fresh binding below.
                if(!inspect && pendingSlider==null && !openPicker.HasValue && bank.DeviceId==id && bank.RefreshMaster()){
                    var row=bank.Rows["@"];
                    Fader master;
                    if(faders.TryGetValue("@",out master) && (!master.Slider.IsEnabled || !master.Mute.IsEnabled ||
                        master.Slider.Value!=row.Percent || master.Mute.Tag==null || (bool)master.Mute.Tag!=row.Muted))UpdateFaders();
                    return;
                }
                next=new Audio.Bank(id,inspect);
                // Activity can change the two visible apps without adding or removing sessions.
                // Compare with the rendered keys so keyboard edits can defer a reorder across ticks.
                if(miniMix && (bank==null || !next.Keys.SequenceEqual(bank.Keys) ||
                    (!next.InlineKeys.SequenceEqual(inlineKeys) &&
                     !(InputManager.Current.MostRecentInputDevice is KeyboardDevice &&
                       faders.Values.Any(f=>f.Slider.IsKeyboardFocusWithin || f.Mute.IsKeyboardFocusWithin))))){
                    next.Dispose();next=null;Home();return;
                }
                if(showMixer && (bank==null || mixerAvailable!=true || !next.Keys.SequenceEqual(bank.Keys))) {
                    next.Dispose();next=null;MixerPage(id,mixerPage);return;
                }
                if(inspect){
                    hasProbed=true;mixerAvailable=true;knownStreams=Math.Max(0,next.Rows.Count-1);
                }
                if(bank!=null)bank.Dispose();
                bank=next;next=null;UpdateFaders();
            }catch {
                if(next!=null)next.Dispose();
                if(showMixer && mixerAvailable==true)MixerPage(id,mixerPage);
                else if(bank==null) {
                    try {bank=new Audio.Bank(id,false);UpdateFaders();}catch{}
                }
                else if(!showMixer && bank!=null) {
                    bank.Dispose();bank=null;
                    mixerAvailable=false;hasProbed=false;knownStreams=0;
                    foreach(var f in faders.Values){
                        f.Mute.IsEnabled=f.Slider.IsEnabled=false;
                        f.Percent.Text="—";
                    }
                }
            }
        }
        void UpdateFaders() {
            if(bank==null)return;
            syncing=true;
            try {
                foreach(var pair in faders) {
                    Audio.Level level;if(!bank.Rows.TryGetValue(pair.Key,out level))continue;
                    var f=pair.Value;
                    f.Slider.IsEnabled=f.Mute.IsEnabled=true;
                    f.Slider.Value=level.Percent;
                    f.Slider.Foreground=B(level.Muted?Dim:Mint);
                    f.Percent.Text=level.Percent+"%";
                    string action=level.Muted?"Unmute ":"Mute ";
                    AutomationProperties.SetName(f.Mute,action+level.Name);
                    if(f.MutedBadge!=null) {
                        string status=level.Muted?"Muted":level.Active?"Playing":"Idle";
                        f.MutedBadge.Visibility=level.Muted?Visibility.Visible:Visibility.Collapsed;
                        f.Mute.ToolTip=action+level.Name+" · "+status;
                        AutomationProperties.SetHelpText(f.Mute,status);
                        AutomationProperties.SetHelpText(f.Slider,status);
                    }else if(f.Mute.Tag==null || (bool)f.Mute.Tag!=level.Muted) {
                        f.Mute.ToolTip=action+level.Name;
                        f.Mute.Content=Glyph(level.Muted?"mute":"speakers",White,f.MuteIconSize);
                        f.Mute.Tag=level.Muted;
                    }
                }
            } finally {syncing=false;}
        }
        void CancelVolumeDrag(string key) {
            volumeWrite.Stop();pendingSlider=null;
            Fader f;
            if(faders.TryGetValue(key,out f) && f.Slider.IsMouseCaptured)f.Slider.ReleaseMouseCapture();
        }
        void EditVolume(string key,int? value) {
            if(syncing || (testing && !ExampleMode) || bank==null || busy)return;
            Audio.Level row;if(!bank.Rows.TryGetValue(key,out row))return;
            try {
                // Mouse capture only keeps input with this slider. The OS can
                // still unplug or change the endpoint mid-drag.
                if(!testing && !Audio.CanEditOutput(mixDevice,bank.DeviceId,showMixer)){
                    CancelVolumeDrag(key);
                    Home("Output changed. Volume left alone.");return;
                }
                if(value.HasValue)row.Set(value.Value);else row.Mute(!row.Muted);
                if(Mouse.Captured==null)UpdateFaders();RestartTimeout();
            }catch(Exception) {
                CancelVolumeDrag(key);
                Failure(new Exception("That audio session changed. Reopen the mixer."));
            }
        }
        readonly Dictionary<string,ImageSource> mixerIcons=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
        FrameworkElement MixerAppIcon(Audio.Level level,Fader f) {
            const int size=22;
            string file=level.Executable;
            FrameworkElement icon=null;
            if(ExampleMode){
                switch(level.Key){
                    case "chat":icon=ClientIcon(Client.Discord,size);break;
                    case "store":icon=ClientIcon(Client.Steam,size);break;
                    case "capture":file=ToolPath("PushFPS");break;
                    case "browser":
                        foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                Desktop.Local,Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}){
                            file=System.IO.Path.Combine(root,@"BraveSoftware\Brave-Browser\Application\brave.exe");
                            if(System.IO.File.Exists(file))break;
                        }
                        break;
                }
            }
            // Session IDs may contain paths as well. Only use the active process
            // executable or a known preview application for icon extraction.
            if(icon==null && !String.IsNullOrEmpty(file) && file.Length>3 && file[1]==':' && file[2]=='\\'){
                ImageSource source;
                if(!mixerIcons.TryGetValue(file,out source)){
                    if(mixerIcons.Count>=96)mixerIcons.Clear();
                    mixerIcons[file]=source=Launcher.ReadIcon(file);
                }
                if(source!=null){
                    icon=new Image{Source=source,Width=size,Height=size,Stretch=Stretch.Uniform,SnapsToDevicePixels=true};
                    RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
                }
            }
            if(icon==null){
                bool system=level.Key=="#system" || level.Key=="system";
                icon=Glyph(system?"windows":level.Key=="capture"?"screen":level.Key=="browser"?"browser":"window",system?Mint:White,size);
            }
            AutomationProperties.SetName(icon,level.Name+" app icon");
            var face=new Grid{Width=34,Height=34,IsHitTestVisible=false};
            face.Children.Add(icon);
            f.MutedBadge=new Border{Width=16,Height=16,CornerRadius=new CornerRadius(8),
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,
                Background=B(Panel),Child=Glyph("mute",White,12),Visibility=Visibility.Collapsed};
            AutomationProperties.SetName(f.MutedBadge,"Muted");
            face.Children.Add(f.MutedBadge);
            return face;
        }
        const int OutputMuteSize=30,OutputMuteIconSize=18;
        const int MixerButtonSize=28,MixerIconSize=16;
        FrameworkElement FaderLine(string key,bool direct) {
            Audio.Level level=null;
            if(bank!=null)bank.Rows.TryGetValue(key,out level);
            bool master=key=="@";
            var row=direct?Columns(36,0,52,36):master?Columns(36,122,0,52):Columns(36,0,52);
            row.Height=master?44:52;
            string name=level!=null?level.Name:"Output volume";
            var f=new Fader{Key=key,MuteIconSize=direct?OutputMuteIconSize:20};
            var face=master?Glyph("speakers",White,f.MuteIconSize):MixerAppIcon(level,f);
            var mute=ActionButton(face,"Mute "+name,()=>{if(CurrentFader(f))EditVolume(key,null);},Panel,Panel,iconOnly:true);
            mute.Width=mute.Height=direct?OutputMuteSize:master?32:36;
            if(!master)ToolTipService.SetInitialShowDelay(mute,200);
            Place(row,0,mute);
            var text=Label(level==null?"—":level.Percent+"%",14,White);
            text.HorizontalAlignment=HorizontalAlignment.Center;
            var slider=TrackSlider(master?"Output volume":name+" volume",0,level==null?0:level.Percent,1);
            slider.IsEnabled=mute.IsEnabled=level!=null;
            f.Mute=mute;f.Slider=slider;f.Percent=text;
            faders[key]=f;
            if(direct) {
                bool solid=SolidSelection(inlineMixer,PanelKind.Sound);
                mixerToggle=ActionButton(Glyph("mixer",solid?"#123830":inlineMixer?Mint:White,MixerIconSize),
                    "Open volume mixer, "+(inlineMixer?"expanded":"collapsed"),ToggleInlineMixer,
                    solid?Mint:inlineMixer?"#16352F":Panel,solid?Mint:inlineMixer?"#377866":Panel,
                    solid?SolidHover():inlineMixer?"#1B463D":"#293341",iconOnly:true);
                mixerToggle.Width=mixerToggle.Height=MixerButtonSize;
                mixerToggle.ToolTip=inlineMixer?"Hide volume mixer":"Volume mixer";
                Place(row,3,mixerToggle);
            }else if(master){
                var lab=Label(name,14,White);lab.ToolTip=name;lab.Margin=new Thickness(8,0,7,0);
                Place(row,1,lab);
            }
            int sliderColumn=master && !direct?2:1;
            Place(row,sliderColumn,slider);Place(row,sliderColumn+1,text);
            slider.ValueChanged+=delegate {QueueVolume(f);};
            slider.GotMouseCapture+=delegate{StopTimeout();};
            slider.LostMouseCapture+=delegate{
                if(!CurrentFader(f))return;
                if(pendingSlider==f)CommitVolume();
                RestartTimeout();
            };
            return row;
        }
        Button MixerOutputTile(Output device,bool selected) {
            // The mixer browses one endpoint without switching Windows playback.
            string title="View "+device.Label+" ("+device.Detail+")";
            var tile=Tile(device.Symbol,device.Label,device.Detail,()=>MixerPage(device.Id),selected,actionName:title);
            tile.ToolTip=title;
            return tile;
        }
        internal void MixerPage(string device=null,int page=0) {
            Start();showMixer=true;Header("Volume mixer",true);
            var devices=MixerOutputs();string current=ExampleMode?devices[0].Id:DefaultId(0);
            mixerDevices=devices.Select(x=>x.Id).ToArray();
            var target=devices.FirstOrDefault(o=>o.Id==(device??current))??devices.FirstOrDefault();
            Group("Output device","Windows mixer",()=>SystemPage(MixerPageUri));
            if(target==null){
                mixerPage=0;
                Paragraph("No audio output is connected. Connect a device to adjust the volume.");
                Single(Command("Check again",()=>MixerPage()));
                Footer("Windows will detect connected devices automatically");Finish();return;
            }
            for(int i=0;i<devices.Count;i+=2) {
                bool pair=i+1<devices.Count;
                var choices=pair?Columns(0,10,0):Columns(0);
                if(i>0)choices.Margin=new Thickness(0,8,0,0);
                Place(choices,0,MixerOutputTile(devices[i],devices[i].Id==target.Id));
                if(pair)Place(choices,2,MixerOutputTile(devices[i+1],devices[i+1].Id==target.Id));
                body.Children.Add(choices);
            }
            BindAudio(target.Id,true);
            body.Children.Add(FaderLine("@",false));
            var keys=bank==null?new string[0]:bank.Keys.Where(k=>k!="@").ToArray();
            int last=Math.Max(0,(keys.Length-1)/7);mixerPage=Math.Max(0,Math.Min(page,last));
            Group("Apps",keys.Length==0?"":keys.Length+" available");
            if(mixerAvailable!=true)Paragraph("Windows could not share app sessions. Try the Windows mixer.");
            else if(keys.Length==0)Paragraph("Play something on this output to see its app here.");
            foreach(string k in keys.Skip(mixerPage*7).Take(7))body.Children.Add(FaderLine(k,false));
            if(last>0)Pair(Command("Previous",()=>MixerPage(target.Id,mixerPage==0?last:mixerPage-1)),Command("Next",()=>MixerPage(target.Id,mixerPage==last?0:mixerPage+1)));
            Footer("Viewing an output here leaves your default device unchanged.");UpdateFaders();Finish();
        }
    }
}

