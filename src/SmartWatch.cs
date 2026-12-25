using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Pulse {
 internal sealed class SmartPolicy {
    internal readonly HashSet<string> Names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    internal readonly HashSet<string> Paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    internal readonly HashSet<string> Exclude=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    internal static readonly string[] Browsers={"chrome","msedge","firefox","opera","brave","vivaldi","browser"};
    internal static SmartPolicy Read(IEnumerable<string> lines){
        var policy=new SmartPolicy();
        foreach(string row in lines){
            if(row.Length<2)continue;
            string value=row.Substring(1);
            if(row[0]=='='&&Browsers.Contains(value,StringComparer.OrdinalIgnoreCase))policy.Names.Add(value);
            if(row[0]=='+')policy.Paths.Add(value);
            if(row[0]=='-')policy.Exclude.Add(value);
        }
        return policy;
    }
    internal bool Allows(DesktopApp app){
        return !app.Locked&&!app.AutoKeep&&!app.Extra&&!Exclude.Contains(app.Key)
            &&(Names.Contains(app.Name)||Paths.Contains(app.Key));
    }
 }
 internal sealed class LoadGate {
    int hot,cold;
    // 100% here means one fully occupied logical processor, regardless of CPU topology.
    internal bool Decide(double corePercent,bool applied){
        hot=corePercent>=20?hot+1:0;
        cold=corePercent<6?cold+1:0;
        return applied?cold<3:hot>=2;
    }
 }
 internal static partial class Session {
    sealed class SmartWatch {
        sealed class Target {
            internal string Key,Name;
            internal Process Handle;
            internal Process GetProcess(){
                if(Handle==null)Handle=Open(Key);
                Handle.Refresh();
                if(Handle.HasExited||Session.Key(Handle)!=Key)throw new InvalidOperationException();
                return Handle;
            }
            internal long Cpu=-1,At;
            internal bool Blocked;
            internal readonly LoadGate Gate=new LoadGate();
            internal readonly List<Change> Owned=new List<Change>();
            internal bool Active{get{return Owned.Count>0;}}
            internal bool Sample(Process process){
                long cpu=process.TotalProcessorTime.Ticks,now=Stopwatch.GetTimestamp();
                double seconds=(now-At)/(double)Stopwatch.Frequency;
                double load=Cpu<0||cpu<Cpu||seconds<=0?-1:100.0*(cpu-Cpu)/TimeSpan.TicksPerSecond/seconds;
                Cpu=cpu;At=now;
                return load<0?Active:Gate.Decide(load,Active);
            }
        }
        readonly Process game;
        readonly string file,gamePath;
        readonly Journal journal;
        readonly SmartPolicy policy;
        readonly uint[] small;
        readonly HashSet<string> names,touched=new HashSet<string>(),blocked=new HashSet<string>();
        readonly Dictionary<string,Target> targets=new Dictionary<string,Target>();
        readonly HashSet<string> affected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int peak,maxEfficient,cycle;
        string last;
        bool dirty;
        internal SmartWatch(Process game,Journal journal,string ready,uint[] small){
            this.game=game;this.journal=journal;this.small=small;
            file=ready;gamePath=game.MainModule.FileName;
            policy=SmartPolicy.Read(File.ReadAllLines(ready+".rules"));
            names=new HashSet<string>(policy.Names,StringComparer.OrdinalIgnoreCase);
            foreach(string path in policy.Paths)names.Add(Path.GetFileNameWithoutExtension(path));
            names.Remove(game.ProcessName);
        }
        bool Focused(){
#if TEST
            return !File.Exists(file+".paused");
#else
            return GameProbe.Focused(game.Id);
#endif
        }
        void Release(Target t){
            foreach(var change in t.Owned.ToArray()){
                if(!Undo(change)){t.Blocked=true;continue;}
                t.Owned.Remove(change);journal.Changes.Remove(change);dirty=true;
            }
            t.Cpu=-1;
            if(t.Blocked)blocked.Add(t.Key);
        }
        void ApplyLimit(Target t,Process p){
            if(!Focused()||p.PriorityClass!=ProcessPriorityClass.Normal||Quality.Mode(p)!=0||!HybridCpu.Free(p))return;
            var plan=new Journal();
            var priority=Plan(p,false);
            if(priority==null)return;
            plan.Changes.Add(priority);
            PlanEnergy(plan,p,false);
            if(small!=null)HybridCpu.Plan(plan,p,small);
            journal.Changes.AddRange(plan.Changes);
            Save(journal);
            dirty=false;
            t.Owned.AddRange(plan.Changes);
            foreach(var c in plan.Changes){
                if(!Focused()||!Apply(c)){t.Blocked=true;Release(t);return;}
            }
            touched.Add(t.Key);
            affected.Add(t.Name+".exe");
        }
        static bool Intact(Target t,Process p){
            foreach(var c in t.Owned){
                if(c.Sets!=null){if(!new HashSet<uint>(HybridCpu.Current(p)).SetEquals(c.Sets))return false;}
                else if(c.Energy){if(Quality.Mode(p)!=c.FlagsAfter)return false;}
                else if(p.PriorityClass!=c.After)return false;
            }
            return true;
        }
        void Forget(Target t){
            if(t.Active)return;
            targets.Remove(t.Key);
            if(t.Handle!=null)t.Handle.Dispose();
        }
        internal void Close(){
            foreach(var t in targets.Values)if(t.Handle!=null)t.Handle.Dispose();
            targets.Clear();
        }
        void Discover(){
            if(names.Count==0)return;
            var current=new HashSet<string>();
            foreach(var app in Maximum.Inspect(game.Id,gamePath,null,names).Apps.Where(policy.Allows)){
                foreach(string key in app.Keys){
                    if(blocked.Contains(key))continue;
                    current.Add(key);
                    if(!targets.ContainsKey(key))targets[key]=new Target{Key=key,Name=app.Name};
                }
            }
            foreach(var t in targets.Values.Where(x=>!current.Contains(x.Key)).ToArray()){
                Release(t);Forget(t);
            }
        }
        void Publish(bool playing){
            var active=targets.Values.Where(x=>x.Active).ToArray();
            int efficient=active.Count(x=>x.Owned.Any(c=>c.Sets!=null));
            peak=Math.Max(peak,active.Length);maxEfficient=Math.Max(maxEfficient,efficient);
            Reports.SmartTotals(touched.Count,peak,maxEfficient);
            string status=!playing&&active.Length==0?
                (affected.Count==0?"Пауза   ·   Пока ограничений не было":"Пауза   ·   За сеанс ограничено процессов — "+touched.Count+"   ·   Пик — "+peak):
                "Под наблюдением — "+targets.Count+"   ·   Ограничено — "+active.Length+
                (small==null?"":"   ·   E-ядра — "+efficient);
            if(affected.Count>0)status+=Environment.NewLine+"За сеанс — "+String.Join(", ",affected.OrderBy(x=>x));
            if(status==last)return;
            try{Storage.Settings(file+".live",new[]{status});last=status;}catch(IOException){}
        }
        internal void Tick(Func<bool> cancel){
            bool playing=Focused();
            if(playing){
#if TEST
                const int interval=1;
#else
                const int interval=8;
#endif
                if(cycle++%interval!=0)return;
                if((cycle-1)%(4*interval)==0)Discover();
                foreach(var t in targets.Values.ToArray()){
                    if(cancel())return;
                    if(!Focused()){playing=false;break;}
                    try{
                        var p=t.GetProcess();
                        if(t.Blocked||!Intact(t,p)){t.Blocked=true;Release(t);Forget(t);continue;}
                        bool limit=t.Sample(p);
                        if(!limit&&t.Active)Release(t);
                        else if(limit&&!t.Active)ApplyLimit(t,p);
                    }catch(IOException){throw;}
                    catch{
                        t.Blocked=true;Release(t);
                        Forget(t);
                    }
                }
            }
            if(!playing){
                cycle=0;
                foreach(var t in targets.Values.ToArray()){
                    Release(t);
                    Forget(t);
                }
            }
            if(dirty){Save(journal);dirty=false;}
            Publish(playing);
        }
    }
 }
}
