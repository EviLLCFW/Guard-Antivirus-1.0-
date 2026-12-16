using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

partial class Guard
{
    const long GraphWindow=600_000;
    sealed record PerfPoint(long At,double Value);
    sealed class PerfSeries {
        readonly Queue<PerfPoint> entries=new();
        public void Add(long time,double value){
            if(!double.IsFinite(value)||value<0)return;
            entries.Enqueue(new(time,value));
            Trim(time);
        }
        void Trim(long time){
            while(entries.Count>240||entries.Count>0&&time-entries.Peek().At>GraphWindow)entries.Dequeue();
        }
        public PerfPoint[] Values(long time){Trim(time);return entries.ToArray();}
        public void Reset()=>entries.Clear();
    }
    readonly PerfSeries systemCpu=new(),systemRam=new(),chipCpu=new(),chipGpu=new(),gameFrames=new();
    string perfGameName="";
    int perfGamePid;
    StackPanel perfHistory;
    Action<long> drawPerf;
    Action<int> selectPerf;
    bool fetchingTemp;
    long nextHeat;

    [DllImport("kernel32.dll",EntryPoint="GetSystemTimes",ExactSpelling=true)]
    static extern bool PerfSystemTimes(out long idle,out long kernel,out long user);
    sealed record ProcessorTime(long Idle,long Kernel,long User);
    static double? ProcessorBusy(ProcessorTime last,ProcessorTime next){
        if(last==null||next==null||next.Idle<last.Idle||next.Kernel<last.Kernel||next.User<last.User)return null;
        // GetSystemTimes includes idle time in the kernel counter.
        double elapsed=next.Kernel-last.Kernel+(next.User-last.User);
        double idle=next.Idle-last.Idle;
        return elapsed<=0||idle>elapsed?null:100*(elapsed-idle)/elapsed;
    }

    void RecordGameFrames(int pid,string name,double fps){
        if(pid!=perfGamePid||name!=perfGameName)gameFrames.Reset();
        perfGameName=name;perfGamePid=pid;
        gameFrames.Add(Environment.TickCount64,fps);
    }
    void SaveTemperatures(ChipTemp[] data){
        long now=Environment.TickCount64;
        var cpu=Hottest(data,"cpu");var gpu=Hottest(data,"gpu");
        if(cpu!=null)chipCpu.Add(now,cpu.Value);
        if(gpu!=null)chipGpu.Add(now,gpu.Value);
        nextHeat=now+(cpu==null&&gpu==null?60000:15000);
    }

    void StartPerformance(){
        if(testing)return;
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(3)};
        bool disposed=false;
        ProcessorTime prior=null;
        bool Visible()=>perfHistory.IsVisible&&IsVisible&&WindowState!=WindowState.Minimized;
        bool Capture()=>activeGame?.Record!=false&&(Visible()||manualGaming||DevicePrefs.Auto&&autoGaming);
        async Task ReadHeat(){
            fetchingTemp=true;
            try{
                var samples=JsonSerializer.Deserialize<ChipTemp[]>(await Run(sensorQuery))??[];
                if(!disposed&&Capture())SaveTemperatures(samples);
            }catch{nextHeat=Environment.TickCount64+60000;}
            finally{fetchingTemp=false;}
        }
        void Update(){
            if(disposed)return;
            long time=Environment.TickCount64;
            if(Capture()){
                try{
                    ProcessorTime current=PerfSystemTimes(out long idle,out long kernel,out long user)
                        ?new(idle,kernel,user):null;
                    if(ProcessorBusy(prior,current) is double usage)systemCpu.Add(time,usage);
                    prior=current;
                    var memory=new MaintenanceMemory{Size=(uint)Marshal.SizeOf<MaintenanceMemory>()};
                    if(MaintenanceReadMemory(ref memory)&&memory.Load<=100)systemRam.Add(time,memory.Load);
                }catch{prior=null;}
                if(!fetchingTemp&&time>=nextHeat)_=ReadHeat();
            }else prior=null;
            if(Visible())drawPerf(time);
        }
        timer.Tick+=(_,_)=>Update();
        perfHistory.IsVisibleChanged+=(_,_)=>Update();
        Closed+=(_,_)=>{disposed=true;timer.Stop();};
        timer.Start();Update();
    }

    static Action<long> PerfPlot(Panel host,PerfSeries series,Func<string> caption,string unit,string color,
        double limit,int maxGap,string missing){
        var area=Stack(host);
        area.Margin=new Thickness(0,8,0,3);
        var head=Add(area,new DockPanel());
        var stats=Text(head,"",12);
        DockPanel.SetDock(stats,Dock.Right);
        var title=Text(head,caption(),15,color);
        var graph=Add(area,new Grid{Height=56,ClipToBounds=true,Margin=new Thickness(0,4,0,1)});
        return time=>{
            var samples=series.Values(time);
            graph.Children.Clear();title.Text=caption();
            if(samples.Length==0){
                stats.Text="—";
                var hint=Text(graph,missing,12);hint.VerticalAlignment=VerticalAlignment.Center;
                return;
            }
            var values=samples.Select(x=>x.Value).ToArray();
            string Metric(double value)=>value.ToString("N1")+unit;
            var latest=samples[^1];
            title.Text+="   "+Metric(latest.Value);
            stats.Text=L("Min.","Min","Min.")+" "+Metric(values.Min())+"   ·   Ø "+Metric(values.Average())+"   ·   "+
                L("Max.","Max","Max.")+" "+Metric(values.Max());
            var art=new Canvas{Width=760,Height=56,ClipToBounds=true};
            Add(graph,new Viewbox{Stretch=Stretch.Fill,Child=art});
            foreach(int y in new[]{3,28,53})Add(art,new Line{X1=0,X2=760,Y1=y,Y2=y,Stroke=C(hair),StrokeThickness=1});
            double scale=Math.Max(limit,values.Max());
            var brush=C(color);
            Point Position(PerfPoint x)=>new(755-750d*(time-x.At)/GraphWindow,53-50*x.Value/scale);
            Polyline line=null;
            void Marker(Point p,double diameter){
                var dot=Add(art,new Ellipse{Width=diameter,Height=diameter,Fill=brush});
                Canvas.SetLeft(dot,p.X-diameter/2);Canvas.SetTop(dot,p.Y-diameter/2);
            }
            for(int i=0;i<samples.Length;i++){
                var point=Position(samples[i]);
                if(i==0||samples[i].At-samples[i-1].At>maxGap){
                    line=Add(art,new Polyline{Stroke=brush,StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round});
                    Marker(point,4);
                }
                line.Points.Add(point);
            }
            Marker(Position(latest),6);
            graph.ToolTip=L("Letzter Messwert","Last reading","Dernière mesure")+"  "+
                DateTime.Now.AddMilliseconds(latest.At-time).ToString("T")+"   ·   "+samples.Length+" ×   ·   0 – "+Metric(scale);
        };
    }

    void PerformanceHistory(StackPanel host){
        perfHistory=host;
        var card=Surface(host);
        var bar=Add(card,new DockPanel());
        var clear=MonitorSmall(bar,L("Leeren","Clear","Effacer"),()=>{
            foreach(var series in new[]{systemCpu,systemRam,chipCpu,chipGpu,gameFrames})series.Reset();
            perfGameName="";drawPerf(Environment.TickCount64);
        });
        DockPanel.SetDock(clear,Dock.Right);
        Text(bar,L("Letzte 10 Minuten","Last 10 minutes","10 dernières minutes"),19,white);
        Text(card,L("Guard sammelt hier und im Spielmodus lokale Messwerte. Die Kurven zeigen den jeweils letzten Wert und den Durchschnitt der Stichproben. Lücken bedeuten fehlende Daten.",
            "Guard samples locally on this tab and in gaming mode. Charts show the latest reading and the sample average. Gaps indicate missing data.",
            "Guard mesure localement dans cet onglet et en mode jeu. Les courbes indiquent la dernière mesure et la moyenne des échantillons. Les interruptions signalent des données manquantes."),13);
        var axis=Text(card,"",12);
        var wait=L("Warte auf Messwerte …","Waiting for readings…","En attente de mesures…");
        var noTemp=L("Keine Messung. LibreHardwareMonitor oder OpenHardwareMonitor muss Temperaturwerte über WMI bereitstellen.",
            "No reading. LibreHardwareMonitor or OpenHardwareMonitor must provide WMI temperatures.",
            "Aucune mesure. LibreHardwareMonitor ou OpenHardwareMonitor doit fournir les températures via WMI.");
        var noFrames=L("Für FPS benötigt Guard ein erkanntes Spiel und aktive RTSS-Daten.",
            "FPS requires a recognized game and active RTSS data.","Les FPS nécessitent un jeu détecté et des données RTSS actives.");
        var plots=new[]{
            PerfPlot(card,systemCpu,()=>"CPU"," %",mint,100,6500,wait),
            PerfPlot(card,systemRam,()=>"RAM"," %","#AD9AFF",100,6500,wait),
            PerfPlot(card,chipCpu,()=>"CPU"," °C","#FFB47A",100,32000,noTemp),
            PerfPlot(card,chipGpu,()=>"GPU"," °C","#85BEFF",100,32000,noTemp),
            PerfPlot(card,gameFrames,()=>gameFrames.Values(Environment.TickCount64).Length==0?"FPS":"FPS · "+ShortText(perfGameName,16),
                "",mint,60,6500,noFrames)
        };
        drawPerf=time=>{
            var now=DateTime.Now;
            axis.Text=now.AddMinutes(-10).ToString("T")+"   →   "+now.ToString("T")+"    ·    "+
                L("CPU, RAM, FPS alle 3 s, Sensoren ab 15 s","CPU, RAM, FPS every 3 s, sensors every 15 s or longer",
                  "CPU, RAM, FPS toutes les 3 s, capteurs à partir de 15 s");
            foreach(var plot in plots)plot(time);
        };
        drawPerf(Environment.TickCount64);
    }

    void OpenPerformance(int index){
        selectPerf(index);ShowPage(22);
    }
    void PerformancePage(StackPanel page){
        var nav=Add(page,new WrapPanel{Margin=new Thickness(0,0,0,12)});
        string[] labels=[L("Verlauf","History","Historique"),L("Spielprofile","Game profiles","Profils de jeu"),
            L("Bluescreens","Blue screens","Écrans bleus"),L("Treiber","Drivers","Pilotes"),L("Kurztest","Benchmark","Test rapide")];
        var panels=labels.Select(_=>Stack(page)).ToArray();
        var buttons=new Button[labels.Length];
        selectPerf=index=>{
            for(int i=0;i<buttons.Length;i++){
                panels[i].Visibility=index==i?Visibility.Visible:Visibility.Collapsed;
                buttons[i].Background=C(index==i?mint:panel);buttons[i].Foreground=C(index==i?ink:white);
            }
        };
        for(int i=0;i<labels.Length;i++){
            int tab=i;
            buttons[i]=MonitorSmall(nav,labels[i],()=>selectPerf(tab));
        }
        selectPerf(0);
        PerformanceHistory(panels[0]);PerformanceProfiles(panels[1]);PerformanceStops(panels[2]);
        PerformanceDrivers(panels[3]);PerformanceBenchmark(panels[4]);
    }
}
