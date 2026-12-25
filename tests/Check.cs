using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Linq;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Automation;
using System.Windows.Input;
using System.Collections.Generic;
namespace Pulse {
 internal static class Check {
    static MainUI ui;static Window w;
    static BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
    static object Call(string method,params object[] args){return typeof(MainUI).GetMethod(method,flags).Invoke(ui,args);}
    static void Press(string n){((Button)w.FindName(n)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    static void Assert(bool success,string note){if(!success)throw new Exception(note);Console.WriteLine("OK "+note);}
    static void WaitFor(Func<bool> done,string name){
        for(int i=0;i<120&&!done();i++){Thread.Sleep(65);Call("Tick");}
        if(!done()) {
            Console.WriteLine("pending "+name+" "+((TextBlock)w.FindName("Message")).Text+" | "+((TextBlock)w.FindName("State")).Text+" | journal="+File.Exists(Session.FileName));
            foreach(var p in Process.GetProcesses().Where(x=>x.ProcessName.StartsWith("PulseFixture")||x.ProcessName=="Check"))using(p)Console.WriteLine(p.ProcessName+" "+p.Id+" "+p.PriorityClass);
        }
        Assert(done(),name);
    }
    static void Snapshot(string file){
        w.Measure(new Size(936,706));w.Arrange(new Rect(0,0,936,706));w.UpdateLayout();
        var content=(FrameworkElement)w.Content;
        content.Measure(new Size(936,706));content.Arrange(new Rect(0,0,936,706));content.UpdateLayout();
        var img=new RenderTargetBitmap(936,706,96,96,PixelFormats.Pbgra32);
        img.Render(content);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(img));
        using(var stream=File.Create("tests/"+file+".png"))encoder.Save(stream);
    }
    static Process Launch(string name) {
        for(int i=0;;i++){
            var child=Process.Start(new ProcessStartInfo(Path.GetFullPath("tests/"+name+".exe"),"--fixture"){UseShellExecute=false,CreateNoWindow=true});
            if(!child.WaitForExit(200))return child;
            int code=child.ExitCode;child.Dispose();
            if(i>=2 || (code!=unchecked((int)0xC0000005)&&code!=unchecked((int)0xC000001D)))throw new Exception("Test child exited "+code);
            Console.WriteLine("Retry test process "+name+" after exit "+code.ToString("X8"));
        }
    }
    static ProcessPriorityClass Priority(Process p){p.Refresh();return p.PriorityClass;}
    static Process Worker(){return (Process)typeof(MainUI).GetField("worker",flags).GetValue(ui);}
    static void StartGame(Process game,Process back){
        Thread.Sleep(125); if(game.HasExited)throw new Exception("Test game exited "+game.ExitCode); Call("Select",Game.From(game));
        ((CheckBox)w.FindName("PowerOpt")).IsChecked=true;
        Press("Go");
        WaitFor(()=>Worker()!=null && Priority(game)==ProcessPriorityClass.AboveNormal &&
                     Priority(back)==ProcessPriorityClass.BelowNormal && File.Exists(Session.FileName),"applied priorities + durable journal");
        WaitFor(()=>((TextBlock)w.FindName("State")).Text=="Режим включён","active UI");
    }
    class TestWindow:System.Windows.Forms.Form {
        protected override System.Windows.Forms.CreateParams CreateParams {get{
            var cp=base.CreateParams;cp.ExStyle=(cp.ExStyle & ~0x40000)|0x80|0x08000000;return cp;
        }}
        protected override bool ShowWithoutActivation {get{return true;}}
    }
    static int AppFixture(){
        if(Process.GetCurrentProcess().ProcessName=="PulseFixtureAppBurn"){
            var load=new Thread(delegate(){
                while(true){
                    if(File.Exists(Path.Combine(Session.Folder,"hot"))){
                        var now=Stopwatch.StartNew();
                        while(now.ElapsedMilliseconds<32)Thread.SpinWait(2000);
                    }
                    Thread.Sleep(9);
                }
            });
            load.IsBackground=true;load.Start();
        }
        var wnd=new TestWindow{ShowInTaskbar=true,Opacity=0,StartPosition=System.Windows.Forms.FormStartPosition.Manual,
            Location=new System.Drawing.Point(-25000,-25000),Text="Test program"};
        if(Process.GetCurrentProcess().ProcessName.EndsWith("Hold"))wnd.FormClosing+=delegate(object x,System.Windows.Forms.FormClosingEventArgs e){e.Cancel=true;};
        var timer=new System.Windows.Forms.Timer{Interval=75000};
        timer.Tick+=delegate{Environment.Exit(0);};timer.Start();
        System.Windows.Forms.Application.Run(wnd);return 0;
    }
    static Process[] Fixtures(string suffix) {
        string exe=Path.GetFullPath("tests/PulseFixtureApp"+suffix+".exe");
        return Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).Where(p=>{
            try{return !p.HasExited && String.Equals(p.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase);}catch{return false;}
        }).ToArray();
    }
    static void MaximumChecks() {
        var targets=new[]{"Close","Keep","Hold"};
        var launch=new List<Process>();
        try {
            var game=Launch("PulseFixtureGame");launch.Add(game);
            foreach(string n in targets)launch.Add(Launch("PulseFixtureApp"+n));
            WaitFor(()=>Maximum.ListApps(game.Id,game.MainModule.FileName).Count(a=>a.Entry.HadWindow)==3,"detect desktop apps");
            Call("Select",Game.From(game));
            Press("MaxMode");Press("KeepNone");
            var boxes=(Dictionary<string,CheckBox>)typeof(MainUI).GetField("marks",flags).GetValue(ui);
            Press("Presets");Press("JustExtras");
            Assert(boxes.Values.All(b=>b.IsChecked==true),"components only keeps normal apps");
            Press("Team");Press("UndoPreset");
            Assert(boxes.Values.All(b=>b.IsChecked==false),"preset undo restores initial selection");
            Press("JustExtras");Press("Accept");
            var otherApp=new DesktopApp{Entry=new RestartEntry{Exe="new.exe",HadWindow=true}};
            Assert((bool)Call("DefaultKeep",otherApp),"components only covers unseen apps too");
            Press("Edit");Press("Presets");Press("Solo");
            Assert(boxes[launch[1].MainModule.FileName].IsChecked==false,"change saved scenario without sticky generated checks");
            Assert(((CheckBox)w.FindName("TrayEnd")).IsChecked==false&&((CheckBox)w.FindName("Force")).IsChecked==false,"presets never force close");
            Press("KeepNone");
            boxes[launch[2].MainModule.FileName].IsChecked=true;
            boxes[launch[3].MainModule.FileName].IsChecked=true;
            Press("Accept");Press("Go");
            WaitFor(()=>launch[1].HasExited,"normal WM_CLOSE");
            Assert(!launch[2].HasExited&&!launch[3].HasExited,"checked apps left running");
            game.Kill();
            WaitFor(()=>Worker()==null && Fixtures("Close").Length==1,"reopen after game exit");
            var second=Launch("PulseFixtureGame");launch.Add(second);
            WaitFor(()=>Maximum.ListApps(second.Id,second.MainModule.FileName).Count(a=>a.Entry.HadWindow)==3,"restored app ready");
            Call("Select",Game.From(second));Press("Go");
            WaitFor(()=>Fixtures("Close").Length==0,"remember unchecked list");
            var manual=Launch("PulseFixtureAppClose");launch.Add(manual);Thread.Sleep(400);
            Press("Go");WaitFor(()=>Worker()==null,"manual undo after user relaunch");
            Assert(!manual.HasExited && Fixtures("Close").Length==1,"no duplicate on user relaunch");
            Press("Edit");Press("KeepAll");
            boxes[launch[3].MainModule.FileName].IsChecked=false;
            ((CheckBox)w.FindName("Force")).IsChecked=true;
            Press("Accept");Press("Go");
            WaitFor(()=>launch[3].HasExited,"opt-in forced termination");
            WaitFor(()=>((TextBlock)w.FindName("State")).Text=="Режим включён","active maximum session");
            Worker().Kill();
            WaitFor(()=>Worker()==null && Fixtures("Hold").Length==1,"restore after worker failure");
            Assert(!launch[2].HasExited && !manual.HasExited && !File.Exists(Session.FileName),"kept apps and clean journal");
            Assert(!(bool)typeof(MainUI).GetField("forceOnce",flags).GetValue(ui),"force option reset");
            var gone=Path.GetFullPath("tests/PulseFixtureAppGone.exe");
            var missing=new Journal();missing.Restart.Add(new RestartEntry{Exe=gone});
            Session.Save(missing);
            Assert(Session.Restore() && File.ReadAllText(Maximum.SkippedPath).Contains("PulseFixtureAppGone") &&
                !File.Exists(Session.FileName),"missing executable reported without blocking later sessions");
            Call("ShowMissed");
            Assert(((TextBlock)w.FindName("Message")).Text.Contains("PulseFixtureAppGone"),"warning names missing app");
            var saved=(Dictionary<string,bool>)typeof(MainUI).GetField("keep",flags).GetValue(ui);
            saved.Remove(manual.MainModule.FileName);
            Press("Go");
            Assert(Worker()==null && ((Grid)w.FindName("Modal")).Visibility==Visibility.Visible,"review previously unseen apps");
            Press("Cancel");
            Assert(!manual.HasExited,"cancelling review leaves app open");
            var silent=Launch("PulseFixtureAppSilent");launch.Add(silent);
            WaitFor(()=>Maximum.ListApps(second.Id,second.MainModule.FileName).Any(a=>a.Name=="PulseFixtureAppSilent"&&!a.Entry.HadWindow),"discover previously unlisted background EXE without window");
            var silentPath=silent.MainModule.FileName;
            Assert(!Maximum.ListApps(silent.Id,silentPath).Any(a=>a.Entry.Exe==silentPath),"selected game excluded");
            Assert(Maximum.Inspect(silent.Id,silentPath).Apps.Any(a=>a.Entry.Exe==silentPath&&a.Locked),"game lock explained");
            Press("Edit");Press("Suggest");Assert(((CheckBox)w.FindName("AutoNew")).IsChecked==true,"automatic recommendations");
            Assert(((CheckBox)w.FindName("TrayEnd")).IsChecked==true && ((CheckBox)w.FindName("Force")).IsChecked==false,"automatic tray opt-in without force for windows");
            Assert(boxes[launch[2].MainModule.FileName].IsChecked==true,"saved keep wins over recommendation");
            Press("KeepAll");boxes[silentPath].IsChecked=false;
            ((TextBox)w.FindName("FindApp")).Text=silent.Id.ToString();
            Assert(((StackPanel)w.FindName("Items")).Children.Count==1,"PID search");
            Press("RefreshApps");Assert(boxes[silentPath].IsChecked==false,"refresh preserves manual exception");
            ((TextBox)w.FindName("FindApp")).Clear();
            ((CheckBox)w.FindName("TrayEnd")).IsChecked=false;
            ((CheckBox)w.FindName("AutoNew")).IsChecked=false;
            Press("Accept");Press("Go");
            WaitFor(()=>((TextBlock)w.FindName("State")).Text=="Режим включён","start without forced background flag");
            Assert(!silent.HasExited,"background termination requires opt-in");
            Assert(((TextBlock)w.FindName("BgDetail")).Text.Contains("Пропущено — 1"),"headless skip status shown");
            Press("Go");WaitFor(()=>Worker()==null,"stop with background untouched");
            Press("Edit");((CheckBox)w.FindName("TrayEnd")).IsChecked=true;
            Call("CountApps");Press("ClosingApps");Assert(((StackPanel)w.FindName("Items")).Children.Count==1,"closing filter");
            Press("Accept");Press("Go");
            WaitFor(()=>silent.HasExited,"background-only termination");
            Assert(!manual.HasExited && !launch[2].HasExited,"background-only respects kept apps");
            WaitFor(()=>((TextBlock)w.FindName("BgDetail")).Text.Contains("Доступная ОЗУ"),"post-close available memory measurement");
            Press("Go");WaitFor(()=>Worker()==null && Fixtures("Silent").Length==1,"background EXE restarted");
            Press("Edit");Press("KeepAll");((CheckBox)w.FindName("AutoNew")).IsChecked=true;Press("Accept");
            var persisted=File.ReadAllLines(Path.Combine(Session.Folder,"settings.txt"));
            Assert(persisted.Any(t=>t.EndsWith("|+@auto-new"))&&persisted.Any(t=>t.EndsWith("|+@tray-end"))&&persisted.Any(t=>t.EndsWith("|+"+silentPath)),"persist per-game modes and keep list");
            saved.Remove(manual.MainModule.FileName);saved.Remove(silentPath);
            Press("Go");WaitFor(()=>manual.HasExited,"unseen ordinary window closed automatically");
            Assert(Fixtures("Silent").Length==1,"unseen headless process not forcibly closed");
            Press("Go");WaitFor(()=>Worker()==null && Fixtures("Close").Length==1,"automatic choice restored");
            Press("Edit");((CheckBox)w.FindName("AutoNew")).IsChecked=false;
            ((CheckBox)w.FindName("TrayEnd")).IsChecked=false;Press("Accept");
            var firstPath=second.MainModule.FileName;
            Call("UseProfile",Path.GetFullPath("tests/other.exe"));
            Assert(!saved.ContainsKey(silentPath),"independent per-game exceptions");
            Call("UseProfile",firstPath);
            Assert(saved.ContainsKey(silentPath),"recover original game exceptions");
            saved[Components.NvidiaKey]=true;
            Assert(Components.Flags(saved,firstPath)=="","keep checked overlay unchanged");
            saved[Components.NvidiaKey]=false;
            second.Kill();second.WaitForExit();
            Call("Select",Game.FileTarget(firstPath));
            Press("Edit");Press("KeepAll");Press("Accept");
            Press("Go");
            Assert(Worker()!=null && ((TextBlock)w.FindName("Action")).Text=="Отменить подготовку","preparing overlays before launch");
            Press("Go");
            WaitFor(()=>Worker()==null,"cancel preparation");
            Assert(!File.Exists(Session.FileName)&&Process.GetProcessesByName("PulseFixtureGame").Length==0,"cancel leaves no game or changes");
            Press("Go");
            WaitFor(()=>((TextBlock)w.FindName("State")).Text=="Режим включён","launch EXE from UI after overlay preparation");
            var prepared=(Game)typeof(MainUI).GetField("selected",flags).GetValue(ui);
            var launched=Process.GetProcessById(prepared.Id);launch.Add(launched);
            Assert(launched.MainModule.FileName==firstPath&&File.ReadAllText(Session.FileName).Contains("<NvidiaWasOn>true"),"overlay change saved before game exit");
            launched.Kill();
            WaitFor(()=>Worker()==null&&!File.Exists(Session.FileName),"automatic recovery after prepared launch");
            CheckProfiles(firstPath,Path.GetFullPath("tests/PulseFixtureBackground.exe"),launch[2].MainModule.FileName);
            Press("Standard");
        } finally {
            if(Worker()!=null){Press("Go");Worker().WaitForExit(7000);}
            foreach(var p in launch)if(!p.HasExited)p.Kill();
            foreach(string suffix in targets.Concat(new[]{"Silent"}))foreach(var p in Fixtures(suffix))if(!p.HasExited)p.Kill();
        }
    }
    static void CheckProfiles(string first,string other,string appPath){
        var settings=Path.Combine(Session.Folder,"settings.txt");
        var profiles=(Dictionary<string,Dictionary<string,bool>>)typeof(MainUI).GetField("profiles",flags).GetValue(ui);
        var pins=(HashSet<string>)typeof(MainUI).GetField("pinned",flags).GetValue(ui);
        var items=(StackPanel)w.FindName("Items");
        var marks=(Dictionary<string,CheckBox>)typeof(MainUI).GetField("marks",flags).GetValue(ui);
        var known=(Dictionary<string,string>)typeof(MainUI).GetField("stamps",flags).GetValue(ui);
        Press("Edit");Press("KeepAll");marks[appPath].IsChecked=false;
        ((CheckBox)w.FindName("TrayEnd")).IsChecked=true;
        ((CheckBox)w.FindName("AutoNew")).IsChecked=true;
        ((CheckBox)w.FindName("Force")).IsChecked=true;
        Press("Accept");
        Call("Select",Game.FileTarget(other));
        Assert(!(bool)typeof(MainUI).GetField("forceOnce",flags).GetValue(ui)&&!(bool)typeof(MainUI).GetField("trayEnd",flags).GetValue(ui),"force settings isolated after game selection");
        Press("Go");
        Assert(Worker()==null && ((TextBlock)w.FindName("DialogTitle")).Text=="План · "+Path.GetFileName(other),"first maximum launch shows game-specific plan");
        Press("Cancel");
        Press("Profiles");Press("GameRules");
        Action selectSource=delegate{
            var b=items.Children.OfType<Button>().Single(x=>Object.Equals(x.ToolTip,first));
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        selectSource();Press("Cancel");
        Assert(!profiles.ContainsKey(other),"cancel copy leaves game unchanged");
        Press("Profiles");selectSource();Snapshot("copy-profile");Press("Accept");
        Assert(!profiles[other][appPath]&&profiles[first]["@tray-end"]&&!profiles[other]["@tray-end"]&&!profiles[other]["@auto-new"],"copy choices without copying forced termination");
        Assert(!Object.ReferenceEquals(profiles[other],profiles[first]),"profile copy is independent");
        Press("Profiles");Press("AlwaysKeep");
        Action pin=delegate{
            ((TextBox)w.FindName("GameQuery")).Text=Path.GetFileName(appPath);
            var box=(CheckBox)items.Children.OfType<Border>().Single().Child;
            box.IsChecked=!box.IsChecked;
            box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        };
        pin();Press("Cancel");Assert(!pins.Contains(appPath),"cancel pin changes");
        Press("Profiles");Press("AlwaysKeep");pin();Press("Accept");
        Assert(pins.Contains(appPath)&&File.ReadAllLines(settings).Contains("@pin|"+appPath),"permanent exception persisted");
        var app=new DesktopApp{Entry=new RestartEntry{Exe=appPath,HadWindow=true}};
        Assert(!(bool)Call("CloseOnStart",app),"pin overrides copied close choice");
        Press("Edit");Press("KeepNone");
        Assert(!marks.ContainsKey(appPath),"protected app excluded from bulk uncheck");Press("Cancel");
        Press("Profiles");Press("GameRules");
        var reset=items.Children.OfType<Button>().Single(x=>Object.Equals(x.ToolTip,"Сбросить отдельный выбор этой игры после сохранения."));
        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Press("Accept");
        Assert(!profiles.ContainsKey(other)&&pins.Contains(appPath),"reset to defaults leaves global exceptions");
        Call("Select",Game.FileTarget(first));
        Assert(!(bool)Call("CloseOnStart",app),"pin applies across games");
        Press("Profiles");Press("AlwaysKeep");pin();Press("Accept");
        Assert((bool)Call("CloseOnStart",app),"removing exception restores original app choice");
        Press("Edit");Press("KeepAll");marks[appPath].IsChecked=false;
        ((CheckBox)w.FindName("TrayEnd")).IsChecked=false;
        ((CheckBox)w.FindName("AutoNew")).IsChecked=false;Press("Accept");
        string stamp=known[first];
        known[first]="changed";Press("Go");
        Assert(Worker()==null&&((TextBlock)w.FindName("DialogHelp")).Text.Contains("Файл игры изменился"),"updated game file triggers review");
        Press("Cancel");known[first]=stamp;
        known[first+"?"+appPath]="changed";Press("Go");
        Assert(Worker()==null&&((TextBlock)w.FindName("DialogHelp")).Text.Contains("Обновились приложения"),"updated app triggers review");
        Press("Cancel");
        app.Members.Add(new ProcessRow{Id=12});
        var oldWindows=new Dictionary<int,List<IntPtr>>{{12,new List<IntPtr>{new IntPtr(1)}}};
        var extra=new Dictionary<int,List<IntPtr>>{{12,new List<IntPtr>{new IntPtr(1),new IntPtr(2)}}};
        Assert(Maximum.UserInteracting(app,oldWindows,extra,0),"new dialog prevents forced termination");
        Assert(Maximum.UserInteracting(app,oldWindows,oldWindows,12),"foreground app is protected from force");
        Assert(!Maximum.UserInteracting(app,oldWindows,oldWindows,0),"unchanged background still eligible");
        pins.Add(Components.NvidiaKey);
        Assert((string)Call("FeatureFlags",first)=="","global overlay pin overrides game preference");
        pins.Remove(Components.NvidiaKey);
        Press("Choose");Press("ClearGame");
        Assert((string)typeof(MainUI).GetField("profile",flags).GetValue(ui)==""&&profiles.ContainsKey(first),"clear selection leaves stored profiles intact");
        Call("Select",Game.FileTarget(first));
        if(w.IsVisible)CheckLayout();
    }
    static void CheckLayout(){
        var profiles=(Button)w.FindName("Profiles");
        profiles.Focus();Press("Profiles");Press("AlwaysKeep");
        var query=(TextBox)w.FindName("GameQuery");
        query.Focus();
        Assert(Keyboard.FocusedElement==query,"keyboard can reach profile search");
        Press("Cancel");
        Assert(Keyboard.FocusedElement==profiles,"restore focus to profiles button");
        Assert(new[]{"Quit","Tray","Min","Browse","RefreshApps","Force","GameOpt","BgOpt","PowerOpt","GameQuery","FindApp"}
            .All(name=>!String.IsNullOrWhiteSpace(AutomationProperties.GetName((DependencyObject)w.FindName(name)))),"accessible control names");
        var current=(Game)typeof(MainUI).GetField("selected",flags).GetValue(ui);
        Call("Select",Game.FileTarget(Path.GetFullPath("tests/PulseFixtureThisIsAnExtremelyLongNameForLayoutTesting.exe")));
        Press("Edit");Press("Presets");Snapshot("wide-name");
        var sheet=(FrameworkElement)w.FindName("Sheet");
        var title=(TextBlock)w.FindName("DialogTitle");
        Assert(sheet.ActualHeight<=706&&title.ActualWidth<=340&&title.Text.Contains("…"),"long title and presets fit layout");
        var view=(FrameworkElement)w.Content;
        foreach(double scale in new[]{1.0,1.25,1.5,1.75,2.0}){
            int width=(int)Math.Ceiling(936*scale),height=(int)Math.Ceiling(706*scale);
            var target=new RenderTargetBitmap(width,height,96*scale,96*scale,PixelFormats.Pbgra32);
            target.Render(view);
            var point=((FrameworkElement)w.FindName("Accept")).TranslatePoint(new Point(4,4),view);
            Assert(point.X>0 && point.Y>0 && (point.X+50)*scale<width && (point.Y+18)*scale<height,"dialog actions fit render at "+scale*100+"%");
        }
        Press("Cancel");Call("Select",current);
    }

    static void CheckDrops(Process game){
        long hz=Stopwatch.Frequency,origin=hz*600;
        var points=(List<LoadPoint>)typeof(MainUI).GetField("points",flags).GetValue(ui);
        points.Clear();
        for(int i=0;i<60;i++)points.Add(new LoadPoint{Start=origin+i*hz,Time=origin+(i+1)*hz,
            Hot=63,Gpu=72,Other=5,Temp=67,Thermal=0,Pages=12,Ram=66,Vram=72,Free=10450});
        points[5].Gpu=99;points[17].Pages=800;points[17].Free=755;points[17].Ram=97;
        points[17].Other=23;points[46].Hot=97;
        string target=game.MainModule.FileName;
        string file=Path.Combine(Session.Folder,"drop-replay.csv");
        int elapsed=0,count=0;
        using(var writer=File.CreateText(file)){
            writer.WriteLine("Application,ProcessID,QPCTime,MsBetweenPresents,msGPUActive");
            while(elapsed<60000){
                int ms=elapsed==5200?80:elapsed==5300?60:elapsed==17200?120:elapsed==46000?90:elapsed<40000?10:15;
                elapsed+=ms;count++;
                writer.WriteLine(Path.GetFileName(target)+","+game.Id+","+(origin+elapsed*hz/1000)+","+ms+",7");
            }
        }
        var source=Frames.FileData(file,Path.GetFileName(target),game.Id);
        var capture=new FrameCapture{GamePath=target,Id=game.Id,Csv=file,Mode="Тестовые данные",ToolProcess=CompletedProcess()};
        typeof(MainUI).GetField("capture",flags).SetValue(ui,capture);
        Call("TrackFrames");
        var runs=(Dictionary<string,Frames[]>)typeof(MainUI).GetField("results",flags).GetValue(ui);
        var data=runs[target][0];var report=data.Drops;
        Assert(!File.Exists(file)&&data.Timeline==null&&report!=null,"end-to-end frame report survives raw capture cleanup");
        Assert(Math.Abs(data.Average-1000.0*count/elapsed)<.001,"independent FPS replay reference");
        Assert(report.Slow==4&&report.Groups==3&&report.Peaks.Max()==120,"combine nearby stalls and graph worst duration");
        Assert(report.Worst[0].Ms==120&&Math.Abs(report.Worst[0].At-17.26)<.001&&report.Matched==3,"QPC aligns the midpoint of the worst frame");
        Assert(report.Worst[0].Title.Contains("ОЗУ")&&report.Worst[0].Title.Contains("вне игры"),"paging and background CPU can coincide");
        Assert(report.Worst[1].Title.Contains("поток")&&report.Worst[2].Title.Contains("GPU")&&report.Worst[2].Count==2,"identify game thread and GPU pressure by episode");
        Assert(report.First.Average>report.Last.Average&&report.First.P99<report.Last.P99,"compare first and last thirds by elapsed time");
        Assert(report.ThermalSamples==0,"temperature alone never asserts thermal throttling");
        Press("Fps");Snapshot("drops-entry");Call("ShowDrops",data,0);Snapshot("drops");
        var items=(StackPanel)w.FindName("Items");
        var buttons=items.Children.OfType<WrapPanel>().Single();
        ((Button)buttons.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(buttons.Children.Count==3,"select another event");
        Press("Accept");Assert((bool)typeof(MainUI).GetField("showingFps",flags).GetValue(ui),"return to frame comparison");Press("Cancel");
        points[46].Thermal=1;
        var thermal=DropReport.Analyze(source,points);
        Assert(thermal.Worst[1].Title.Contains("Тепловое")&&thermal.ThermalSamples==1,"explicit driver thermal flag");
        source.Source="CSV";
        Assert(DropReport.Analyze(source,points).Matched==0,"foreign CSV cannot borrow local readings");
        int index=source.Timeline.FindIndex(f=>f.Ms==120);
        var spike=source.Timeline[index];spike.Busy=99;source.Timeline[index]=spike;
        var imported=DropReport.Analyze(source,points);
        Assert(imported.TypicalGpuMs==7&&imported.Worst[0].Title.Contains("работы GPU")&&imported.ThermalSamples<0,"CSV can show GPU work without inventing system telemetry");
        source.Source="live";
        points.RemoveAt(17);
        var gap=DropReport.Analyze(source,points);
        Assert(gap.Matched==2&&gap.Worst[0].Sensor==null,"never stretch a missing sensor interval");
        var broken=source.Timeline[2];broken.Qpc=0;source.Timeline[2]=broken;
        Assert(DropReport.Analyze(source,points).Matched==0,"invalid QPC disables sensor correlation");
        var stable=Enumerable.Range(0,200).Select(i=>new Present{Ms=40}).ToList();
        var slow=Frames.Analyze(stable);slow.Timeline=stable;
        Assert(DropReport.Analyze(slow,null).Slow==0,"stable low FPS is distinct from a spike");
        for(int i=0;i<20;i++)stable[i*10]=new Present{Ms=100+i};
        slow=Frames.Analyze(stable);slow.Timeline=stable;
        var many=DropReport.Analyze(slow,null);
        Assert(many.Groups==20&&many.Worst.Count==12&&many.Worst[0].Ms==119,"large reports retain the twelve worst events");
        points.Clear();
        var hardware=new Hardware(null);
        try{
            using(var sensors=new DropSensors()){
                var p=LoadPoint.From(hardware.Latest,-1);
                sensors.Read(p,hardware,0);Thread.Sleep(1050);
                hardware.Update();var next=LoadPoint.From(hardware.Latest,-1);
                sensors.Read(next,hardware,0);
                Console.WriteLine("Sensors: pages="+next.Pages+" otherCPU="+next.Other+" GPUthermal="+next.Thermal+" temp="+next.Temp);
                Assert(next.Start==p.Time&&next.Other>=0&&next.Other<=100,"live CPU sensor interval");
                sensors.Pause();
                var after=LoadPoint.From(hardware.Latest,-1);sensors.Read(after,hardware,0);
                Assert(after.Pages<0&&after.Start==0&&after.Other<0,"pause clears previous sensor baselines");
            }
        }finally{hardware.Shutdown();}
    }
    static void CheckFrames(Process game){
        string csv="Application,ProcessID,SwapChainAddress,MsBetweenPresents\n";
        for(int i=0;i<1000;i++){
            csv+="test.exe,17,0xABC,"+(i%100==0?100:10)+"\n";
            csv+="test.exe,20,0xCCC,1.7\n";
            if(i%3==0)csv+="test.exe,17,0xDEF,30\n";
        }
        var a=Frames.Parse(new StringReader(csv),"TEST.exe",17);
        Assert(a.Count==1000&&Math.Abs(a.Average-1000/10.9)<.001,"FPS from primary swap chain for selected PID");
        Assert(a.Median==100&&a.P99==10&&a.Low==10&&a.Over33==10&&a.Over50==10,"1% low and frame time statistics");
        bool rejected=false;
        try{Frames.Parse(new StringReader(csv),"another.exe",17);}catch(InvalidDataException){rejected=true;}
        Assert(rejected,"reject foreign process CSV");
        rejected=false;
        try{Frames.Compute(new List<double>{10,20,30});}catch(InvalidDataException){rejected=true;}
        Assert(rejected,"reject short run");
        var b=Frames.Parse(new StringReader(csv.Replace(',', ';').Replace(";100\n",";50,5\n")),"test.exe",17);
        Assert(b.Over50==10&&Math.Abs(b.Low-1000/50.5)<.01,"decimal comma supported");
        a.Source=b.Source="Тестовые данные";
        Call("Select",Game.From(game));
        string path=game.MainModule.FileName;
        Call("StoreRun",path,0,a);Call("StoreRun",path,1,b);
        Press("Fps");Snapshot("bench");
        Assert((string)Call("CoreFlags")=="","core tuning off by default");
        if(HybridCpu.Detect()!=null){
            ((CheckBox)typeof(MainUI).GetField("fastGame",flags).GetValue(ui)).IsChecked=true;
            ((CheckBox)typeof(MainUI).GetField("slowBackground",flags).GetValue(ui)).IsChecked=true;
            Press("Accept");
            Assert((string)Call("CoreFlags")=="JL","save game and background core settings");
            Call("UseProfile",Path.GetFullPath("tests/PulseFixtureBackground.exe"));
            Assert((string)Call("CoreFlags")=="","other games do not inherit CPU sets");
            Call("UseProfile",path);
        }else Press("Cancel");
    }
    static Trial SampleTrial(string order,Func<char,int,double> rate,Action<Frames,string[]> replay=null){
        long hz=Stopwatch.Frequency,t=hz;
        var frames=new Frames{Timeline=new List<Present>()};
        var rows=new List<string>();
        for(int i=0;i<order.Length;i++){
            char kind=order[i];
            long end=t+99*hz/order.Length;
            rows.Add(kind+"|"+t+"|"+end);
            double ms=1000/rate(kind,i);
            for(long q=t;q<end;q+=(long)(hz*ms/1000))
                frames.Timeline.Add(new Present{Qpc=q,Ms=ms,Busy=ms*.65});
            t=end;
        }
        if(replay!=null)replay(frames,rows.ToArray());
        return Trial.Evaluate(frames,rows.ToArray());
    }
    static Process CompletedProcess(){
        var process=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"whoami.exe")){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true});
        if(!process.WaitForExit(3000)||process.ExitCode!=0)throw new Exception("Test helper failed");
        return process;
    }
    static void Replay(Process game,string mark,bool valid){
        string path=game.MainModule.FileName;
        string ready=Path.Combine(Session.Folder,"replay.txt");
        var run=new FrameCapture{GamePath=path,Stamp=mark,Tuning=true,Id=game.Id,Identity=Session.Key(game),Csv=ready+".csv",ToolProcess=CompletedProcess()};
        SampleTrial(Trial.Two,(c,i)=>c=='W'?97:87,(data,rows)=>{
            File.WriteAllLines(ready+".steps",rows);
            using(var output=File.CreateText(run.Csv)){
                output.WriteLine("Application,ProcessID,MsBetweenPresents,QPCTime,msGPUActive");
                foreach(var f in data.Timeline)
                    output.WriteLine(Path.GetFileName(path)+","+game.Id+","+f.Ms.ToString(System.Globalization.CultureInfo.InvariantCulture)+","+(valid?f.Qpc:0)+",6");
            }
        });
        typeof(MainUI).GetField("capture",flags).SetValue(ui,run);
        typeof(MainUI).GetField("ready",flags).SetValue(ui,ready);
        typeof(MainUI).GetField("stop",flags).SetValue(ui,new EventWaitHandle(false,EventResetMode.ManualReset));
        typeof(MainUI).GetField("worker",flags).SetValue(ui,CompletedProcess());
        Call("Tick");
        Assert(Worker()==null&&!File.Exists(run.Csv)&&!File.Exists(ready+".steps"),"replay disposes capture and temporary files");
        Assert((string)typeof(MainUI).GetField("fit",flags).GetValue(ui)=="W",valid?"replay commits measured winner":"incomplete replay preserves previous winner");
    }
    static void CheckTuning(Process game){
        var win=SampleTrial(Trial.Three,(c,i)=>c=='P'?113:c=='G'?104:96);
        Assert(win.Winner=="P"&&win.Scores.Count==3,"best of three CPU modes");
        Assert(SampleTrial(Trial.Two,(c,i)=>c=='W'?97:87).Winner=="W","initial mode can win");
        Assert(SampleTrial(Trial.Two,(c,i)=>c=='G'?97:87).Winner=="G","non-hybrid priority win");
        Assert(SampleTrial(Trial.Two,(c,i)=>c=='G'?97:96).Winner==null,"ignore small differences");
        Assert(SampleTrial(Trial.Three,(c,i)=>i==2?140:c=='P'?108:97).Winner==null,"reject noisy rounds");
        Assert(SampleTrial(Trial.Two,(c,i)=>c=='G'?60:54).Winner==null,"suspected frame limit");
        Assert(SampleTrial(Trial.Two,(c,i)=>i==1?3:80).Winner==null,"reject loading screen");
        Assert(Trial.Evaluate(new Frames(),new string[6]).Winner==null,"reject absent QPC timeline");
        var csv="Application,ProcessID,MsBetweenPresents,QPCTime,msGPUActive\n"+
            String.Join("",Enumerable.Range(1,400).Select(i=>"a.exe,7,11,"+(10000000000L+i*100000)+",10.5\n"));
        var frames=Frames.Parse(new StringReader(csv),"a.exe",7);
        var points=Enumerable.Range(0,20).Select(i=>new LoadPoint{Gpu=65,Hot=91,Ram=60,Vram=72}).ToList();
        Assert(frames.GpuBusy==95&&frames.Timeline[0].Qpc==10000100000L,"GPU time and 64-bit QPC");
        Assert(Diagnosis.Assess(new List<LoadPoint>(),frames).Title.Contains("видеокарту"),"GPU-limited game without NVML");
        var cpu=Diagnosis.Assess(points,null);
        Assert(cpu.Title.Contains("процессор"),"saturated game thread");
        points.ForEach(x=>{x.Ram=96;x.Free=600;});
        Assert(Diagnosis.Assess(points,null).Title.Contains("ОЗУ"),"low system memory");
        points.ForEach(x=>{x.Ram=60;x.Vram=99;});
        frames.Over50=40;
        Assert(Diagnosis.Assess(points,frames).Title.Contains("видеопамять"),"VRAM pressure with stalls");
        Assert(Diagnosis.Assess(points.Take(3).ToList(),null).Title.Contains("данные"),"sparse telemetry");
        string path=game.MainModule.FileName;
        var file=new FileInfo(path);
        string mark=file.Length+":"+file.LastWriteTimeUtc.Ticks;
        Assert(!(bool)Call("SetFit","P","stale"),"reject stale game version");
        Replay(game,mark,true);Replay(game,mark,false);
        Assert(!((CheckBox)w.FindName("GameOpt")).IsChecked.Value,"keep initial priority for this EXE");
        var saved=File.ReadAllLines(Path.Combine(Session.Folder,"settings.txt"));
        Assert(saved[1].Contains("G")&&saved.Contains("@tuned|"+path+"|"+mark+"|W"),"preserve manual default on disk");
        Call("Select",Game.FileTarget(Path.GetFullPath("tests/PulseFixtureBackground.exe")));
        Assert(((CheckBox)w.FindName("GameOpt")).IsChecked.Value,"another game keeps manual default");
        ((Dictionary<string,string>)typeof(MainUI).GetField("tuned",flags).GetValue(ui)).Clear();
        Call("ReadPrefs");Call("Select",Game.From(game));
        Assert(!((CheckBox)w.FindName("GameOpt")).IsChecked.Value,"restore per-game profile");
        var bgBox=(CheckBox)w.FindName("BgOpt");var powerBox=(CheckBox)w.FindName("PowerOpt");
        bgBox.IsChecked=powerBox.IsChecked=false;
        Press("Go");
        WaitFor(()=>Worker()!=null&&((TextBlock)w.FindName("State")).Text=="Без изменений","start with original settings as measured");
        Assert(Priority(game)==ProcessPriorityClass.Normal&&HybridCpu.Current(game).Length==0,"skip manual P cores when baseline wins");
        Press("Go");WaitFor(()=>Worker()==null,"end measured profile");
        Assert(Reports.Load().Count==1&&!Reports.Load().First().Priority,"baseline report records original priority");
        File.Delete(Reports.FileName);
        bgBox.IsChecked=powerBox.IsChecked=true;
        var hybrid=HybridCpu.Detect()!=null;
        if(hybrid)Assert((bool)Call("SetFit","P",mark)&&((string)Call("CoreFlags")).Contains("J"),"apply P-core winner");
        ((Dictionary<string,Diagnosis>)typeof(MainUI).GetField("findings",flags).GetValue(ui))[path]=cpu;
        ((Dictionary<string,Trial>)typeof(MainUI).GetField("trials",flags).GetValue(ui))[path]=win;
        Press("Tune");Snapshot("auto-results");Press("Accept");
        Assert((bool)Call("SetFit",null,null)&&((CheckBox)w.FindName("GameOpt")).IsChecked.Value,"return to manual profile");
        foreach(bool cancel in new[]{false,true}){
            string token="PulseStop"+Guid.NewGuid().ToString("N");
            string steps=Path.Combine(Session.Folder,token+".txt.steps");
            using(var signal=new EventWaitHandle(false,EventResetMode.ManualReset,token))
            using(var guard=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                "--guard "+Session.Key(Process.GetCurrentProcess())+" "+Session.Key(game)+" "+token+" T"){UseShellExecute=false,CreateNoWindow=true})){
                if(cancel){
                    WaitFor(()=>Priority(game)==ProcessPriorityClass.AboveNormal,"trial enters temporary mode");
                    signal.Set();
                }
                if(!guard.WaitForExit(7000))throw new Exception("trial guard timeout");
                Assert(guard.ExitCode==0,"trial guard exit 0x"+guard.ExitCode.ToString("X8"));
                Assert(Priority(game)==ProcessPriorityClass.Normal&&Quality.Mode(game)==0&&HybridCpu.Current(game).Length==0&&!File.Exists(Session.FileName),"trial restores priority, QoS and CPU sets");
                Assert(cancel?!File.Exists(steps):File.ReadAllLines(steps).Length==(hybrid?9:6),"only completed trials emit steps");
                File.Delete(steps);
            }
        }
    }
    static void CheckSmart(Process game){
        var gate=new LoadGate();
        Assert(!gate.Decide(42,false)&&!gate.Decide(0,false)&&!gate.Decide(21,false)&&gate.Decide(26,false),"smart requires sustained CPU load");
        Assert(gate.Decide(3,true)&&gate.Decide(4,true)&&!gate.Decide(0,true),"smart releases after three quiet intervals");
        var one=new Dictionary<string,long>{{"pid_5_luid_0_eng_1",300},{"pid_5_luid_0_eng_2",100}};
        var two=new Dictionary<string,long>{{"pid_5_luid_0_eng_1",400},{"pid_5_luid_0_eng_2",25}};
        var gpu=SmartScan.Engines(one,two,200);
        Assert(gpu[5].Count==1&&gpu[5]["_luid_0_eng_1"]==50&&SmartScan.Engines(one,two,0).Count==0,"GPU counter delta and reset");
        string path=Path.GetFullPath("tests/PulseFixtureAppBurn.exe");
        var app=new DesktopApp{Entry=new RestartEntry{Exe=path}};
        var policy=SmartPolicy.Read(new[]{"+"+path});
        Assert(policy.Allows(app)&&!SmartPolicy.Read(new[]{"+"+path,"-"+path}).Allows(app),"smart exact path and permanent exclusion");
        app.AutoKeep=true;Assert(!policy.Allows(app),"keep sensitive apps");
        app.AutoKeep=false;app.LockReason="game";Assert(!policy.Allows(app),"protect game family");
        Call("Select",Game.From(game));
        string target=game.MainModule.FileName;
        Press("Smart");Press("Cancel");
        Assert(!(bool)typeof(MainUI).GetField("smart",flags).GetValue(ui),"cancel smart leaves previous mode");
        Press("Smart");
        ((Dictionary<string,bool>)typeof(MainUI).GetField("smartDraft",flags).GetValue(ui))[path]=true;
        Press("Accept");
        Assert(File.ReadAllLines(Path.Combine(Session.Folder,"settings.txt")).Contains("@smart|"+target+"|"+path+"|1"),"save smart per game path");
        Call("Select",Game.FileTarget(Path.GetFullPath("tests/PulseFixtureParent.exe")));
        Assert(!((IEnumerable<string>)Call("SmartLines")).Contains("+"+path),"different games have separate permissions");
        Call("Select",Game.From(game));
        var a=Frames.Compute(Enumerable.Repeat(11.0,5400).ToList());a.Source="Умный фон";
        var b=Frames.Compute(Enumerable.Repeat(12.0,5000).ToList());b.Source="Максимальный";
        Call("StoreRun",target,1,a);Call("StoreRun",target,1,b);
        var comparisons=(Dictionary<string,Dictionary<string,Frames>>)typeof(MainUI).GetField("backgroundRuns",flags).GetValue(ui);
        Assert(comparisons[target].Count==2&&comparisons[target]["Умный фон"]==a,"retain measurements for both background modes");
        Press("Fps");Snapshot("smart-compare");Press("Accept");
        string hot=Path.Combine(Session.Folder,"hot"),pause=null;
        Process burner=null;
        try{
            File.Delete(hot);
            Press("Go");
            string ready=(string)typeof(MainUI).GetField("ready",flags).GetValue(ui);
            pause=ready+".paused";
            WaitFor(()=>Worker()!=null&&File.Exists(ready+".live"),"smart worker starts");
            burner=Launch("PulseFixtureAppBurn");
            WaitFor(()=>File.ReadAllText(ready+".live").Contains("Под наблюдением — 1"),"detect new approved application");
            Assert(Priority(burner)==ProcessPriorityClass.Normal&&Quality.Mode(burner)==0,"idle foreground candidates untouched");
            File.WriteAllText(hot,"run");
            WaitFor(()=>Priority(burner)==ProcessPriorityClass.BelowNormal&&Quality.Mode(burner)==3,"apply temporary limit under real CPU load");
            var map=HybridCpu.Detect();
            if(map!=null)Assert(HybridCpu.Current(burner).SequenceEqual(map.Small),"auto assignment to E cores");
            File.Delete(hot);
            WaitFor(()=>Priority(burner)==ProcessPriorityClass.Normal&&Quality.Mode(burner)==0&&HybridCpu.Current(burner).Length==0,"release after load decreases");
            File.WriteAllText(hot,"run");
            WaitFor(()=>Priority(burner)==ProcessPriorityClass.BelowNormal,"reapply on sustained load");
            File.WriteAllText(pause,"pause");
            WaitFor(()=>Priority(burner)==ProcessPriorityClass.Normal&&Quality.Mode(burner)==0&&HybridCpu.Current(burner).Length==0,"restore on simulated focus loss");
            WaitFor(()=>File.ReadAllText(ready+".live").Contains("PulseFixtureAppBurn.exe"),"list affected apps while paused");
            File.Delete(pause);
            WaitFor(()=>Priority(burner)==ProcessPriorityClass.BelowNormal,"resume when game regains focus");
            burner.PriorityClass=ProcessPriorityClass.Idle;
            WaitFor(()=>Quality.Mode(burner)==0&&HybridCpu.Current(burner).Length==0,"release smart overrides after manual change");
            Press("Go");WaitFor(()=>Worker()==null,"smart stops");
            Assert(Priority(burner)==ProcessPriorityClass.Idle&&!File.Exists(Session.FileName)&&!File.Exists(ready+".rules")&&!File.Exists(ready+".live"),"retain manual priority and clean smart state");
            var report=Reports.Load().First();
            Assert(report.Mode=="Умный фон"&&report.Reduced==1&&report.Restored,"report counts unique limited processes");
            Assert(!File.ReadAllText(Reports.FileName).Contains("PulseFixtureAppBurn"),"keep monitored application names out of report history");
            burner.PriorityClass=ProcessPriorityClass.Normal;
            Press("Go");
            WaitFor(()=>Priority(burner)==ProcessPriorityClass.BelowNormal&&Quality.Mode(burner)==3,"smart applies to approved busy process at session start");
            Worker().Kill();
            WaitFor(()=>Worker()==null&&!File.Exists(Session.FileName),"recover smart journal after worker crash");
            Assert(Priority(burner)==ProcessPriorityClass.Normal&&Quality.Mode(burner)==0&&HybridCpu.Current(burner).Length==0,"worker crash restores dynamic priority, EcoQoS and CPU sets");
            Call("Select",Game.From(game));
            Press("Go");WaitFor(()=>Priority(burner)==ProcessPriorityClass.BelowNormal&&Quality.Mode(burner)==3,"smart starts after recovery");
            Press("Go");WaitFor(()=>Worker()==null,"stop with smart limits active");
            Assert(Priority(burner)==ProcessPriorityClass.Normal&&Quality.Mode(burner)==0&&HybridCpu.Current(burner).Length==0,"manual stop while busy restores all settings");
            File.Delete(Reports.FileName);
            Press("Standard");
        }finally{
            File.Delete(hot);if(pause!=null)File.Delete(pause);
            if(Worker()!=null){Press("Go");Worker().WaitForExit(6000);Call("Tick");}
            if(burner!=null){if(!burner.HasExited)burner.Kill();burner.Dispose();}
        }
    }
    static void CheckLibrary(){
        var bar=new DesktopApp{Entry=new RestartEntry{Exe="GameBar.exe"},Component=Components.XboxKey};
        var overlay=new DesktopApp{Entry=new RestartEntry{Exe="NVIDIA Overlay.exe"},Component=Components.NvidiaKey};
        var browser=new DesktopApp{Entry=new RestartEntry{Exe="browser.exe",HadWindow=true}};
        Assert(MainUI.PresetKeep("Team",bar,false)&&!MainUI.PresetKeep("Solo",bar,false),"team keeps Xbox voice chat");
        Assert(MainUI.PresetKeep("Stream",overlay,false)&&MainUI.PresetKeep("Stream",browser,false),"stream keeps capture and browser");
        Assert(MainUI.PresetKeep("Solo",overlay,true),"manual keep wins over scenario");
        var r=new SessionReport{Game="Fixture.exe",Started=DateTime.UtcNow,Mode="Максимальный"};
        r.Add(new Reading{Cpu=0,Gpu=83,Video=3421,Temp=56,Ram=14500});
        r.Add(new Reading{Cpu=52,Temp=59,Ram=12400});
        Assert(r.PeakRam==14500&&r.MaxTemp==59&&r.CpuCount==2&&r.GpuCount==1&&r.CpuSum==52,"record zero, ignore absent values, keep peaks");
        Assert(SessionReport.Duration(3688)=="01:01:28","duration over one hour");
        File.Delete(Reports.FileName);
        for(int i=0;i<22;i++){r.Seconds=i;Reports.Save(r);}
        var rows=Reports.Load();
        Assert(rows.Count==20&&rows[0].Seconds==21&&rows[19].Seconds==2,"history bounded and newest first");
        try{Storage.Commit(Reports.FileName,s=>{s.WriteByte(0);throw new IOException();});}catch(IOException){}
        Assert(Reports.Load().Count==20,"failed write leaves previous history intact");
        Press("History");Press("ClearReports");
        Assert(File.Exists(Reports.FileName),"clear requires second click");
        Press("ClearReports");Assert(!File.Exists(Reports.FileName),"confirmed clear");
        Snapshot("history-empty");Press("Accept");
        var record=(CheckBox)w.FindName("Record");
        Press("History");record.IsChecked=false;record.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Press("Accept");
        Assert(File.ReadAllLines(Path.Combine(Session.Folder,"settings.txt")).Contains("@reports-off"),"remember local reports opt-out");
        Press("History");record.IsChecked=true;record.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));Press("Accept");
        Call("Remember",Path.GetFullPath("tests/PulseFixtureGame.exe"));
        Press("Choose");var query=(TextBox)w.FindName("GameQuery");
        query.Text="pulsefixturegame.exe";
        Assert(((StackPanel)w.FindName("Items")).Children.Count==2,"filter recent game by filename");
        Snapshot("picker");query.Text="ZZ_No_Game_123";
        Assert(((StackPanel)w.FindName("Items")).Children.Count==1,"empty game search");
        Press("Cancel");
    }
    [STAThread] public static int Main(string[] args){
        if(Process.GetCurrentProcess().ProcessName=="PulseFixtureAppSilent"){Thread.Sleep(75000);return 0;}
        if(Process.GetCurrentProcess().ProcessName.StartsWith("PulseFixtureApp"))return AppFixture();
        if(Process.GetCurrentProcess().ProcessName.StartsWith("PulseFixture")){Thread.Sleep(90000);return 0;}
        if(args.Length>0){
            if(args[0]=="--fixture"){Thread.Sleep(90000);return 0;}
            return Session.Worker(args);
        }
        try {
            var app=new Application();
            var vr=new Inventory();
            var appA=new DesktopApp{Entry=new RestartEntry{Exe="a.exe"}};
            appA.Members.Add(new ProcessRow{Id=11});appA.Members.Add(new ProcessRow{Id=42});
            var appB=new DesktopApp{Entry=new RestartEntry{Exe="b.exe"}};
            appB.Members.Add(new ProcessRow{Id=9});
            vr.Apps.Add(appA);vr.Apps.Add(appB);
            VideoCounters.Assign(vr,new Dictionary<int,long>{{11,3000000},{42,700000}});
            Assert(appA.Video==3700000 && appA.Members[1].Video==700000 && appB.Video==-1,"VRAM aggregation and missing data");
            if(!Session.Restore())throw new Exception("Test recovery failed");
            Directory.CreateDirectory(Session.Folder);
            File.WriteAllLines(Path.Combine(Session.Folder,"settings.txt"),new[]{"","GBP",String.Join(",",Session.Background),"standard"});
            ui=new MainUI();
            w=(Window)typeof(MainUI).GetField("w",flags).GetValue(ui);
            Thread.Sleep(500);Call("Tick");Call("Tick");Call("Tick");
            Press("Standard");Snapshot("preview"); Press("Choose");Assert(((Grid)w.FindName("Modal")).IsVisible || ((Grid)w.FindName("Modal")).Visibility==Visibility.Visible,"picker");
            Press("Cancel");Press("Edit");Press("Accept");CheckLibrary();
            if(Environment.GetEnvironmentVariable("MAX_ONLY")=="1"){MaximumChecks(); w.Close();return 0;}
            Power.Set(Power.Balanced); var power=Power.Current();
            using(var game=Launch("PulseFixtureGame"))
            using(var bg=Launch("PulseFixtureBackground"))
            using(var parent=Launch("PulseFixtureParent")) {
                try{
                    game.PriorityClass=bg.PriorityClass=ProcessPriorityClass.Normal;
                    CheckFrames(game);
                    CheckDrops(game);
                    CheckTuning(game);
                    CheckSmart(game);
                    var map=HybridCpu.Detect();
                    StartGame(game,bg);
                    Assert(Power.Current()==Power.High,"balanced to high (simulation)");
                    if(map!=null){
                        Assert(HybridCpu.Current(game).SequenceEqual(map.Fast),"game uses performance CPU sets");
                        Assert(HybridCpu.Current(bg).SequenceEqual(map.Small),"background uses efficient CPU sets");
                        Assert(!HybridCpu.Plan(new Journal(),bg,map.Fast),"existing CPU rules protected");
                    }
                    Assert(Quality.Mode(game)==1 && Quality.Mode(bg)==3,"HighQoS + EcoQoS");
                    Thread.Sleep(4450);Call("Tick");
                    Assert(((TextBlock)w.FindName("Elapsed")).Text!="00:00","live session duration");
                    Snapshot("active");
                    w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=-22000;w.Top=-22000;
                    w.ShowActivated=false;w.ShowInTaskbar=false;w.Show();Press("Tray");
                    var item=(System.Windows.Forms.ToolStripItem)typeof(MainUI).GetField("stopItem",flags).GetValue(ui);
                    Assert(item!=null&&item.Enabled,"tray stop available while playing");item.PerformClick();
                    WaitFor(()=>Worker()==null,"manual stop");
                    Call("Tick");Assert(!item.Enabled,"disable tray stop after restore");
                    Call("RestoreWindow");Assert(w.IsVisible,"return to a real window after tray stop");
                    Assert(Priority(game)==ProcessPriorityClass.Normal&&Priority(bg)==ProcessPriorityClass.Normal&&!File.Exists(Session.FileName),"manual undo");
                    Assert(Quality.Mode(game)==0 && Quality.Mode(bg)==0,"QoS restored");
                    if(map!=null)Assert(HybridCpu.Current(game).Length==0&&HybridCpu.Current(bg).Length==0,"CPU sets restored after tray stop");
                    Assert(Power.Current()==power,"balanced restored (simulation)");
                    var report=Reports.Load().First();
                    Assert(report.Seconds>=4&&report.CpuCount>0&&report.Samples>=2,"periodic readings with inactive window");
                    Assert(report.Game=="PulseFixtureGame.exe"&&report.Restored&&report.Priority&&report.Samples>0&&report.PeakRam>0,"worker writes completed local report");
                    Assert(!File.ReadAllText(Reports.FileName).Contains(Path.GetFullPath("tests")),"report excludes path");
                    Press("History");var record=(CheckBox)w.FindName("Record");
                    record.IsChecked=false;record.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));Press("Accept");
                    StartGame(game,bg);
                    bg.PriorityClass=ProcessPriorityClass.Idle;
                    Press("Go");WaitFor(()=>Worker()==null,"manual stop after user override");
                    Assert(Priority(bg)==ProcessPriorityClass.Idle,"manual override retained");bg.PriorityClass=ProcessPriorityClass.Normal;
                    Assert(Reports.Load().Count==1,"no new report when disabled");
                    Press("History");record.IsChecked=true;record.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));Press("Accept");
                    StartGame(game,bg);
                    Worker().Kill();
                    WaitFor(()=>Worker()==null&&!File.Exists(Session.FileName),"worker crash recovery");
                    Assert(Priority(game)==ProcessPriorityClass.Normal && Priority(bg)==ProcessPriorityClass.Normal,"worker crash undo");
                    if(map!=null)Assert(HybridCpu.Current(game).Length==0&&HybridCpu.Current(bg).Length==0,"CPU sets restored after worker crash");
                    var key="PulseStop"+Guid.NewGuid().ToString("N");
                    using(var evt=new EventWaitHandle(false,EventResetMode.ManualReset,key))
                    using(var worker=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                        "--guard "+Session.Key(parent)+" "+Session.Key(game)+" "+key+" GB "+Session.Key(bg)){UseShellExecute=false,CreateNoWindow=true})) {
                        WaitFor(()=>Priority(game)==ProcessPriorityClass.AboveNormal&&Priority(bg)==ProcessPriorityClass.BelowNormal,"independent guard");
                        parent.Kill();
                        Assert(worker.WaitForExit(6000)&&worker.ExitCode==0,"parent crash detection");
                        Assert(Priority(game)==ProcessPriorityClass.Normal&&Priority(bg)==ProcessPriorityClass.Normal,"parent crash undo");
                    }
                    StartGame(game,bg);game.Kill();
                    WaitFor(()=>Worker()==null,"automatic game exit");
                    Assert(Priority(bg)==ProcessPriorityClass.Normal&&!File.Exists(Session.FileName),"game exit undo");
                    Assert(Power.Current()==power,"power restored on game exit (simulation)");
                    Guid custom=Guid.NewGuid();Power.Set(custom);
                    Call("Select",Game.FileTarget(Path.GetFullPath("tests/PulseFixtureGame.exe")));
                    Press("Go");
                    WaitFor(()=>((TextBlock)w.FindName("State")).Text=="Режим включён","launch game by EXE");
                    Assert(Power.Current()==custom,"custom plan retained (simulation)");
                    var selected=(Game)typeof(MainUI).GetField("selected",flags).GetValue(ui);
                    using(var launched=Process.GetProcessById(selected.Id)){
                        Assert(Priority(launched)==ProcessPriorityClass.AboveNormal,"launched game priority");
                        launched.Kill();
                    }
                    WaitFor(()=>Worker()==null,"launched game auto stop");
                    Assert(Priority(bg)==ProcessPriorityClass.Normal && Quality.Mode(bg)==0 && Power.Current()==custom,"all reverted after EXE launch");
                    Power.Set(power);
                    using(var other=Launch("PulseFixtureGame")){ try { StartGame(other,bg);
                    var manual=Guid.NewGuid();Power.Set(manual);
                    Press("Go");WaitFor(()=>Worker()==null,"end after manual power change");
                    Assert(Power.Current()==manual,"manual power override retained (simulation)");
                    Power.Set(power);}finally{if(!other.HasExited)other.Kill();}}
                }finally{foreach(var p in new[]{game,bg,parent})if(!p.HasExited)p.Kill();}
            }
            MaximumChecks();
            Assert(Reports.Load().First().GameEnded && Reports.Load().First().Features.Contains("NVIDIA"),"report contains automatic exit and overlay result");
            Press("History");Press("ThisGame");
            Assert(((StackPanel)w.FindName("Items")).Children.Count>0,"filtered history opens after tray session");
            Snapshot("reports");Press("EveryGame");Press("Accept");
            Assert(w.IsVisible,"reports displayed after tray restore");
            w.Close();return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
 }
}
