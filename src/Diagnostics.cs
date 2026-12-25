using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Pulse {
 internal sealed class LoadPoint {
    public int Gpu=-1,Hot=-1,Cpu=-1,Vram=-1,Ram=-1,Free=-1;
    public long Time,Start;
    internal int Pages=-1,Other=-1,Temp=-1,Thermal=-1;
    internal static LoadPoint From(Reading r,int hot){
        return new LoadPoint{Time=Stopwatch.GetTimestamp(),Gpu=r.Gpu,Hot=hot,Cpu=r.Cpu,Temp=r.Temp,
            Vram=r.VideoTotal>0&&r.Video>=0?(int)(100L*r.Video/r.VideoTotal):-1,
            Ram=r.RamTotal>0&&r.Ram>=0?(int)(100L*r.Ram/r.RamTotal):-1,
            Free=r.RamTotal>0&&r.Ram>=0?r.RamTotal-r.Ram:-1};
    }
 }
 internal sealed class GameProbe {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle,out int id);
    internal static bool Focused(int pid){
        int id;return GetWindowThreadProcessId(GetForegroundWindow(),out id)!=0&&id==pid;
    }
    Dictionary<int,long> previous;
    long at;
    internal void Pause(){previous=null;}
    internal int ThreadLoad(Process game){
        long now=Stopwatch.GetTimestamp();
        var times=new Dictionary<int,long>();
        int hot=-1;
        double span=(now-at)/(double)Stopwatch.Frequency;
        game.Refresh();
        var threads=game.Threads;
        foreach(ProcessThread thread in threads)using(thread){
            if(threads.Count>512)continue;
            try{
                long cpu=thread.TotalProcessorTime.Ticks,prior;
                if(previous!=null&&span>.3&&span<5&&previous.TryGetValue(thread.Id,out prior)&&cpu>=prior){
                    int value=(int)Math.Min(100.0,100.0*(cpu-prior)/TimeSpan.TicksPerSecond/span);
                    hot=Math.Max(hot,value);
                }
                times[thread.Id]=cpu;
            }catch{}
        }
        at=now;previous=times;
        return hot;
    }
 }
 internal sealed class Diagnosis {
    internal string Title,Detail,Advice;
    internal int Gpu,Hot,Ram,Vram,Count;
    internal static int Median(IEnumerable<int> values){
        var v=values.Where(x=>x>=0).OrderBy(x=>x).ToArray();
        return v.Length==0?-1:v[v.Length/2];
    }
    static bool Sustained(IEnumerable<int> values,int limit){
        var v=values.Where(x=>x>=0).ToArray();
        return v.Length>=8&&v.Count(x=>x>=limit)>=v.Length*.65;
    }
    internal static Diagnosis Assess(List<LoadPoint> points,Frames frames){
        var d=new Diagnosis{Count=points.Count,Gpu=Median(points.Select(x=>x.Gpu)),Hot=Median(points.Select(x=>x.Hot)),
            Vram=Median(points.Select(x=>x.Vram)),Ram=Median(points.Select(x=>x.Ram))};
        bool gpu=Sustained(points.Select(x=>x.Gpu),94);
        bool cpu=Sustained(points.Select(x=>x.Hot),84);
        bool ram=Sustained(points.Select(x=>x.Ram),94)&&points.Count(x=>x.Free>=0&&x.Free<1500)>=6;
        bool vram=Sustained(points.Select(x=>x.Vram),94);
        bool measured=frames!=null&&frames.GpuBusy>=0;
        bool direct=measured&&frames.GpuBusy>=90;
        bool stalls=frames!=null&&(frames.P99>2*1000/frames.Median||frames.Over50>=frames.Seconds*.25);
        bool capped=frames!=null&&frames.Cap>0;
        if(capped&&!direct&&!gpu){
            d.Title="Возможен лимит FPS";
            d.Detail="Кадры идут почти ровно на "+frames.Cap+" FPS. Проверь ограничитель и вертикальную синхронизацию.";
            d.Advice="Для проверки сравни ту же сцену с другим лимитом кадров.";
        }else if(ram){
            d.Title="Мало свободной ОЗУ";
            d.Detail="Во время игры оставалось около "+Median(points.Select(x=>x.Free))+" МБ. Возможны задержки при подгрузке.";
            d.Advice="Закрой тяжёлые программы в фоне и повтори сцену. Проверь, улучшился ли 1% low.";
        }else if(vram&&stalls){
            d.Title="Проверь видеопамять";
            d.Detail="Видеопамять почти заполнена и есть длинные кадры. Это косвенные признаки.";
            d.Advice="Снизь качество текстур на одну ступень. Сравни P99 и 1% low в той же сцене.";
        }else if((direct||gpu&&(!measured||frames.GpuBusy>=80))&&cpu){
            d.Title="Высокая нагрузка на CPU и GPU";
            d.Detail="И видеокарта, и отдельный поток игры под высокой нагрузкой.";
            d.Advice="Снизь масштаб рендера на 10%. Если FPS почти не меняется, проверь дальность и плотность объектов.";
        }else if(direct||gpu&&(!measured||frames.GpuBusy>=80)){
            d.Title="Вероятный упор в видеокарту";
            d.Detail=direct?"Занятость GPU по кадрам игры около "+frames.GpuBusy+"% времени.":"Загрузка видеокарты держалась у предела. Показания включают другие приложения.";
            d.Advice="Сначала попробуй DLSS или FSR в режиме качества, если игра поддерживает. Иначе снизь масштаб рендера на 10%.";
        }else if(cpu&&(d.Gpu>=0&&d.Gpu<89||d.Gpu<0&&measured)&&(!measured||frames.GpuBusy<80)){
            d.Title="Вероятный упор в процессор";
            d.Detail="Самый занятый поток игры близок к пределу, у видеокарты есть запас.";
            d.Advice="Сравни режимы CPU через автоподбор. В игре попробуй уменьшить дальность прорисовки и плотность объектов.";
        }else if(vram){
            d.Title="Мало запаса видеопамяти";
            d.Detail="Заполнение памяти само по себе не доказывает, что она ограничивает FPS.";
            d.Advice="Если есть просадки при поворотах камеры, сравни два уровня качества текстур.";
        }else if(d.Count<8){
            d.Title=frames==null?"Собираем данные":"Недостаточно данных датчиков";
            d.Detail=frames==null?"Нужно от 20 секунд в игре на переднем плане.":"По одним интервалам кадров нельзя уверенно разделить нагрузку CPU и GPU.";
            d.Advice="Включи режим и поиграй в типичной сцене. Затем вернись сюда.";
        }else{
            d.Title=stalls?"Есть просадки, причина неясна":"Явного ограничения не видно";
            d.Detail=d.Gpu<0||d.Hot<0?"Часть датчиков недоступна.":"Нет устойчивого признака одного узкого места.";
            d.Advice="Проверь лимит FPS и сравни повторный проход после загрузки шейдеров.";
        }
        return d;
    }
 }
}
