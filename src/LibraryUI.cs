using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Collections.Generic;

namespace Pulse {
 internal partial class MainUI {
    readonly Stopwatch clock=new Stopwatch();
    readonly List<string> recent=new List<string>();
    List<Game> openGames;
    bool recordReports=true,showingHistory,showingPicker,confirmClear,filterGame;
    void Remember(string path){
        if(String.IsNullOrEmpty(path)||!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return;
        recent.RemoveAll(x=>Same(x,path));recent.Insert(0,path);
        if(recent.Count>8)recent.RemoveRange(8,recent.Count-8);
    }
    void ReadLibrary(string[] lines){
        recordReports=!lines.Contains("@reports-off");
        foreach(var row in lines.Skip(4).Where(x=>x.StartsWith("@recent|")).Take(8).Reverse())
            Remember(row.Substring(8));
        Remember(lastPath);
    }
    IEnumerable<string> LibraryLines(){
        yield return recordReports?"@reports-on":"@reports-off";
        foreach(var path in recent)yield return "@recent|"+path;
    }
    void SetupLibrary(){
        B("ClearGame").Click+=delegate{
            Hide();lastPath=null;Select(null);
            Message("Выбор игры снят. В «Максимальном» можно настроить общие правила для новых игр.");
            WritePrefs();
        };
        Get<TextBox>("GameQuery").TextChanged+=delegate{if(showingPicker)DrawPicker();};
        B("History").Click+=delegate{ShowHistory();};
        B("EveryGame").Click+=delegate{filterGame=false;DrawReports();};
        B("ThisGame").Click+=delegate{filterGame=true;DrawReports();};
        C("Record").Click+=delegate{recordReports=On("Record");WritePrefs();DrawReports();};
        B("ClearReports").Click+=delegate{
            if(!confirmClear){
                confirmClear=true;B("ClearReports").Content="Да, удалить все отчёты";
                T("DialogHelp").Text="Повторное нажатие удалит все отчёты на этом ПК. Профили и настройки сохранятся.";return;
            }
            try{File.Delete(Reports.FileName);DrawReports();}
            catch{T("DialogHelp").Text="Не удалось очистить историю. Проверь доступ к папке PulseGame.";}
        };
    }
    void ShowPicker(){
        Dialog(false,"Выбрать игру","Выбери окно самой игры. Для запуска с диска укажи её EXE.","Выбрать EXE…");
        B("ClearGame").Visibility=selected==null?Visibility.Collapsed:Visibility.Visible;
        Get<Border>("Sheet").Width=614;
        Get<Border>("GameSearch").Visibility=Visibility.Visible;
        var query=Get<TextBox>("GameQuery");query.Clear();
        openGames=Games();showingPicker=true;DrawPicker();query.Focus();
    }
    void DrawPicker(){
        var list=Get<StackPanel>("Items");list.Children.Clear();
        string q=Get<TextBox>("GameQuery").Text.Trim();
        T("GameQueryHint").Visibility=q.Length==0?Visibility.Visible:Visibility.Hidden;
        Func<Game,bool> match=g=>(g.Name+".exe "+g.Path+(g.Id>0?" "+g.Id:"")).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0;
        var saved=recent.Where(p=>!openGames.Any(g=>Same(p,g.Path))&&File.Exists(p)).Select(Game.FileTarget).Where(match).ToList();
        var live=openGames.Where(match).OrderByDescending(g=>recent.Any(p=>Same(p,g.Path))).ToList();
        if(live.Count>0)GameGroup(list,"ЗАПУЩЕННЫЕ ОКНА",live);
        if(saved.Count>0)GameGroup(list,"НЕДАВНИЕ ИГРЫ",saved);
        if(list.Children.Count==0){
            var label=Label(q.Length>0?"Совпадений нет. Измени запрос.":"Нет доступных окон. Можно выбрать файл игры.",14,"#ADB9C6");
            label.Margin=new Thickness(10,24,0,24);label.HorizontalAlignment=HorizontalAlignment.Center;list.Children.Add(label);
        }
        Get<ScrollViewer>("Scroll").ScrollToTop();
    }
    void GameGroup(StackPanel list,string title,List<Game> group){
        var head=Label(title+"   ·   "+group.Count,11,"#A6B2BF");head.Margin=new Thickness(2,8,0,7);list.Children.Add(head);
        foreach(var game in group){
            var g=game;
            var row=new DockPanel();
            var stat=Label(g.Id==0?"Запуск из EXE":"PID "+g.Id+"   ·   "+SizeLabel(g.Memory),12,g.Id==0?"#BDF966":"#B6C5D3");
            DockPanel.SetDock(stat,Dock.Right);row.Children.Add(stat);
            row.Children.Add(new Image{Source=g.GetIcon(),Width=25,Height=25,Margin=new Thickness(0,0,12,0)});
            var names=new StackPanel{Margin=new Thickness(0,0,16,0)};
            var name=Label(g.Name+".exe",15,"#F0F4F7");name.FontWeight=FontWeights.SemiBold;names.Children.Add(name);
            if(g.Path!=null)names.Children.Add(Label(Path.GetDirectoryName(g.Path),11,"#AAB5C1"));
            row.Children.Add(names);
            var button=new Button{Content=row,Margin=new Thickness(0,0,6,5),HorizontalContentAlignment=HorizontalAlignment.Stretch,ToolTip=g.Path??g.Name};
            button.Click+=delegate{
                Hide();Select(g);lastPath=g.Path;Remember(g.Path);WritePrefs();
                Message(g.Id==0?"Выбран файл игры. Pulse подготовит режим при запуске.":"Выбрано активное окно. Можно включать игровой режим.");
            };
            list.Children.Add(button);
        }
    }

    void ShowHistory(){
        Dialog(false,"Игровые сеансы","","Готово");
        showingHistory=true;filterGame=false;
        Get<Border>("Sheet").Width=770;
        B("Cancel").Visibility=Visibility.Collapsed;
        Get<StackPanel>("ReportTools").Visibility=Visibility.Visible;
        Get<StackPanel>("HistoryFilter").Visibility=selected==null?Visibility.Collapsed:Visibility.Visible;
        C("Record").IsChecked=recordReports;
        DrawReports();B("Accept").Focus();
    }
    void DrawReports(){
        var list=Get<StackPanel>("Items");list.Children.Clear();
        confirmClear=false;B("ClearReports").Content="Очистить историю";
        B("ClearReports").IsEnabled=File.Exists(Reports.FileName);
        T("DialogHelp").Text=recordReports?"Последние 20 сеансов на этом ПК. Показания всего компьютера примерно раз в 4 секунды.":"Сохранение отчётов выключено. Предыдущие записи останутся до очистки истории.";
        string current=selected==null?"":selected.Name+".exe";
        B("ThisGame").Content=current.Length>38?current.Substring(0,35)+"…":current;
        foreach(string name in new[]{"EveryGame","ThisGame"}){
            bool chosen=filterGame==(name=="ThisGame");
            B(name).Background=Hardware.ColorOf(chosen?"#34432E":"#282F37");
            B(name).Foreground=Hardware.ColorOf(chosen?"#C5F68D":"#CAD3DE");
        }
        try{
            var logs=Reports.Load();
            foreach(var report in logs.Where(r=>!filterGame||Same(current,r.Game)))list.Children.Add(ReportCard(report));
            if(list.Children.Count==0){
                var empty=new StackPanel{Margin=new Thickness(12,44,12,44),HorizontalAlignment=HorizontalAlignment.Center};
                var icon=Label("\uE81C",32,"#BDF966");icon.FontFamily=new FontFamily("Segoe MDL2 Assets");icon.HorizontalAlignment=HorizontalAlignment.Center;
                empty.Children.Add(icon);
                var title=Label(filterGame?"Для этой игры пока нет отчётов":"Сеансов пока нет",19,"#E7EDF3");
                title.Margin=new Thickness(0,12,0,7);title.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(title);
                empty.Children.Add(Label(recordReports?"После игры здесь появятся нагрузка, пики памяти и результат восстановления.":"Включи сохранение отчётов для следующих игр.",13,"#B8C2CE"));
                list.Children.Add(empty);
            }
        }catch{T("DialogHelp").Text="Не удалось прочитать reports.xml. Файл сохранён без изменений.";}
        Get<ScrollViewer>("Scroll").ScrollToTop();
    }
    static string Mean(int sum,int count){
        return count>0?((double)sum/count).ToString("0")+" %":"—";
    }
    static string MemoryText(int mb,int total){
        return mb<0?"—":(mb/1024.0).ToString("0.0")+(total>0?" / "+(total/1024.0).ToString("0.#"):"")+" ГБ";
    }
    static void Metric(Grid grid,int col,string title,string value,string color){
        var p=At(grid,new StackPanel(),col);
        p.Children.Add(Label(title,12,"#ACB9C9"));
        var number=Label(value,16,color);number.FontWeight=FontWeights.SemiBold;
        number.Margin=new Thickness(0,3,0,0);p.Children.Add(number);
    }
    Border ReportCard(SessionReport r){
        var content=new StackPanel();
        var top=new DockPanel();
        var result=Label(!r.Restored?"Проверь восстановление":r.AppsMissed?"Есть пропуски запуска":"Настройки возвращены",12,
            r.Restored&&!r.AppsMissed?"#BDF966":"#FFD099");
        DockPanel.SetDock(result,Dock.Right);top.Children.Add(result);
        var title=Label(r.Game+"    ·    "+SessionReport.Duration(r.Seconds),17,"#F1F4F8");title.FontWeight=FontWeights.SemiBold;
        title.Margin=new Thickness(0,0,12,0);top.Children.Add(title);content.Children.Add(top);
        var date=Label(r.Started.ToLocalTime().ToString("dd.MM.yyyy   HH:mm")+"    ·    "+r.Mode+"    ·    "+(r.GameEnded?"Игра закрыта":"Режим остановлен"),12,"#B5C0CD");
        date.Margin=new Thickness(0,3,0,12);content.Children.Add(date);
        var metrics=new Grid();
        foreach(var width in new[]{1.0,1.0,1.42,1.42,.85})metrics.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(width,GridUnitType.Star)});
        Metric(metrics,0,"ЦП в среднем",Mean(r.CpuSum,r.CpuCount),"#69E2C2");
        Metric(metrics,1,"GPU в среднем",Mean(r.GpuSum,r.GpuCount),"#BDF966");
        Metric(metrics,2,"Пик ОЗУ",MemoryText(r.PeakRam,r.RamTotal),"#C1ABFF");
        Metric(metrics,3,"Пик VRAM",MemoryText(r.PeakVideo,r.VideoTotal),"#7EC8FA");
        Metric(metrics,4,"Пик GPU",r.MaxTemp<0?"—":r.MaxTemp+" °C","#FFD099");
        content.Children.Add(metrics);
        var notes=new List<string>();
        if(r.Priority)notes.Add("Повышен приоритет");
        if(r.HighQoS)notes.Add("HighQoS");
        if(r.Power)notes.Add("Высокая производительность");
        if(r.Reduced>0)notes.Add("Понижен приоритет — "+r.Reduced);
        if(r.Mode=="Максимальный")notes.Add("Закрыто — "+r.Closed);
        if(r.Missed+r.Skipped>0)notes.Add("Пропущено — "+(r.Missed+r.Skipped));
        if(notes.Count>0||!String.IsNullOrWhiteSpace(r.Features)){
            var line=Label(String.Join("  ·  ",notes)+(notes.Count>0&&r.Features!=""?Environment.NewLine:"")+r.Features,12,"#C5D0DC");
            line.TextWrapping=TextWrapping.Wrap;line.Margin=new Thickness(0,11,0,0);content.Children.Add(line);
        }
        return new Border{Child=content,Background=Hardware.ColorOf("#272D35"),CornerRadius=new CornerRadius(12),
            Padding=new Thickness(17,14,17,14),Margin=new Thickness(0,0,8,9),ToolTip="Количество измерений — "+r.Samples+". Пики относятся к моментам опроса."};
    }
 }
}
