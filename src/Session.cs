using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

using System.Xml.Serialization;

namespace Pulse
{
    public class Change {
        public int Id;
        public long Birth;
        public ProcessPriorityClass Before;
        public ProcessPriorityClass After;
        public bool Energy;
        public uint FlagsBefore;
        public uint FlagsAfter;
        public uint[] Sets;
    }

    public class Journal {
        public List<Change> Changes = new List<Change>();
        public Guid PowerBefore;
        public List<SavedOption> Options=new List<SavedOption>();
        public bool NvidiaWasOn,BarWasRunning;
        public List<RestartEntry> Restart = new List<RestartEntry>();
    }

    internal static class Quality {
        [StructLayout(LayoutKind.Sequential)] struct State {public uint Version,Control,Flags;}
        [DllImport("kernel32.dll")] static extern bool GetProcessInformation(IntPtr process,int cls,ref State data,int size);
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr process,int cls,ref State data,int size);
        // Only change EXECUTION_SPEED. All unrelated flags, including timer policy, are preserved.
        const int Throttling=4;
        static State Read(Process p) {
            var s=new State{Version=1};
            if(!GetProcessInformation(p.Handle,Throttling,ref s,12))throw new InvalidOperationException();
            return s;
        }
        static uint Mode(State s){return (s.Control&1) | ((s.Flags&1)<<1);}
        internal static uint Mode(Process p){return Mode(Read(p));}
        internal static bool Set(Process p,uint from,uint to) {
            var s=Read(p);
            if(Mode(s)!=from)return false;
            s.Control=(s.Control & ~1u) | (to&1);
            s.Flags=(s.Flags & ~1u) | ((to>>1)&1);
            return SetProcessInformation(p.Handle,Throttling,ref s,12) && Mode(p)==to;
        }
    }

    internal static class Power {
        internal static readonly Guid High = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        internal static readonly Guid Balanced = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
#if TEST
        static string TestPath {get{return Path.Combine(Session.Folder,"power.test");}}
        public static Guid Current(){return File.Exists(TestPath)?new Guid(File.ReadAllText(TestPath)):Balanced;}
        public static bool Set(Guid id){Directory.CreateDirectory(Session.Folder);File.WriteAllText(TestPath,id.ToString());return true;}
        public static bool Plugged { get{return true;} }
#else
        public static Guid Current() {
            IntPtr p;
            if (PowerGetActiveScheme(IntPtr.Zero,out p)!=0) return Guid.Empty;
            try { return (Guid)Marshal.PtrToStructure(p,typeof(Guid)); }
            finally { LocalFree(p); }
        }
        public static bool Set(Guid id) {
            return PowerSetActiveScheme(IntPtr.Zero,ref id)==0 && Current()==id;
        }
        public static bool Plugged {
            get { return System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus ==
                  System.Windows.Forms.PowerLineStatus.Online; }
        }
#endif
    }

    internal static partial class Session {
#if TEST
        internal static readonly string Folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-state");
#else
        internal static readonly string Folder = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),"PulseGame");
#endif
        internal static readonly string FileName = Path.Combine(Folder,"recovery.xml");
        internal static readonly string[] Background = {
#if TEST
            "PulseFixtureBackground"
#else
            "chrome","msedge","firefox","opera","brave","vivaldi","browser","ChatGPT",
            "OneDrive","Dropbox","ms-teams","Teams","GoogleDriveFS","YandexDisk","Telegram","Slack"
#endif
        };
        internal static bool Allowed(string name) {
            return Background.Contains(name,StringComparer.OrdinalIgnoreCase);
        }
        internal static long Birth(Process p) { return p.StartTime.ToUniversalTime().Ticks; }
        internal static string Key(Process p) { return p.Id + ":" + Birth(p); }

        internal static void Save(Journal state) {
            Directory.CreateDirectory(Folder);
            string tmp=FileName+".new";
            using (var f=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)) {
                new XmlSerializer(typeof(Journal)).Serialize(f,state);
                f.Flush(true);
            }
            if (File.Exists(FileName)) File.Replace(tmp,FileName,null);
            else File.Move(tmp,FileName);
        }
        internal static void Log(string message) {
            try {
                Directory.CreateDirectory(Folder);
                string path=Path.Combine(Folder,"sessions.log");
                if (File.Exists(path) && new FileInfo(path).Length>262144)
                    File.WriteAllText(path,"");
                File.AppendAllText(path,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"  "+message+Environment.NewLine);
            } catch {}
        }
        // Hold the original process object while validating its identity, including PID reuse.
        static Process Open(string key) {
            var fields=key.Split(':');
            Process proc=Process.GetProcessById(int.Parse(fields[0]));
            try {
                if (Birth(proc)!=long.Parse(fields[1]) || proc.HasExited)
                    throw new InvalidOperationException("Процесс уже завершён");
                return proc;
            } catch { proc.Dispose(); throw; }
        }
        static bool Undo(Change c) {
            Process p;
            try { p=Process.GetProcessById(c.Id); }
            catch (ArgumentException) { return true; }
            using(p) {
                try {
                    if (Birth(p)!=c.Birth || p.HasExited) return true;
                    if(c.Sets!=null&&c.Sets.Length>0)return HybridCpu.Undo(p,c.Sets);
                    if(c.Energy) {
                        if(Quality.Mode(p)!=c.FlagsAfter)return true;
                        return Quality.Set(p,c.FlagsAfter,c.FlagsBefore);
                    }
                    // Do not overwrite a later manual priority change.
                    if (p.PriorityClass!=c.After) return true;
                    p.PriorityClass=c.Before;
                    p.Refresh();
                    return p.HasExited || p.PriorityClass==c.Before;
                } catch {
                    try { return p.HasExited; } catch {return false;}
                }
            }
        }
        internal static bool Restore() {
            if (!File.Exists(FileName)) return true;
            try {
                Journal j;
                using(var f=File.OpenRead(FileName)) j=(Journal)new XmlSerializer(typeof(Journal)).Deserialize(f);
                if (j.PowerBefore!=Guid.Empty) {
                    var current=Power.Current();
                    if (current!=Guid.Empty && (current!=Power.High || Power.Set(j.PowerBefore)))
                        j.PowerBefore=Guid.Empty;
                }
                j.Changes.RemoveAll(c=>Undo(c));
                bool componentRecovery=Components.Restore(j);
                if(j.Restart.Count!=0)Save(j);
                foreach(var entry in j.Restart.ToArray()){
                    if(!Maximum.Reopen(entry)){
                        Thread.Sleep(350);
                        if(!Maximum.Reopen(entry)) Maximum.RecordFailure(entry);
                    }
                    j.Restart.Remove(entry);
                    Save(j);
                }
                if (componentRecovery && j.Changes.Count==0 && j.PowerBefore==Guid.Empty && j.Restart.Count==0) {
                    File.Delete(FileName);
                    Log("Восстановление завершено."); return true;
                }
                Save(j);
                Log("Остались изменения для повторного восстановления.");
            } catch(Exception e) { Log("Восстановление: "+e.Message); }
            return false;
        }
        static Change Plan(Process p,bool game) {
            var current=p.PriorityClass;
            if(game) {
                if(current!=ProcessPriorityClass.Normal && current!=ProcessPriorityClass.BelowNormal &&
                    current!=ProcessPriorityClass.Idle) return null;
            } else if(current!=ProcessPriorityClass.Normal) return null;
            return new Change{Id=p.Id, Birth=Birth(p),Before=current,
                After=game ? ProcessPriorityClass.AboveNormal : ProcessPriorityClass.BelowNormal};
        }
        static void PlanEnergy(Journal j, Process p, bool game) {
            try {
                uint original=Quality.Mode(p);
                // Only override automatic policy. Leave explicit application choices alone.
                if(original!=0)return;
                j.Changes.Add(new Change{Id=p.Id,Birth=Birth(p),Energy=true,FlagsBefore=original,
                    FlagsAfter=game?1u:3u,Before=ProcessPriorityClass.Normal,After=ProcessPriorityClass.Normal});
            }catch{}
        }
        static bool Apply(Change c) {
            using(Process p=Open(c.Id+":"+c.Birth)) {
                if(c.Sets!=null&&c.Sets.Length>0)return HybridCpu.Assign(p,c.Sets);
                if(c.Energy)return Quality.Set(p,c.FlagsBefore,c.FlagsAfter);
                if(p.PriorityClass!=c.Before) return false;
                p.PriorityClass=c.After;
                p.Refresh();
                return p.PriorityClass==c.After;
            }
        }
        // args: --guard, parent, game, stop-event, flags, selected process identities
        static int Run(string[] args) {
            using(var parent=Open(args[1]))
            using(var stop=EventWaitHandle.OpenExisting(args[3])) {
                string ready=Path.Combine(Folder,args[3]+".txt");
                var j=new Journal();
                Process game=args[2]=="launch"?null:Open(args[2]);
                try{
                    if(game!=null && (game.SessionId!=parent.SessionId || game.Id==parent.Id))return 4;
                    Func<bool> cancel=()=>stop.WaitOne(0)||parent.HasExited||(game!=null&&game.HasExited);
                    if(cancel())return 0;
                    if(args[4]=="T"&&game!=null)return RunTrial(game,ready,cancel);
                    bool watchBar;
                    string features=Components.Start(j,args[4],cancel,out watchBar);
                    if(cancel())return game!=null&&game.HasExited?1:0;
                    if(game==null){
                        Directory.CreateDirectory(Folder);
                        File.WriteAllText(ready+".launch","ready");
                        var wait=Stopwatch.StartNew();
                        while(!File.Exists(ready+".game")){
                            if(cancel())return 0;
                            if(wait.ElapsedMilliseconds>120000)return 4;
                            Thread.Sleep(100);
                        }
                        game=Open(File.ReadAllText(ready+".game"));
                        if(game.SessionId!=parent.SessionId||game.Id==parent.Id)return 4;
                    }
                    return MonitorGame(args,parent,game,stop,j,watchBar,features);
                } finally {
                    if(game!=null)game.Dispose();
                    foreach(var suffix in new[]{".launch",".game",".game.tmp"})try{File.Delete(ready+suffix);}catch{}
                }
            }
        }
        static int MonitorGame(string[] args,Process parent,Process game,EventWaitHandle stop,Journal j,bool watchBar,string features){
                string gameResult="off",powerResult="off";
                int skipped=0,backgroundCount=0,ecoCount=0; bool highQos=false;
                bool fast=args[4].Contains("J")&&args[4].Contains("G");
                bool smart=args[4].Contains("S")&&args[4].Contains("B")&&!args[4].Contains("M");
                bool small=args[4].Contains("L")&&args[4].Contains("B")&&!args[4].Contains("M");
                var topology=fast||small?HybridCpu.Detect():null;
                string ready=Path.Combine(Folder,args[3]+".txt");
                var watch=smart?new SmartWatch(game,j,ready,small&&topology!=null?topology.Small:null):null;
                int dedicated=0;bool gameFast=false;
                if(fast&&!HybridCpu.Plan(j,game,topology==null?null:topology.Fast))skipped++;
                if(args[4].Contains("G")) {
                    try {
                        var change=Plan(game,true);
                        if(change!=null) j.Changes.Add(change);
                        else gameResult="already";
                        PlanEnergy(j,game,true);
                    } catch {gameResult="denied"; skipped++;}
                }
                if(!smart&&!args[4].Contains("M"))foreach(string key in args.Skip(5).Distinct()) {
                    try {
                        using(var p=Open(key)) {
                            if(p.SessionId!=game.SessionId || !Allowed(p.ProcessName) ||
                                String.Equals(p.ProcessName,game.ProcessName,StringComparison.OrdinalIgnoreCase)) continue;
                            if(small&&!HybridCpu.Plan(j,p,topology==null?null:topology.Small))skipped++;
                            var change=Plan(p,false);
                            if(change!=null) { j.Changes.Add(change); PlanEnergy(j,p,false); }
                        }
                    } catch { skipped++; }
                }
                if(args[4].Contains("P")) {
                    var plan=Power.Current();
                    if(plan==Guid.Empty) {powerResult="denied"; skipped++;}
                    else if(plan!=Power.Balanced) powerResult="keep";
                    else if(!Power.Plugged) powerResult="battery";
                    else j.PowerBefore=plan;
                }
                if(stop.WaitOne(0)||game.HasExited||parent.HasExited) return 0;
                // Commit intent before touching Windows, even if the worker is interrupted.
                Save(j);
                foreach(var c in j.Changes.ToArray()) {
                    if(stop.WaitOne(0)||game.HasExited||parent.HasExited) return 0;
                    bool changed=false;
                    try {changed=Apply(c);} catch(Exception e){Log("PID "+c.Id+" — "+e.Message);}
                    if(c.Sets!=null&&c.Sets.Length>0){
                        if(c.Id==game.Id)gameFast=changed;
                        else if(changed)dedicated++;
                    }else if(c.Energy) {
                        if(changed && c.Id==game.Id)highQos=true;
                        else if(changed)ecoCount++;
                    }
                    else if(c.Id==game.Id) gameResult=changed?"raised":"denied";
                    else if(changed) backgroundCount++;
                    if(!changed) skipped++;
                }
                if(j.PowerBefore!=Guid.Empty) {
                    if(Power.Current()==j.PowerBefore && Power.Plugged && Power.Set(Power.High)) powerResult="high";
                    else {powerResult="denied";skipped++;}
                }
                int closed=0,missed=0;
                long before=Hardware.AvailableMiB();
                if(args[4].Contains("M") && args.Length>5) {
                    var trayKeys=new HashSet<string>(args.Skip(5).Where(k=>k.StartsWith("t")).Select(k=>k.Substring(1)));
                    var keys=new HashSet<string>(args.Skip(5).Where(k=>!k.StartsWith("t")).Concat(trayKeys));
                    closed=Maximum.Close(j,game,keys,trayKeys,args[4].Contains("F"),
                        ()=>stop.WaitOne(0)||game.HasExited||parent.HasExited,out missed);
                }
                long after=Hardware.AvailableMiB();
                if(fast)features=(gameFast?"Игра на P-ядрах":"P-ядра пропущены")+(features.Length>0?"  ·  "+features:"");
                if(smart)features+=(features.Length>0?"  ·  ":"")+"Умный фон";
                else if(small)features+=(features.Length>0?"  ·  ":"")+"На E-ядрах — "+dedicated;
                string result=gameResult+"|"+backgroundCount+"|"+powerResult+"|"+skipped+"|"+ecoCount+"|"+(highQos?"1":"0")+"|"+closed+"|"+missed+"|"+before+"|"+after+"|"+features;
                Log("PID "+game.Id+"   "+result);
                File.WriteAllText(ready+".tmp",result);
                File.Move(ready+".tmp",ready);
                try {
                    if(args[4].Contains("H"))try {
                        Reports.Begin(new SessionReport{
                            Game=game.ProcessName+".exe",Mode=smart?"Умный фон":args[4].Contains("M")?"Максимальный":"Стандартный",
                            Features=features,Closed=closed,Missed=missed,Reduced=backgroundCount,Skipped=skipped,
                            Priority=gameResult=="raised",HighQoS=highQos,Power=powerResult=="high"
                        });
                    }catch(Exception e){Log("Подготовка отчёта — "+e.Message);}
                    int cycles=0;
                    Func<bool> cancel=()=>stop.WaitOne(0)||game.HasExited||parent.HasExited;
                    while(!stop.WaitOne(400) && !game.HasExited && !parent.HasExited) {
                        cycles++;
                        if(watch!=null)watch.Tick(cancel);
                        if(watchBar&&cycles%4==0)Components.CloseBar(j,false);
                        if(cycles%10==0)Reports.Sample();
                        if(j.PowerBefore!=Guid.Empty && !Power.Plugged && Power.Current()==Power.High)
                            if(Power.Set(j.PowerBefore)){j.PowerBefore=Guid.Empty;Save(j);}
                    }
                } finally {
                    if(watch!=null)watch.Close();
                    try{Reports.End(game.HasExited);}catch{}
                    if(smart)foreach(var ext in new[]{".rules",".live"})try{File.Delete(ready+ext);}catch{}
                    try {File.Delete(ready);}catch{}
                }
                return game.HasExited ? 1 : 0;
        }
        static bool RestoreWithRetry() {
            if(Restore())return true;
            Thread.Sleep(250);
            return Restore();
        }
        public static int Worker(string[] args) {
            using (var gate=new Mutex(false,@"Local\PulseGame.Guard.1")) {
                try {if(!gate.WaitOne(5000))return 5;}catch(AbandonedMutexException){}
                int result=0;
                try {
                    if(!RestoreWithRetry()) return 3;
                    if(args[0]=="--recover") return 0;
                    if(args.Length<5||!System.Text.RegularExpressions.Regex.IsMatch(args[3],"^PulseStop[0-9a-f]{32}$"))return 4;
                    try {result=Run(args);}
                    catch(Exception e){Log("Запуск: "+e.Message);result=4;}
                    finally {
                        var marker=Path.Combine(Folder,args[3]+".restore");
                        try{File.WriteAllText(marker,"restore");}catch{}
                        if(!RestoreWithRetry())result=3;
                        Reports.Finish(result!=3,File.Exists(Maximum.SkippedPath));
                        try{File.Delete(marker);}catch{}
                    }
                    return result;
                } finally {gate.ReleaseMutex();}
            }
        }
    }
}











