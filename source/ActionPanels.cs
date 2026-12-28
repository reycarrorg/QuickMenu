using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;

namespace QuickMenu {
    internal partial class Palette {
        // Slot zero is the primary view. Extra cards retain their shortcut position.
        enum PanelKind { Sound, Display, Master, Screenshot, Taskbar, Mic }
        readonly PanelKind[] slots=(PanelKind[])Enum.GetValues(typeof(PanelKind));
        readonly Dictionary<PanelKind,Button> shortcuts=new Dictionary<PanelKind,Button>();
        PanelKind? openPicker;
        bool animatePicker;
        bool inlineMixer,animateMixer;
        Button mixerToggle;
        readonly List<PanelKind> addedPanels=new List<PanelKind>();
        // A right-hand panel follows its left neighbour in reading order.
        readonly HashSet<PanelKind> rightPanels=new HashSet<PanelKind>();
        bool HasRight(PanelKind item){
            int next=addedPanels.IndexOf(item)+1;
            return IsLarge(item) && next<addedPanels.Count && rightPanels.Contains(addedPanels[next]);
        }
        bool IsPaired(PanelKind item){return rightPanels.Contains(item) || HasRight(item);}
        static bool FullWidth(PanelKind k){return k==PanelKind.Sound || k==PanelKind.Mic;}
        static bool HasPicker(PanelKind k){return k!=PanelKind.Master && k!=PanelKind.Taskbar;}
        bool CanPair(PanelKind item,PanelKind target){
            return !FullWidth(item) && !FullWidth(target) && item!=target && !IsPaired(target);
        }
        bool CanSwap(PanelKind item,PanelKind target){
            return !(FullWidth(item) && IsPaired(target)) && !(FullWidth(target) && IsPaired(item));
        }
        void NormalizeSoundRow(){
            foreach(var kind in new[]{PanelKind.Sound,PanelKind.Mic}){
                rightPanels.Remove(kind);
                if(HasRight(kind))rightPanels.Remove(addedPanels[addedPanels.IndexOf(kind)+1]);
            }
        }
        readonly Dictionary<PanelKind,Grid> largeZones=new Dictionary<PanelKind,Grid>();
        readonly Dictionary<PanelKind,FrameworkElement> largeMotion=new Dictionary<PanelKind,FrameworkElement>();
        FrameworkElement mixerMotion,pickerMotion;
        PanelKind? openingPanel;
        double openingFrom,pickerFrom;
        bool IsLarge(PanelKind k){return slots[0]==k || addedPanels.Contains(k);}
        bool PanelVisible(PanelKind k){return (HasSection(Category.System) && IsLarge(k)) || openPicker==k;}
        bool showCaptureOptions {get{return openPicker==PanelKind.Screenshot;}}
        void ToggleCaptureOptions(){TogglePicker(PanelKind.Screenshot);}
        static string PanelName(PanelKind k){
            return k==PanelKind.Master?"Master Alt+F4":k.ToString();
        }
        static string PanelTitle(PanelKind k){
            return k==PanelKind.Mic?"Microphone":PanelName(k);
        }
        partial void SavePreviewPanel();
        partial void RestorePreviewPanel();
        void RefreshActionView(){
            SavePreviewPanel();
            Home();
            RestorePreviewPanel();
        }
        bool CanChangeLayout(){
            return home && compact==Compact.Full && !askingQuit && !busy && pending==null && HasControls;
        }
        bool PromoteAction(PanelKind item){return PlaceAction(item,slots[0],false);}
        bool AppendAction(PanelKind item){
            return PlaceAction(item,addedPanels.Count==0?slots[0]:addedPanels.Last(),true);
        }
        bool PairAction(PanelKind item){
            foreach(var target in new[]{slots[0]}.Concat(addedPanels)){
                if(CanPair(item,target))return PlaceAction(item,target,true,true);
            }
            return false;
        }
        bool PlaceAction(PanelKind item,PanelKind target,bool add,bool right=false){
            if(!HasSection(Category.System) && CanChangeLayout() && !HiddenAction((int)item)){
                if(right)return false;
                // Opening a large view from the actions tab restores System.
                // A previously configured card can be revealed in place.
                sections.Insert(sections.IndexOf(Category.QuickActions)+1,Category.System);
                if(IsLarge(item)){
                    openPicker=null;openingPanel=item;RefreshActionView();return true;
                }
                if(!add && !CanSwap(item,target))add=true;
            }
            int where=Array.IndexOf(slots,item);
            if(HiddenAction((int)item) || where<=0 || !CanChangeLayout() || IsLarge(item) || !IsLarge(target))return false;
            if(right && (!add || !CanPair(item,target)))return false;
            if(!add && !CanSwap(item,target))return false;
            int at=addedPanels.IndexOf(target);
            Grid old;
            openingFrom=(!add || right) && largeZones.TryGetValue(target,out old)?old.ActualHeight:0;
            if(add){
                int index=at+(HasRight(target)?2:1);
                addedPanels.Insert(index,item);
                if(right)rightPanels.Add(item);
            }
            else {
                // Keep a slot for every action so removing a card restores its shortcut.
                int prior=Array.IndexOf(slots,target);
                slots[prior]=item;slots[where]=target;
                if(at>=0)addedPanels[at]=item;
                if(rightPanels.Remove(target))rightPanels.Add(item);
                ExchangeGroups((HomeGroup)item,(HomeGroup)target);
            }
            openPicker=null;
            if(!IsLarge(PanelKind.Sound))inlineMixer=false;
            openingPanel=item;RefreshActionView();
            if(!add && shortcuts.ContainsKey(target) && InputManager.Current.MostRecentInputDevice is KeyboardDevice)shortcuts[target].Focus();
            return true;
        }
        void RemovePanel(PanelKind item){
            if(!CanChangeLayout() || !IsLarge(item) || addedPanels.Count==0)return;
            CloseThen(largeMotion[item],delegate{
                if(HasRight(item))rightPanels.Remove(addedPanels[addedPanels.IndexOf(item)+1]);
                rightPanels.Remove(item);
                if(item==slots[0]){
                    var next=addedPanels[0];addedPanels.RemoveAt(0);
                    slots[Array.IndexOf(slots,next)]=item;slots[0]=next;
                }else addedPanels.Remove(item);
                if(item==PanelKind.Sound)inlineMixer=false;
                RefreshActionView();
                if(shortcuts.ContainsKey(item) && InputManager.Current.MostRecentInputDevice is KeyboardDevice)shortcuts[item].Focus();
            });
        }
        void CloseThen(FrameworkElement element,Action change){
            int page=version;
            // A queued fold unloads the motion host before its close callback can run.
            if(outsideFoldQueued || element==null || !PanelMotion.Close(element,delegate{
                if(page==version && CanChangeLayout())change();
            }))change();
        }
        void HidePicker(){
            if(!openPicker.HasValue)return;
            PanelKind item=openPicker.Value;
            CloseThen(pickerMotion,delegate{
                openPicker=null;
                if(item==PanelKind.Sound)inlineMixer=false;
                RefreshActionView();
                Button opener;
                if(shortcuts.TryGetValue(item,out opener)){
                    var host=Window.GetWindow(opener);
                    if(host!=null && host.IsActive && InputManager.Current.MostRecentInputDevice is KeyboardDevice)opener.Focus();
                }
            });
        }
        void TogglePicker(PanelKind item){
            if(openPicker==item){HidePicker();return;}
            if(!HasSection(Category.QuickActions) || (HasSection(Category.System) && IsLarge(item)) || !CanChangeLayout())return;
            if(!IsLarge(PanelKind.Sound))inlineMixer=false;
            pickerFrom=pickerMotion==null?0:pickerMotion.ActualHeight;
            managingActions=false;moreOpen=moreOpen || IsMoreAction(TileId(item));openPicker=item;animatePicker=true;RefreshActionView();
            if(shortcuts.ContainsKey(item) && InputManager.Current.MostRecentInputDevice is KeyboardDevice)shortcuts[item].Focus();
        }
        void ToggleInlineMixer(){
            if(!CanChangeLayout() || !PanelVisible(PanelKind.Sound))return;
            bool focus=mixerToggle!=null && mixerToggle.IsKeyboardFocusWithin;
            bool expand=!inlineMixer;
            Action apply=delegate{
                if(HasSection(Category.System) && IsLarge(PanelKind.Sound))openPicker=null;
                inlineMixer=expand;animateMixer=expand;
                RefreshActionView();
                if(focus && mixerToggle!=null)mixerToggle.Focus();
            };
            if(expand)apply();else CloseThen(mixerMotion,apply);
        }
        const string SoundPageUri="ms-settings:sound", MixerPageUri="ms-settings:apps-volume", DisplayPageUri="ms-settings:display";
        const string InputPageUri="ms-settings:sound-defaultinputproperties";
        Button WindowsSettingsLink(string uri,bool iconOnly=false){
            bool mixer=uri==MixerPageUri,display=uri==DisplayPageUri,mic=uri==InputPageUri;
            string title=mic?"Input settings":display?"Display settings":mixer?"Windows mixer":"Sound settings";
            string help="Open "+(mic?"Input":display?"Display":mixer?"Volume mixer":"Sound")+" in Windows Settings";
            var face=Columns(-1,iconOnly?26:22);
            if(!iconOnly)Place(face,0,Label(title,13,Mint));
            Place(face,1,Glyph(iconOnly?"prefs":"external",Mint,iconOnly?15:13));
            var button=ActionButton(face,display?"Open display settings":title,()=>SystemPage(uri),Panel,Panel,iconOnly:iconOnly);
            button.ToolTip=help;
            AutomationProperties.SetHelpText(button,help);
            if(iconOnly)button.Width=button.Height=30;
            else button.Height=mixer?28:26;
            button.Padding=new Thickness(iconOnly?0:5,0,0,0);
            return button;
        }
        string[] inlineKeys=new string[0];
        FrameworkElement InlineMixer(){
            var content=new StackPanel();
            var header=Columns(0,-1);
            Place(header,0,Label("App volume",13,White,true));
            Place(header,1,WindowsSettingsLink(MixerPageUri));content.Children.Add(header);
            var keys=inlineKeys=bank==null?new string[0]:bank.InlineKeys;
            foreach(var key in keys){
                var line=FaderLine(key,false);line.Height=46;content.Children.Add(line);
            }
            if(keys.Length==0)content.Children.Add(Label("Play audio in an app to adjust its volume here.",13,Dim));
            var divider=new Border{Child=content,BorderThickness=new Thickness(0,1,0,0),BorderBrush=B(Line),
                Margin=new Thickness(0,6,0,0),Padding=new Thickness(0,6,0,0)};
            mixerMotion=PanelMotion.Open(divider,animateMixer);animateMixer=false;
            return mixerMotion;
        }
        Button ActionTile(PanelKind kind,Master.State master,bool? hidden,bool secondary=false) {
            if(kind==PanelKind.Master)return MasterShortcut(master,secondary);
            if(kind==PanelKind.Taskbar){
                string title=hidden==true?"Show taskbar":"Hide taskbar";
                string detail=!hidden.HasValue?"Unavailable":hidden==true?"Turn auto-hide off":"Turn auto-hide on";
                return QuickAction("bar",title,title+", "+detail,
                    hidden.HasValue?(Action)(()=>ToggleBar(!hidden.Value)):null,hidden==true,secondary);
            }
            bool active=openPicker==kind;
            string label=PanelName(kind);
            string symbol=kind==PanelKind.Mic?"mic":kind==PanelKind.Display?"screen":kind==PanelKind.Sound?"speakers":"snip";
            string titleText=label+" options, "+(active?"expanded":"collapsed");
            var button=QuickAction(symbol,label,titleText,()=>TogglePicker(kind),active,secondary,type:QuickActionType.Picker);
            button.ToolTip=(active?"Close ":"Choose ")+(kind==PanelKind.Mic?"microphone level":kind==PanelKind.Display?"main display":kind==PanelKind.Sound?"audio output":"capture options");
            return button;
        }
        void DrawActionPanels(string current,Master.State master,bool? hidden,ref string message){
            bool audio=PanelVisible(PanelKind.Sound);
            mixerToggle=null;mixerMotion=null;
            if(audio)BindAudio(current,inlineMixer);
            var outs=audio?MixerOutputs():new List<Output>();
            if(audio && message=="" && current!=null){
                var alt=outs.FirstOrDefault(o=>o.Id==current);
                if(alt!=null && alt!=outs.FirstOrDefault(o=>o.IsSpeakers) && alt!=outs.FirstOrDefault(o=>o.IsHeadset))
                    message="Playing on "+alt.Label;
            }
            largeZones.Clear();largeCards.Clear();panelTitles.Clear();largeMotion.Clear();shortcuts.Clear();pickerMotion=null;
            Grid splitRow=null;
            if(HasSection(Category.System))foreach(var item in new[]{slots[0]}.Concat(addedPanels)){
                if(!rightPanels.Contains(item))BeginGroup((HomeGroup)item);
                var zone=new Grid();
                bool medium=IsPaired(item);
                var panel=PanelView(item,true,outs,current,master,hidden,medium);
                var motion=PanelMotion.Open(panel,openingPanel==item,openingPanel==item?openingFrom:0);
                largeMotion[item]=motion;largeZones[item]=zone;
                AutomationProperties.SetName(zone,(medium?"Medium view, ":"Large view, ")+PanelTitle(item));
                zone.Children.Add(motion);
                if(!medium)body.Children.Add(zone);
                else if(rightPanels.Contains(item))Place(splitRow,2,zone);
                else {splitRow=Columns(0,10,0);Place(splitRow,0,zone);body.Children.Add(splitRow);}
            }
            openingPanel=null;
            if(HasSection(Category.QuickActions)){
                BeginGroup(HomeGroup.Actions);
                QuickActionHeading();
                DrawOrderedActions(outs,current,master,hidden);
            }
            UpdateFaders();
        }
        // A two-row Display sets the usual height. Extra displays and mixer rows can grow.
        const int PickerBodyHeight=105, CardBodyHeight=142;
        static FrameworkElement ActionBody(FrameworkElement controls,bool large){
            var area=new Grid{MinHeight=large?CardBodyHeight:PickerBodyHeight};
            controls.VerticalAlignment=VerticalAlignment.Center;
            area.Children.Add(controls);
            return area;
        }
        // A separate top row leaves the full width available to the action controls.
        FrameworkElement PickerSettingsRow(FrameworkElement controls,FrameworkElement tools){
            var rows=new StackPanel();
            tools.HorizontalAlignment=HorizontalAlignment.Right;
            tools.Margin=new Thickness(0,-6,-4,4);
            rows.Children.Add(tools);
            rows.Children.Add(ActionBody(controls,false));
            return rows;
        }
        FrameworkElement PanelView(PanelKind kind,bool large,List<Output> outs,string current,Master.State master,bool? hidden,bool medium=false){
            var stack=new StackPanel();
            var heading=Columns(0,-1);
            if(large){
                heading.Height=30;
                heading.Margin=new Thickness(0,0,-4,5);
                if(addedPanels.Count>0)
                    Place(heading,0,CloseHeading(PanelTitle(kind),"Remove "+PanelName(kind)+" from large view",()=>RemovePanel(kind),kind));
                else Place(heading,0,PanelHandle(kind));
                if(kind==PanelKind.Sound || kind==PanelKind.Display || kind==PanelKind.Mic){
                    var gear=WindowsSettingsLink(kind==PanelKind.Mic?InputPageUri:kind==PanelKind.Sound?SoundPageUri:DisplayPageUri,true);
                    Place(heading,1,gear);
                }
            }
            FrameworkElement contents;
            if(kind==PanelKind.Sound){
                var audio=new StackPanel();
                var speakers=OutputTile(outs.FirstOrDefault(o=>o.IsSpeakers),current);
                var phones=OutputTile(outs.FirstOrDefault(o=>o.IsHeadset),current,true);
                var choices=Columns(0,10,0);Place(choices,0,speakers);Place(choices,2,phones);
                speakers.Height=phones.Height=large?76:60;
                audio.Children.Add(choices);
                var fader=FaderLine("@",true);
                if(large)fader.Height=54;
                fader.Margin=new Thickness(-3,large?8:0,-3,0);
                audio.Children.Add(fader);
                if(inlineMixer)audio.Children.Add(InlineMixer());
                contents=large?audio:PickerSettingsRow(audio,WindowsSettingsLink(SoundPageUri,true));
            }else if(kind==PanelKind.Mic)contents=MicrophoneControls(large);
            else if(kind==PanelKind.Display)contents=DisplayPicker(large,medium);
            else if(kind==PanelKind.Screenshot)contents=ShotPicker(large,medium,heading);
            else{
                bool isMaster=kind==PanelKind.Master;
                bool on=isMaster?master==Master.State.On:hidden==true;
                var group=new StackPanel();
                string title=isMaster?"Master Alt-F4":on?"Show taskbar":"Hide taskbar";
                string help=isMaster?"Force close the active application":"Automatically hide the Windows taskbar";
                var line=Columns(medium?32:40,0,48);
                var description=Label(help,medium?13:14,White);
                if(medium){description.TextWrapping=TextWrapping.Wrap;description.Margin=new Thickness(0,0,4,0);}
                Place(line,0,Glyph(isMaster?"keyboard":"bar",White,20));Place(line,1,description);Place(line,2,SwitchVisual(on));
                var change=ActionButton(line,title+", "+(on?"On":"Off"),isMaster?(Action)(()=>SwitchMaster(master)):()=>ToggleBar(!on));
                change.Height=medium?78:72;change.Padding=new Thickness(0,0,medium?4:10,0);
                change.IsEnabled=isMaster || hidden.HasValue;group.Children.Add(change);
                var tip=Label(isMaster?"Forced closing can discard unsaved work.":hidden.HasValue?"Move the pointer to the screen edge to reveal the taskbar.":"Taskbar settings are unavailable.",13,Dim);
                tip.TextWrapping=TextWrapping.Wrap;tip.Margin=new Thickness(4,10,4,5);group.Children.Add(tip);
                contents=group;
            }
            if(large){
                stack.Children.Add(heading);
                stack.Children.Add(ActionBody(contents,true));
                var card=SettingsCard(stack);
                card.Margin=new Thickness(0,7,0,0);
                card.Padding=new Thickness(10,4,10,8);
                largeCards[kind]=card;
                return card;
            }
            if(kind==PanelKind.Display)contents=PickerSettingsRow(contents,WindowsSettingsLink(DisplayPageUri,true));
            if(kind==PanelKind.Mic)contents=PickerSettingsRow(contents,WindowsSettingsLink(InputPageUri,true));
            stack.Children.Add(contents);
            var flyout=SettingsCard(stack);flyout.Padding=new Thickness(10,10,10,9);
            AutomationProperties.SetName(flyout,PanelTitle(kind)+" options");
            flyout.BorderBrush=B("#526070");
            return flyout;
        }
    }
}
