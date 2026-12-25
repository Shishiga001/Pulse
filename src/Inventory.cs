using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Collections.Generic;

namespace Pulse {
    internal class ProcessRow {
        internal int Id,Parent;
        internal string Owner;
        internal long Memory,Video=-1;
        internal bool Visible;
    }
    internal class Inventory {
        internal int Total, Outside, Windows, Unavailable;
        internal List<DesktopApp> Apps=new List<DesktopApp>();
    }
    internal static partial class Maximum {
        [DllImport("kernel32.dll")] static extern bool IsProcessCritical(IntPtr handle,out bool critical);
        static readonly string[] Runtimes={"cmd","conhost","powershell","pwsh","WindowsTerminal","OpenConsole",
            "bash","wsl","wslhost","wscript","cscript","java","javaw","node","node_repl","dotnet","python","pythonw","ruby","php","perl",
            "deno","bun","rundll32","msiexec","dllhost","electron","regsvr32","mshta","ssh","git","git-bash","adb"};
        static readonly string[] Launchers={"steam","steamwebhelper","Battle.net","EADesktop","EpicGamesLauncher",
            "GalaxyClient","UbisoftConnect","upc","RiotClientServices","RiotClientUx","RiotClientUxRender",
            "GameBar","GameBarFTServer","XboxPcApp","RockstarService","Origin","OverwolfBrowser"};
        static readonly string[] Sensitive={"ChatGPT","winword","excel","powerpnt","notepad","Code","devenv","obs64","obs32","obs",
            "Photoshop","Discord","Teams","ms-teams","Telegram","Spotify","Zoom","Slack","Signal","WhatsApp","Viber","WeChat",
            "OneDrive","Dropbox","GoogleDriveFS","YandexDisk","MailRuCloud","KeePass","KeePassXC","Bitwarden","1Password",
            "Audacity","blender","idea64","pycharm64","Resolve","AfterFX","Adobe Premiere Pro","soffice","soffice.bin","notepad++",
            "AnyDesk","TeamViewer","RustDesk","Parsec","Sunshine","Moonlight","Voicemeeter","iCUE","lghub","SteelSeriesGG"};
        static bool HasPart(string name,params string[] fragments){
            return fragments.Any(k=>name.IndexOf(k,StringComparison.OrdinalIgnoreCase)>=0);
        }
        static bool IsLauncher(string name){return Launchers.Contains(name,CI)||HasPart(name,"launcher","gamelaunch","gameclient");}
        static bool IsNetwork(string name){
            return HasPart(name,"clash","vpn","proxy","hiddify","nekoray","sing-box","v2ray","warp","tailscale","wireguard","zerotier","tun2socks");
        }
        static string CoreReason(string path,string name){
            if(CI.Equals(name,"Pulse")||CI.Equals(path,System.Reflection.Assembly.GetExecutingAssembly().Location))return "Сам Pulse";
            if(new[]{"explorer","sihost","ApplicationFrameHost","ShellExperienceHost","StartMenuExperienceHost","Taskmgr",
                "SystemSettings","TextInputHost","SearchHost","SecurityHealthSystray","Widgets","winlogon","csrss","dwm",
                "MsMpEng","taskhostw","smartscreen","ctfmon","svchost","lsass","services","wininit"}.Contains(name,CI))
                return "Компонент Windows";
            if(HasPart(name,"anti-cheat","anticheat","antivirus","security","battleye","vanguard","firewall","defender","driver",
                "gameguard","antimalware","authenticator","kaspersky","eset","faceit","vgtray","vgc","beservice","easyanticheat")||
                HasPart(path,@"\Windows Defender\",@"\EasyAntiCheat",@"\BattlEye\",@"\Riot Vanguard\"))return "Защита ПК или античит";
            if(CI.Equals(name,"NVIDIA Overlay"))return "Оверлей запускает NVIDIA Container";
            if(HasPart(path,@"\NVIDIA Corporation\",@"\AMD\CNext\",@"\Realtek\")||
                new[]{"nvcontainer","NVIDIA App","RadeonSoftware","AMDRSServ","audiodg","nvsphelper64"}.Contains(name,CI))
                return "Драйвер или оборудование";
            if(HasPart(name,"service","updater","installer","uninstall","crashpad","crashreport","redistributable")||
               CI.Equals(name,"Update"))return "Служба, обновление или установка";
            if(CI.Equals(name,"msedgewebview2"))return "Веб-компонент других программ";
            if(Runtimes.Contains(name,CI))return "Среда выполнения или терминал";
            if(HasPart(name,"helper","code-mode-host","computer-use-swift","subprocess")||CI.Equals(name,"codex"))
                return "Вспомогательный процесс";
            return null;
        }
        static void Classify(DesktopApp a,string gamePath){
            if(a.Locked)return;
            var path=a.Entry.Exe;string name=a.Name;
            if(!Eligible(path)){a.LockReason=CoreReason(path,name)??"Недоступен самостоятельный запуск";return;}
            if(path.StartsWith(StoreDir,StringComparison.OrdinalIgnoreCase) && a.Entry.AppId==null){
                a.LockReason="Нет самостоятельного запуска пакета";return;
            }
            if(IsLauncher(name)){
                string game=String.IsNullOrEmpty(gamePath)?"":Path.GetFileNameWithoutExtension(gamePath);
                if(game.Length==0 || name.IndexOf(game,StringComparison.OrdinalIgnoreCase)>=0 ||
                   Launchers.Contains(name,CI) || CI.Equals(Path.GetDirectoryName(gamePath),Path.GetDirectoryName(path))){
                    a.LockReason="Игровая платформа или лаунчер";return;
                }
                a.AutoKeep=true;a.Note="Лаунчер · может требоваться игре";return;
            }
            if(!String.IsNullOrEmpty(gamePath)){
                string dir=Path.GetDirectoryName(gamePath);
                if(CI.Equals(Path.GetDirectoryName(path),dir) && !CI.Equals(dir,Path.GetPathRoot(path)) &&
                   !HasPart(dir,@"\Downloads",@"\Desktop",@"\Documents") &&
                   !CI.Equals(dir,AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'))){
                    a.LockReason="В папке выбранной игры";return;
                }
            }
            if(Components.IsOptional(name)){
                a.Note="Дополнительный оверлей · проверить запись";
                a.AutoKeep=!new[]{"RTSS","HudSight","CrosshairX","FPSMonitor"}.Contains(name,CI);
                return;
            }
            if(IsNetwork(name)){
                a.AutoKeep=true;a.Note="Сеть или VPN · может требоваться игре";return;
            }
            if(Sensitive.Contains(name,CI)||HasPart(name,"capture","record","sync","password","backup","streamlabs","remote","studio","editor")){
                a.AutoKeep=true;a.Note="Работа, связь или запись · оставляем";return;
            }
            bool separate=a.Members.Any(r=>String.IsNullOrEmpty(r.Owner)||CI.Equals(r.Owner,"explorer")||
                CI.Equals(r.Owner,"userinit")||CI.Equals(r.Owner,"sihost"));
            if(!a.Entry.HadWindow && !separate && !Session.Allowed(name)){
                var host=a.Members.FirstOrDefault(r=>!CI.Equals(r.Owner,name)&&!String.IsNullOrEmpty(r.Owner));
                if(host!=null){
                    a.AutoKeep=true;a.Note="Запущен через "+host.Owner+".exe";return;
                }
            }
            if(!a.Entry.HadWindow){
                a.Note="Фоновое приложение без окна";
                a.AutoKeep=!separate && !Session.Allowed(name);
            } else a.Note="Обычное приложение";
        }
        // Group by exact image path for restart. Shared hosts stay visible but cannot be killed on their own.
        internal static Inventory Inspect(int game,string gamePath,ISet<string> only=null,ISet<string> candidates=null){
            var inventory=new Inventory();
            var apps=new Dictionary<string,DesktopApp>(CI);
            var windows=Windows();
            var parents=new Dictionary<int,int>();
            var blocked=Family(game,parents);
            var names=new Dictionary<int,string>();
            var never=new HashSet<string>(CI);
            if(!String.IsNullOrEmpty(gamePath))never.Add(gamePath);
            var processes=Process.GetProcesses();
            inventory.Total=processes.Length;
            foreach(var p in processes)try{names[p.Id]=p.ProcessName;}catch{}
            foreach(var p in processes)using(p)try{
                if(candidates!=null&&!candidates.Contains(p.ProcessName))continue;
                if(p.SessionId!=CurrentSession){inventory.Outside++;continue;}
                string path=p.MainModule.FileName;
                if(String.IsNullOrEmpty(path)){inventory.Unavailable++;continue;}
                if(path.StartsWith(WindowsDir,StringComparison.OrdinalIgnoreCase)){inventory.Windows++;continue;}
                if(blocked.Contains(p.Id)&&p.Id!=ThisId)never.Add(path);
                string key=Session.Key(p);
                if(only!=null&&!only.Contains(key))continue;
#if TEST
                if(!Eligible(path))continue;
#endif
                bool critical;
                bool canTouch=Mine(p)&&IsProcessCritical(p.Handle,out critical)&&!critical;
                DesktopApp a;
                if(!apps.TryGetValue(path,out a)){
                    var f=new FileInfo(path);
                    var entry=new RestartEntry{Exe=path,Size=f.Length,Stamp=f.LastWriteTimeUtc.Ticks};
                    a=new DesktopApp{Entry=entry};apps.Add(path,a);
                }
                if(p.Id==ThisId)a.LockReason="Сам Pulse";
                else if(!canTouch)a.LockReason="Защищённый процесс или другой пользователь";
                if(path.StartsWith(StoreDir,StringComparison.OrdinalIgnoreCase)&&a.Entry.AppId==null)a.Entry.AppId=AppId(p);
                bool window=windows.ContainsKey(p.Id);
                long bytes=p.WorkingSet64;
                int parent;string owner;
                parents.TryGetValue(p.Id,out parent);names.TryGetValue(parent,out owner);
                a.Members.Add(new ProcessRow{Id=p.Id,Parent=parent,Owner=owner,Memory=bytes,Visible=window});
                a.Memory+=bytes;
                a.Keys.Add(key);
                a.Entry.HadWindow|=window;
            }catch{inventory.Unavailable++;}
            foreach(var a in apps.Values.Where(x=>x.Keys.Count>0)){
                if(never.Contains(a.Entry.Exe))
                    a.LockReason=CI.Equals(a.Entry.Exe,gamePath)?"Выбранная игра":"Связан с процессом игры";
                Classify(a,gamePath);
                inventory.Apps.Add(a);
            }
            inventory.Apps=inventory.Apps.OrderBy(a=>a.Locked).ThenByDescending(a=>a.Memory).ToList();
            return inventory;
        }
        internal static List<DesktopApp> ListApps(int game,string gamePath,ISet<string> only=null){
            return Inspect(game,gamePath,only).Apps.Where(a=>!a.Locked).ToList();
        }
    }
}



