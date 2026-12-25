using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace Pulse {
 internal partial class MainUI {
    bool smart,showingSmart,smartLoading;
    int smartRequest;
    const string EcoKey="@efficient";
    readonly Dictionary<string,Dictionary<string,bool>> smartRules=new Dictionary<string,Dictionary<string,bool>>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,bool> smartDraft=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
    CheckBox smartEco;
    TextBlock smartInfo;
    StackPanel smartRows;
    Button rescan;
    Dictionary<string,bool> SmartRules(string game){
        Dictionary<string,bool> rules;
        if(!smartRules.TryGetValue(game,out rules))smartRules[game]=rules=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
        return rules;
    }
    Dictionary<string,bool> SmartEffective(){
        var rules=new Dictionary<string,bool>(SmartRules(""),StringComparer.OrdinalIgnoreCase);
        foreach(var pair in SmartRules(profile))rules[pair.Key]=pair.Value;
        return rules;
    }
    bool SmartEco{get{bool value;return cpuMap!=null&&(!SmartEffective().TryGetValue(EcoKey,out value)||value);}}
    IEnumerable<string> SmartLines(){
        foreach(string name in SmartPolicy.Browsers)if(allowed.Contains(name))yield return "="+name;
        foreach(var pair in SmartEffective())if(pair.Key!=EcoKey)yield return (pair.Value?"+":"-")+pair.Key;
        foreach(string path in pinned)yield return "-"+path;
    }
    void ReadSmartStatus(){
        try{
            if(!File.Exists(ready+".live"))return;
            string[] lines=File.ReadAllLines(ready+".live");
            if(lines.Length>0)T("BgDetail").Text=lines[0];
            T("BgDetail").ToolTip=lines.Length>1?lines[1]:null;
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void CleanSmartFiles(){
        if(ready!=null)foreach(string suffix in new[]{".live",".rules"})try{File.Delete(ready+suffix);}catch{}
    }
    void CloseSmart(){
        if(!showingSmart)return;
        showingSmart=smartLoading=false;smartRequest++;
        smartRows=null;smartInfo=null;rescan=null;smartEco=null;smartDraft.Clear();
    }
    void ShowSmart(){
        if(Busy)return;
        var list=Dialog(false,"Умный фон", (profile.Length==0?"Общие настройки":PinName(profile))+
            "   ·   Галочка разрешает временно ограничить процесс при устойчивой нагрузке на CPU. Программы остаются открытыми.","Сохранить и выбрать");
        showingSmart=true;
        Get<Border>("Sheet").Width=872;
        Get<ScrollViewer>("Scroll").MaxHeight=432;
        smartEco=CoreOption(list,"Переносить активный фон на E-ядра",cpuMap==null?"Два класса ядер не обнаружены. Доступны приоритет и EcoQoS.":
            "Снижаем приоритет после двух замеров. При уходе из игры возвращаем исходные параметры.",cpuMap!=null,SmartEco);
        var head=new DockPanel{Margin=new Thickness(3,5,4,8)};
        rescan=FpsButton("Измерить снова");rescan.Click+=delegate{ScanSmart();};
        DockPanel.SetDock(rescan,Dock.Right);head.Children.Add(rescan);
        smartInfo=Label("",13,"#C5F68D");head.Children.Add(smartInfo);list.Children.Add(head);
        var header=SmartGrid();
        string[] labels={"Приложение","CPU","GPU","ОЗУ","VRAM","Ввод-вывод","Авто"};
        for(int i=0;i<labels.Length;i++)At(header,Label(labels[i],12,"#B2BDCA"),i);
        list.Children.Add(header);
        smartRows=new StackPanel();list.Children.Add(smartRows);
        AutoText(list,"По умолчанию разрешены браузеры из стандартного режима. Остальные программы можно добавить вручную. Ввод-вывод включает диск, сеть и устройства. Память и GPU сами по себе не запускают ограничение.",12,"#B7C4D5");
        ScanSmart();
    }
    static Grid SmartGrid(){
        var grid=new Grid{Margin=new Thickness(12,5,8,5)};
        foreach(int width in new[]{224,75,73,90,90,116,55})grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(width,GridUnitType.Star)});
        return grid;
    }
    static string Rate(double value,string unit){return value<0?"—":value.ToString("0.#")+unit;}
    void ScanSmart(){
        if(smartLoading)return;
        int request=++smartRequest;
        string path=profile;int id=selected==null?0:selected.Id;
        smartLoading=true;rescan.IsEnabled=false;
        smartInfo.Text="Измеряем нагрузку…";
        Task.Run(()=>SmartScan.Measure(id,path)).ContinueWith(task=>w.Dispatcher.BeginInvoke(
            new Action(()=>DrawSmart(request,task))));
    }
    void DrawSmart(int request,Task<SmartScan> task){
        if(!showingSmart||request!=smartRequest)return;
        try{
            var data=task.GetAwaiter().GetResult();
            var policy=SmartPolicy.Read(SmartLines());
            smartRows.Children.Clear();
            foreach(var row in data.Rows.OrderByDescending(r=>r.Weight).ThenBy(r=>r.App.Name)){
                var app=row.App;
                string key=app.Key;
                bool pin=pinned.Contains(key);
                bool editable=!pin&&!app.Locked&&!app.AutoKeep&&!app.Extra;
                bool enabled;
                if(!smartDraft.TryGetValue(key,out enabled))enabled=policy.Allows(app);
                var grid=SmartGrid();
                var name=At(grid,new DockPanel(),0);
                var expand=FpsButton("›");expand.Width=22;expand.Padding=new Thickness(0);expand.Margin=new Thickness(0,0,6,0);
                expand.FontSize=18;expand.ToolTip="Нагрузка отдельных процессов";
                AutomationProperties.SetName(expand,"Процессы "+app.Name);
                name.Children.Add(expand);
                var stack=new StackPanel();name.Children.Add(stack);
                stack.Children.Add(Label(app.Name+".exe",14,"#F3F6FB"));
                var reason=Label(pin?"Всегда оставлять":row.Hint,12,row.Weight>=1&&editable?"#FFD090":"#ADB8C7");
                stack.Children.Add(reason);
                stack.ToolTip=key+Environment.NewLine+reason.Text+Environment.NewLine+"Процессов — "+app.Keys.Count;
                At(grid,Label(Rate(row.Cpu," %"),13,"#85E3D0"),1).ToolTip="Доля всего CPU. Самый активный процесс в долях одного логического ядра — "+Rate(row.PeakCore," %");
                At(grid,Label(Rate(row.Gpu," %"),13,"#C4F58D"),2).ToolTip="Самый занятый движок GPU по процессам программы";
                At(grid,Label(SizeLabel(app.Memory),13,"#D0BDFE"),3);
                At(grid,Label(app.Video<0?"—":SizeLabel(app.Video),13,"#9BD6FF"),4);
                At(grid,Label(Rate(row.Io," МБ/с"),13,"#E1E7EF"),5);
                var box=At(grid,new CheckBox{IsChecked=enabled&&editable,IsEnabled=editable,VerticalAlignment=VerticalAlignment.Center},6);
                AutomationProperties.SetName(box,"Разрешить ограничение "+app.Name);
                box.ToolTip=editable?"Только при устойчивой нагрузке":reason.Text;
                box.Click+=delegate{smartDraft[key]=box.IsChecked==true;};
                var group=new StackPanel();group.Children.Add(grid);
                var details=new StackPanel{Visibility=Visibility.Collapsed};
                expand.Click+=delegate{
                    if(details.Children.Count==0)foreach(var p in row.Details.OrderByDescending(x=>x.Cpu)){
                        var line=SmartGrid();
                        At(line,Label("       PID  "+p.Member.Id,12,"#BCC9D9"),0);
                        string[] values={Rate(p.Cpu," %"),Rate(p.Gpu," %"),SizeLabel(p.Member.Memory),
                            p.Member.Video<0?"—":SizeLabel(p.Member.Video),Rate(p.Io," МБ/с")};
                        for(int i=0;i<values.Length;i++)At(line,Label(values[i],12,"#CBD7E4"),i+1);
                        details.Children.Add(line);
                    }
                    bool open=details.Visibility==Visibility.Collapsed;
                    details.Visibility=open?Visibility.Visible:Visibility.Collapsed;
                    expand.Content=open?"⌄":"›";
                };
                group.Children.Add(details);
                smartRows.Children.Add(new Border{Child=group,Background=Hardware.ColorOf("#252B32"),CornerRadius=new CornerRadius(8),Margin=new Thickness(0,0,0,4)});
            }
            smartInfo.Text="Приложений — "+data.Rows.Count+"    ·    Диски всего   "+Rate(data.Disk," МБ/с")+"    ·    Снимок на "+DateTime.Now.ToString("HH:mm:ss");
        }catch(Exception e){
            if(showingSmart&&request==smartRequest)smartInfo.Text="Ошибка замера. "+e.GetBaseException().Message;
        }finally{if(request==smartRequest){smartLoading=false;rescan.IsEnabled=true;}}
    }
    void AcceptSmart(){
        var rules=SmartRules(profile);
        foreach(var pair in smartDraft)rules[pair.Key]=pair.Value;
        if(cpuMap!=null)rules[EcoKey]=smartEco.IsChecked==true;
        smart=true;maximum=forceOnce=false;C("BgOpt").IsChecked=true;
        Hide();Idle();ModeHint();WritePrefs();
    }
 }
}
