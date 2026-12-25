using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace Pulse {
 internal sealed class HybridCpu {
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetSystemCpuSetInformation([Out]byte[] bytes,uint size,out uint returned,IntPtr process,uint flags);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetProcessDefaultCpuSets(IntPtr process,[Out]uint[] sets,uint count,out uint needed);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetProcessDefaultCpuSets(IntPtr process,uint[] sets,uint count);
    [DllImport("kernel32.dll")]
    static extern bool GetProcessAffinityMask(IntPtr process,out UIntPtr current,out UIntPtr system);
    internal uint[] Fast,Small;
    internal int FastCores,SmallCores;
    internal static HybridCpu Detect(){
        try{
            var bytes=new byte[65536];uint size;
            if(!GetSystemCpuSetInformation(bytes,(uint)bytes.Length,out size,IntPtr.Zero,0))return null;
            var ids=new Dictionary<byte,List<uint>>();
            var cores=new Dictionary<byte,HashSet<byte>>();
            for(int offset=0;offset<size;){
                int n=BitConverter.ToInt32(bytes,offset);
                if(n<8 || offset+n>size)return null;
                if(BitConverter.ToInt32(bytes,offset+4)==0){
                    if(n<24 || BitConverter.ToUInt16(bytes,offset+12)!=0 || (bytes[offset+19]&2)!=0)return null;
                    byte tier=bytes[offset+18];
                    if(!ids.ContainsKey(tier)){ids[tier]=new List<uint>();cores[tier]=new HashSet<byte>();}
                    ids[tier].Add(BitConverter.ToUInt32(bytes,offset+8));cores[tier].Add(bytes[offset+15]);
                }
                offset+=n;
            }
            if(ids.Count!=2)return null;
            byte fast=ids.Keys.Max(),slow=ids.Keys.Min();
            return new HybridCpu{Fast=ids[fast].ToArray(),Small=ids[slow].ToArray(),FastCores=cores[fast].Count,SmallCores=cores[slow].Count};
        }catch{return null;}
    }
    internal static uint[] Current(Process p){
        uint length;var buffer=new uint[64];
        if(!GetProcessDefaultCpuSets(p.Handle,buffer,(uint)buffer.Length,out length))throw new InvalidOperationException("CPU Sets недоступны");
        return buffer.Take((int)length).ToArray();
    }
    internal static bool Free(Process p){
        UIntPtr current,system;
        return GetProcessAffinityMask(p.Handle,out current,out system)&&current==system&&Current(p).Length==0;
    }
    internal static bool Plan(Journal j,Process p,uint[] ids){
        try{
            if(ids==null||ids.Length==0||!Free(p))return false;
            j.Changes.Add(new Change{Id=p.Id,Birth=Session.Birth(p),Sets=ids,
                Before=ProcessPriorityClass.Normal,After=ProcessPriorityClass.Normal});return true;
        }catch{return false;}
    }
    internal static bool Assign(Process p,uint[] ids){
        return Free(p)&&SetProcessDefaultCpuSets(p.Handle,ids,(uint)ids.Length)&&Same(Current(p),ids);
    }
    static bool Same(uint[] a,uint[] b){
        return a.Length==b.Length&&new HashSet<uint>(a).SetEquals(b);
    }
    internal static bool Undo(Process p,uint[] applied){
        if(!Same(Current(p),applied))return true;
        return SetProcessDefaultCpuSets(p.Handle,null,0)&&Current(p).Length==0;
    }
 }
}
