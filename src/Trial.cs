using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace Pulse {
 internal static partial class Session {
    // All intervals share PresentMon's QPC clock. The parent never changes game settings.
    static int RunTrial(Process game,string ready,Func<bool> cancel){
        var change=Plan(game,true);
        if(change==null)return 4;
        var normal=new Journal();normal.Changes.Add(change);PlanEnergy(normal,game,true);
        var fast=new Journal();fast.Changes.AddRange(normal.Changes);
        var map=HybridCpu.Detect();
        bool hybrid=map!=null&&HybridCpu.Plan(fast,game,map.Fast);
        string order=hybrid?Trial.Three:Trial.Two;
        int delay=6000,duration=99000/order.Length,poll=180;
        Func<bool> focused=()=>GameProbe.Focused(game.Id);
#if TEST
        if(game.ProcessName=="PulseFixtureGame"){
            delay=40;duration=200;poll=20;focused=()=>true;
        }
#endif
        var rows=new List<string>();
        var timer=Stopwatch.StartNew();
        while(timer.ElapsedMilliseconds<delay){if(cancel())return 0;Thread.Sleep(poll);}
        Func<char,bool> intact=kind=>{
            game.Refresh();
            if(game.PriorityClass!=(kind=='W'?change.Before:change.After))return false;
            if(normal.Changes.Count>1&&Quality.Mode(game)!=(kind=='W'?0u:1u))return false;
            return !hybrid || (kind=='P'?new HashSet<uint>(HybridCpu.Current(game)).SetEquals(map.Fast):HybridCpu.Current(game).Length==0);
        };
        foreach(char kind in order){
            if(cancel())return 0;
            if(!focused())return 2;
            if(!intact('W'))return 4;
            if(kind!='W'){
                var plan=kind=='P'?fast:normal;
                Save(plan);
                foreach(var c in plan.Changes)if(!Apply(c))return 4;
            }
            long start=Stopwatch.GetTimestamp();
            timer.Restart();
            do{
                if(cancel())return 0;
                if(!focused())return 2;
                if(!intact(kind))return 4;
                Thread.Sleep(Math.Min(poll,Math.Max(1,duration-(int)timer.ElapsedMilliseconds)));
            }while(timer.ElapsedMilliseconds<duration);
            rows.Add(kind+"|"+start+"|"+Stopwatch.GetTimestamp());
            if(!intact(kind))return 4;
            if(kind!='W'&&!Restore())return 3;
        }
        if(!cancel()&&intact('W'))File.WriteAllLines(ready+".steps",rows);
        return 0;
    }
 }
 internal sealed class TrialScore {
    internal string Code;
    internal double Avg,Low,P99;
    internal static double Value(double fps,double low){return Math.Pow(fps,.6)*Math.Pow(low,.4);}
    internal double Score{get{return Value(Avg,Low);}}
    internal List<Frames> Runs=new List<Frames>();
    internal bool Summarize(){
        var fps=Runs.Select(x=>x.Average).OrderBy(x=>x).ToArray();
        var low=Runs.Select(x=>x.Low).OrderBy(x=>x).ToArray();
        Avg=fps[1];Low=low[1];P99=Runs.Select(x=>x.P99).OrderBy(x=>x).ElementAt(1);
        return fps[2]<=fps[0]*1.12&&low[2]<=low[0]*1.30;
    }
 }
 internal sealed class Trial {
    internal const string Two="WGGWWG",Three="WGPGPWPWG";
    internal string Winner,Reason;
    internal List<TrialScore> Scores=new List<TrialScore>();
    internal static string Name(string code){
        return code=="P"?"Приоритет + P-ядра":code=="G"?"Выше обычного":code=="W"?"Как при запуске":"Вручную";
    }
    internal static Trial Evaluate(Frames data,string[] steps){
        string order=steps.Length==9?Three:Two;
        const string missing="Нет полного замера с метками времени. Повтори тест без загрузочных экранов.";
        var stream=data.Timeline;
        if(steps.Length!=order.Length||stream==null||stream.Count==0||stream[0].Qpc<=0)return new Trial{Reason=missing};
        for(int i=1;i<stream.Count;i++)if(stream[i].Qpc<=stream[i-1].Qpc)return new Trial{Reason=missing};
        long hz=Stopwatch.Frequency,last=0;
        var result=new Trial();
        for(int i=0;i<steps.Length;i++){
            string[] row=steps[i].Split('|');
            long start,end;
            if(row.Length!=3||row[0]!=order[i].ToString()||!long.TryParse(row[1],out start)||!long.TryParse(row[2],out end)
                ||start<last||Math.Abs((end-start)/(double)hz-99.0/order.Length)>.7)return new Trial{Reason=missing};
            last=end;
            start+=hz*2;end-=hz/4;
            var section=stream.Where(x=>x.Qpc>=start&&x.Qpc<end).ToList();
            double span=(end-start)*1000.0/hz;
            if(section.Count<100||Math.Abs(section.Sum(x=>x.Ms)-span)>span*.06||
                section.Any(x=>x.Ms>250)||section[0].Qpc-start>hz/4||end-section.Last().Qpc>hz/4)
                return new Trial{Reason=missing};
            for(int k=1;k<section.Count;k++)
                if(section[k].Qpc-section[k-1].Qpc>hz/4)return new Trial{Reason=missing};
            var score=result.Scores.FirstOrDefault(x=>x.Code==row[0]);
            if(score==null){score=new TrialScore{Code=row[0]};result.Scores.Add(score);}
            score.Runs.Add(Frames.Analyze(section));
        }
        bool stable=true;
        foreach(var s in result.Scores)stable&=s.Summarize();
        var top=result.Scores.OrderByDescending(x=>x.Score).First();
        if(result.Scores.Any(x=>x.Runs.Any(r=>r.Cap>0)))
            result.Reason="Похоже, сработал лимит кадров. Проверь его перед повторным тестом.";
        else if(!stable)result.Reason="Слишком большой разброс. Повтори тест в одной прогретой сцене.";
        else if(result.Scores.Where(x=>x!=top).Any(s=>top.Score<s.Score*1.03||top.Avg<s.Avg*.98||
                top.Low<s.Low*.97||top.P99>s.P99*1.05||Enumerable.Range(0,3).Count(k=>
                TrialScore.Value(top.Runs[k].Average,top.Runs[k].Low)>=1.02*TrialScore.Value(s.Runs[k].Average,s.Runs[k].Low))<2))
            result.Reason="Устойчивого преимущества по FPS и плавности нет.";
        else{
            result.Winner=top.Code;
            result.Reason="Выбран режим «"+Name(top.Code)+"». Вступит в силу при включении игрового режима.";
        }
        return result;
    }
 }
}
