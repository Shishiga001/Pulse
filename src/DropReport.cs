using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;

namespace Pulse {
 internal sealed class DropEvent {
    internal double At,Ms,GpuMs=-1;
    internal int Count;
    internal long Qpc;
    internal LoadPoint Sensor;
    internal string Title,Advice;
    internal void Explain(int pages,int other,int gpu,double typicalGpuMs){
        var s=Sensor;
        var signals=new List<string>();
        var tips=new List<string>();
        bool gpuPeak=typicalGpuMs>0&&GpuMs>=typicalGpuMs*2&&GpuMs>=Ms*.65;
        if(gpuPeak){
            signals.Add("Выросло время работы GPU");
            tips.Add("Сравни ту же сцену при меньшем масштабе рендера.");
        }
        if(s==null){
            Title=gpuPeak?signals[0]:"Нет синхронных показаний";
            Advice=(gpuPeak?tips[0]+" ":"")+"Для сопоставления с датчиками сделай замер А или Б в игре.";
            return;
        }
        if(s.Thermal==1){
            signals.Add("Тепловое ограничение GPU");
            tips.Add("Драйвер сообщил о снижении частоты из-за нагрева. Сравни начало и конец прогретой сцены.");
        }
        if(pages>=0&&s.Pages>=Math.Max(128.0,pages*3.0)){
            bool pressure=s.Free>=0&&s.Free<1500&&s.Ram>=90;
            signals.Add(pressure?"Мало ОЗУ и чтение страниц":"Всплеск чтения страниц");
            tips.Add(pressure?"Освободи ОЗУ и повтори сцену.":"Windows читала страницы с диска. Это могут быть и файлы игры. Повтори сцену после загрузки.");
        }
        if(other>=0&&s.Other>=15&&s.Other-other>=10){
            signals.Add("Скачок CPU вне игры");
            tips.Add("Сравни тот же участок с «Умным фоном».");
        }
        if(s.Gpu>=94&&!gpuPeak){
            signals.Add(gpu>=0&&s.Gpu-gpu>=12?"Скачок GPU":"GPU у предела");
            tips.Add("Проверь, как меняется время кадра при снижении масштаба рендера в этой сцене.");
        }
        if(s.Hot>=85&&s.Gpu>=0&&s.Gpu<89&&!gpuPeak){
            signals.Add("Загружен поток игры");
            tips.Add("У GPU есть запас. Сравни режимы CPU через «Автоподбор FPS».");
        }
        if(s.Vram>=95){
            signals.Add("Мало запаса VRAM");
            tips.Add("Сравни два уровня текстур. Заполнение памяти само по себе не доказывает нехватку.");
        }
        Title=signals.Count==0?"Явного совпадения нет":String.Join("  ·  ",signals);
        Advice=tips.Count==0?"Короткие пики могут пройти между опросами. Повтори тот же участок после прогрева.":String.Join(" ",tips);
    }
 }
 internal sealed class DropReport {
    internal int Groups,Slow,Matched,SampleCount,TypicalPages=-1,TypicalOther=-1,ThermalSamples=-1;
    internal double Normal,Threshold,Seconds,TypicalGpuMs=-1;
    internal Frames First,Last;
    internal readonly double[] Peaks=new double[96];
    internal readonly List<DropEvent> Worst=new List<DropEvent>();
    static int Typical(IEnumerable<int> values){
        var good=values.Where(x=>x>=0).ToArray();
        return good.Length>=8?Diagnosis.Median(good):-1;
    }
    void Add(DropEvent item){
        if(item==null)return;
        Groups++;
        if(Worst.Count==12&&item.Ms<=Worst[11].Ms)return;
        int pos=Worst.FindIndex(x=>item.Ms>x.Ms);
        if(pos<0)Worst.Add(item);else Worst.Insert(pos,item);
        if(Worst.Count>12)Worst.RemoveAt(12);
    }
    internal static DropReport Analyze(Frames frames,IList<LoadPoint> points){
        var stream=frames.Timeline;
        if(stream==null||stream.Count==0||frames.Seconds<=0||double.IsInfinity(frames.Seconds))return null;
        var report=new DropReport{Normal=1000/frames.Median,Seconds=frames.Seconds};
        report.Threshold=Math.Max(20,1.8*report.Normal);
        if(frames.GpuBusy>=0){
            var busy=stream.Where(x=>x.Busy>0&&x.Busy<=x.Ms*3).Select(x=>x.Busy).OrderBy(x=>x).ToArray();
            if(busy.Length>=stream.Count*.65)report.TypicalGpuMs=busy[busy.Length/2];
        }
        double total=frames.Seconds*1000,elapsed=0,previousEnd=0;
        var start=new List<double>();var end=new List<double>();
        DropEvent current=null;
        long hz=Stopwatch.Frequency,previous=0;
        bool sync=points!=null&&points.Count>0&&frames.Source!="CSV";
        foreach(var f in stream){
            if(f.Qpc<=previous||previous>0&&Math.Abs((f.Qpc-previous)*1000.0/hz-f.Ms)>Math.Max(2,f.Ms*.1))sync=false;
            previous=f.Qpc;
            if(frames.Seconds>=30){
                if(elapsed+f.Ms<=total/3)start.Add(f.Ms);
                if(elapsed>=total*2/3)end.Add(f.Ms);
            }
            double mid=elapsed+f.Ms/2;
            int bin=Math.Min(report.Peaks.Length-1,(int)(mid/total*report.Peaks.Length));
            report.Peaks[bin]=Math.Max(report.Peaks[bin],f.Ms);
            if(f.Ms>=report.Threshold){
                report.Slow++;
                if(current==null||elapsed-previousEnd>250){report.Add(current);current=new DropEvent();}
                current.Count++;
                if(f.Ms>current.Ms){
                    current.At=mid/1000;current.Ms=f.Ms;
                    current.GpuMs=f.Busy>0&&f.Busy<=f.Ms*3?f.Busy:-1;
                    current.Qpc=sync?f.Qpc-(long)(f.Ms*hz/2000):0;
                }
                previousEnd=elapsed+f.Ms;
            }
            elapsed+=f.Ms;
        }
        report.Add(current);
        if(start.Count>=100&&end.Count>=100&&start.Sum()>=2000&&end.Sum()>=2000){
            report.First=Frames.Compute(start);report.Last=Frames.Compute(end);
        }
        var samples=sync?points.Where(p=>p.Start>0&&p.Start<p.Time&&p.Time-p.Start<=hz*1.8
            &&p.Time>=stream[0].Qpc&&p.Start<=previous).ToList():new List<LoadPoint>();
        report.SampleCount=samples.Count;
        report.TypicalPages=Typical(samples.Select(x=>x.Pages));
        report.TypicalOther=Typical(samples.Select(x=>x.Other));
        if(samples.Any(x=>x.Thermal>=0))report.ThermalSamples=samples.Count(x=>x.Thermal==1);
        int gpu=Typical(samples.Select(x=>x.Gpu));
        foreach(var item in report.Worst){
            item.Sensor=samples.FirstOrDefault(x=>x.Start<item.Qpc&&item.Qpc<=x.Time);
            if(item.Sensor!=null)report.Matched++;
            item.Explain(report.TypicalPages,report.TypicalOther,gpu,report.TypicalGpuMs);
        }
        return report;
    }
 }
}
