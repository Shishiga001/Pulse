using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Collections.Generic;
using System.Threading;

namespace Pulse {
    public class RestartEntry {
        public string Exe, AppId;
        public long Stamp, Size;
        public bool HadWindow;
        public List<string> OriginalKeys=new List<string>();
    }
    internal class DesktopApp {
        internal RestartEntry Entry;
        internal string Name { get {return Path.GetFileNameWithoutExtension(Entry.Exe);} }
        internal List<string> Keys=new List<string>();
        internal long Memory;
        internal string LockReason,Note,Component,Title;
        internal string Key {get{return Component??Entry.Exe;}}
        internal bool Extra {get{return Component!=null||Components.IsOptional(Name);}}
        internal long Video=-1;
        internal bool AutoKeep;
        internal List<ProcessRow> Members=new List<ProcessRow>();
        internal bool Locked {get{return LockReason!=null;}}
    }
    internal static partial class Maximum {
        [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visitor,IntPtr data);
        delegate bool Visitor(IntPtr w,IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,int cmd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int pid);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetApplicationUserModelId(IntPtr p,ref uint length,[Out] StringBuilder name);
        [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr process,int rights,out IntPtr token);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr ptr);
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags,uint pid);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snap,ref ProcInfo info);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool Process32NextW(IntPtr snap,ref ProcInfo info);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct ProcInfo {
            public int Size,Usage,Id; public IntPtr Heap;
            public int Module,Threads,Parent,Priority,Flags;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string Name;
        }
        static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
        static readonly int CurrentSession=Process.GetCurrentProcess().SessionId;
        static readonly int ThisId=Process.GetCurrentProcess().Id;
        static readonly SecurityIdentifier CurrentUser=WindowsIdentity.GetCurrent().User;
        static readonly string WindowsDir=Environment.GetFolderPath(Environment.SpecialFolder.Windows)+@"\";
        static readonly string StoreDir=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)+@"\WindowsApps\";
        static bool Mine(Process p) {
            IntPtr token;
            if(!OpenProcessToken(p.Handle,8,out token))return false;
            try {using(var id=new WindowsIdentity(token))return CurrentUser.Equals(id.User);}
            finally{CloseHandle(token);}
        }
        static bool Eligible(string path) {
            if(String.IsNullOrEmpty(path)||path.Length<4||path[1]!=':'||path[2]!='\\'||
               !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||!CI.Equals(Path.GetFullPath(path),path)||
               path.StartsWith(WindowsDir,StringComparison.OrdinalIgnoreCase))return false;
            string name=Path.GetFileNameWithoutExtension(path);
#if TEST
            return name.StartsWith("PulseFixtureApp",StringComparison.Ordinal) &&
                CI.Equals(Path.GetDirectoryName(path),AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'));
#else
            return CoreReason(path,name)==null;
#endif
        }
        static string AppId(Process p) {
            uint length=256;var buffer=new StringBuilder((int)length);
            if(GetApplicationUserModelId(p.Handle,ref length,buffer)!=0)return null;
            string s=buffer.ToString();
            return ValidId(s)?s:null;
        }
        static bool ValidId(string s) {
            return !String.IsNullOrEmpty(s)&&System.Text.RegularExpressions.Regex.IsMatch(s,@"^[A-Za-z0-9._-]+![A-Za-z0-9._-]+$");
        }
        static Dictionary<int,List<IntPtr>> Windows(bool includeOwned=false) {
            var result=new Dictionary<int,List<IntPtr>>();
            EnumWindows(delegate(IntPtr h,IntPtr unused){
                int id;
                if(IsWindowVisible(h)&&(includeOwned||GetWindow(h,4)==IntPtr.Zero) && GetWindowThreadProcessId(h,out id)!=0) {
                    if(!result.ContainsKey(id))result[id]=new List<IntPtr>();
                    result[id].Add(h);
                }
                return true;
            },IntPtr.Zero);
            return result;
        }
        static HashSet<int> Family(int game,Dictionary<int,int> parents) {
            var protectedIds=new HashSet<int>{game,ThisId};
            IntPtr snap=CreateToolhelp32Snapshot(2,0);
            if(snap==new IntPtr(-1))throw new InvalidOperationException("Не удалось проверить связанные процессы.");
            try {
                var info=new ProcInfo();info.Size=Marshal.SizeOf(info);

                if(!Process32FirstW(snap,ref info))throw new InvalidOperationException("Нет списка процессов.");
                do{parents[info.Id]=info.Parent;}while(Process32NextW(snap,ref info));
                if(game!=0) {
                    while(true){
                        int n=protectedIds.Count;
                        foreach(var pair in parents)if(pair.Value!=0&&protectedIds.Contains(pair.Value)&&pair.Value!=ThisId)protectedIds.Add(pair.Key);
                        if(n==protectedIds.Count)break;
                    }
                    int id=game,up;
                    while(parents.TryGetValue(id,out up)&&up!=0&&protectedIds.Add(up))id=up;
                }
            }finally{CloseHandle(snap);}
            return protectedIds;
        }
        static bool Alive(string key,string path,bool force,Dictionary<int,List<IntPtr>> windows) {
            try {
                using(var p=Process.GetProcessById(Int32.Parse(key.Split(':')[0]))) {
                    if(p.HasExited||Session.Key(p)!=key || p.SessionId!=CurrentSession ||
                       !CI.Equals(path,p.MainModule.FileName)||!Mine(p))return false;
                    bool critical;if(!IsProcessCritical(p.Handle,out critical)||critical)return false;
                    if(force){p.Kill();return true;}
                    if(windows!=null && windows.ContainsKey(p.Id)){
                        foreach(IntPtr hwnd in windows[p.Id]){
                            int id;
                            if(GetWindowThreadProcessId(hwnd,out id)!=0 && id==p.Id && !p.HasExited)
                                PostMessage(hwnd,0x10,IntPtr.Zero,IntPtr.Zero);
                        }
                    }
                    return true;
                }
            }catch{return false;}
        }
        static bool StillRunning(DesktopApp a) {
            return a.Keys.Any(key=>Alive(key,a.Entry.Exe,false,null));
        }
        internal static bool UserInteracting(DesktopApp app,Dictionary<int,List<IntPtr>> before,Dictionary<int,List<IntPtr>> now,int foreground){
            foreach(var member in app.Members){
                if(member.Id==foreground)return true;
                List<IntPtr> current,initial;
                if(!now.TryGetValue(member.Id,out current))continue;
                if(!before.TryGetValue(member.Id,out initial)||current.Except(initial).Any())return true;
            }
            return false;
        }
        internal static int Close(Journal journal, Process game, ISet<string> keys, ISet<string> backgroundKeys, bool force, Func<bool> cancel,out int missed) {
            var apps=ListApps(game.Id,game.MainModule.FileName,keys);
            var windows=Windows();
            var before=Windows(true);
            missed=0;
            var hidden=new HashSet<DesktopApp>(apps.Where(a=>!a.Entry.HadWindow && a.Keys.All(k=>backgroundKeys.Contains(k))));
            var active=new HashSet<DesktopApp>();
            foreach(var app in apps){
                if(cancel())break;
                if(!StillRunning(app))continue;
                if(!app.Entry.HadWindow && !force && !hidden.Contains(app)){missed++;continue;}
                active.Add(app);
                app.Entry.OriginalKeys.AddRange(app.Keys);
                journal.Restart.Add(app.Entry);
                Session.Save(journal);
                if(app.Entry.HadWindow)foreach(var key in app.Keys)Alive(key,app.Entry.Exe,false,windows);
            }
            var timer=Stopwatch.StartNew();
            while(timer.ElapsedMilliseconds<5000 && active.Any(a=>(a.Entry.HadWindow||force)&&StillRunning(a)) && !cancel())Thread.Sleep(150);
            // Give in-flight close requests time to complete when the game quits immediately.
            if(cancel()) {
                var grace=Stopwatch.StartNew();
                while(grace.ElapsedMilliseconds<1200 && apps.Any(a=>a.Entry.HadWindow&&StillRunning(a)))Thread.Sleep(100);
            }
            if((force||hidden.Count>0) && !cancel()) {
                var blocked=Family(game.Id,new Dictionary<int,int>());
                var now=Windows(true);
                foreach(var a in active) {
                    int foreground;GetWindowThreadProcessId(GetForegroundWindow(),out foreground);
                    if(UserInteracting(a,before,now,foreground)){
                        Session.Log("Активное или новое окно, завершение пропущено — "+a.Name);continue;
                    }
                    if(!force && (!hidden.Contains(a)||a.Members.Any(m=>now.ContainsKey(m.Id))))continue;
                    foreach(string key in a.Keys){
                        if(cancel())break;
                        if(!blocked.Contains(Int32.Parse(key.Split(':')[0])))Alive(key,a.Entry.Exe,true,null);
                    }
                }
                Thread.Sleep(200);
            }
            int closed=0;
            foreach(var app in apps) {
                if(!journal.Restart.Contains(app.Entry))continue;
                if(StillRunning(app)){missed++;Session.Log("Осталось открыто — "+app.Name);}
                else {closed++;Session.Log("Закрыто — "+app.Name);}
            }
            return closed;
        }
        internal static readonly string SkippedPath=Path.Combine(Session.Folder,"not-restarted.txt");
        internal static void RecordFailure(RestartEntry entry){
            string name=Path.GetFileName(entry.Exe);
            Session.Log("Не запущено — "+name);
            File.AppendAllText(SkippedPath,name+Environment.NewLine);
        }
        internal static bool Reopen(RestartEntry entry) {
            try {
                if(!Eligible(entry.Exe))return false;
                string name=Path.GetFileNameWithoutExtension(entry.Exe);
                bool present=false,original=false;
                bool browser=entry.HadWindow && new[]{"browser","chrome","msedge","brave","vivaldi","opera"}.Contains(name,CI);
                var windows=browser?Windows():null;
                foreach(var p in Process.GetProcessesByName(name))using(p)try{
                    if(p.SessionId!=CurrentSession || p.HasExited || !CI.Equals(p.MainModule.FileName,entry.Exe))continue;
                    present=true;
                    if(!browser || windows.ContainsKey(p.Id))return true;
                    if(entry.OriginalKeys.Contains(Session.Key(p)))original=true;
                }catch{}
                // Chromium can keep the original process alive without a browser window.
                if(present && !original)return true;
                var file=new FileInfo(entry.Exe);
                if(!file.Exists || file.Length!=entry.Size || file.LastWriteTimeUtc.Ticks!=entry.Stamp){
                    Session.Log("Изменён или удалён файл "+name);return false;
                }
                ProcessStartInfo start;
                if(entry.Exe.StartsWith(StoreDir,StringComparison.OrdinalIgnoreCase)){
                    if(!ValidId(entry.AppId))return false;
                    start=new ProcessStartInfo("shell:AppsFolder\\"+entry.AppId){UseShellExecute=true};
                }else {
                    start=new ProcessStartInfo(entry.Exe){WorkingDirectory=file.DirectoryName,UseShellExecute=false};
                }
                using(var proc=Process.Start(start)){
                    if(proc!=null && proc.WaitForExit(150) && proc.ExitCode!=0)return false;
                }
                Session.Log("Запущено повторно — "+name);
                return true;
            }catch(Exception e){Session.Log("Повторный запуск "+Path.GetFileName(entry.Exe)+" — "+e.Message);return false;}
        }
    }
}








