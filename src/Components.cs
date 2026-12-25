using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Pulse {
    public sealed class SavedOption {
        public int Index;
        public bool Present;
        public int Original;
    }
    internal static class Components {
        internal const string XboxKey="@xbox-overlay", RecordingKey="@game-dvr", NvidiaKey="@nvidia-overlay";
        const string BarPackage="Microsoft.XboxGamingOverlay_8wekyb3d8bbwe!App";
        static readonly string[] Paths={@"Software\Microsoft\GameBar",@"Software\Microsoft\Windows\CurrentVersion\GameDVR",
            @"Software\Microsoft\Windows\CurrentVersion\GameDVR",@"System\GameConfigStore"};
        static readonly string[] Fields={"UseNexusForGameBarEnabled","HistoricalCaptureEnabled","AppCaptureEnabled","GameDVR_Enabled"};
        static readonly string WindowsApps=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps");
        internal static bool IsBar(string path){
            return path!=null && path.StartsWith(WindowsApps+@"\Microsoft.XboxGamingOverlay_",StringComparison.OrdinalIgnoreCase) &&
                path.EndsWith(@"__8wekyb3d8bbwe\GameBar.exe",StringComparison.OrdinalIgnoreCase);
        }
        internal static bool IsOptional(string name){
            return new[]{"RTSS","Overwolf","Medal","Outplayed","Fraps","PlayClaw","Bandicam","GamePP","FPSMonitor","HudSight","CrosshairX","LosslessScalingOverlay"}.Contains(name,StringComparer.OrdinalIgnoreCase);
        }
        static bool Want(Dictionary<string,bool> keep,string key){
            bool value;return !keep.TryGetValue(key,out value)||!value;
        }
        static bool CanToggleNvidia(string gamePath){
            return File.Exists(NvidiaSwitch.AppPath) &&
                !String.Equals(gamePath,NvidiaSwitch.OverlayPath,StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(gamePath,NvidiaSwitch.AppPath,StringComparison.OrdinalIgnoreCase);
        }
        internal static string Flags(Dictionary<string,bool> keep,string gamePath) {
#if TEST
            return Want(keep,NvidiaKey)?"N":"";
#else
            return (Want(keep,NvidiaKey)&&CanToggleNvidia(gamePath)?"N":"")+
                (Want(keep,XboxKey)&&!IsBar(gamePath)?"X":"")+(Want(keep,RecordingKey)?"R":"");
#endif
        }
        static void Feature(Inventory scan,DesktopApp app,string key,string title,string hint,string exe){
            if(app==null){app=new DesktopApp{Entry=new RestartEntry()};scan.Apps.Add(app);}
            app.Component=key;app.Title=title;app.Note=hint;app.LockReason=null;
            app.Entry.Exe=exe??key;app.AutoKeep=false;
        }
        internal static void AddRows(Inventory scan,string gamePath){
#if !TEST
            var nv=scan.Apps.FirstOrDefault(x=>String.Equals(x.Entry.Exe,NvidiaSwitch.OverlayPath,StringComparison.OrdinalIgnoreCase));
            if(CanToggleNvidia(gamePath))
                Feature(scan,nv,NvidiaKey,"NVIDIA Overlay",nv!=null?"Оверлей, повторы и фильтры":"Сейчас не запущен",NvidiaSwitch.OverlayPath);
            var bar=scan.Apps.FirstOrDefault(x=>IsBar(x.Entry.Exe));
            if(!IsBar(gamePath))
                Feature(scan,bar,XboxKey,"Xbox Game Bar","Панель и запуск с геймпада",bar==null?null:bar.Entry.Exe);
            Feature(scan,null,RecordingKey,"Запись Windows","Фоновая запись и захват игр",null);
#endif
        }
        static RegistryKey OpenKey(int idx,bool write) {
#if TEST
            return Registry.CurrentUser.CreateSubKey(@"Software\PulseGameFixture\"+idx);
#else
            return Registry.CurrentUser.OpenSubKey(Paths[idx],write);
#endif
        }
        static bool Disable(Journal j,int index){
            try{
                using(var k=OpenKey(index,true)){
                    if(k==null)return false;
                    string field=Fields[index];
                    object v=k.GetValue(field);
                    if(v!=null && (k.GetValueKind(field)!=RegistryValueKind.DWord || !(v is int)))return false;
                    if(v!=null && (int)v==0)return true;
                    j.Options.Add(new SavedOption{Index=index,Present=v!=null,Original=v==null?0:(int)v});
                    Session.Save(j);
                    k.SetValue(field,0,RegistryValueKind.DWord);
                    return Object.Equals(k.GetValue(field),0);
                }
            }catch(Exception e){Session.Log("Захват Windows — "+e.Message);return false;}
        }
        static bool Undo(SavedOption o){
            try{
                using(var k=OpenKey(o.Index,true)){
                    if(k==null)return !o.Present;
                    string field=Fields[o.Index];
                    // Preserve manual changes since activation.
                    if(!Object.Equals(k.GetValue(field),0))return true;
                    if(o.Present)k.SetValue(field,o.Original,RegistryValueKind.DWord);
                    else k.DeleteValue(field,false);
                    return o.Present?Object.Equals(k.GetValue(field),o.Original):k.GetValue(field)==null;
                }
            }catch(Exception e){Session.Log("Возврат захвата — "+e.Message);return false;}
        }
        internal static bool CloseBar(Journal j,bool startup) {
#if !TEST
            int session=Process.GetCurrentProcess().SessionId;
            foreach(var p in Process.GetProcessesByName("GameBar"))using(p)try{
                if(p.SessionId!=session || !IsBar(p.MainModule.FileName) || p.HasExited)continue;
                if(!startup && Hardware.EncoderBusy())return false;
                if(startup && !j.BarWasRunning){
                    j.BarWasRunning=true;
                    Session.Save(j);
                }
                if(!p.CloseMainWindow() || !p.WaitForExit(450)){
                    if(!p.HasExited)p.Kill();
                    if(!p.WaitForExit(900))return false;
                }
            }catch(Exception e){Session.Log("Game Bar — "+e.Message);return false;}
#endif
            return true;
        }
        static bool RestoreBar(){
#if !TEST
            try{
                foreach(var p in Process.GetProcessesByName("GameBar"))using(p)
                    if(p.SessionId==Process.GetCurrentProcess().SessionId && IsBar(p.MainModule.FileName))return true;
                using(var p=Process.Start(new ProcessStartInfo(@"shell:AppsFolder\"+BarPackage){UseShellExecute=true})){}
                for(int i=0;i<20;i++){
                    Thread.Sleep(200);
                    foreach(var p in Process.GetProcessesByName("GameBar"))using(p)
                        if(p.SessionId==Process.GetCurrentProcess().SessionId && IsBar(p.MainModule.FileName))return true;
                }
            }catch(Exception e){Session.Log("Запуск Game Bar — "+e.Message);}
            return false;
#else
            return true;
#endif
        }
        internal static string Start(Journal j,string flags,Func<bool> cancel,out bool watchBar){
            watchBar=false;
            if(flags.IndexOfAny(new[]{'N','R','X'})<0)return "";
#if !TEST
            if(Hardware.EncoderBusy())return "Захват оставлен включённым — занят видеокодер";
#endif
            var result=new List<string>();
            if(flags.Contains("N")&&!cancel()){
                if(!NvidiaSwitch.Active())result.Add("NVIDIA не запущен");
                else {
                    Action remember=delegate{j.NvidiaWasOn=true;Session.Save(j);};
                    bool ok=NvidiaSwitch.Set(false,remember,cancel);
                    if(!ok&&!j.NvidiaWasOn&&!cancel())ok=NvidiaSwitch.Set(false,remember,cancel);
                    result.Add(ok?"NVIDIA выкл.":"NVIDIA не подтверждён");
                }
            }
            if(flags.Contains("X")&&!cancel()){
                watchBar=true;
                // A just-started Game Bar can still be writing its own settings.
                bool ok=CloseBar(j,true)&Disable(j,0);
                result.Add(ok?"Game Bar под контролем":"Game Bar частично");
            }
            if(flags.Contains("R")&&!cancel()){
                bool ok=Disable(j,1)&Disable(j,2)&Disable(j,3);
                result.Add(ok?"Запись Windows выкл.":"Запись Windows частично");
            }
            return String.Join("  ·  ",result);
        }
        internal static bool Restore(Journal j){
            j.Options.RemoveAll(o=>Undo(o));
            if(j.BarWasRunning && RestoreBar())j.BarWasRunning=false;
            if(j.NvidiaWasOn && NvidiaSwitch.Set(true,delegate{},()=>false))j.NvidiaWasOn=false;
            return !j.NvidiaWasOn&&!j.BarWasRunning&&j.Options.Count==0;
        }
    }
}


