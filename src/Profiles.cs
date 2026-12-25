using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Windows.Automation;

namespace Pulse {
 internal partial class MainUI {
    readonly HashSet<string> pinned=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> pendingPins=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> stamps=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> pinChoices=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    bool showingProfiles,pinPage,commonAuto,commonTray;
    string copySource;
    const string AutoRule="@auto-new",TrayRule="@tray-end";
    static bool Yes(Dictionary<string,bool> map,string key){
        bool value;return map.TryGetValue(key,out value)&&value;
    }
    void LoadRules(){
        keep.Clear();
        foreach(var pair in sharedPrefs)keep[pair.Key]=pair.Value;
        Dictionary<string,bool> local;
        autoNew=commonAuto;trayEnd=profile.Length==0&&commonTray;forceOnce=false;
        if(!profiles.TryGetValue(profile,out local))return;
        foreach(var pair in local)keep[pair.Key]=pair.Value;
        if(local.ContainsKey(AutoRule))autoNew=Yes(local,AutoRule);
        trayEnd=Yes(local,TrayRule);
    }
    string FeatureFlags(string path){
        var effective=new Dictionary<string,bool>(keep,StringComparer.OrdinalIgnoreCase);
        foreach(var key in pinned)effective[key]=true;
        return Components.Flags(effective,path);
    }
    void SetupProfiles(){
        B("Profiles").Click+=delegate{ShowProfiles();};
        B("GameRules").Click+=delegate{ProfilePage(false);};
        B("AlwaysKeep").Click+=delegate{ProfilePage(true);};
        B("ClearSource").Click+=delegate{copySource=null;ProfilePage(false);};
        Get<TextBox>("GameQuery").TextChanged+=delegate{if(showingProfiles&&pinPage)DrawPins();};
    }
    void ShowProfiles(){
        Dialog(false,"Профили и исключения","","Сохранить");
        Get<Border>("Sheet").Width=742;
        Get<Grid>("ProfileTools").Visibility=T("ProfileInfo").Visibility=Visibility.Visible;
        showingProfiles=true;copySource=null;
        pendingPins.Clear();pendingPins.UnionWith(pinned);
        pinChoices.Clear();
        foreach(var key in pinned)pinChoices[key]=PinName(key);
        foreach(var key in sharedPrefs.Keys.Concat(profiles.Values.SelectMany(p=>p.Keys)))
            if(key.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&!key.StartsWith("@")&&File.Exists(key))pinChoices[key]=PinName(key);
        try{
            var all=Maximum.Inspect(0,null);Components.AddRows(all,null);
            foreach(var a in all.Apps.Where(x=>!x.Locked))pinChoices[a.Key]=a.Title??PinName(a.Key);
        }catch(Exception e){Session.Log("Список исключений — "+e.Message);}
        ProfilePage(profile.Length==0);
    }
    static string PinName(string key){
        if(key==Components.XboxKey)return "Xbox Game Bar";
        if(key==Components.NvidiaKey)return "NVIDIA Overlay";
        if(key==Components.RecordingKey)return "Запись Windows";
        try{return Path.GetFileName(key);}catch{return key;}
    }
    void UpdateProfileInfo(){
        B("AlwaysKeep").Content="Оставлять всегда   "+pendingPins.Count;
        T("ProfileInfo").Text=copySource==null?"Постоянных исключений — "+pendingPins.Count:
            copySource.Length==0?"После сохранения игра получит общие правила":"Копировать из "+PinName(copySource);
        T("ProfileInfo").ToolTip=copySource;
    }
    void ProfilePage(bool pins){
        pinPage=pins;UpdateProfileInfo();
        B("ClearSource").Visibility=!pins&&copySource!=null?Visibility.Visible:Visibility.Collapsed;
        foreach(string name in new[]{"GameRules","AlwaysKeep"}){
            bool active=pins==(name=="AlwaysKeep");
            B(name).Background=Hardware.ColorOf(active?"#34432E":"#282F37");
            B(name).Foreground=Hardware.ColorOf(active?"#C5F68D":"#CAD3DE");
        }
        Get<Border>("GameSearch").Visibility=pins?Visibility.Visible:Visibility.Collapsed;
        Get<ScrollViewer>("Scroll").ScrollToTop();
        if(pins){
            T("DialogHelp").Text="Эти приложения и компоненты Pulse оставит без изменений во всех играх. Для программ учитывается полный путь к EXE.";
            T("GameQueryHint").Text="Поиск по названию или пути";
            Get<TextBox>("GameQuery").Clear();DrawPins();return;
        }
        T("DialogHelp").Text="Копируются галочки приложений и компонентов. Автовыбор новых окон и принудительное закрытие при копировании выключатся.";
        var list=Get<StackPanel>("Items");list.Children.Clear();
        if(profile.Length==0){
            list.Children.Add(ProfileRow("Общие правила","Выбери игру на главном экране, чтобы скопировать для неё настройки.",null,false));
            return;
        }
        list.Children.Add(ProfileRow("Для "+PinName(profile),profile,null,false));
        list.Children.Add(ProfileRow("Вернуть общие правила","Сбросить отдельный выбор этой игры после сохранения.","",copySource==""));
        var others=profiles.Keys.Where(p=>!Same(profile,p)).OrderBy(p=>PinName(p)).ToList();
        var title=Label(others.Count==0?"Профилей других игр пока нет":"КОПИРОВАТЬ ИЗ ДРУГОЙ ИГРЫ",12,"#ABBBCA");
        title.Margin=new Thickness(3,14,0,10);list.Children.Add(title);
        foreach(string path in others)list.Children.Add(ProfileRow(PinName(path),path,path,Same(copySource,path)));
    }
    Button ProfileRow(string title,string detail,string path,bool chosen){
        var row=new DockPanel();
        var right=Label(chosen?"Выбрано":path==null?"Текущий":path==""?"Сбросить":"Копировать",13,chosen?"#BDF966":"#C9D7E6");
        DockPanel.SetDock(right,Dock.Right);row.Children.Add(right);
        var text=new StackPanel{Margin=new Thickness(0,0,12,0)};
        text.Children.Add(Label(title,15,"#F8FAFC"));text.Children.Add(Label(detail,12,"#A6B4C1"));row.Children.Add(text);
        var button=new Button{Content=row,Margin=new Thickness(0,0,6,5),HorizontalContentAlignment=HorizontalAlignment.Stretch,ToolTip=detail,
            Background=Hardware.ColorOf(chosen?"#32412F":"#282E35"),Focusable=path!=null,IsHitTestVisible=path!=null};
        AutomationProperties.SetName(button,title+" "+right.Text);
        if(path!=null)button.Click+=delegate{copySource=path;ProfilePage(false);};
        return button;
    }
    void DrawPins(){
        var list=Get<StackPanel>("Items");list.Children.Clear();
        string q=Get<TextBox>("GameQuery").Text.Trim();
        T("GameQueryHint").Visibility=q.Length==0?Visibility.Visible:Visibility.Hidden;
        foreach(var pair in pinChoices.OrderByDescending(x=>pendingPins.Contains(x.Key)).ThenBy(x=>x.Value)){
            string key=pair.Key;
            if((pair.Value+" "+key).IndexOf(q,StringComparison.OrdinalIgnoreCase)<0)continue;
            var text=new StackPanel{Margin=new Thickness(0,6,12,6),VerticalAlignment=VerticalAlignment.Center};
            text.Children.Add(Label(pair.Value,14,"#F8FAFC"));
            text.Children.Add(Label(key.StartsWith("@")?"Компонент игрового режима":key,12,"#ABB8C6"));
            var box=new CheckBox{Content=text,IsChecked=pendingPins.Contains(key),Style=(Style)w.FindResource("KeepMark"),ToolTip=key.StartsWith("@")?pair.Value:key};
            AutomationProperties.SetName(box,"Оставлять всегда — "+pair.Value);
            box.Click+=delegate{
                if(box.IsChecked==true)pendingPins.Add(key);else pendingPins.Remove(key);
                UpdateProfileInfo();
            };
            list.Children.Add(new Border{Background=Hardware.ColorOf("#282E35"),Child=box,Margin=new Thickness(0,0,6,5),CornerRadius=new CornerRadius(8)});
        }
        if(list.Children.Count==0)list.Children.Add(Label("Подходящих приложений нет.",14,"#ADB9C6"));
        Get<ScrollViewer>("Scroll").ScrollToTop();
    }
    void AcceptProfiles(){
        if(copySource!=null&&profile.Length>0){
            if(copySource.Length==0)profiles.Remove(profile);
            else{
                var copy=new Dictionary<string,bool>(profiles[copySource],StringComparer.OrdinalIgnoreCase);
                copy[TrayRule]=copy[AutoRule]=false;
                profiles[profile]=copy;
            }
            stamps.Remove(profile);
        }
        if(pinned.Except(pendingPins,StringComparer.OrdinalIgnoreCase).Any())stamps.Clear();
        pinned.Clear();pinned.UnionWith(pendingPins);
        LoadRules();Hide();Idle();
        Message(copySource==null?"Постоянные исключения применены.":"Профиль обновлён. Перед запуском максимального режима проверь список.");
        WritePrefs();
    }
 }
}
