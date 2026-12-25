using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly:DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
[assembly:AssemblyTitle("Pulse")]
[assembly:AssemblyProduct("Pulse")]
[assembly:AssemblyVersion("2.0.0.0")]

namespace Pulse {
 internal class Game {
    internal string Path, Name, Identity;
    internal int Id;
    internal long Memory;
    public static Game From(Process p){
        string path=null;
        try {path=p.MainModule.FileName;}catch{}
        return new Game{Name=p.ProcessName,Path=path,Identity=Session.Key(p),Id=p.Id,Memory=p.WorkingSet64};
    }
    public static Game FileTarget(string path) {
        return new Game{Path=path,Name=System.IO.Path.GetFileNameWithoutExtension(path)};
    }
    public ImageSource GetIcon() {
        try {
            if(Path!=null)using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(Path)) {
                return Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromWidthAndHeight(32,32));
            }
        } catch{}
        return null;
    }
 }
 internal partial class MainUI {
    Window w;
    Hardware sensors;
    Game selected;
    Process worker;
    EventWaitHandle stop;
    string ready;
    string preference=Path.Combine(Session.Folder,"settings.txt");
    string lastPath;
    bool running,recovery,showingBackground,stopping;
    readonly int myId=Process.GetCurrentProcess().Id,sessionId=Process.GetCurrentProcess().SessionId;
    readonly HashSet<string> allowed=new HashSet<string>(Session.Background,StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,CheckBox> selections=new Dictionary<string,CheckBox>();
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
    int ticks,retries,launchAttempts;
    string workerArgs,pendingExe;
    T Get<T>(string name) where T:class {return (T)w.FindName(name);}
    TextBlock T(string n){return Get<TextBlock>(n);}
    Button B(string n){return Get<Button>(n);}
    CheckBox C(string n){return Get<CheckBox>(n);}
    void Message(string s){T("Message").ToolTip=null;T("Message").Text=s;}
    bool On(string n) {return C(n).IsChecked==true;}
    string Options(){return (On("GameOpt")?"G":"")+(On("BgOpt")?(maximum?(forceOnce?"MF":"M"):"B"):"")+(On("PowerOpt")?"P":"");}
    bool Busy { get {return worker!=null;} }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr handle,int command);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);

    [STAThread] public static int Main(string[] args) {
        if(args.Length>0 && (args[0]=="--guard"||args[0]=="--recover"))return Session.Worker(args);
        using(var mutex=new Mutex(true,@"Local\PulseGame.Window.1",out firstInstance)) {
            if(!firstInstance) {
                try{using(var activate=EventWaitHandle.OpenExisting(ActivationName))activate.Set();}catch{}
                foreach(var p in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName))
                    using(p)if(p.SessionId==Process.GetCurrentProcess().SessionId && p.MainWindowHandle!=IntPtr.Zero){
                        ShowWindowAsync(p.MainWindowHandle,9);SetForegroundWindow(p.MainWindowHandle);break;
                    }
                return 0;
            }
            try {
                RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
                var app=new Application();
                using(activateWindow=new EventWaitHandle(false,EventResetMode.AutoReset,ActivationName)){
                    var ui=new MainUI();
                    return app.Run(ui.w);
                }
            } catch(Exception e) {
                MessageBox.Show(e.GetBaseException().Message,"Pulse",MessageBoxButton.OK,MessageBoxImage.Error);
                return 2;
            }
        }
    }
    static bool firstInstance;
    internal MainUI() {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
            w=(Window)XamlReader.Load(stream);
        double scale=Math.Min(1,Math.Min((SystemParameters.WorkArea.Height-12)/w.Height,(SystemParameters.WorkArea.Width-12)/w.Width));
        w.Height*=scale;w.Width*=scale;
        w.SourceInitialized+=delegate{int value=2;DwmSetWindowAttribute(new WindowInteropHelper(w).Handle,33,ref value,4);};
        Get<Image>("Landscape").Source=Hardware.Landscape();
        sensors=new Hardware(Get<Panel>("Meters"));
        T("Device").Text=sensors.Name;
        ReadPrefs();SetupMaxControls();SetupLibrary();SetupPresets();SetupProfiles();
        B("Fps").Click+=delegate{ShowFps();};
        B("Tune").Click+=delegate{ShowAuto();};
        C("GameOpt").Click+=delegate{
            manualPriority=On("GameOpt");
            if(tuned.Remove(profile))trials.Remove(profile);
            fit=null;
        };
        foreach(var id in new[]{"Min","Quit","Tray","Browse","RefreshApps","GameOpt","BgOpt","PowerOpt","Record","TrayEnd","Force","AutoNew"}){
            var control=Get<Control>(id);
            System.Windows.Automation.AutomationProperties.SetName(control,Convert.ToString(control.ToolTip)??id);
        }
        System.Windows.Automation.AutomationProperties.SetName(Get<TextBox>("FindApp"),"Поиск приложений");
        System.Windows.Automation.AutomationProperties.SetName(Get<TextBox>("GameQuery"),"Поиск по названию или пути");
        B("Standard").Click+=delegate{smart=maximum=forceOnce=false;WritePrefs();Idle();ModeHint();};
        B("Smart").Click+=delegate{ShowSmart();};
        B("MaxMode").Click+=delegate{ShowMaximum(false);};
        B("KeepAll").Click+=delegate{MarkAll(true);};
        B("KeepNone").Click+=delegate{MarkAll(false);};
        C("Force").Click+=delegate{CountApps();};
        Get<Grid>("Header").MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
            if(e.LeftButton==MouseButtonState.Pressed) w.DragMove();
        };
        B("Quit").Click+=delegate{w.Close();};
        B("Min").Click+=delegate{w.WindowState=WindowState.Minimized;};
        B("Tray").Click+=delegate{HideToTray();};
        B("Choose").Click+=delegate{ShowPicker();};
        B("Browse").Click+=delegate{Browse();};
        B("Go").Click+=delegate{StartOrStop();};
        B("Edit").Click+=delegate{if(maximum)ShowMaximum(false);else if(smart)ShowSmart();else BackgroundPicker();};
        B("Cancel").Click+=delegate{Hide();};
        B("Accept").Click+=delegate{
            if(showingDrops){ReturnToFrames();return;}
            if(showingSmart){AcceptSmart();return;}
            if(showingAuto){Hide();return;}
            if(showingFps){AcceptFps();return;}
            if(showingProfiles){AcceptProfiles();return;}
            if(showingHistory){Hide();return;}if(inMaximumDialog){AcceptMaximum();return;}
            if(!showingBackground){Hide();Browse();return;}
            allowed.Clear();
            foreach(var pair in selections)if(pair.Value.IsChecked==true)allowed.Add(pair.Key);
            Hide();WritePrefs();Details();
        };
        foreach(string name in new[]{"GameOpt","BgOpt","PowerOpt"})C(name).Click+=delegate{WritePrefs();Details();ModeHint();};
        w.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(Get<Grid>("Modal").Visibility!=Visibility.Visible)return;
            if(e.Key==Key.Escape){if(showingDrops)ReturnToFrames();else Hide();e.Handled=true;}
            if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control&&(inMaximumDialog||showingPicker||showingProfiles&&pinPage)){
                var input=Get<TextBox>(inMaximumDialog?"FindApp":"GameQuery");
                input.Focus();input.SelectAll();e.Handled=true;
            }
        };
        w.Closed+=delegate{
            FinishOnClose();
            timer.Stop();
            if(stop!=null)stop.Set();
            DisposeTray();
            sensors.Shutdown();
            if(probeHardware!=null)probeHardware.Shutdown();
        };
        var targets=Games();
        Game initial=targets.FirstOrDefault(x=>Same(x.Path,lastPath));
        if(initial==null && !String.IsNullOrEmpty(lastPath) && File.Exists(lastPath))initial=Game.FileTarget(lastPath);
        
        Select(initial);
        ModeHint();
        timer.Tick+=delegate{Tick();};timer.Start();
        if(File.Exists(Session.FileName)) Recover();else ShowMissed();
    }

    static bool Same(string a,string b){return !String.IsNullOrEmpty(a) && String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    void ReadPrefs(){
        try{
            var lines=File.ReadAllLines(preference);
            if(lines.Length<3)return;
            lastPath=lines[0];commonAuto=autoNew=lines.Contains("@auto");commonTray=trayEnd=lines.Contains("@tray");
            maximum=lines.Length>3 && lines[3]=="maximum";
            smart=lines.Length>3 && lines[3]=="smart";
            ReadProfiles(lines.Skip(4));ReadLibrary(lines);
            C("GameOpt").IsChecked=manualPriority=lines[1].Contains("G");
            C("BgOpt").IsChecked=lines[1].Contains("B")||lines[1].Contains("M");
            C("PowerOpt").IsChecked=lines[1].Contains("P");
            allowed.Clear();
            foreach(string n in lines[2].Split(','))if(Session.Allowed(n))allowed.Add(n);
        }catch{}
    }
    void WritePrefs(){SaveSettings();}
    bool SaveSettings() {
        try {
            Directory.CreateDirectory(Session.Folder);
            string options=(manualPriority?"G":"")+Options().Replace("F","").Replace("G","");
            Storage.Settings(preference,new[]{lastPath??"",options,String.Join(",",allowed),maximum?"maximum":smart?"smart":"standard"}.Concat(ProfileLines()).Concat(LibraryLines()).Concat(new[]{commonAuto?"@auto":"@review",commonTray?"@tray":"@windows"}));
            return true;
        }catch{Message("Не удалось сохранить выбор для следующего запуска.");return false;}
    }
    List<Game> Games(){
        var result=new List<Game>();
        var ignored=new[]{"explorer","ShellExperienceHost","StartMenuExperienceHost","ApplicationFrameHost",
            "TextInputHost","SearchHost","SystemSettings","Taskmgr","NVIDIA Overlay","NVIDIA App","GameBar","GameBarFTServer","LockApp","Pulse","ShellHost","dwm","sihost","Widgets"};
        foreach(var p in Process.GetProcesses())using(p)try{
            if(p.Id==myId || p.SessionId!=sessionId || ignored.Contains(p.ProcessName,StringComparer.OrdinalIgnoreCase)
                || p.MainWindowHandle==IntPtr.Zero || String.IsNullOrWhiteSpace(p.MainWindowTitle))continue;
            result.Add(Game.From(p));
        }catch{}
        return result.OrderByDescending(g=>g.Memory).ToList();
    }
    void Select(Game g) {
        selected=g;UseProfile(g==null?null:g.Path);
        LoadFit();
        T("GameName").Text=g==null?"Окно игры или EXE":g.Name+".exe";
        T("GameCaption").Text=g==null?"ИГРА":g.Id==0?"ЗАПУСК ИЗ ФАЙЛА":"ИГРА ЗАПУЩЕНА   ·   PID "+g.Id;
        B("Choose").ToolTip=g==null?"Выбрать окно игры":g.Path??g.Name;
        var image=Get<Image>("GameIcon");
        image.Source=g==null?null:g.GetIcon();
        image.Visibility=image.Source==null?Visibility.Collapsed:Visibility.Visible;
        if(!Busy)Idle();
    }
    void Details() {
        B("Fps").Content=CoreFlags().Length==0?"FPS и ядра":"FPS и ядра   ·   "+CoreFlags().Replace("J","P").Replace("L","E");
        T("ProfileLabel").Text=pinned.Count>0?"Профили   ·   "+pinned.Count+" всегда":"Профили";
        T("BgDetail").ToolTip=null;
        T("GameDetail").Text=On("GameOpt")?"Установить «Выше обычного» и запросить высокую производительность ЦП":"Оставить исходный приоритет";
        if(fit!=null)T("GameDetail").Text="Автоподбор   ·   "+Trial.Name(fit);
        T("BgDetail").Text=!On("BgOpt")?"Приоритет фоновых программ останется прежним":
          allowed.Count==0?"Список пуст. Выберите приложения":"Понизить приоритет и включить экономичный режим  ·  В списке "+allowed.Count;
        ModeDetails();
        Guid power=Power.Current();
        T("PowerDetail").Text=!On("PowerOpt")?"Оставить текущую схему":
            power==Power.Balanced?(Power.Plugged?"На время игры включить «Высокую производительность»":"Сохранить текущую схему при работе от батареи"):
            power==Power.High?"Уже включена высокая производительность":
            power==Guid.Empty?"Не удалось прочитать текущую схему":"Текущая схема сохранится. Меняем только сбалансированную.";
        B("Edit").IsEnabled=!Busy&&On("BgOpt");
    }
    void Lock(bool locked) {
        B("Smart").IsEnabled=B("Tune").IsEnabled=B("Fps").IsEnabled=!locked;
        B("Profiles").IsEnabled=!locked;
        foreach(string n in new[]{"GameOpt","BgOpt","PowerOpt"})C(n).IsEnabled=!locked;
        B("History").IsEnabled=B("Standard").IsEnabled=B("MaxMode").IsEnabled=B("Choose").IsEnabled=B("Browse").IsEnabled=B("Edit").IsEnabled=!locked;
    }
    void Idle(){
        Lock(false);Details();T("Elapsed").Text="";clock.Reset();
        T("State").Text="Готов к запуску";Get<System.Windows.Shapes.Ellipse>("Dot").Fill=Hardware.ColorOf("#ABB5C2");
        B("Go").Background=Hardware.ColorOf("#BDFA60");B("Go").Foreground=Hardware.ColorOf("#15200A");
        B("Go").IsEnabled=true;
        T("ActionIcon").Text="\uE768";
        T("Action").Text=selected==null?"Выбрать игру":selected.Id==0?"Запустить игру и режим":"Включить игровой режим";
        T("Hint").Text=selected==null?"Выбери запущенную игру или укажи её EXE":
            maximum&&On("BgOpt")&&!SavedComponentsOnly?"После игры Pulse попробует открыть программы снова":"После выхода из игры настройки восстановятся";
        if(maximum&&selected!=null)T("Action").Text=selected.Id==0?"Запустить игру на максимуме":"Включить максимальный режим";
    }
    IInputElement previousFocus;
    void Hide(){
        CloseSmart();
        showingDrops=false;
        showingAuto=showingFps=false;
        if(inMaximumDialog){
            scan=null;marks.Clear();actions.Clear();appRows.Clear();draft.Clear();videoRefresh.Clear();
            Get<StackPanel>("Items").Children.Clear();
        }
        inMaximumDialog=false;showingProfiles=showingHistory=showingPicker=false;
        Get<Grid>("Modal").Visibility=Visibility.Collapsed;
        if(previousFocus==null||Keyboard.Focus(previousFocus)!=previousFocus)B("Go").Focus();
        previousFocus=null;
    }
    StackPanel Dialog(bool bg,string title,string hint,string accept) {
        CloseSmart();
        showingDrops=false;
        showingAuto=showingFps=false;
        previousFocus=Keyboard.FocusedElement;
        showingBackground=bg;T("DialogHelp").ToolTip=null;
        showingProfiles=false;
        B("ClearGame").Visibility=Visibility.Collapsed;
        Get<Grid>("ProfileTools").Visibility=T("ProfileInfo").Visibility=Visibility.Collapsed;
        T("GameQueryHint").Text="Поиск по названию, пути или PID";
        Get<Border>("PresetsBar").Visibility=Visibility.Collapsed;
        showingHistory=showingPicker=false;
        Get<StackPanel>("ReportTools").Visibility=Get<StackPanel>("HistoryFilter").Visibility=Get<Border>("GameSearch").Visibility=Visibility.Collapsed;
        B("Cancel").Visibility=Visibility.Visible;
        Get<Border>("Sheet").Width=556;
        Get<StackPanel>("TopTools").Visibility=Get<StackPanel>("MaxSummary").Visibility=Visibility.Collapsed;
        Get<ScrollViewer>("Scroll").Height=Double.NaN;
        Get<Grid>("MaxTools").Visibility=Get<Border>("MaxForce").Visibility=Visibility.Collapsed;
        Get<ScrollViewer>("Scroll").MaxHeight=385;
        Get<ScrollViewer>("Scroll").ScrollToTop();
        T("DialogTitle").ToolTip=null;T("DialogTitle").Text=title;T("DialogHelp").Text=hint;
        B("Accept").Content=accept;
        var list=Get<StackPanel>("Items");list.Children.Clear();
        Get<Grid>("Modal").Visibility=Visibility.Visible;
        KeyboardNavigation.SetTabNavigation(Get<Grid>("Modal"),KeyboardNavigationMode.Cycle);
        B("Cancel").Focus();
        return list;
    }
    void Browse(){
        var dialog=new OpenFileDialog{Title="Выберите EXE-файл самой игры",Filter="Приложения Windows (*.exe)|*.exe",CheckFileExists=true};
        if(dialog.ShowDialog(w)!=true)return;
        if(Same(dialog.FileName,Assembly.GetExecutingAssembly().Location)){Message("Выберите игру, а не само приложение Pulse.");return;}
        lastPath=dialog.FileName;Remember(lastPath);
        Select(Games().FirstOrDefault(t=>Same(t.Path,lastPath))??Game.FileTarget(lastPath));
        WritePrefs();Message("Если игра запускается через лаунчер, выбери окно самой игры после запуска.");
    }
    void BackgroundPicker() {
        var list=Dialog(true,"Фоновые приложения","Понизим приоритет и по возможности включим EcoQoS для отмеченных программ, которые уже запущены. Сними отметку, чтобы добавить исключение.","Сохранить");
        selections.Clear();
        var counts=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        foreach(var p in Process.GetProcesses())using(p)try{
            if(p.SessionId!=sessionId || !Session.Allowed(p.ProcessName))continue;
            int n;counts.TryGetValue(p.ProcessName,out n);counts[p.ProcessName]=n+1;
        }catch{}
        foreach(var name in Session.Background.OrderByDescending(n=>counts.ContainsKey(n)).ThenBy(n=>n)){
            var panel=new DockPanel{Height=39,Margin=new Thickness(4,0,12,0)};
            var toggle=new CheckBox{IsChecked=allowed.Contains(name),ToolTip=name};
            DockPanel.SetDock(toggle,Dock.Right);panel.Children.Add(toggle);selections[name]=toggle;
            var label=new TextBlock{Text=name+".exe",VerticalAlignment=VerticalAlignment.Center,Width=204};
            panel.Children.Add(label);
            panel.Children.Add(new TextBlock{Text=counts.ContainsKey(name)?"Запущено · "+counts[name]:"Не запущено",VerticalAlignment=VerticalAlignment.Center,Foreground=Hardware.ColorOf("#B6BDC9")});
            list.Children.Add(panel);
        }
    }
    void LaunchWorker(string args) {
        workerArgs=args;
        worker=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,args){UseShellExecute=false,CreateNoWindow=true});
        Lock(true);B("Go").IsEnabled=false;
        Get<System.Windows.Shapes.Ellipse>("Dot").Fill=Hardware.ColorOf("#8CCDF6");T("State").Text=recovery?"Восстановление":"Подготовка";
        T("Action").Text=recovery?"Возвращаем настройки…":"Включаем режим…";
    }
    void Recover(){
        recovery=true;
        try {LaunchWorker("--recover");}
        catch(Exception e){
            B("Go").IsEnabled=true;
            T("Action").Text="Повторить восстановление";
            Message("Ошибка восстановления. "+e.Message);
        }
    }
    void StartOrStop(){
        if(!Busy&&capture!=null){Message("Дождись завершения контрольного замера FPS.");return;}
        if(Busy) {
            if(stop!=null)stop.Set();
            stopping=true;
            B("Go").IsEnabled=false;T("Action").Text="Возвращаем настройки…";return;
        }
        if(File.Exists(Session.FileName)){retries=0;Recover();return;}
        if(selected==null){ShowPicker();return;}
        LoadFit();
        if(Options()==""&&fit!="W"){Message("Выбери хотя бы один параметр режима.");return;}
        try {
            var apps=new List<DesktopApp>();
            if(maximum&&On("BgOpt")){
                apps=Maximum.ListApps(selected.Id,selected.Path);
                if(ReviewNeeded(apps)){ShowMaximum(true);return;}
            }
            string featureFlags=maximum&&On("BgOpt")?FeatureFlags(selected.Path):"";
            pendingExe=null;
            Game g=selected;
            if(g.Id!=0){
                try{using(var p=Process.GetProcessById(g.Id))if(!p.HasExited && Session.Key(p)==g.Identity)g=Game.From(p);else throw new InvalidOperationException();}
                catch{
                    if(g.Path!=null && File.Exists(g.Path))Select(Game.FileTarget(g.Path));else Select(null);
                    Message("Выбранная игра уже закрылась. Можно запустить её снова.");return;
                }
            }else{
                g=Games().FirstOrDefault(t=>Same(t.Path,selected.Path));
                if(g==null) {
                    if(!File.Exists(selected.Path))throw new FileNotFoundException("Файл игры не найден.");
                    if(featureFlags.Length>0){
                        pendingExe=selected.Path;pendingStamp=FileMark(pendingExe);g=selected;
                    }else
                    using(var p=Process.Start(new ProcessStartInfo(selected.Path){WorkingDirectory=Path.GetDirectoryName(selected.Path),UseShellExecute=true})){
                        if(p==null)throw new InvalidOperationException("Выберите окно запущенной игры.");
                        g=Game.From(p);
                    }
                }
            }
            Select(g);lastPath=g.Path;Remember(lastPath);WritePrefs();
            string token="PulseStop"+Guid.NewGuid().ToString("N");
            stop=new EventWaitHandle(false,EventResetMode.ManualReset,token);
            ready=Path.Combine(Session.Folder,token+".txt");
            var parts=new List<string>{"--guard",Session.Key(Process.GetCurrentProcess()),pendingExe!=null?"launch":g.Identity,token,(Options()==""?"W":Options())+featureFlags+CoreFlags()+(recordReports?"H":"")};
            if(maximum&&On("BgOpt")){
                foreach(var a in apps)if(CloseOnStart(a) && !Same(a.Entry.Exe,g.Path)){
                    bool background=trayEnd && !a.Entry.HadWindow;
                    parts.AddRange(a.Keys.Select(k=>background?"t"+k:k));
                }
            }else if(smart&&On("BgOpt")){
                Storage.Settings(ready+".rules",SmartLines());
                parts[4]+="S";
            }else if(On("BgOpt"))foreach(var p in Process.GetProcesses())using(p)try{
                if(p.SessionId==sessionId && allowed.Contains(p.ProcessName) && p.Id!=g.Id &&
                    (pinned.Count==0||!pinned.Contains(p.MainModule.FileName)))parts.Add(Session.Key(p));
            }catch{}
            launchAttempts=0;recovery=running=stopping=false;
            LaunchWorker(String.Join(" ",parts));
            forceOnce=false;
            if(featureFlags.Length>0){
                T("Action").Text="Отменить подготовку";B("Go").IsEnabled=true;
                Message("Настраиваем оверлеи и захват. Для переключения может ненадолго открыться NVIDIA App.");
            }else Message(maximum&&On("BgOpt")?"Закрываем приложения без галочки. Сохрани изменения, если программа попросит.":"Сохраняем исходные параметры и проверяем доступ.");
        }catch(Exception e){
            if(stop!=null){stop.Set();stop.Dispose();stop=null;}
            CleanSmartFiles();Idle(); Message("Не удалось включить режим. "+e.GetBaseException().Message);
        }
    }
    void Active(string[] info) {
        B("Tune").IsEnabled=B("Fps").IsEnabled=true;
        running=true;clock.Restart();T("Elapsed").Text="00:00";
        bool changed=info[0]=="raised" || info[1]!="0" || info[2]=="high" || info[4]!="0" || info[5]=="1" || info[6]!="0" || info[10].Contains("выкл.") || info[10].Contains("под контролем")||info[10].Contains("Игра на P-ядрах")||info[10].Contains("На E-ядрах — ")&&!info[10].EndsWith("На E-ядрах — 0");
        if(smart&&On("BgOpt"))changed=true;
        T("State").Text=changed?"Режим включён":"Без изменений";
        Get<System.Windows.Shapes.Ellipse>("Dot").Fill=Hardware.ColorOf(changed?"#BDF264":"#FFC375");
        T("Action").Text="Остановить режим";T("ActionIcon").Text="\uE71A";
        B("Go").Background=Hardware.ColorOf("#414B43");B("Go").Foreground=Brushes.White;B("Go").IsEnabled=true;
        T("Hint").Text="Можно свернуть Pulse и вернуться в игру";
        if(info[0]!="off") T("GameDetail").Text=info[0]=="raised"?"Установлен приоритет «Выше обычного»":info[0]=="already"?"Приоритет уже повышен":"Windows не разрешила сменить приоритет";
        if(info[5]=="1")T("GameDetail").Text+="  ·  HighQoS";
        if(On("BgOpt"))T("BgDetail").Text="Понижен приоритет — "+info[1]+"  ·  Экономичный режим — "+info[4];
        if(smart&&On("BgOpt"))T("BgDetail").Text="Ожидание окна игры";
        if(maximum&&On("BgOpt")){
            long before,after;
            string detail="Закрыто — "+info[6]+"  ·  Пропущено — "+info[7];
            if(info[6]!="0" && long.TryParse(info[8],out before)&&long.TryParse(info[9],out after)&&before>=0&&after>=0){
                detail+="  ·  Доступная ОЗУ  "+(after-before).ToString("+0;-0;0")+" МБ";
                T("BgDetail").ToolTip="Доступно до и после закрытия — "+before+" и "+after+" МБ. Учитывается весь ПК, включая игру.";
            }
            T("BgDetail").Text=detail;
        }
        if(info[2]=="high")T("PowerDetail").Text="Временно включена высокая производительность";
        if(info[2]=="denied")T("PowerDetail").Text="Сменить схему не удалось";
        if(info[10].Length>0){
            string status=info[10];
            if(info[7]!="0"||info[3]!="0")status+="  ·  Есть пропущенные действия";
            Message(status);
        }else if(maximum&&info[7]!="0")Message("Часть приложений осталась в фоне. Проверь запросы на сохранение и опцию «Закрывать без окон».");
        else Message(info[3]!="0"?"Пропущено действий — "+info[3]+". Часть процессов недоступна или уже завершена.":
            changed?"Pulse следит за выходом из игры. При закрытии Pulse режим также завершится.":"Доступные настройки уже применены или нет подходящих процессов. Изменений нет.");
    }
    void Tick() {
        if(capture!=null&&!capture.Tuning)TrackFrames();
        ProbeTick();
        if(activateWindow!=null && activateWindow.WaitOne(0))RestoreWindow();
        if(trayIcon!=null)RefreshTray();
        if(++ticks%3==0 && w.WindowState!=WindowState.Minimized && (w.IsActive || ticks<=3))sensors.Update();
        if(!Busy)return;if(running&&!stopping)T("Elapsed").Text=SessionReport.Duration((int)clock.Elapsed.TotalSeconds);
        if(capture!=null&&capture.Tuning){TrackTrial();return;}
        if(running&&smart&&On("BgOpt")&&!stopping&&ticks%2==0)ReadSmartStatus();
        if(!worker.HasExited){
            if(!recovery&&ready!=null&&File.Exists(Path.ChangeExtension(ready,".restore"))){
                stopping=true;
                B("Go").IsEnabled=false;T("State").Text="Восстановление";T("Action").Text="Возвращаем настройки…";
                Message("Идёт восстановление приложений, оверлеев и параметров Windows.");return;
            }
            if(!recovery&&!stopping&&pendingExe!=null&&File.Exists(ready+".launch")){
                string path=pendingExe;pendingExe=null;
                try{
                    var game=Games().FirstOrDefault(t=>Same(t.Path,path));
                    if(game==null&&pendingStamp!=FileMark(path))throw new IOException("Во время подготовки файл игры изменился.");
                    if(game==null)using(var p=Process.Start(new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=true})){
                        if(p==null)throw new InvalidOperationException("Выбери запущенное окно игры.");
                        game=Game.From(p);
                    }
                    Select(game);
                    File.WriteAllText(ready+".game.tmp",game.Identity);
                    File.Move(ready+".game.tmp",ready+".game");
                }catch(Exception e){
                    Message("Игра не запущена. "+e.GetBaseException().Message);
                    stop.Set();stopping=true;
                }
            }
            if(!recovery&&!stopping&&!running&&File.Exists(ready))try{
                var info=File.ReadAllText(ready).Split('|');if(info.Length==11)Active(info);
            }catch(IOException){}
            return;
        }
        int result=worker.ExitCode;
        worker.Dispose();worker=null;
        if(result<0 || result>5) Session.Log("Завершение процесса 0x"+result.ToString("X8"));
        if((result<0 || result>5) && !recovery && !running && !stopping && !workerArgs.Contains(" launch ") &&
            !File.Exists(Session.FileName) && !File.Exists(ready) && launchAttempts<2) {
            launchAttempts++;
            try {LaunchWorker(workerArgs);return;}catch(Exception e){Session.Log(e.Message);}
        }
        if(stop!=null){stop.Dispose();stop=null;}
        CleanSmartFiles();
        if(ready!=null)try{File.Delete(ready);File.Delete(Path.ChangeExtension(ready,".restore"));}catch{}
        if(File.Exists(Session.FileName) && result!=5 && retries<2) {
            retries++;Recover();return;
        }
        retries=0;
        if(!recovery && result==1 && selected!=null){
            Select(selected.Path!=null&&File.Exists(selected.Path)?Game.FileTarget(selected.Path):null);
        }
        Idle();
        if(result==3 || result==5 || File.Exists(Session.FileName)){
            Get<System.Windows.Shapes.Ellipse>("Dot").Fill=Hardware.ColorOf("#FFAA85");T("State").Text="Требуется восстановление";T("Action").Text="Повторить восстановление";
            Message("Не всё удалось восстановить. Журнал сохранён. Проверь доступность программ и повтори.");
        }else if(result==4)Message("Процесс недоступен. Если игра запущена через лаунчер, выбери окно самой игры.");
        else if(result!=0&&result!=1)Message("Сеанс прерван (0x"+result.ToString("X8")+"). Отложенных изменений нет.");
        else Message(recovery?"Восстановление выполнено.":result==1?"Игра закрыта. Исходные параметры восстановлены.":"Режим выключен. Исходные параметры восстановлены.");
        ShowMissed();
        recovery=running=stopping=false;
    }
 }
}
