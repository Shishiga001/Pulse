using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text;
using System.Diagnostics;
using System.ComponentModel;
using System.Security.Principal;

namespace Pulse {
 internal struct Present {
    internal double Ms,Busy;
    internal long Qpc;
 }
 internal sealed class Frames {
    internal int Cap,GpuBusy=-1;
    internal List<Present> Timeline;
    internal DropReport Drops;
    internal double Average,Median,Low,P99,Seconds;
    internal int Over33,Over50,Count;
    internal double[] Graph;
    internal string Source;
    internal static Frames Compute(List<double> frames){
        if(frames.Count<100||frames.Sum()<2000)throw new InvalidDataException("Слишком короткий замер. Нужно хотя бы 100 кадров и две секунды.");
        var sorted=frames.OrderBy(x=>x).ToArray();
        int n=sorted.Length,tail=(int)Math.Ceiling(n*.01);
        var peaks=new double[80];
        for(int i=0;i<n;i++){
            int index=i*peaks.Length/n;
            peaks[index]=Math.Max(peaks[index],frames[i]);
        }
        int cap=new[]{30,40,45,50,60,72,75,90,100,120,125,144,165,180,200,240,300,360}.FirstOrDefault(fps=>
            Math.Abs(sorted[n/2]*fps-1000)<8 && sorted.Count(t=>Math.Abs(t*fps-1000)<22)>=n*.92);
        return new Frames{Count=n,Seconds=sorted.Sum()/1000,Cap=cap,
            Average=1000/sorted.Average(),Median=2000/(sorted[(n-1)/2]+sorted[n/2]),
            Low=1000/sorted.Skip(n-tail).Average(),P99=sorted[(int)Math.Ceiling(n*.99)-1],
            Over33=sorted.Count(v=>v>1000.0/30),Over50=sorted.Count(v=>v>50),Graph=peaks};
    }
    internal static Frames Analyze(List<Present> stream){
        var stats=Compute(stream.Select(s=>s.Ms).ToList());
        var gpu=stream.Where(s=>s.Busy>=0&&s.Busy<=s.Ms*3).ToArray();
        if(gpu.Length>=stream.Count*.8&&gpu.Count(s=>s.Busy>0)>=stream.Count*.65)
            stats.GpuBusy=(int)Math.Min(100,Math.Round(100*gpu.Sum(s=>s.Busy)/gpu.Sum(s=>s.Ms)));
        return stats;
    }
    static string[] Fields(string line,char delimiter){
        if(line.IndexOf('"')<0)return line.Split(delimiter);
        var values=new List<string>();var value=new StringBuilder();bool quoted=false;
        for(int i=0;i<line.Length;i++){
            char c=line[i];
            if(c=='"'){
                if(quoted&&i+1<line.Length&&line[i+1]=='"'){value.Append(c);i++;}
                else quoted=!quoted;
            }else if(c==delimiter&&!quoted){values.Add(value.ToString());value.Clear();}
            else value.Append(c);
        }
        values.Add(value.ToString());return values.ToArray();
    }
    internal static Frames Parse(TextReader input,string exe,int pid){
        string line=input.ReadLine();
        if(line==null)throw new InvalidDataException("Нет данных PresentMon.");
        char delimiter=line.Contains(";")?';':',';
        string[] columns=Fields(line,delimiter);
        Func<string,int> find=key=>Array.FindIndex(columns,c=>String.Equals(c.Trim(),key,StringComparison.OrdinalIgnoreCase));
        int name=find("Application"),id=find("ProcessID"),chain=find("SwapChainAddress"),time=find("MsBetweenPresents");
        if(name<0||id<0||time<0)throw new InvalidDataException("Нужен CSV PresentMon с Application, ProcessID и MsBetweenPresents.");
        int qpc=find("QPCTime"),busy=find("msGPUActive");
        var groups=new Dictionary<string,List<Present>>();
        int lines=0;
        while((line=input.ReadLine())!=null){
            if(++lines>1000000||line.Length>32768)throw new InvalidDataException("Файл слишком большой. Экспортируй короткий отрезок.");
            var fields=Fields(line,delimiter);
            if(fields.Length!=columns.Length)continue;
            int process;
            if(!int.TryParse(fields[id],out process)||pid>0&&pid!=process)continue;
            string application=fields[name].Trim();
            if(!String.Equals(application,exe,StringComparison.OrdinalIgnoreCase)&&!application.EndsWith(@"\"+exe,StringComparison.OrdinalIgnoreCase))continue;
            double ms;
            if(!double.TryParse(fields[time].Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out ms)||!(ms>0)||double.IsInfinity(ms))continue;
            string key=process+"|"+(chain<0?"":fields[chain]);
            List<Present> samples;
            if(!groups.TryGetValue(key,out samples)){
                if(groups.Count>=512)throw new InvalidDataException("Слишком много потоков кадров в одном файле.");
                groups[key]=samples=new List<Present>();
            }
            long stamp=0;double active;
            if(qpc>=0)long.TryParse(fields[qpc],out stamp);
            if(busy<0||!double.TryParse(fields[busy].Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out active))active=-1;
            samples.Add(new Present{Qpc=stamp,Ms=ms,Busy=active});
        }
        if(groups.Count==0)throw new InvalidDataException("Нет кадров для "+exe+". Проверь игру и формат файла.");
        var stream=groups.Values.OrderByDescending(g=>g.Count).First();
        var data=Analyze(stream);data.Timeline=stream;return data;
    }
    internal static Frames FileData(string path,string game,int pid){
        if(new FileInfo(path).Length>128*1024*1024)throw new InvalidDataException("Размер CSV больше 128 МБ.");
        using(var reader=new StreamReader(path))return Parse(reader,game,pid);
    }
    internal static string Difference(double current,double first){
        return first>0?(100*(current/first-1)).ToString("+0.0;-0.0;0.0")+" %":"—";
    }
 }
 internal sealed class FrameCapture {
    internal static readonly string Tool=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"NVIDIA Corporation\FrameViewSDK\bin\PresentMon_x64.exe");
    internal static bool NeedAdmin(){
        using(var id=WindowsIdentity.GetCurrent()){
            var user=new WindowsPrincipal(id);
            return !user.IsInRole(WindowsBuiltInRole.Administrator)&&!user.IsInRole(new SecurityIdentifier("S-1-5-32-558"));
        }
    }
    internal string Csv,GamePath,Identity,Mode;
    internal int Id;
    internal bool Optimized,Invalid,Tuning;
    internal string Stamp;
    internal Process ToolProcess;
    internal DropSensors Sensors;
    internal Stopwatch Clock= new Stopwatch();
    internal static FrameCapture Start(Game game,bool optimized,string mode,bool tuning=false){
        var run=new FrameCapture{GamePath=game.Path,Id=game.Id,Identity=game.Identity,Optimized=optimized,Mode=mode,Tuning=tuning};
        var key="PulseFrames"+Guid.NewGuid().ToString("N");
        run.Csv=Path.Combine(Path.GetTempPath(),key+".csv");
        var options=new ProcessStartInfo(Tool,"--process_id "+run.Id+" --session_name "+key+
            " --v1_metrics --qpc_time --no_track_input --no_console_stats --delay 5 --timed "+(tuning?106:60)+" --terminate_after_timed --terminate_on_proc_exit --output_file \""+run.Csv+"\""){
            WorkingDirectory=Path.GetDirectoryName(Tool),WindowStyle=ProcessWindowStyle.Hidden,UseShellExecute=true};
        if(NeedAdmin())options.Verb="runas";
        run.ToolProcess=Process.Start(options);
        if(run.ToolProcess==null)throw new InvalidOperationException("Не удалось запустить PresentMon.");
        if(!tuning)run.Sensors=new DropSensors();
        run.Clock.Start();return run;
    }
 }
}
