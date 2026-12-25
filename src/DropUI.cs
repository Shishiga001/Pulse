using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Shapes;

namespace Pulse {
 internal partial class MainUI {
    bool showingDrops;
    void ReturnToFrames(){
        bool game=fastGame.IsChecked==true,background=slowBackground.IsChecked==true;
        ShowFps();fastGame.IsChecked=game;slowBackground.IsChecked=background;
    }
    static string Millis(double ms){return ms.ToString("0.0")+" мс";}
    static string AtTime(double t){return t.ToString("0.00")+" с";}
    static string ValueOf(int value,string suffix){return value<0?"—":value+suffix;}
    static string CompareValue(int value,int baseline,string suffix){
        return ValueOf(value,suffix)+(baseline>=0&&value>=0?"  /  "+baseline:"");
    }
    static void EventPanel(StackPanel panel,DropReport report,DropEvent item){
        panel.Children.Clear();
        var title=AutoText(panel,AtTime(item.At)+"    ·    "+Millis(item.Ms)+"    ·    "+item.Title,15,"#FFE0AE");
        title.FontWeight=FontWeights.SemiBold;
        var s=item.Sensor;
        if(s!=null){
            var grid=AutoGrid(panel,12,10,12,12,13,13);
            Metric(grid,0,"Поток игры",Percent(s.Hot),"#8BDFCF");
            Metric(grid,1,"GPU",Percent(s.Gpu),"#C6F98E");
            Metric(grid,2,"Темп. GPU",ValueOf(s.Temp," °C"),"#FFDBA9");
            Metric(grid,3,"VRAM",Percent(s.Vram),"#90D5FF");
            Metric(grid,4,"ОЗУ свободно",ValueOf(s.Free," МБ"),"#CCB7FD");
            Metric(grid,5,"CPU вне игры",Percent(s.Other),"#F2F4FF");
            AutoText(panel,"Чтение страниц в секунду   "+CompareValue(s.Pages,report.TypicalPages,"")+
                "     ·     Обычный CPU вне игры   "+Percent(report.TypicalOther)+
                "     ·     Тепловой лимит GPU   "+(s.Thermal<0?"—":s.Thermal==1?"да":"нет"),12,"#C6D0DC");
        }
        if(item.GpuMs>0)AutoText(panel,"Время работы GPU по PresentMon   "+Millis(item.GpuMs)+
            (report.TypicalGpuMs>0?"    ·    Обычно   "+Millis(report.TypicalGpuMs):""),12,"#B5D9F9");
        AutoText(panel,item.Advice,13,"#DAE6F2");
    }
    void ShowDrops(Frames data,int slot){
        var r=data.Drops;
        if(r==null)return;
        var list=Dialog(false,"Просадки FPS",PinName(profile)+"    ·    Замер "+(slot==0?"А":"Б")+"    ·    "+data.Source+
            "    ·    "+data.Seconds.ToString("0.0")+" с    ·    "+data.Count+" кадров","К замерам");
        showingDrops=true;
        Get<Border>("Sheet").Width=852;
        Get<ScrollViewer>("Scroll").MaxHeight=477;
        B("Cancel").Visibility=Visibility.Collapsed;B("Accept").Focus();
        var metrics=AutoGrid(list,10,10,10,11,10);
        Metric(metrics,0,"Средний FPS",data.Average.ToString("0.0"),"#BDF966");
        Metric(metrics,1,"1% low",data.Low.ToString("0.0"),"#A2D8FF");
        Metric(metrics,2,"P99",Millis(data.P99),"#D0BCFF");
        Metric(metrics,3,"Макс. кадр",Millis(r.Peaks.Max()),"#FFD69D");
        Metric(metrics,4,"Эпизоды",r.Groups.ToString(),"#FFFFFF");
        var chart=new UniformGrid{Rows=1,Height=66,Margin=new Thickness(0,8,0,1)};
        list.Children.Add(chart);
        var bars=new List<Rectangle>();
        var buttons=new List<Button>();
        var detail=new StackPanel();
        Action<DropEvent> select=chosen=>{
            int highlight=chosen==null?-1:Math.Min(r.Peaks.Length-1,(int)(chosen.At/r.Seconds*r.Peaks.Length));
            for(int i=0;i<bars.Count;i++)bars[i].Fill=Hardware.ColorOf(i==highlight?"#BDF966":
                r.Peaks[i]>=r.Threshold?"#FFB579":"#599AC5");
            for(int i=0;i<buttons.Count;i++){
                bool on=r.Worst[i]==chosen;
                buttons[i].Background=Hardware.ColorOf(on?"#36482E":"#2A323B");
                buttons[i].Foreground=Hardware.ColorOf(on?"#C9FF91":"#DCE5F0");
            }
            if(chosen!=null)EventPanel(detail,r,chosen);
        };
        double max=r.Peaks.Max();
        for(int i=0;i<r.Peaks.Length;i++){
            int index=i;
            var bar=new Rectangle{Height=Math.Max(1,63*r.Peaks[i]/max),VerticalAlignment=VerticalAlignment.Bottom,
                RadiusX=2,RadiusY=2,Margin=new Thickness(1,0,1,0)};
            var area=new Border{Child=bar,Background=Hardware.ColorOf("#181E24"),
                ToolTip=AtTime(i*r.Seconds/r.Peaks.Length)+"  ·  "+(r.Peaks[i]==0?"Нет кадров":"Пик  "+Millis(r.Peaks[i]))};
            var hit=r.Worst.FirstOrDefault(e=>Math.Min(r.Peaks.Length-1,(int)(e.At/r.Seconds*r.Peaks.Length))==index);
            if(hit!=null){
                area.Cursor=System.Windows.Input.Cursors.Hand;
                area.MouseLeftButtonDown+=delegate{select(hit);};
            }
            bars.Add(bar);chart.Children.Add(area);
        }
        var axis=AutoGrid(list,1,5,1);
        At(axis,Label("0 с",12,"#AAB8C9"),0);
        At(axis,Label("Время кадра   ·   оранжевый от "+Millis(r.Threshold)+"   ·   длинных кадров — "+r.Slow,12,"#D6DEE8"),1).HorizontalAlignment=HorizontalAlignment.Center;
        At(axis,Label(AtTime(r.Seconds),12,"#AAB8C9"),2).HorizontalAlignment=HorizontalAlignment.Right;
        if(r.First!=null){
            var a=r.First;var b=r.Last;
            var trend=AutoText(list,"Конец к началу    ·    FPS  "+Frames.Difference(b.Average,a.Average)+"    ·    1% low  "+
                Frames.Difference(b.Low,a.Low)+"    ·    P99  "+Frames.Difference(b.P99,a.P99)+"  (меньше лучше)",13,"#B9D7EF");
            trend.ToolTip="Первая и последняя треть записи. Различия могут зависеть от сцены.";
        }
        if(r.Groups>0){
            AutoText(list,"Эпизоды по длительности худшего кадра   ·   показано "+r.Worst.Count+" из "+r.Groups,13,"#E1E9F1");
            var row=new WrapPanel();list.Children.Add(row);
            foreach(var item in r.Worst){
                var button=FpsButton(AtTime(item.At));button.Margin=new Thickness(0,2,6,3);
                button.Padding=new Thickness(9,3,9,3);button.MinWidth=72;
                button.ToolTip=Millis(item.Ms)+"   ·   Длинных кадров — "+item.Count;
                AutomationProperties.SetName(button,AtTime(item.At)+" "+Millis(item.Ms));
                button.Click+=delegate{select(item);};buttons.Add(button);row.Children.Add(button);
            }
            list.Children.Add(new Border{Background=Hardware.ColorOf("#272F37"),Child=detail,
                Margin=new Thickness(0,5,1,5),CornerRadius=new CornerRadius(10),Padding=new Thickness(12,6,12,6)});
        }else AutoText(list,"Длинных кадров по выбранному порогу нет.",15,"#C6F98E");
        select(r.Worst.FirstOrDefault());
        string coverage=data.Source=="CSV"?"Импорт CSV. Показания этого ПК к записи не привязываются.":
            r.SampleCount==0?"Нет сопоставимых меток времени датчиков.":
            "Опрос раз в секунду. Датчики доступны для "+r.Matched+" из "+r.Worst.Count+" показанных эпизодов. Опросов с тепловым лимитом GPU — "+ValueOf(r.ThermalSamples,"")+".";
        AutoText(list,coverage,12,"#B6C5D6");
        AutoText(list,"Совпадение по времени не доказывает причину. Порог — 1,8 × медиана ("+Millis(r.Normal)+"), минимум 20 мс. Паузы до 250 мс объединены. CPU вне игры включает систему и драйверы. Для страниц указаны значение и медиана.",12,"#A8B6C7");
    }
 }
}
