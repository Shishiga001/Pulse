using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Pulse {
 internal sealed class SmartRow {
    internal DesktopApp App;
    internal sealed class ProcessLoad {
        internal ProcessRow Member;
        internal double Cpu=-1,Gpu=-1,Io=-1;
    }
    internal readonly List<ProcessLoad> Details=new List<ProcessLoad>();
    internal double Cpu=-1,Gpu=-1,Io=-1,PeakCore=-1;
    internal double Weight {
        get{return Math.Max(Math.Max(PeakCore/20,Gpu/10),Math.Max(Io/10,Math.Max(App.Memory/2147483648.0,App.Video/536870912.0)));}
    }
    internal string Hint {
        get{
            if(App.Locked)return App.LockReason;
            if(App.AutoKeep||App.Extra)return App.Note??"Защищено";
            if(PeakCore>=20)return "Высокая нагрузка на CPU";
            if(Gpu>=10)return "Занимает GPU";
            if(Io>=10)return "Активный ввод-вывод";
            if(App.Video>=536870912)return "Занимает видеопамять";
            if(App.Memory>=2147483648L)return "Занимает ОЗУ";
            return Cpu<0?"Нет данных CPU":"Низкая нагрузка";
        }
    }
 }
 internal sealed class SmartScan {
    [StructLayout(LayoutKind.Sequential)]struct IoCounters{
        internal ulong Reads,Writes,Other,ReadBytes,WrittenBytes,OtherBytes;
    }
    [DllImport("kernel32.dll")]static extern bool GetProcessIoCounters(IntPtr process,out IoCounters io);
    sealed class Sample {
        internal long Cpu,Time,Bytes;
        internal static Sample Take(string key){
            try{
                using(var p=Process.GetProcessById(int.Parse(key.Split(':')[0]))){
                    if(Session.Key(p)!=key||p.HasExited)return null;
                    IoCounters io;
                    return new Sample{Time=Stopwatch.GetTimestamp(),Cpu=p.TotalProcessorTime.Ticks,
                        Bytes=GetProcessIoCounters(p.Handle,out io)?(long)(io.ReadBytes+io.WrittenBytes):-1};
                }
            }catch{return null;}
        }
    }
    sealed class Counters {
        internal long Disk=-1,DiskTime;
        internal readonly Dictionary<string,long> Engines=new Dictionary<string,long>();
        internal long GpuTime;
        static void Query(string statement,Action<ManagementObject> add){
            try{
                var options=new EnumerationOptions{ReturnImmediately=true,Rewindable=false,Timeout=TimeSpan.FromSeconds(2)};
                using(var search=new ManagementObjectSearcher(@"root\CIMV2",statement,options))
                using(var rows=search.Get())foreach(ManagementObject row in rows)using(row)add(row);
            }catch{}
        }
        internal Counters(){
            Query("SELECT DiskBytesPersec,Timestamp_Sys100NS FROM Win32_PerfRawData_PerfDisk_PhysicalDisk WHERE Name='_Total'",r=>{
                if(r["DiskBytesPersec"]==null)return;
                Disk=Convert.ToInt64(r["DiskBytesPersec"]);DiskTime=Convert.ToInt64(r["Timestamp_Sys100NS"]);
            });
            Query("SELECT Name,RunningTime,Timestamp_Sys100NS FROM Win32_PerfRawData_GPUPerformanceCounters_GPUEngine",r=>{
                if(r["RunningTime"]==null)return;
                GpuTime=Convert.ToInt64(r["Timestamp_Sys100NS"]);
                Engines[Convert.ToString(r["Name"])]=Convert.ToInt64(r["RunningTime"]);
            });
        }
    }
    internal static Dictionary<int,Dictionary<string,double>> Engines(Dictionary<string,long> first,Dictionary<string,long> last,long elapsed){
        var result=new Dictionary<int,Dictionary<string,double>>();
        if(elapsed<=0)return result;
        foreach(var pair in last){
            long before;
            string name=pair.Key;
            int pid,end=name.IndexOf("_luid_",StringComparison.Ordinal);
            if(end<=4||!name.StartsWith("pid_")||!int.TryParse(name.Substring(4,end-4),out pid)||
                !first.TryGetValue(name,out before)||before>pair.Value)continue;
            if(!result.ContainsKey(pid))result[pid]=new Dictionary<string,double>();
            result[pid][name.Substring(end)]=100.0*(pair.Value-before)/elapsed;
        }
        return result;
    }
    internal readonly List<SmartRow> Rows=new List<SmartRow>();
    internal double Disk=-1;
    internal static SmartScan Measure(int game,string path){
        var result=new SmartScan();
        var inventory=Maximum.Inspect(game,path);
        var apps=inventory.Apps.Where(a=>!a.Locked||a.Members.Any(m=>m.Visible))
            .Where(a=>!String.Equals(a.Key,path,StringComparison.OrdinalIgnoreCase)&&a.LockReason!="Сам Pulse").ToList();
        var video=VideoCounters.Begin();
        var first=apps.SelectMany(x=>x.Keys).ToDictionary(k=>k,Sample.Take);
        var a1=new Counters();
        Thread.Sleep(1250);
        var a2=new Counters();
        if(a1.Disk>=0&&a2.Disk>=a1.Disk&&a2.DiskTime>a1.DiskTime)
            result.Disk=(a2.Disk-a1.Disk)*10000000.0/(a2.DiskTime-a1.DiskTime)/1048576;
        var gpu=Engines(a1.Engines,a2.Engines,a2.GpuTime-a1.GpuTime);
        if(video.Wait(1200))VideoCounters.Assign(inventory,video.Result);
        foreach(var app in apps){
            var row=new SmartRow{App=app};
            var sums=new Dictionary<string,double>();
            for(int i=0;i<app.Keys.Count;i++){
                string key=app.Keys[i];
                var part=new SmartRow.ProcessLoad{Member=app.Members[i]};
                row.Details.Add(part);
                var prev=first[key];var now=Sample.Take(key);
                if(prev==null||now==null||now.Time<=prev.Time||now.Cpu<prev.Cpu)continue;
                double seconds=(now.Time-prev.Time)/(double)Stopwatch.Frequency;
                double cores=100.0*(now.Cpu-prev.Cpu)/TimeSpan.TicksPerSecond/seconds;
                part.Cpu=Math.Min(100,cores/Environment.ProcessorCount);
                row.Cpu=Math.Min(100,Math.Max(0,row.Cpu)+part.Cpu);
                row.PeakCore=Math.Max(cores,row.PeakCore);
                if(prev.Bytes>=0&&now.Bytes>=prev.Bytes){
                    part.Io=(now.Bytes-prev.Bytes)/1048576.0/seconds;
                    row.Io=Math.Max(0,row.Io)+part.Io;
                }
                Dictionary<string,double> engines;
                if(!gpu.TryGetValue(part.Member.Id,out engines))continue;
                part.Gpu=Math.Min(100,engines.Values.Max());
                foreach(var engine in engines){
                    double total;sums.TryGetValue(engine.Key,out total);
                    sums[engine.Key]=total+engine.Value;
                }
            }
            if(sums.Count>0)row.Gpu=Math.Min(100,sums.Values.Max());
            result.Rows.Add(row);
        }
        return result;
    }
 }
}
