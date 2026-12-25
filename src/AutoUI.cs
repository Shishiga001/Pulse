using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Pulse {
 internal partial class MainUI {
    TextBlock autoStatus;
    static TextBlock AutoText(StackPanel panel,string text,int size,string color){
        var label=Label(text,size,color);
        label.TextWrapping=TextWrapping.Wrap;label.TextTrimming=TextTrimming.None;
        label.Margin=new Thickness(0,3,0,3);
        panel.Children.Add(label);return label;
    }
    static string Percent(int value){return value<0?"—":value+" %";}
    static Grid AutoGrid(StackPanel panel,params int[] weights){
        var grid=new Grid{Margin=new Thickness(0,4,0,4)};
        foreach(int width in weights)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(width,GridUnitType.Star)});
        panel.Children.Add(grid);return grid;
    }
    void ShowAuto(){
        bool chosen=profile.Length>0;
        if(!Busy)LoadFit();
        bool expired=tuned.ContainsKey(profile)&&fit==null;
        var list=Dialog(false,"Автоподбор FPS",chosen?PinName(profile)+"    ·    Режим процессора — "+Trial.Name(fit):
            "Выбери игру на главном экране, чтобы начать.","Готово");
        showingAuto=true;
        Get<Border>("Sheet").Width=764;
        Get<ScrollViewer>("Scroll").MaxHeight=468;
        B("Cancel").Visibility=Visibility.Collapsed;
        B("Accept").Focus();
        const string white="#F4F7FA",soft="#C2CDDA",lime="#BDF966",blue="#90D1FF";
        if(expired)AutoText(list,"Сохранённый режим недоступен. Проверь версию игры и повтори тест.",13,"#FFD090");
        var box=new StackPanel();
        list.Children.Add(new Border{Background=Hardware.ColorOf("#272E36"),Padding=new Thickness(16,10,16,10),
            CornerRadius=new CornerRadius(12),Child=box,Margin=new Thickness(0,0,0,7)});
        Diagnosis d;
        if(findings.TryGetValue(profile,out d)){
            AutoText(box,d.Title,18,lime).FontWeight=FontWeights.SemiBold;
            AutoText(box,d.Detail,13,soft);
            if(d.Count>0){
                var meters=AutoGrid(box,12,10,10,12);
                Metric(meters,0,"Поток игры",Percent(d.Hot),white);
                Metric(meters,1,"GPU",Percent(d.Gpu),white);
                Metric(meters,2,"ОЗУ",Percent(d.Ram),white);
                Metric(meters,3,"Видеопамять",Percent(d.Vram),white);
                meters.ToolTip="Медианы по "+d.Count+" замерам. Для CPU показан самый занятый поток игры. GPU и память измеряются по всему ПК.";
            }
            AutoText(box,d.Advice,13,blue);
        }else{
            AutoText(box,"Что ограничивает FPS",18,lime).FontWeight=FontWeights.SemiBold;
            AutoText(box,"Включи игровой режим и поиграй хотя бы 20 секунд. Здесь появятся оценка нагрузки и рекомендации для твоей игры.",14,soft);
            AutoText(box,"Поток игры     /     Видеокарта     /     ОЗУ     /     Видеопамять",13,blue);
        }
        Trial report;
        if(trials.TryGetValue(profile,out report)){
            if(report.Scores.Count>0){
                var labels=AutoGrid(list,19,10,10,10);
                string[] titles={"Последний тест","Средний FPS","1% low","P99, мс"};
                for(int i=0;i<4;i++)At(labels,Label(titles[i],12,soft),i);
                foreach(var s in report.Scores){
                    var row=AutoGrid(list,19,10,10,10);
                    string color=report.Winner==s.Code?lime:white;
                    At(row,Label(Trial.Name(s.Code),14,color),0);
                    At(row,Label(s.Avg.ToString("0.0"),14,color),1);
                    At(row,Label(s.Low.ToString("0.0"),14,color),2);
                    At(row,Label(s.P99.ToString("0.0"),14,color),3);
                }
            }
            AutoText(list,report.Reason,13,report.Winner==null?"#FFD090":lime);
        }
        AutoText(list,"Сравнить режимы процессора",16,white).FontWeight=FontWeights.SemiBold;
        AutoText(list,"Три прогона каждого варианта — исходные параметры, повышенный приоритет"+
            (cpuMap!=null?" и приоритет с P-ядрами, если они доступны":"")+". При явном выигрыше Pulse запомнит лучший вариант для этой игры. Графика и фон останутся как есть.",13,soft);
        var tools=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,8,0,5)};
        list.Children.Add(tools);
        bool enabled=!Busy&&capture==null&&chosen;
        var start=FpsButton("Начать тест   ·   ~2 мин");
        start.IsEnabled=enabled&&File.Exists(FrameCapture.Tool);
        start.Background=Hardware.ColorOf("#BDFA60");start.Foreground=Hardware.ColorOf("#15200A");
        start.Click+=delegate{StartAuto();};tools.Children.Add(start);
        if(tuned.ContainsKey(profile)){
            var reset=FpsButton("Вернуть ручные настройки");reset.Margin=new Thickness(8,0,0,0);reset.IsEnabled=enabled;
            reset.Click+=delegate{
                if(SetFit(null,null)){trials.Remove(profile);ShowAuto();}
                else autoStatus.Text="Не удалось сохранить сброс.";
            };
            tools.Children.Add(reset);
        }
        autoStatus=AutoText(list,!chosen?"Для теста выбери окно запущенной игры.":Busy?"Останови текущий режим перед тестом.":capture!=null?"Дождись завершения замера.":
            !File.Exists(FrameCapture.Tool)?"Для автоподбора нужен PresentMon из NVIDIA FrameView. Диагностика доступна без него.":
            "Открой нагруженную сцену. "+(FrameCapture.NeedAdmin()?"Подтверди запрос Windows для PresentMon. ":"")+
            "Вернись в игру за 6 секунд и оставайся в той же сцене до конца теста.",13,blue);
    }
 }
}
