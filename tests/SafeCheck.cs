using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace Pulse {
    // Pure calculations only. No UI, hardware access, process management or fixtures.
    internal static class SafeCheck {
        static int passed;
        static void Expect(bool ok,string name){
            if(!ok)throw new InvalidDataException(name);
            Console.WriteLine("OK "+name);passed++;
        }
        static void Run(){
            var csv=new StringBuilder("Application,ProcessID,SwapChainAddress,MsBetweenPresents,QPCTime,msGPUActive\n");
            long origin=Stopwatch.Frequency*100L;
            int ms=0;
            for(int i=0;i<1000;i++){
                int dt=i==200?80:i==205?60:i==750?120:10;
                ms+=dt;
                csv.AppendLine("game.exe,8,primary,"+dt+","+(origin+ms*Stopwatch.Frequency/1000)+","+(i==750?110:6));
                csv.AppendLine("game.exe,9,primary,1,1,1");
                if(i%2==0)csv.AppendLine("game.exe,8,other,1,1,1");
            }
            var frames=Frames.Parse(new StringReader(csv.ToString()),"game.exe",8);
            Expect(frames.Count==1000&&frames.Over50==3,"process and primary swap chain");
            Expect(Math.Abs(frames.Average-1000000.0/ms)<0.001&&frames.Median==100,"FPS and median");
            Expect(frames.P99==10&&Math.Abs(frames.Low-10000.0/330)<0.001,"P99 and slowest one percent");
            var points=new List<LoadPoint>();
            for(int i=0;i<11;i++)points.Add(new LoadPoint{
                Start=origin+i*Stopwatch.Frequency,Time=origin+(i+1)*Stopwatch.Frequency,
                Hot=92,Gpu=60,Other=i==7?30:4,Pages=i==7?900:4,Thermal=i==7?1:0});
            var report=DropReport.Analyze(frames,points);
            Expect(report.Groups==2&&report.Slow==3&&report.Worst[1].Count==2,"group adjacent stalls");
            Expect(report.Matched==2&&report.Worst[0].Sensor==points[7],"QPC event alignment");
            Expect(report.Worst[0].Ms==120&&report.Worst[0].GpuMs==110&&report.ThermalSamples==1,"frame and thermal observations");
            Expect(report.TypicalPages==4&&report.TypicalOther==4,"memory and CPU baselines");
            frames.Source="CSV";
            Expect(DropReport.Analyze(frames,points).Matched==0,"import excludes local readings");
            var gate=new LoadGate();
            Expect(!gate.Decide(40,false)&&gate.Decide(35,false),"sustained load threshold");
            Expect(gate.Decide(0,true)&&gate.Decide(0,true)&&!gate.Decide(0,true),"release threshold");
            Expect(Trial.Evaluate(new Frames(),new string[6]).Winner==null,"no automatic choice without timestamps");
            bool rejected=false;
            try{Frames.Parse(new StringReader("bad,data\n1,2"),"game.exe",8);}catch(InvalidDataException){rejected=true;}
            Expect(rejected,"malformed CSV rejected");
        }
        public static int Main(){
            try{Run();Console.WriteLine("Passed "+passed+" isolated checks.");return 0;}
            catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
        }
    }
}
