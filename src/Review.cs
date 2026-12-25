using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;

namespace Pulse {
 internal partial class MainUI {
    string reviewReason,reviewFile,pendingStamp;
    static string FileMark(string path){
        if(String.IsNullOrEmpty(path))return null;
        try{
            var file=new FileInfo(path);
            if(file.Exists)return file.Length+":"+file.LastWriteTimeUtc.Ticks;
        }catch{}
        return null;
    }
    static string AppMark(DesktopApp app){return app.Entry.Size+":"+app.Entry.Stamp;}
    string AppRule(DesktopApp app){return profile+"?"+app.Key;}
    bool ChangedApp(DesktopApp app){
        string before;
        return app.Component==null&&stamps.TryGetValue(AppRule(app),out before)&&before!=AppMark(app);
    }
    bool ReviewNeeded(List<DesktopApp> apps){
        reviewReason=null;
        string mark=FileMark(profile),known;
        if(profile.Length>0&&!stamps.TryGetValue(profile,out known))
            reviewReason="Проверь профиль перед запуском";
        else if(mark!=null&&stamps.TryGetValue(profile,out known)&&mark!=known)
            reviewReason="Файл игры изменился";
        else if(apps.Any(a=>CloseOnStart(a)&&ChangedApp(a)))
            reviewReason="Обновились приложения из списка";
        else if(!SavedComponentsOnly&&(!autoNew||forceOnce)&&apps.Any(a=>!pinned.Contains(a.Key)&&!keep.ContainsKey(a.Key)))
            reviewReason="Появились новые приложения";
        return reviewReason!=null;
    }
    bool RememberReview(){
        if(profile.Length==0)return true;
        string now=FileMark(profile);
        if(reviewFile!=now){
            reviewFile=now;
            T("DialogHelp").Text="Файл игры изменился во время выбора. Проверь путь и нажми ещё раз.";
            T("DialogHelp").ToolTip=profile;
            return false;
        }
        stamps[profile]=now??"unknown";
        foreach(var a in scan.Apps.Where(a=>!a.Locked&&a.Component==null))stamps[AppRule(a)]=AppMark(a);
        return true;
    }
    static string CareNote(DesktopApp app){
        if(app.Component!=null||app.Locked)return null;
        string name=app.Name.ToLowerInvariant();
        if(new[]{"vpn","clash","proxy","hiddify","wireguard","tailscale","zerotier","tun2socks"}.Any(name.Contains))
            return "Сеть · возможен разрыв соединения";
        if(new[]{"icue","ghub","lghub","steelseries","synapse","armoury","ghelper","razer","logioptions"}.Any(name.Contains))
            return "Устройства · настройки управления";
        if(new[]{"voicemeeter","sonar","realtek","audioswitch","nahimic","soundblaster","equalizer","discord","teamspeak","mumble"}.Any(name.Contains))
            return "Звук или голосовой чат";
        if(new[]{"obs","obs32","obs64","medal","bandicam","outplayed","fraps","overwolf"}.Contains(name)||name.Contains("record")||name.Contains("capture"))
            return "Запись · возможна потеря видео";
        if(new[]{"winword","excel","powerpnt","code","notepad","notepad++","blender","photoshop","devenv","soffice","chatgpt","browser","chrome","msedge","firefox","opera","brave","vivaldi"}.Contains(name))
            return "Проверь несохранённую работу";
        return null;
    }
 }
}
