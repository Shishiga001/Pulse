using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Threading.Tasks;

namespace Pulse {
    internal static class VideoCounters {
        // DedicatedUsage is per PID and per adapter. Shared surfaces can occur in multiple PIDs.
        internal static Task<Dictionary<int,long>> Begin(){
            return Task.Run<Dictionary<int,long>>(delegate {
                for(int attempt=0;attempt<2;attempt++)try{
                    if(attempt>0)System.Threading.Thread.Sleep(300);
                    var samples=new Dictionary<int,long>();
                    var options=new EnumerationOptions{ReturnImmediately=true,Rewindable=false,Timeout=TimeSpan.FromSeconds(2)};
                    using(var search=new ManagementObjectSearcher(@"root\CIMV2","SELECT Name,DedicatedUsage FROM Win32_PerfRawData_GPUPerformanceCounters_GPUProcessMemory",options))
                    using(var rows=search.Get()){
                        foreach(ManagementObject row in rows)using(row){
                            string[] id=Convert.ToString(row["Name"]).Split('_');
                            int pid;
                            if(id.Length<2||id[0]!="pid"||!Int32.TryParse(id[1],out pid)||row["DedicatedUsage"]==null)continue;
                            long current;samples.TryGetValue(pid,out current);
                            samples[pid]=current+Convert.ToInt64(row["DedicatedUsage"]);
                        }
                    }
                    if(samples.Count>0)return samples;
                }catch{}
                return null;
            });
        }
        internal static void Assign(Inventory inventory,Dictionary<int,long> data){
            if(data==null||data.Count==0)return;
            foreach(var a in inventory.Apps){
                if(a.Members.Count==0)continue;
                long sum=0;
                foreach(var m in a.Members){
                    long usage;
                    if(data.TryGetValue(m.Id,out usage)){m.Video=usage;sum+=usage;}
                }
                if(a.Members.Any(m=>m.Video>=0))a.Video=sum;
            }
        }
    }
}
