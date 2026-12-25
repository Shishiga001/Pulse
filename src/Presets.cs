using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Pulse {
 internal partial class MainUI {
    static readonly string[] presets={"JustExtras","Solo","Team","Stream"};
    static readonly string[] voice={"discord","discordptb","discordcanary","mumble","ts3client_win64","ts3client_win32",
        "teamspeak","teamspeak3","guilded","element","skype","steamchat","xboxpcapp","xbox","raidcall"};
    static readonly string[] broadcast={"browser","chrome","msedge","firefox","opera","opera_gx","brave","vivaldi",
        "obs","obs32","obs64","obs-browser-page","streamlabs","streamdeck","streamlabs obs","xsplit.core","vdo.ninja","prism live studio","vtubestudio"};
    Dictionary<string,bool> beforePreset;
    bool previousAuto,previousTray,previousForce,componentsOnly;
    string chosenPreset;
    bool SavedComponentsOnly {
        get {bool value;return keep.TryGetValue("@components-only",out value)&&value;}
    }
    bool ExplicitKeep(DesktopApp app){
        bool value,generated;
        return keep.TryGetValue(app.Key,out value)&&value&&
            !(keep.TryGetValue("@suggested:"+app.Key,out generated)&&generated);
    }
    void SaveMarks(Dictionary<string,bool> target){
        bool only=componentsOnly && scan.Apps.Where(a=>!a.Locked&&a.Component==null).All(a=>marks[a.Key].IsChecked==true);
        target["@components-only"]=keep["@components-only"]=only;
        foreach(var app in scan.Apps.Where(a=>!a.Locked)){
            bool value=marks[app.Key].IsChecked==true;
            string key="@suggested:"+app.Key;
            bool prior;
            bool generated=value&&(chosenPreset!=null?
                !ExplicitKeep(app)&&PresetKeep(chosenPreset,app,false):
                keep.TryGetValue(key,out prior)&&prior);
            if(generated||keep.ContainsKey(key))target[key]=keep[key]=generated;
            target[app.Key]=keep[app.Key]=value;
        }
        if(chosenPreset=="Stream"&&!marks.ContainsKey(Components.NvidiaKey))
            target[Components.NvidiaKey]=keep[Components.NvidiaKey]=true;
    }

    void SetupPresets(){
        B("Presets").Click+=delegate{
            var panel=Get<Border>("PresetsBar");
            panel.Visibility=panel.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
            B("Presets").Foreground=Hardware.ColorOf(panel.Visibility==Visibility.Visible?"#BDF966":"#E4EAF0");
        };
        foreach(string name in presets){
            string key=name;B(key).Click+=delegate{UsePreset(key);};
        }
        B("UndoPreset").Click+=delegate{
            if(beforePreset==null)return;
            foreach(var pair in beforePreset)if(marks.ContainsKey(pair.Key))marks[pair.Key].IsChecked=pair.Value;
            C("TrayEnd").IsChecked=previousTray;C("AutoNew").IsChecked=previousAuto;C("Force").IsChecked=previousForce;
            ResetPreset();filter=0;CountApps();
        };
    }
    void ResetPreset(){
        beforePreset=null;chosenPreset=null;componentsOnly=SavedComponentsOnly;
        B("Presets").Foreground=Hardware.ColorOf("#E4EAF0");
        B("UndoPreset").IsEnabled=false;
        T("PresetDetail").Text="Без принудительного закрытия";
        foreach(string n in presets){
            B(n).Background=Hardware.ColorOf("#2C323A");
            B(n).Foreground=Hardware.ColorOf("#E4EAF0");
        }
    }
    internal static bool PresetKeep(string preset,DesktopApp app,bool saved){
        if(saved||app.Locked||app.AutoKeep)return true;
        if(preset=="JustExtras")return app.Component==null;
        if(preset=="Team"||preset=="Stream"){
            if(app.Component==Components.XboxKey || voice.Contains(app.Name,StringComparer.OrdinalIgnoreCase))return true;
            if(preset=="Stream"&&(app.Extra||broadcast.Contains(app.Name,StringComparer.OrdinalIgnoreCase)))return true;
        }
        return app.Component==null&&!app.Entry.HadWindow;
    }
    void UsePreset(string key){
        if(beforePreset==null){
            beforePreset=marks.ToDictionary(pair=>pair.Key,pair=>pair.Value.IsChecked==true,StringComparer.OrdinalIgnoreCase);
            previousTray=On("TrayEnd");previousAuto=On("AutoNew");previousForce=On("Force");
        }

        chosenPreset=key;componentsOnly=key=="JustExtras";
        foreach(var app in scan.Apps.Where(a=>!a.Locked)){
            if(!beforePreset.ContainsKey(app.Key))beforePreset[app.Key]=marks[app.Key].IsChecked==true;
            marks[app.Key].IsChecked=PresetKeep(key,app,ExplicitKeep(app));
        }
        C("TrayEnd").IsChecked=C("AutoNew").IsChecked=C("Force").IsChecked=false;
        B("UndoPreset").IsEnabled=true;
        foreach(string name in presets){
            B(name).Background=Hardware.ColorOf(name==key?"#394A32":"#2C323A");
            B(name).Foreground=Hardware.ColorOf(name==key?"#CCFA93":"#E4EAF0");
        }
        filter=1;Get<TextBox>("FindApp").Clear();CountApps();Get<ScrollViewer>("Scroll").ScrollToTop();
    }
    void PresetChanges(){
        if(beforePreset==null)return;
        int delta=marks.Count(p=>beforePreset.ContainsKey(p.Key)&&beforePreset[p.Key]!=(p.Value.IsChecked==true));
        T("PresetDetail").Text="Изменено галочек — "+delta+(On("Force")||On("TrayEnd")?"   ·   Принудительно":"");
        B("UndoPreset").ToolTip="Вернуть галочки и переключатели, которые были до выбора первого сценария.";
    }
 }
}
