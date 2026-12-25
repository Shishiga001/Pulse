using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Pulse {
 internal partial class MainUI {
    readonly HybridCpu cpuMap=HybridCpu.Detect();
    readonly Dictionary<string,string> cores=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Frames[]> results=new Dictionary<string,Frames[]>(StringComparer.OrdinalIgnoreCase);
    bool showingFps;
    FrameCapture capture;
    CheckBox fastGame,slowBackground;
    TextBlock frameMessage;
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr handle,out int id);
    string CoreFlags(){
        string mode;
        if(cpuMap==null)return "";
        if(!cores.TryGetValue(profile,out mode))mode="";
        return (On("GameOpt")&&(fit==null?mode.Contains("J"):fit=="P")?"J":"")+(!maximum&&On("BgOpt")&&(smart?SmartEco:mode.Contains("L"))?"L":"");
    }
    void SaveCoreFlags(){
        if(Busy||cpuMap==null||profile.Length==0)return;
        string previous;
        bool fast=fit==null?fastGame.IsChecked==true:cores.TryGetValue(profile,out previous)&&previous.Contains("J");
        bool slow=smart?cores.TryGetValue(profile,out previous)&&previous.Contains("L"):slowBackground.IsChecked==true;
        string mode=(fast?"J":"")+(slow?"L":"");
        if(mode=="")cores.Remove(profile);else cores[profile]=mode;
        WritePrefs();Details();
    }
    void AcceptFps(){SaveCoreFlags();Hide();}
    static CheckBox CoreOption(StackPanel list,string title,string hint,bool enabled,bool value){
        var panel=new DockPanel{Margin=new Thickness(14,9,13,9)};
        var box=new CheckBox{IsChecked=value,IsEnabled=enabled,ToolTip=hint};
        AutomationProperties.SetName(box,title);DockPanel.SetDock(box,Dock.Right);panel.Children.Add(box);
        var labels=new StackPanel();var head=Label(title,14,"#F5F7FA");head.FontWeight=FontWeights.SemiBold;
        labels.Children.Add(head);labels.Children.Add(Label(hint,12,"#BCC7D3"));panel.Children.Add(labels);
        list.Children.Add(new Border{Background=Hardware.ColorOf("#282E35"),CornerRadius=new CornerRadius(10),Child=panel,Margin=new Thickness(0,0,0,5)});
        return box;
    }
    Button FpsButton(string text){
        return new Button{Content=text,Style=(Style)w.FindResource("Tool")};
    }
    void ShowFps(){
        bool chosen=profile.Length>0;
        var list=Dialog(false,"FPS и ядра",!chosen?"Сначала выбери игру на главном экране.":
            PinName(profile)+"   ·   "+(cpuMap==null?"Два класса ядер не обнаружены":cpuMap.FastCores+" P-ядер   ·   "+cpuMap.SmallCores+" E-ядер")+"   ·   "+
            (Busy?"Изменения доступны после сеанса":"Настройки только для этой игры"),Busy||!chosen?"Готово":"Сохранить");
        showingFps=true;
        Get<Border>("Sheet").Width=756;
        Get<ScrollViewer>("Scroll").MaxHeight=488;
        string flags;cores.TryGetValue(profile,out flags);flags=flags??"";
        bool canEdit=chosen&&cpuMap!=null&&!Busy;
        fastGame=CoreOption(list,"Игра на производительных ядрах",fit!=null?"Управляет автоподбор FPS. Для ручной настройки сбрось его результат.":!On("GameOpt")?"Для применения включи «Приоритет игры».":"Может улучшить плавность или снизить FPS. Сравни результаты в одной сцене.",canEdit&&fit==null,fit==null?flags.Contains("J"):fit=="P");
        slowBackground=CoreOption(list,"Фон на энергоэффективных ядрах",smart?"Для умного фона настройка находится в разделе «Нагрузка».":maximum?"Только в стандартном режиме. В максимальном действует список закрытия.":!On("BgOpt")?"Для применения включи «Фоновые приложения».":"Только программы из списка снижения приоритета. Постоянные исключения сохраняются.",canEdit&&!smart,smart?SmartEco:flags.Contains("L"));
        Frames[] data;
        if(!results.TryGetValue(profile,out data))data=new Frames[2];
        var grid=new Grid{Margin=new Thickness(0,10,0,10)};
        grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition());
        double max=data.Where(v=>v!=null).Select(v=>v.Graph.Max()).DefaultIfEmpty(33.34).Max();
        for(int i=0;i<2;i++){
            int slot=i;var item=data[i];string color=i==0?"#81C9FC":"#C0F875";
            var panel=new StackPanel{Margin=new Thickness(14,11,14,12)};
            var top=new DockPanel();
            var load=FpsButton("CSV…");load.ToolTip="Импорт CSV PresentMon в эту колонку";
            load.IsEnabled=chosen&&capture==null;load.Click+=delegate{ImportRun(slot);};
            AutomationProperties.SetName(load,"Импорт CSV — "+(i==0?"без режима":"с Pulse"));
            DockPanel.SetDock(load,Dock.Right);top.Children.Add(load);
            if(item!=null&&item.Drops!=null){
                var details=FpsButton("Просадки");
                details.Padding=new Thickness(9,3,9,3);details.Margin=new Thickness(0,0,5,0);
                details.Click+=delegate{ShowDrops(item,slot);};
                DockPanel.SetDock(details,Dock.Right);top.Children.Add(details);
            }
            var heading=Label(i==0?"А    Без режима":"Б    С Pulse",15,color);heading.FontWeight=FontWeights.SemiBold;
            top.Children.Add(heading);panel.Children.Add(top);
            if(item==null){
                var note=Label(i==0?"Измерь игру до включения режима":"Повтори сцену с активным режимом",13,"#B2BFCC");
                note.HorizontalAlignment=HorizontalAlignment.Center;note.Margin=new Thickness(0,37,0,36);panel.Children.Add(note);
            }else{
                var fps=Label(item.Average.ToString("0.0")+" FPS    ·    1% low "+item.Low.ToString("0.0"),18,"#F0F6FB");
                fps.Margin=new Thickness(0,4,0,3);panel.Children.Add(fps);
                var chart=new System.Windows.Shapes.Polyline{Stroke=Hardware.ColorOf(color),StrokeThickness=1.5,StrokeLineJoin=PenLineJoin.Round,Height=30,Width=297};
                for(int k=0;k<item.Graph.Length;k++)chart.Points.Add(new Point(295.0*k/(item.Graph.Length-1),29-28*item.Graph[k]/max));
                chart.ToolTip="Максимальное время кадра в каждом из 80 отрезков. Верх шкалы — "+max.ToString("0.0")+" мс.";
                panel.Children.Add(chart);
                panel.Children.Add(Label("P99 "+item.P99.ToString("0.0")+" мс   ·   >33 мс  "+item.Over33+"   ·   >50 мс  "+item.Over50,12,"#CBD6E1"));
                var detail=Label(item.Source+"   ·   "+item.Seconds.ToString("0.0")+" с   ·   "+item.Count+" кадров",12,"#A6B4BF");
                detail.ToolTip="Медиана "+item.Median.ToString("0.0")+" FPS";panel.Children.Add(detail);
            }
            At(grid,new Border{Child=panel,Background=Hardware.ColorOf("#14191D"),CornerRadius=new CornerRadius(12),
                Margin=new Thickness(i==0?0:5,0,i==0?5:0,0)},i);
        }
        list.Children.Add(grid);
        var first=data[0];var last=data[1];
        string delta="Одинаковые сцена, разрешение и настройки. Сначала замер А, затем Б.";
        if(first!=null&&last!=null){
            delta=Math.Abs(first.Seconds-last.Seconds)>Math.Max(first.Seconds,last.Seconds)*.05?
                "Длительность отличается более чем на 5 %. Повтори замеры.":
                "Средний FPS  "+Frames.Difference(last.Average,first.Average)+"    ·    1% low  "+Frames.Difference(last.Low,first.Low)+"    ·    P99  "+Frames.Difference(last.P99,first.P99)+"  (меньше лучше)";
        }
        var comparison=Label(delta,14,"#DAE6F1");comparison.Margin=new Thickness(0,0,0,10);list.Children.Add(comparison);
        var buttons=new DockPanel();
        var run=FpsButton(capture==null?"Замер "+(running?"Б":"А")+"  ·  60 с"+(FrameCapture.NeedAdmin()?"  ·  UAC":""):"Идёт замер…");
        run.IsEnabled=capture==null&&chosen&&File.Exists(FrameCapture.Tool)&&(!Busy||running&&!stopping);
        run.Background=Hardware.ColorOf("#354731");run.Foreground=Hardware.ColorOf("#CAFA8D");
        run.Click+=delegate{StartFrames();};DockPanel.SetDock(run,Dock.Left);buttons.Children.Add(run);
        frameMessage=Label(!File.Exists(FrameCapture.Tool)?"PresentMon не найден. Доступен импорт CSV.":capture!=null?"Вернись в игру. Выход из игры прервёт замер.":"Игра должна быть открыта. На возврат в игру есть 5 секунд.",13,"#C8D2DF");
        frameMessage.Margin=new Thickness(12,0,0,0);frameMessage.TextWrapping=TextWrapping.Wrap;buttons.Children.Add(frameMessage);
        list.Children.Add(buttons);
        var hint=Label("UAC запрашивает права только для PresentMon. Замеры хранятся до выхода из Pulse. Результат зависит от сцены.",12,"#9EADBC");
        hint.TextWrapping=TextWrapping.Wrap;hint.Margin=new Thickness(0,8,0,0);list.Children.Add(hint);
        ShowBackgroundRuns(list);
    }
    readonly Dictionary<string,Dictionary<string,Frames>> backgroundRuns=new Dictionary<string,Dictionary<string,Frames>>(StringComparer.OrdinalIgnoreCase);
    static readonly string[] backgroundModes={"Умный фон","Максимальный","Стандартный"};
    void ShowBackgroundRuns(StackPanel list){
        Dictionary<string,Frames> runs;
        if(!backgroundRuns.TryGetValue(profile,out runs)&&!smart)return;
        AutoText(list,"Сравнение режимов фона",15,"#F4F7FA").FontWeight=FontWeights.SemiBold;
        if(runs!=null){
            foreach(var name in backgroundModes){
                Frames data;
                if(!runs.TryGetValue(name,out data))continue;
                var line=AutoGrid(list,16,12,12,12);
                At(line,Label(name,13,"#C5F68D"),0);
                At(line,Label(data.Average.ToString("0.0")+" FPS",13,"#F4F7FA"),1);
                At(line,Label("1% low   "+data.Low.ToString("0.0"),13,"#F4F7FA"),2);
                At(line,Label("P99   "+data.P99.ToString("0.0")+" мс",13,"#F4F7FA"),3);
            }
            Frames adaptive,closed;
            if(runs.TryGetValue("Умный фон",out adaptive)&&runs.TryGetValue("Максимальный",out closed)){
                AutoText(list,Math.Abs(adaptive.Seconds-closed.Seconds)>Math.Max(adaptive.Seconds,closed.Seconds)*.05?
                    "Разная длительность. Повтори замеры.":"Умный относительно максимального    ·    FPS  "+Frames.Difference(adaptive.Average,closed.Average)+
                    "    ·    1% low  "+Frames.Difference(adaptive.Low,closed.Low),13,"#90D1FF");
            }
        }
        AutoText(list,"Сделай замер Б в каждом режиме в одной и той же сцене. Сравниваются последние замеры с включённым фоном. На результат влияют и другие настройки.",12,"#ADB9C9");
    }
    void FrameError(string error){
        Message(error);if(showingFps){frameMessage.Text=error;frameMessage.Foreground=Hardware.ColorOf("#FFD099");}
    }
    void StoreRun(string path,int slot,Frames data){
        RecordDiagnosis(path,data);
        if(data.Drops==null)data.Drops=DropReport.Analyze(data,points);
        data.Timeline=null;
        if(slot==1&&backgroundModes.Contains(data.Source)){
            Dictionary<string,Frames> runs;
            if(!backgroundRuns.TryGetValue(path,out runs))backgroundRuns[path]=runs=new Dictionary<string,Frames>();
            runs[data.Source]=data;
        }
        Frames[] pair;
        if(!results.TryGetValue(path,out pair))results[path]=pair=new Frames[2];
        pair[slot]=data;
        if(showingFps&&Same(profile,path)){
            bool fast=fastGame.IsChecked==true,slow=slowBackground.IsChecked==true;
            ShowFps();fastGame.IsChecked=fast;slowBackground.IsChecked=slow;
        }
    }
    async void ImportRun(int slot){
        string path=profile;
        var dialog=new OpenFileDialog{Title="Импорт замера PresentMon",Filter="CSV PresentMon|*.csv",CheckFileExists=true};
        if(dialog.ShowDialog(w)!=true)return;
        string source=dialog.FileName;
        try{
            var data=await Task.Run(()=>{
                var parsed=Frames.FileData(source,Path.GetFileName(path),0);
                parsed.Source="CSV";parsed.Drops=DropReport.Analyze(parsed,null);
                return parsed;
            });
            StoreRun(path,slot,data);
        }catch(Exception e){FrameError("Импорт — "+e.GetBaseException().Message);}
    }
    void StartFrames(){
        try{
            var g=Games().FirstOrDefault(t=>Same(t.Path,profile)&&(selected.Id==0||selected.Identity==t.Identity));
            if(g==null){FrameError("Сначала открой игру и выбери её окно.");return;}
            SaveCoreFlags();
            capture=FrameCapture.Start(g,running,!running?"Без режима":!On("BgOpt")?"Фон выключен":maximum?"Максимальный":smart?"Умный фон":"Стандартный");
            Hide();w.WindowState=WindowState.Minimized;
            Message("Вернись в игру. Сбор кадров начнётся через 5 секунд.");
        }catch(Exception e){FrameError("PresentMon — "+e.GetBaseException().Message);}
    }
    void TrackFrames(){
        var run=capture;
        try{
            if(!run.ToolProcess.HasExited){
                int foreground;GetWindowThreadProcessId(GetForegroundWindow(),out foreground);
                double t=run.Clock.Elapsed.TotalSeconds;
                if(t>5.5&&t<64.8&&foreground!=run.Id)run.Invalid=true;
                if(run.Optimized&&(!running||stopping))run.Invalid=true;
                B("Fps").Content="Замер   "+Math.Max(0,65-(int)t)+" с";
                return;
            }
            capture=null;B("Fps").Content="FPS и ядра";
            if(run.ToolProcess.ExitCode!=0||!File.Exists(run.Csv))throw new InvalidDataException("PresentMon не записал кадры. Проверь права или импортируй CSV.");
            if(run.Invalid)throw new InvalidDataException("Фокус или режим изменился. Повтори замер.");
            var data=Frames.FileData(run.Csv,Path.GetFileName(run.GamePath),run.Id);
            if(data.Seconds<57||data.Seconds>63)throw new InvalidDataException("Неполный замер. Оставь игру активной на 60 секунд.");
            data.Source=run.Mode;StoreRun(run.GamePath,run.Optimized?1:0,data);
            Message("Готово  ·  "+data.Average.ToString("0.0")+" FPS  ·  1% low "+data.Low.ToString("0.0")+"  ·  Эпизодов — "+data.Drops.Groups+"  ·  «FPS и ядра» → «Просадки».");
        }catch(Exception e){
            capture=null;B("Fps").Content="FPS и ядра";
            if(showingFps)ShowFps();
            FrameError(e.GetBaseException().Message);
        }finally{
            if(capture==null){if(run.Sensors!=null)run.Sensors.Dispose();run.ToolProcess.Dispose();try{File.Delete(run.Csv);}catch{}}
        }
    }
    void FinishOnClose(){
        if(capture==null)return;
        var run=capture;
        if(run.Sensors!=null)run.Sensors.Dispose();
        run.ToolProcess.Dispose();
        try{File.Delete(run.Csv);}catch{}
    }
 }
}
