using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Windows;

namespace Pulse {
 internal partial class MainUI {
    readonly Dictionary<string,string> tuned=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Diagnosis> findings=new Dictionary<string,Diagnosis>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Trial> trials=new Dictionary<string,Trial>(StringComparer.OrdinalIgnoreCase);
    readonly GameProbe probe=new GameProbe();
    readonly List<LoadPoint> points=new List<LoadPoint>();
    Hardware probeHardware;
    string probeKey,fit;
    bool manualPriority=true,showingAuto;

    void LoadFit(){
        string saved;
        fit=null;
        if(tuned.TryGetValue(profile,out saved)){
            string mark=FileMark(profile);
            var pair=saved.Split('|');
            if(mark==pair[0]&&(pair[1]!="P"||cpuMap!=null))fit=pair[1];
            else if(mark!=null&&mark!=pair[0]){trials.Remove(profile);findings.Remove(profile);}
        }
        C("GameOpt").IsChecked=fit==null?manualPriority:fit!="W";
    }
    bool SetFit(string choice,string stamp){
        string old;
        tuned.TryGetValue(profile,out old);
        if(choice==null)tuned.Remove(profile);
        else if(stamp==null||stamp!=FileMark(profile))return false;
        else tuned[profile]=stamp+"|"+choice;
        if(!SaveSettings()){
            if(old==null)tuned.Remove(profile);else tuned[profile]=old;
            return false;
        }
        LoadFit();Details();return true;
    }
    void ProbeTick(){
        if(stopping||capture==null&&(!running||selected==null))return;
        var run=capture;
        string key=run==null?ready:run.Csv;
        string path=run==null?selected.Path:run.GamePath;
        int id=run==null?selected.Id:run.Id;
        if(String.IsNullOrEmpty(path)||id==0)return;
        if(probeKey!=key){
            probeKey=key;points.Clear();probe.Pause();
        }
        var extra=run==null?null:run.Sensors;
        if(ticks%(extra==null?4:2)!=0)return;
        if(!GameProbe.Focused(id)){probe.Pause();if(extra!=null)extra.Pause();return;}
        try{
            int hot=-1;
            long gameTicks=-1;
            using(var game=Process.GetProcessById(id)){
                if(Session.Key(game)!=(run==null?selected.Identity:run.Identity))return;
                try{hot=probe.ThreadLoad(game);}catch{probe.Pause();}
                if(extra!=null)try{gameTicks=game.TotalProcessorTime.Ticks;}catch{}
            }
            if(probeHardware==null)probeHardware=new Hardware(null);else probeHardware.Update();
            var sample=LoadPoint.From(probeHardware.Latest,hot);
            if(extra!=null)extra.Read(sample,probeHardware,gameTicks);
            points.Add(sample);
            if(points.Count>(extra==null?60:80))points.RemoveAt(0);
            if(points.Count>=8||!findings.ContainsKey(path))findings[path]=Diagnosis.Assess(points,null);
            if(running&&points.Count>=8)T("Hint").Text=findings[path].Title+"   ·   Подробнее в «Автоподбор FPS»";
        }catch{probe.Pause();if(extra!=null)extra.Pause();}
    }
    void RecordDiagnosis(string path,Frames frames){
        var samples=new List<LoadPoint>();
        var stream=frames.Timeline;
        if(frames.Source!="CSV"&&stream!=null&&stream.Count>0&&stream[0].Qpc>0)
            samples=points.Where(x=>x.Time>=stream[0].Qpc&&x.Time<=stream.Last().Qpc).ToList();
        findings[path]=Diagnosis.Assess(samples,frames);
    }
    void StartAuto(){
        if(Busy||capture!=null||selected==null)return;
        try{
            if(File.Exists(Session.FileName))throw new IOException("Сначала заверши восстановление.");
            var g=Games().FirstOrDefault(t=>Same(t.Path,profile)&&(selected.Id==0||selected.Identity==t.Identity));
            if(g==null)throw new IOException("Открой игру и выбери окно самой игры.");
            string stamp=FileMark(profile);
            if(stamp==null)throw new IOException("Нет доступа к файлу игры.");
            Directory.CreateDirectory(Session.Folder);
            string token="PulseStop"+Guid.NewGuid().ToString("N");
            stop=new EventWaitHandle(false,EventResetMode.ManualReset,token);
            ready=Path.Combine(Session.Folder,token+".txt");
            pendingExe=null;recovery=running=stopping=false;
            capture=FrameCapture.Start(g,false,"Автоподбор",true);
            capture.Stamp=stamp;
            LaunchWorker("--guard "+Session.Key(Process.GetCurrentProcess())+" "+g.Identity+" "+token+" T");
            Hide();w.WindowState=WindowState.Minimized;
            T("State").Text="Автоподбор FPS";T("Action").Text="Остановить подбор";T("ActionIcon").Text="\uE71A";
            B("Go").IsEnabled=true;
            T("Hint").Text="Временные настройки вернутся после теста";
            Message("Вернись в игру за 6 секунд и оставайся в той же сцене до конца теста.");
        }catch(Exception e){
            if(stop!=null)stop.Set();
            if(worker==null){
                if(stop!=null){stop.Dispose();stop=null;}
                if(capture!=null){ReleaseCapture(capture);capture=null;}
                autoStatus.Text="Тест не запущен. "+e.GetBaseException().Message;
            }
        }
    }
    static void ReleaseCapture(FrameCapture run){
        var pm=run.ToolProcess;
        Action clean=()=>{try{File.Delete(run.Csv);}catch{}pm.Dispose();};
        try{
            if(pm.HasExited){clean();return;}
            // PresentMon may be elevated. Let its own timeout stop it.
            pm.Exited+=delegate{clean();};pm.EnableRaisingEvents=true;
        }catch{clean();}
    }
    void TrackTrial(){
        var run=capture;
        var pm=run.ToolProcess;
        double elapsed=run.Clock.Elapsed.TotalSeconds;
        T("Elapsed").Text=Math.Max(0,111-(int)elapsed)+" с";
        bool done=pm.HasExited;
        bool timeout=elapsed>125;
        if(!worker.HasExited){
            if(timeout||done&&elapsed<103){run.Invalid=true;stop.Set();}
            return;
        }
        int result=worker.ExitCode;
        string file=ready+".steps";
        bool completed=result==0&&File.Exists(file)&&!stopping&&!run.Invalid;
        if(completed&&!done&&!timeout)return;
        worker.Dispose();worker=null;stop.Dispose();stop=null;capture=null;
        Trial report;
        try{
            if(stopping)throw new IOException("Тест остановлен.");
            if(run.Invalid||timeout||done&&pm.ExitCode!=0)throw new IOException("PresentMon не завершил замер. Проверь доступ к счётчикам.");
            if(result==2)throw new IOException("Игра потеряла фокус. Повтори тест без переключения окон.");
            if(result==5)throw new IOException("Другой сеанс уже выполняется.");
            if(!completed||File.Exists(Session.FileName))throw new IOException("Игра закрылась или параметры процесса недоступны.");
            if(!Same(profile,run.GamePath)||FileMark(profile)!=run.Stamp)throw new IOException("Игра изменилась во время теста.");
            if(!File.Exists(run.Csv))throw new IOException("Нет записи кадров PresentMon.");
            var data=Frames.FileData(run.Csv,Path.GetFileName(run.GamePath),run.Id);
            RecordDiagnosis(run.GamePath,data);
            report=Trial.Evaluate(data,File.ReadAllLines(file));
            if(report.Winner!=null&&!SetFit(report.Winner,run.Stamp)){
                report.Winner=null;report.Reason="Не удалось записать профиль. Проверь доступ к файлам игры и Pulse.";
            }
        }catch(Exception e){report=new Trial{Reason=e.GetBaseException().Message};}
        finally{
            try{File.Delete(file);}catch{}
            ReleaseCapture(run);
        }
        trials[run.GamePath]=report;
        recovery=running=stopping=false;
        if(File.Exists(Session.FileName)&&result!=5){retries=0;Recover();return;}
        Idle();
        Message(report.Winner!=null?"Автоподбор FPS   ·   "+report.Reason:"Профиль не изменён. "+report.Reason);
        T("Message").ToolTip=report.Reason;
    }
 }
}
