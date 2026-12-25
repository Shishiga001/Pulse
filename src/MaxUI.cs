using System.IO;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Pulse {
 internal partial class MainUI {
    readonly Dictionary<string,bool> keep=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,bool> sharedPrefs=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Dictionary<string,bool>> profiles=new Dictionary<string,Dictionary<string,bool>>(StringComparer.OrdinalIgnoreCase);
    string profile="";
    void UseProfile(string path){
        path=path??"";
        if(String.Equals(path,profile,StringComparison.OrdinalIgnoreCase))return;
        profile=path;
        LoadRules();
    }
    void ReadProfiles(IEnumerable<string> lines){
        foreach(var row in lines){
            if(row.StartsWith("@smart|")){
                var parts=row.Split('|');
                if(parts.Length==4&&(parts[3]=="0"||parts[3]=="1"))SmartRules(parts[1])[parts[2]]=parts[3]=="1";
                continue;
            }
            if(row.StartsWith("@tuned|")){
                var parts=row.Split('|');
                if(parts.Length==4&&parts[2].Length>0&&new[]{"W","G","P"}.Contains(parts[3]))tuned[parts[1]]=parts[2]+"|"+parts[3];
                continue;
            }
            if(row.StartsWith("@cores|")){
                var parts=row.Split('|');
                if(parts.Length==3&&new[]{"J","L","JL"}.Contains(parts[2]))cores[parts[1]]=parts[2];
                continue;
            }
            if(row.StartsWith("@pin|")&&row.Length>5){pinned.Add(row.Substring(5));continue;}
            if(row.StartsWith("@seen|")){
                var parts=row.Split('|');
                if(parts.Length==3)stamps[parts[1]]=parts[2];
                continue;
            }
            if(row.Length>2&&(row[0]=='+'||row[0]=='-')){
                sharedPrefs[row.Substring(1)]=row[0]=='+';continue;
            }
            if(!row.StartsWith("@game|"))continue;
            var fields=row.Split('|');
            if(fields.Length!=3||fields[2].Length<2)continue;
            Dictionary<string,bool> custom;
            if(!profiles.TryGetValue(fields[1],out custom))
                profiles[fields[1]]=custom=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
            custom[fields[2].Substring(1)]=fields[2][0]=='+';
        }
        foreach(var p in sharedPrefs)keep[p.Key]=p.Value;
    }
    IEnumerable<string> ProfileLines(){
        foreach(var game in smartRules)foreach(var pair in game.Value)
            yield return "@smart|"+game.Key+"|"+pair.Key+"|"+(pair.Value?"1":"0");
        foreach(var c in tuned)yield return "@tuned|"+c.Key+"|"+c.Value;
        foreach(var c in cores)yield return "@cores|"+c.Key+"|"+c.Value;
        foreach(var key in pinned)yield return "@pin|"+key;
        foreach(var item in stamps)yield return "@seen|"+item.Key+"|"+item.Value;
        foreach(var pair in sharedPrefs)yield return (pair.Value?"+":"-")+pair.Key;
        foreach(var entry in profiles)foreach(var pair in entry.Value)
            yield return "@game|"+entry.Key+"|"+(pair.Value?"+":"-")+pair.Key;
    }
    readonly Dictionary<string,CheckBox> marks=new Dictionary<string,CheckBox>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,TextBlock> actions=new Dictionary<string,TextBlock>(StringComparer.OrdinalIgnoreCase);
    bool maximum,forceOnce,inMaximumDialog,continueStart;

    void ShowMissed(){
        try{
            if(!File.Exists(Maximum.SkippedPath))return;
            string names=String.Join(", ",File.ReadAllLines(Maximum.SkippedPath).Distinct());
            string message="Не удалось открыть повторно — "+names+". Проверь, установлен ли актуальный файл программы.";
            Message(message);
            T("Message").ToolTip=message;
            File.Delete(Maximum.SkippedPath);
        }catch{}
    }
    void ModeHint(){
        if(smart&&On("BgOpt")){
            Message("Умный фон   ·   Ограничения действуют только пока окно игры активно. Программы остаются открытыми.");return;
        }
        if(maximum&&On("BgOpt")&&SavedComponentsOnly){
            Message("Обычные приложения останутся открытыми. Список оверлеев доступен через «Процессы».");return;
        }
        if(maximum&&On("BgOpt")&&trayEnd&&!forceOnce){
            Message("Фон без окна и без галочки завершится принудительно. Сохрани данные до запуска.");return;
        }
        Message(maximum&&On("BgOpt") ?
            (forceOnce?"Принудительное закрытие включено на один сеанс. Сохрани данные перед запуском.":"Галочка оставляет программу или компонент как есть. Проверь «К закрытию» перед запуском.") :
            "Программы останутся открытыми. При выходе из Pulse настройки тоже восстановятся.");
    }
    void ModeDetails(){
        foreach(string name in new[]{"Standard","Smart","MaxMode"}){
            bool active=name==(maximum?"MaxMode":smart?"Smart":"Standard");
            B(name).Background=Hardware.ColorOf(active?"#34412D":"#1B1E23");
            B(name).Foreground=Hardware.ColorOf(active?"#BDF966":"#BDC4CB");
        }
        T("BgTitle").Text=maximum?"Приложения и оверлеи":smart?"Умный фон":"Фоновые приложения";
        B("Edit").Content=maximum?"Процессы":smart?"Нагрузка":"Настроить";
        if(smart&&On("BgOpt"))T("BgDetail").Text="По нагрузке на CPU   ·   "+(SmartEco?"EcoQoS и E-ядра":"EcoQoS")+"   ·   Без закрытия";
        C("BgOpt").ToolTip=maximum?"Закрыть приложения без галочки":"Снизить приоритет фоновых процессов";
        System.Windows.Automation.AutomationProperties.SetName(C("BgOpt"),T("BgTitle").Text);
        if(maximum){
            T("BgDetail").Text=!On("BgOpt")?"Приложения останутся открытыми":
                SavedComponentsOnly?"Только компоненты  ·  Обычные приложения останутся открытыми":
                forceOnce?"Без галочки — завершить через 5 секунд":(autoNew?"Автовыбор":"Ручной выбор")+(trayEnd?"  ·  Включая фон без окон":"") + "  ·  Компоненты — "+FeatureFlags(profile).Length;
        }
    }

    Inventory scan;
    readonly List<Action> videoRefresh=new List<Action>();
    bool loadingVideo;
    readonly Dictionary<string,Border> appRows=new Dictionary<string,Border>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,bool> draft=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
    readonly string[] filters={"AllApps","ClosingApps","KeepApps","Extras","LockedApps"};
    bool autoNew,trayEnd,byName,byVideo,reversed;
    int filter;
    static string SizeLabel(long bytes) {
        return bytes>=1073741824? (bytes/1073741824.0).ToString("0.0")+" ГБ" : Math.Max(1,bytes/1048576)+" МБ";
    }
    static TextBlock Label(string text,double size,string colour){
        return new TextBlock{Text=text,FontSize=size,Foreground=Hardware.ColorOf(colour),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    static T At<T>(Grid grid,T item,int col) where T:UIElement {
        Grid.SetColumn(item,col);grid.Children.Add(item);return item;
    }
    void SetupMaxControls(){
        foreach(var name in filters){
            string current=name;
            B(name).Click+=delegate{filter=Array.IndexOf(filters,current);CountApps();Get<ScrollViewer>("Scroll").ScrollToTop();};
        }
        B("SortName").Click+=delegate{reversed=byName&&!reversed;byName=true;byVideo=false;CountApps();};
        B("SortMemory").Click+=delegate{reversed=!byName&&!byVideo&&!reversed;byName=byVideo=false;CountApps();};
        B("SortVideo").Click+=delegate{reversed=byVideo&&!reversed;byName=false;byVideo=true;CountApps();};
        B("RefreshApps").Click+=delegate{RefreshApps();};
        B("Suggest").Click+=delegate{
            ResetPreset();componentsOnly=false;
            foreach(var a in scan.Apps.Where(a=>!a.Locked)){
                bool saved;
                marks[a.Key].IsChecked=a.AutoKeep || (keep.TryGetValue(a.Key,out saved)&&saved);
            }
            C("AutoNew").IsChecked=true;
            C("TrayEnd").IsChecked=true;
            C("Force").IsChecked=false;
            Get<TextBox>("FindApp").Clear();filter=0;CountApps();
        };
        C("TrayEnd").Click+=delegate{CountApps();};
        C("AutoNew").Click+=delegate{CountApps();};
        Get<TextBox>("FindApp").TextChanged+=delegate{if(inMaximumDialog && scan!=null)CountApps();};
    }
    void MarkAll(bool value){
        ResetPreset();componentsOnly=false;
        foreach(var c in marks.Values)c.IsChecked=value;
        filter=0;Get<TextBox>("FindApp").Clear();
        CountApps();
    }
    bool DefaultKeep(DesktopApp a) {
        bool on;
        if(pinned.Contains(a.Key))return true;
        if(SavedComponentsOnly&&a.Component==null)return true;
        return keep.TryGetValue(a.Key,out on)?on:a.AutoKeep;
    }
    bool CloseOnStart(DesktopApp a) {
        if(a.Locked||a.Component!=null||DefaultKeep(a))return false;
        // An unseen app never gets forced out simply because the automatic rule matched.
        return keep.ContainsKey(a.Key) || (autoNew && a.Entry.HadWindow);
    }
    void CountApps(){
        if(scan==null || !inMaximumDialog)return;PresetChanges();
        long bytes=0,video=0;int closing=0,locked=0,hidden=0,extras=0,risks=0;bool measured=false;
        var list=Get<StackPanel>("Items");
        string query=Get<TextBox>("FindApp").Text.Trim();
        T("FindHint").Visibility=(query.Length==0?Visibility.Visible:Visibility.Hidden);
        var ordered=byName ? scan.Apps.OrderBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase) : byVideo?scan.Apps.OrderByDescending(a=>a.Video):scan.Apps.OrderByDescending(a=>a.Memory);
        IEnumerable<DesktopApp> rows=ordered;
        if(reversed)rows=rows.Reverse();
        var visible=new List<Border>();
        if(byVideo)rows=rows.OrderBy(a=>a.Video<0);
        foreach(var a in (!byName&&!byVideo&&!reversed?rows.OrderBy(x=>x.Locked?2:x.Component!=null?0:1):rows)){
            string path=a.Key;
            bool retained=a.Locked||marks[path].IsChecked==true;
            bool feature=a.Component!=null;
            if(a.Extra)extras++;
            bool forced=!feature&&(On("Force")||(!a.Entry.HadWindow&&On("TrayEnd")));
            bool closes=!retained&&(feature||a.Entry.HadWindow||forced);
            if(a.Locked)locked++;
            else {
                if(closes){if(CareNote(a)!=null)risks++;closing++;bytes+=a.Memory;if(a.Video>=0){measured=true;video+=a.Video;}}
                if(!retained&&!closes)hidden++;
                var label=actions[path];
                label.Foreground=Hardware.ColorOf(retained?"#BDF966":forced?"#FFB28F":closes?"#FFD29C":"#ADB8C6");
                label.Text=retained?"Оставить":feature?"Отключить":forced?"Завершить":closes?"Закрыть":"Нет окна";
            }
            if((filter==1&&!closes)||(filter==2&&(closes||a.Locked))||(filter==3&&!a.Extra)||(filter==4&&!a.Locked))continue;
            if(query.Length>0 && (path+" "+a.Entry.Exe+" "+a.Title+" "+a.Note).IndexOf(query,StringComparison.OrdinalIgnoreCase)<0 &&
               !a.Members.Any(m=>m.Id.ToString().Contains(query)))continue;
            visible.Add(appRows[path]);
        }
        int count=scan.Apps.Count;
        var totals=new[]{count,closing,count-locked-closing,extras,locked};
        string[] titles={"Все","К закрытию","Оставить","Компоненты","Защищены"};
        for(int i=0;i<filters.Length;i++){
            var tab=B(filters[i]);tab.Content=titles[i]+"  "+totals[i];
            tab.Foreground=Hardware.ColorOf(filter==i?"#C5F68D":"#B4BDC8");
            tab.Background=Hardware.ColorOf(filter==i?"#34432E":"#272D34");
        }
        B("SortName").Content="ПРИЛОЖЕНИЕ"+(byName?(reversed?"  ↓":"  ↑"):"");
        B("SortVideo").Content="ВИДЕОПАМЯТЬ"+(byVideo?(reversed?"  ↑":"  ↓"):"");
        B("SortVideo").Foreground=Hardware.ColorOf(byVideo?"#BEFA69":"#ADB3BE");
        B("SortMemory").Content="ОЗУ"+(!byName&&!byVideo?(reversed?"  ↑":"  ↓"):"");
        B("SortMemory").Foreground=Hardware.ColorOf(byName||byVideo?"#ADB3BE":"#BEFA69");
        B("SortName").Foreground=Hardware.ColorOf(!byName?"#ADB3BE":"#BEFA69");
        T("Counts").Text=closing==0?"К закрытию ничего не выбрано":"Выбрано — "+closing+"   ·   ОЗУ "+VideoLabel(bytes)+(measured?"   ·   VRAM "+VideoLabel(video):"");
        T("Counts").ToolTip="Сумма показаний процессов, включая общую память. Она не равна объёму, который освободится.";
        T("MaxHelp").Foreground=Hardware.ColorOf(risks>0||On("Force")||On("TrayEnd")?"#FFD099":"#ADB3BE");
        T("MaxHelp").Text=On("Force")?"Через 5 секунд отмеченные к закрытию процессы могут потерять данные.":
            On("TrayEnd")?"Программы без окон и галочек будут завершены принудительно.":
            risks>0?"Проверь важные программы в списке закрытия — "+risks+". Сохрани изменения.":hidden!=0?"Без окна останутся работать — "+hidden+". Для завершения включи «Закрывать без окон».":"Галочка оставляет приложение открытым. Стрелка раскрывает процессы.";
        if(visible.Count!=list.Children.Count || !list.Children.Cast<UIElement>().SequenceEqual(visible)){
            list.Children.Clear();foreach(var row in visible)list.Children.Add(row);
        }
        if(visible.Count==0&&list.Children.Count==0)list.Children.Add(new TextBlock{
            Text=query.Length>0?"Совпадений нет. Измени запрос.":"В этой группе нет приложений.",
            Margin=new Thickness(10,30,0,0),Foreground=Hardware.ColorOf("#BEC6CF"),HorizontalAlignment=HorizontalAlignment.Center});
    }
    static string VideoLabel(long bytes){
        if(bytes<0)return "—";
        if(bytes==0)return "0 МБ";
        if(bytes<1048576)return "<1 МБ";
        return SizeLabel(bytes);
    }
    Border MakeRow(DesktopApp a,bool retained) {
        string path=a.Key;
        var stack=new StackPanel();
        var top=new DockPanel{Height=52};
        var extra=new StackPanel{Visibility=Visibility.Collapsed,Margin=new Thickness(45,0,24,10)};
        var arrow=new Button{Width=34,Height=32,Padding=new Thickness(0),Margin=new Thickness(0,0,7,0),
            FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=12,Content="\uE70D",ToolTip="Путь и процессы",Background=Hardware.ColorOf("#303640")};
        DockPanel.SetDock(arrow,Dock.Right);top.Children.Add(arrow);
        arrow.Click+=delegate{
            bool expand=extra.Visibility!=Visibility.Visible;
            if(expand && extra.Children.Count==0){
                var exe=Label(a.Component==null?a.Entry.Exe:ComponentHint(a),12,"#D0D9DF");exe.TextWrapping=TextWrapping.Wrap;exe.Margin=new Thickness(0,2,0,7);
                extra.Children.Add(exe);
                foreach(var m in a.Members.OrderByDescending(m=>m.Memory)){
                    string parent=String.IsNullOrEmpty(m.Owner)?"":"   ·   Родитель  "+m.Owner+".exe";
                    var d=Label("",12,"#AAB5C1");
                    Action updateDetail=delegate{
                        d.Text="PID "+m.Id+"     "+SizeLabel(m.Memory)+" ОЗУ   ·   "+(loadingVideo?"…":VideoLabel(m.Video))+" VRAM   ·   "+(m.Visible?"Окно":"Фон")+parent;
                    };
                    updateDetail();
                    if(loadingVideo)videoRefresh.Add(updateDetail);
                    d.Margin=new Thickness(0,1,0,2);extra.Children.Add(d);
                }
            }
            extra.Visibility=expand?Visibility.Visible:Visibility.Collapsed;
            arrow.Content=expand?"\uE70E":"\uE70D";
        };
        System.Windows.Automation.AutomationProperties.SetName(arrow,"Путь и процессы — "+(a.Title??a.Name));
        var grid=new Grid();
        foreach(double width in new[]{34,243,79,113,119,0})grid.ColumnDefinitions.Add(new ColumnDefinition{Width=width==0?new GridLength(1,GridUnitType.Star):new GridLength(width)});
        var icon=At(grid,new Image{Source=a.Entry.Exe.StartsWith("@")?null:Game.FileTarget(a.Entry.Exe).GetIcon(),Width=23,Height=23,HorizontalAlignment=HorizontalAlignment.Left},0);
        if(icon.Source==null)At(grid,new TextBlock{FontFamily=new FontFamily("Segoe MDL2 Assets"),Text=a.Component==Components.RecordingKey?"\uE714":a.Component==Components.XboxKey?"\uE7FC":"\uE8B7",VerticalAlignment=VerticalAlignment.Center},0);
        var names=At(grid,new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)},1);
        var name=Label(a.Title??(a.Name+".exe"),14,a.Locked?"#C5CCD6":"#F9FAFB");name.FontWeight=FontWeights.SemiBold;
        names.Children.Add(name);
        string sub=a.LockReason??a.Note;
        if(!a.Locked&&a.Component==null&&!a.Entry.HadWindow && a.Note!="Фоновое приложение без окна" && !a.AutoKeep)sub="Без окна · "+sub;
        if(!a.Locked && a.Component==null && !keep.ContainsKey(path) && continueStart)sub="Новое · "+sub;
        string warning=a.Locked?null:ChangedApp(a)?"Файл обновлён · проверь выбор":CareNote(a);
        if(warning!=null)sub=warning;
        var note=Label(sub,12,warning==null?"#AAB4BF":"#FFD099");note.ToolTip=sub;names.Children.Add(note);
        At(grid,Label(a.Keys.Count==0?"—":a.Keys.Count.ToString(),13,"#C2CAD6"),2).HorizontalAlignment=HorizontalAlignment.Center;
        var mem=At(grid,new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(23,0,6,0)},3);
        mem.Children.Add(Label(a.Members.Count>0?SizeLabel(a.Memory):"—",13,"#DAE0E7"));
        if(a.Members.Count>0)mem.Children.Add(new Border{Width=76,Height=3,HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(2),Margin=new Thickness(0,5,0,0),
            Background=Hardware.ColorOf("#414751"),Child=new Border{HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(2),
            Width=Math.Max(2,76.0*a.Memory/Math.Max(1,scan.Apps.Max(x=>x.Memory))),Background=Hardware.ColorOf(a.Locked?"#6C7884":"#9FC881")}});
        var video=At(grid,new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(16,0,2,0)},4);
        video.ToolTip="Выделенная видеопамять по счётчикам Windows. «—» означает, что данных нет.";
        Action updateVideo=delegate{
            video.Children.Clear();
            video.Children.Add(Label(loadingVideo&&a.Members.Count>0?"…":VideoLabel(a.Video),13,a.Video<0?"#87929F":"#C5E6FC"));
            if(a.Video>=0)video.Children.Add(new Border{Width=76,Height=3,HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(2),Margin=new Thickness(0,5,0,0),
                Background=Hardware.ColorOf("#414751"),Child=new Border{HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(2),
                Width=Math.Max(0,76.0*a.Video/Math.Max(1,scan.Apps.Max(x=>x.Video))),Background=Hardware.ColorOf("#7EC8FA")}});
        };
        updateVideo();
        if(loadingVideo)videoRefresh.Add(updateVideo);
        var action=At(grid,Label("Защищено",13,"#9DAEBF"),5);
        action.HorizontalAlignment=HorizontalAlignment.Right;action.Margin=new Thickness(0,0,16,0);
        if(a.Locked){
            var pad=new DockPanel{ToolTip=a.LockReason};
            pad.Children.Add(new TextBlock{Text="\uE72E",FontFamily=new FontFamily("Segoe MDL2 Assets"),Width=46,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Foreground=Hardware.ColorOf("#94A1AD")});
            pad.Children.Add(grid);top.Children.Add(pad);
        }else{
            actions[path]=action;
            var box=new CheckBox{Content=grid,IsChecked=retained,Style=(Style)w.FindResource("KeepMark"),ToolTip="Галочка — оставить без изменений. "+(a.Component==null?path:ComponentHint(a))};
            System.Windows.Automation.AutomationProperties.SetName(box,"Оставить — "+name.Text+" · "+sub);
            box.Click+=delegate{CountApps();};
            marks.Add(path,box);top.Children.Add(box);
        }
        stack.Children.Add(top);stack.Children.Add(extra);
        return new Border{Background=Hardware.ColorOf(a.Locked?"#21262C":"#282E35"),CornerRadius=new CornerRadius(9),Child=stack,Margin=new Thickness(0,0,5,4)};
    }
    string ComponentHint(DesktopApp a){
        if(a.Component==Components.NvidiaKey)return "Pulse использует штатный переключатель NVIDIA App. Во время игры не будет Alt+Z, фильтров и повторов. При активном кодировании изменение пропускается.";
        if(a.Component==Components.XboxKey)return "Pulse закроет панель Xbox и приостановит её запуск с геймпада. Если панель была запущена, Pulse откроет её после игры.";
        return "На время игры Pulse отключит фоновую запись и захват Windows для текущего пользователя, затем вернёт исходные значения.";
    }
    void RefreshApps(){
        try{
            foreach(var kv in marks)draft[kv.Key]=kv.Value.IsChecked==true;
            var counters=VideoCounters.Begin();
            scan=Maximum.Inspect(selected==null?0:selected.Id,selected==null?null:selected.Path);
            Components.AddRows(scan,selected==null?null:selected.Path);
            foreach(var app in scan.Apps.Where(a=>pinned.Contains(a.Key)&&!a.Locked))
                app.LockReason="Оставлять всегда · измени в «Профили»";
            videoRefresh.Clear();
            loadingVideo=!counters.IsCompleted;
            if(!loadingVideo)VideoCounters.Assign(scan,counters.Result);
            else {
                var target=scan;
                counters.ContinueWith(task=>w.Dispatcher.BeginInvoke(new Action(delegate{
                    if(!inMaximumDialog || scan!=target)return;
                    loadingVideo=false;
                    VideoCounters.Assign(target,task.Result);
                    foreach(var render in videoRefresh)render();
                    videoRefresh.Clear();
                    CountApps();
                })));
            }
            marks.Clear();actions.Clear();appRows.Clear();
            foreach(var a in scan.Apps){
                bool retained;
                if(!draft.TryGetValue(a.Key,out retained))
                    retained=chosenPreset==null?DefaultKeep(a):PresetKeep(chosenPreset,a,ExplicitKeep(a));
                appRows[a.Key]=MakeRow(a,retained);
            }
            int included=scan.Apps.Sum(a=>a.Keys.Count);
            T("DialogHelp").Text=continueStart?reviewReason+"   ·   Галочка оставит без изменений   ·   Сохрани открытые документы":"В списке "+included+" из "+scan.Total+" процессов   ·   Галочка оставит без изменений   ·   "+(profile.Length==0?"Общие настройки":"Выбор для этой игры");
            T("DialogHelp").ToolTip="Windows — "+scan.Windows+"   ·   Службы и другие сеансы — "+scan.Outside+"   ·   Нет доступа — "+scan.Unavailable;
            CountApps();
        }catch(Exception e){Hide();Message("Не удалось обновить список. "+e.GetBaseException().Message);}
    }
    void ShowMaximum(bool start){
        ResetPreset();
        reviewFile=FileMark(profile);scan=null;marks.Clear();draft.Clear();filter=start?1:0;reversed=byName=byVideo=false;
        string caption=profile.Length==0?"Фоновые процессы":"Для "+Path.GetFileName(profile);
        if(caption.Length>28)caption=caption.Substring(0,25)+"…";
        Dialog(false,start?"План запуска":caption,"",start?"Применить и запустить":"Сохранить");
        T("DialogTitle").ToolTip=profile;
        if(start&&selected!=null)T("DialogTitle").Text="План · "+selected.Name+".exe";
        inMaximumDialog=true;continueStart=start;
        Get<Border>("Sheet").Width=890;
        Get<StackPanel>("TopTools").Visibility=Get<StackPanel>("MaxSummary").Visibility=Visibility.Visible;
        Get<Grid>("MaxTools").Visibility=Get<Border>("MaxForce").Visibility=Visibility.Visible;
        Get<TextBox>("FindApp").Clear();
        var sc=Get<ScrollViewer>("Scroll");sc.Height=sc.MaxHeight=280;
        C("Force").IsChecked=forceOnce;C("AutoNew").IsChecked=autoNew;C("TrayEnd").IsChecked=trayEnd;
        RefreshApps();
    }
    void AcceptMaximum(){
        if(!RememberReview())return;
        Dictionary<string,bool> target=sharedPrefs;
        if(profile.Length>0&&!profiles.TryGetValue(profile,out target))
            profiles[profile]=target=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
        SaveMarks(target);
        smart=false;maximum=true;forceOnce=On("Force");autoNew=On("AutoNew");trayEnd=On("TrayEnd");C("BgOpt").IsChecked=true;
        if(profile.Length==0){commonAuto=autoNew;commonTray=trayEnd;}
        else {target[AutoRule]=autoNew;target[TrayRule]=trayEnd;}
        Hide();Idle();ModeHint();WritePrefs();
        if(continueStart)StartOrStop();
    }
 }
}
