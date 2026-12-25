using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Text;
using System.Collections.Generic;

namespace Pulse {
 internal class Reading {
    internal int Cpu=-1,Gpu=-1,Temp=-1,Ram=-1,RamTotal=-1,Video=-1,VideoTotal=-1;
    internal long SystemTicks,IdleTicks;
 }
 internal sealed class Hardware {
    internal Reading Latest {get;private set;}
    [StructLayout(LayoutKind.Sequential)] struct Ram {
        public uint Size,Load; public ulong Total,Available,A,B,C,D,E;
    }
    [StructLayout(LayoutKind.Sequential)] struct GpuRam {public ulong Total,Free,Used;}
    [StructLayout(LayoutKind.Sequential)] struct Load {public uint GPU,Memory;}
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Ram data);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint i,out IntPtr d);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr d,out Load usage);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr d,out GpuRam ram);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetName(IntPtr d,StringBuilder data,uint size);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr d,int sensor,out uint temp);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrentClocksEventReasons(IntPtr d,out ulong reasons);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr d,out ulong reasons);
    bool legacyReasons,noReasons;
    internal int ThermalState(){
        if(gpu==IntPtr.Zero||noReasons)return -1;
        try{
            ulong mask=0;int status=-1;
            if(!legacyReasons)try{status=nvmlDeviceGetCurrentClocksEventReasons(gpu,out mask);}
                catch(EntryPointNotFoundException){legacyReasons=true;}
            if(legacyReasons)status=nvmlDeviceGetCurrentClocksThrottleReasons(gpu,out mask);
            // NVML SW and HW thermal slowdown only. A power cap is not a thermal event.
            if(status==0)return (mask&0x60UL)!=0?1:0;
        }catch{noReasons=true;}
        return -1;
    }
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetEncoderStats(IntPtr d,out uint count,out uint fps,out uint latency);
    internal static bool EncoderBusy(){
        try{
            if(nvmlInit_v2()!=0)return false;
            try{
                IntPtr handle;uint count,rate,latency;
                return nvmlDeviceGetHandleByIndex_v2(0,out handle)==0 &&
                    nvmlDeviceGetEncoderStats(handle,out count,out rate,out latency)==0 && count>0;
            }finally{nvmlShutdown();}
        }catch{return false;}
    }
    internal static long AvailableMiB() {
        var mem=new Ram();mem.Size=(uint)Marshal.SizeOf(mem);
        return GlobalMemoryStatusEx(ref mem)?(long)(mem.Available/1048576):-1;
    }
    long lastTime,lastIdle;
    bool nv;
    IntPtr gpu;
    public string Name="Датчики NVIDIA недоступны";
    class Meter {
        readonly TextBlock value,tag;
        readonly Canvas graph=new Canvas{Width=178,Height=27,Margin=new Thickness(0,5,0,0)};
        readonly Brush ink;
        readonly List<double> samples=new List<double>();
        readonly bool memory;
        long last;
        public Meter(Panel panel,string title,string color,bool capacity) {
            memory=capacity;ink=ColorOf(color);
            var line=new StackPanel{Margin=new Thickness(16,12,16,8)};
            var header=new DockPanel();
            tag=new TextBlock{Foreground=ink,FontSize=12,VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(tag,Dock.Right);header.Children.Add(tag);
            header.Children.Add(new TextBlock{Text=title,FontSize=13,Foreground=ColorOf("#B6BDC9")});
            line.Children.Add(header);
            value=new TextBlock{Text="—",FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,3,0,0)};
            line.Children.Add(value);line.Children.Add(graph);
            panel.Children.Add(new Border{Margin=new Thickness(6,0,6,0),CornerRadius=new CornerRadius(14),Background=ColorOf("#1B1E23"),Child=line,
                ToolTip=title+" по всему ПК. До 30 последних замеров в активном окне. Шкала от 0 до 100 %."});
        }
        public void Show(double pct,string s){
            if(value.Text!=s)value.Text=s;
            long now=DateTime.UtcNow.Ticks;
            if(now-last>TimeSpan.FromSeconds(5).Ticks)samples.Clear();
            last=now;graph.Children.Clear();
            graph.Children.Add(new Line{X1=0,X2=178,Y1=24,Y2=24,Stroke=ColorOf("#363D43"),StrokeThickness=1});
            if(pct<0){samples.Clear();tag.Text="";return;}
            pct=Math.Min(100,pct);
            samples.Add(pct);if(samples.Count>30)samples.RemoveAt(0);
            tag.Text=memory?pct.ToString("0")+" %":samples.Count>1?"↑ "+System.Linq.Enumerable.Max(samples).ToString("0")+" %":"";
            var points=new PointCollection();
            for(int i=0;i<samples.Count;i++)points.Add(new Point(samples.Count==1?175:2+173.0*i/(samples.Count-1),24-21*samples[i]/100.0));
            var end=points[points.Count-1];
            if(samples.Count>1){
                var fill=points.Clone();
                fill.Add(new Point(175,27));fill.Add(new Point(points[0].X,27));
                var shade=new LinearGradientBrush(((SolidColorBrush)ink).Color,Colors.Transparent,90);
                graph.Children.Add(new Polygon{Points=fill,Fill=shade,Opacity=.28});
                graph.Children.Add(new Polyline{Points=points,Stroke=ink,StrokeThickness=1.65,StrokeLineJoin=PenLineJoin.Round});
            }
            var dot=new Ellipse{Width=5,Height=5,Fill=ink};
            Canvas.SetLeft(dot,end.X-2.5);Canvas.SetTop(dot,end.Y-2.5);graph.Children.Add(dot);
        }
    }
    Meter cpu,ram,video,vram;
    internal static SolidColorBrush ColorOf(string s) {
        var b=(SolidColorBrush)new BrushConverter().ConvertFromString(s);
        b.Freeze(); return b;
    }
    public Hardware(Panel panel) {
        if(panel!=null){cpu=new Meter(panel,"Процессор","#69E2C2",false);video=new Meter(panel,"Видеокарта","#BDF966",false);
        ram=new Meter(panel,"ОЗУ","#C1ABFF",true);vram=new Meter(panel,"Видеопамять","#7EC8FA",true);}
        try {
            nv=nvmlInit_v2()==0;
            if(nv && nvmlDeviceGetHandleByIndex_v2(0,out gpu)==0) {
                StringBuilder name=new StringBuilder(128);
                if(nvmlDeviceGetName(gpu,name,128)==0)Name=name.ToString();
            }
        } catch { gpu=IntPtr.Zero; }
        Update();
    }
    public void Shutdown(){if(nv)try{nvmlShutdown();}catch{}}
    static string Capacity(ulong used,ulong total) {
        return String.Format("{0:0.0} / {1:0.#} ГБ",used/1073741824.0,total/1073741824.0);
    }
    public void Update() {
        var r=Latest=new Reading();
        long i,k,u;
        if(GetSystemTimes(out i,out k,out u)) {
            r.SystemTicks=k+u;r.IdleTicks=i;
            long delta=k+u-lastTime;
            if(lastTime>0 && delta>0 && delta<TimeSpan.TicksPerSecond*12L*Environment.ProcessorCount)
                r.Cpu=(int)Math.Round(Math.Max(0,Math.Min(100,100-100.0*(i-lastIdle)/delta)));
            lastTime=k+u;lastIdle=i;
        }
        Ram m=new Ram();m.Size=(uint)Marshal.SizeOf(m);
        if(GlobalMemoryStatusEx(ref m)){
            r.Ram=(int)((m.Total-m.Available)/1048576);
            r.RamTotal=(int)(m.Total/1048576);
        }
        GpuRam mem=new GpuRam();
        if(gpu!=IntPtr.Zero)try{
            Load load;uint temp;
            if(nvmlDeviceGetUtilizationRates(gpu,out load)==0 && load.GPU<=100)r.Gpu=(int)load.GPU;
            if(nvmlDeviceGetTemperature(gpu,0,out temp)==0)r.Temp=(int)temp;
            if(nvmlDeviceGetMemoryInfo(gpu,out mem)==0 && mem.Total!=0){
                r.Video=(int)(mem.Used/1048576);r.VideoTotal=(int)(mem.Total/1048576);
            }
        }catch{gpu=IntPtr.Zero;}
        if(cpu==null)return;
        cpu.Show(r.Cpu,r.Cpu<0?"—":r.Cpu+" %");
        ram.Show(r.Ram<0?-1:(double)m.Load,r.Ram<0?"—":Capacity(m.Total-m.Available,m.Total));
        video.Show(r.Gpu,r.Gpu<0?"—":r.Gpu+" %"+(r.Temp<0?"":"  ·  "+r.Temp+" °C"));
        vram.Show(r.Video<0?-1:100.0*mem.Used/mem.Total,r.Video<0?"—":Capacity(mem.Used,mem.Total));
    }
    public static ImageSource Landscape() {
        var group=new DrawingGroup();
        using(DrawingContext dc=group.Open()) {
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,535,204));
            var halo=new RadialGradientBrush(Color.FromArgb(38,171,242,65),Colors.Transparent);
            dc.DrawEllipse(halo,null,new Point(347,104),180,104);
            dc.PushClip(new RectangleGeometry(new Rect(0,0,535,204),16,16));
            for(int j=0;j<52;j++){
                double t=j/51.0;
                var g=new StreamGeometry();
                using(var ctx=g.Open()){
                    for(int x=0;x<=536;x+=2) {
                        double u=x-74*t;
                        double y=144+73*t-42*Math.Exp(-Math.Pow((u-145)/58,2))
                          -115*Math.Exp(-Math.Pow((u-320+18*Math.Cos(t*4))/67,2))*(1-.5*t)
                          -62*Math.Exp(-Math.Pow((u-523)/66,2))
                          +12*Math.Sin(x*.034+t*4)+7*Math.Cos(x*.069-t*3);
                        if(x==0)ctx.BeginFigure(new Point(x,y),false,false);
                        else ctx.LineTo(new Point(x,y),true,false);
                    }
                }
                var ink=new LinearGradientBrush();
                ink.StartPoint=new Point(0,.5);ink.EndPoint=new Point(1,.5);
                ink.GradientStops.Add(new GradientStop(Colors.Transparent,.045));
                ink.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(76-49*t),135,216,135),.32));
                ink.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(220-165*t),199,255,91),.69));
                ink.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(119-80*t),122,217,99),1));
                dc.DrawGeometry(null,new Pen(ink,.98),g);
            }
            dc.Pop();
        }
        group.Freeze();
        var image=new DrawingImage(group);image.Freeze();return image;
    }
 }
}
