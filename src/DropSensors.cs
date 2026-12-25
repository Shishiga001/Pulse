using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Pulse {
 // Keep the PDH query local to one foreground A/B measurement.
 internal sealed class DropSensors:IDisposable {
    [StructLayout(LayoutKind.Explicit)]struct CounterValue {
        [FieldOffset(0)]internal uint Status;
        [FieldOffset(8)]internal double Value;
    }
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhOpenQueryW(string source,UIntPtr user,out IntPtr query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhAddEnglishCounterW(IntPtr query,string path,UIntPtr user,out IntPtr counter);
    [DllImport("pdh.dll")]static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")]static extern uint PdhGetFormattedCounterValue(IntPtr counter,uint format,IntPtr type,out CounterValue value);
    [DllImport("pdh.dll")]static extern uint PdhCloseQuery(IntPtr query);
    IntPtr query,counter;
    long time,total,idle,game;
    bool primed;
    internal void Pause(){time=0;primed=false;}
    public void Dispose(){
        if(query!=IntPtr.Zero)try{PdhCloseQuery(query);}catch{}
        query=counter=IntPtr.Zero;Pause();
    }
    internal DropSensors(){
        try{
            if(PdhOpenQueryW(null,UIntPtr.Zero,out query)!=0||
                PdhAddEnglishCounterW(query,@"\Memory\Pages Input/sec",UIntPtr.Zero,out counter)!=0)Dispose();
        }catch{Dispose();}
    }
    int Pages(){
        if(counter==IntPtr.Zero)return -1;
        try{
            if(PdhCollectQueryData(query)!=0){primed=false;return -1;}
            if(!primed){primed=true;return -1;}
            CounterValue v;
            if(PdhGetFormattedCounterValue(counter,0x200,IntPtr.Zero,out v)==0&&v.Status<=1&&v.Value>=0&&v.Value<int.MaxValue)
                return (int)Math.Round(v.Value);
        }catch{Dispose();}
        return -1;
    }
    internal void Read(LoadPoint point,Hardware hardware,long gameTicks){
        var r=hardware.Latest;
        point.Thermal=hardware.ThermalState();
        int pages=Pages();
        double seconds=(point.Time-time)/(double)Stopwatch.Frequency;
        if(time!=0&&seconds>=.4&&seconds<=1.8){
            point.Start=time;point.Pages=pages;
            long span=r.SystemTicks-total;
            if(total>0&&span>0&&r.IdleTicks>=idle&&game>=0&&gameTicks>=game){
                long rest=span-(r.IdleTicks-idle)-(gameTicks-game);
                point.Other=(int)Math.Max(0,Math.Min(100,Math.Round(rest*100.0/span)));
            }
        }
        total=r.SystemTicks;idle=r.IdleTicks;time=point.Time;game=gameTicks;
    }
 }
}
