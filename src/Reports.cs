using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Xml.Serialization;
using System.Xml;

namespace Pulse {
 internal static class Storage {
    internal static void Commit(string path,Action<Stream> write) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var s=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                write(s);s.Flush(true);
            }
            if(File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        }finally{try{File.Delete(tmp);}catch{}}
    }
    internal static void Settings(string path,IEnumerable<string> lines){
        Commit(path,delegate(Stream s){
            using(var writer=new StreamWriter(s,new System.Text.UTF8Encoding(false),1024,true))
                foreach(var line in lines)writer.WriteLine(line);
        });
    }
 }
 public class SessionReport {
    public DateTime Started;
    public string Game,Mode,Features;
    public int Seconds,Closed,Missed,Reduced,Skipped;
    public bool Restored,AppsMissed,GameEnded,Priority,HighQoS,Power;
    public int CpuCount,GpuCount,CpuSum,GpuSum;
    public int MaxTemp=-1,PeakRam=-1,PeakVideo=-1,RamTotal=-1,VideoTotal=-1;
    public int Samples;
    internal void Add(Reading s) {
        Samples++;
        if(s.Cpu>=0){CpuCount++;CpuSum+=s.Cpu;}
        if(s.Gpu>=0){GpuCount++;GpuSum+=s.Gpu;}
        MaxTemp=Math.Max(MaxTemp,s.Temp);
        PeakRam=Math.Max(PeakRam,s.Ram);
        PeakVideo=Math.Max(PeakVideo,s.Video);
        RamTotal=Math.Max(RamTotal,s.RamTotal);
        VideoTotal=Math.Max(VideoTotal,s.VideoTotal);
    }
    internal static string Duration(int seconds){
        var t=TimeSpan.FromSeconds(Math.Max(0,seconds));
        return ((int)t.TotalHours>0?((int)t.TotalHours).ToString("00")+":":"")+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00");
    }
 }
 internal static class Reports {
    internal static readonly string FileName=Path.Combine(Session.Folder,"reports.xml");
    internal static List<SessionReport> Load() {
        if(!File.Exists(FileName))return new List<SessionReport>();
        using(var reader=XmlReader.Create(FileName,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=512000})){
            var items=(List<SessionReport>)new XmlSerializer(typeof(List<SessionReport>)).Deserialize(reader);
            return items.Where(r=>r!=null).Take(20).ToList();
        }
    }
    internal static void Save(SessionReport report){
        var data=Load();
        data.Insert(0,report);
        Storage.Commit(FileName,stream=>new XmlSerializer(typeof(List<SessionReport>)).Serialize(stream,data.Take(20).ToList()));
    }
    static SessionReport current;
    static string originalFeatures;
    internal static void SmartTotals(int touched,int peak,int efficient){
        if(current==null)return;
        current.Reduced=touched;
        current.Features=originalFeatures+"   ·   Одновременно до "+peak+"   ·   На E-ядрах до "+efficient;
    }
    static Hardware sensor;
    static Stopwatch elapsed;
    internal static void Begin(SessionReport record){
        originalFeatures=record.Features;
        current=record;current.Started=DateTime.UtcNow;
        elapsed=Stopwatch.StartNew();
        try {sensor=new Hardware(null);current.Add(sensor.Latest);}
        catch(Exception e){Session.Log("Сбор показаний — "+e.Message);}
    }
    internal static void Sample(){
        if(current==null||sensor==null)return;
        try{sensor.Update();current.Add(sensor.Latest);}catch{}
    }
    internal static void End(bool exited){
        if(current==null)return;
        elapsed.Stop();
        if(elapsed.ElapsedMilliseconds>=850)Sample();
        current.Seconds=(int)elapsed.Elapsed.TotalSeconds;
        current.GameEnded=exited;
        if(sensor!=null)sensor.Shutdown();
        sensor=null;
    }
    internal static void Finish(bool ok,bool missed){
        if(current==null)return;
        try{
            current.Restored=ok;current.AppsMissed=missed;
            Save(current);
        }catch(Exception e){Session.Log("Не удалось сохранить отчёт — "+e.Message);}
        finally{current=null;}
    }
 }
}
