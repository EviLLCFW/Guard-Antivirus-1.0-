using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Guard
{
    sealed class HardwareOptions {
        public bool Auto {get;set;}=true;
        public bool Install {get;set;}
        public List<GameProfile> Profiles {get;set;}=[];
    }
    HardwareOptions hardwarePreferences;
    HardwareOptions DevicePrefs=>hardwarePreferences??=testing?new HardwareOptions():
        ReadSetting<HardwareOptions>(Path.Combine(dataFolder,"Hardware.json"));
    void SaveDevices()=>SaveSetting("Hardware",DevicePrefs);

    static class GameWindows {
        [StructLayout(LayoutKind.Sequential)] internal struct Box { public int Left,Top,Right,Bottom; }
        [StructLayout(LayoutKind.Sequential)] internal struct Monitor { public int Size; public Box Bounds,Work; public int Flags; }
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd,out Box rect);
        [DllImport("user32.dll")] internal static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
        [DllImport("user32.dll",EntryPoint="GetMonitorInfoW",ExactSpelling=true)] internal static extern bool GetMonitorInfo(IntPtr handle,ref Monitor monitor);
        [DllImport("shell32.dll")] internal static extern int SHQueryUserNotificationState(out int mode);
    }

    // Shared RTSS v2 app entries use a PID and a running sample interval in ms.
    // The mapping is optional and opened read-only. Validate all offsets before use.
    static double? FrameSample(Func<long,uint> word,long capacity,int pid,uint now) {
        if(pid<=0||capacity<20||word(0)!=0x52545353||word(4)>>16!=2)return null;
        long size=word(8),offset=word(12),count=word(16);
        if(size<280||offset<20||count>4096||offset+size*count>capacity)return null;
        for(int i=0;i<count;i++,offset+=size) {
            if(word(offset)!=pid)continue;
            uint end=word(offset+272),start=word(offset+268),frames=word(offset+276);
            uint delta=unchecked(end-start);
            if(delta is 0 or >10000||frames==0||unchecked(now-end)>5000||
               word(offset+272)!=end||word(offset)!=pid)return null;
            double rate=frames*1000d/delta;
            return rate<=10000?rate:null;
        }
        return null;
    }
    static double? ReadFrames(int pid) {
        try {
            using var map=MemoryMappedFile.OpenExisting("RTSSSharedMemoryV2",MemoryMappedFileRights.Read);
            using var view=map.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read);
            return FrameSample(view.ReadUInt32,view.Capacity,pid,unchecked((uint)Environment.TickCount));
        }catch{return null;}
    }
    static readonly string[] GameFolders=[@"\steamapps\common\",@"\Epic Games\",@"\XboxGames\",@"\GOG Games\",@"\GOG Galaxy\Games\",@"\EA Games\",@"\Ubisoft Game Launcher\games\"];
    static bool IsGameFolder(string path)=>GameFolders.Any(x=>path.Contains(x,StringComparison.OrdinalIgnoreCase));
    sealed record GameReading(int Pid,string Name,double? Fps,bool Recognized,bool Record);
    static GameReading FindGame(bool manual,GameProfile[] profiles) {
        try{
            var hwnd=GameWindows.GetForegroundWindow();
            if(hwnd==IntPtr.Zero||GameWindows.GetWindowThreadProcessId(hwnd,out uint pid)==0||pid==Environment.ProcessId)return null;
            bool d3d=GameWindows.SHQueryUserNotificationState(out int mode)==0&&mode==3;
            var monitor=new GameWindows.Monitor{Size=Marshal.SizeOf<GameWindows.Monitor>()};
            bool full=GameWindows.GetWindowRect(hwnd,out var rect)&&
                GameWindows.GetMonitorInfo(GameWindows.MonitorFromWindow(hwnd,2),ref monitor)&&
                rect.Left<=monitor.Bounds.Left&&rect.Top<=monitor.Bounds.Top&&
                rect.Right>=monitor.Bounds.Right&&rect.Bottom>=monitor.Bounds.Bottom;
            if(!d3d&&!full&&!manual&&profiles.Length==0)return null;
            using var process=Process.GetProcessById((int)pid);
            string name=process.ProcessName;
            if(name is "explorer" or "dwm" or "ShellExperienceHost")return null;
            string path="";
            if(profiles.Length>0||full&&!d3d)try{path=process.MainModule?.FileName??"";}catch{}
            var profile=MatchGame(profiles,path);
            if(!full&&!d3d&&!manual&&profile==null)return null;
            bool record=profile?.Record??true;
            var fps=record?ReadFrames((int)pid):null;
            bool recognized=GameRecognized(profile,d3d,full,IsGameFolder(path),fps.HasValue);
            return recognized||manual&&(fps.HasValue||profile!=null)
                ?new((int)pid,ShortText(name,70),fps,recognized,record):null;
        }catch{return null;}
    }

    bool manualGaming,autoGaming;
    long awaitingGameSince;
    static bool WaitingForGame(long since,long now)=>since>0&&now>=since&&now-since<6000;
    bool LookingForGame=>DevicePrefs.Auto&&WaitingForGame(awaitingGameSince,Environment.TickCount64);
    bool GamingActive=>manualGaming||LookingForGame||(DevicePrefs.Auto&&autoGaming);
    GameReading activeGame,lastFrames;
    DateTime lastFrameTime;
    Action refreshGaming;
    void StartGameMonitor() {
        if(testing)return;
        // The schedule runs every two seconds. Hold it until the initial
        // foreground check completes, even if the worker has to wait to run.
        // A stalled provider must not block antivirus tasks indefinitely.
        if(DevicePrefs.Auto)awaitingGameSince=Environment.TickCount64;
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(3)};
        bool reading=false,disposed=false;
        async void Tick(object sender,EventArgs args){
            if(reading||disposed||(!DevicePrefs.Auto&&!manualGaming))return;
            reading=true;
            try{
                bool manual=manualGaming;
                var profiles=ProfileSnapshot();
                var sample=await Task.Run(()=>FindGame(manual,profiles));
                if(disposed)return;
                awaitingGameSince=0;
                activeGame=manualGaming||DevicePrefs.Auto?sample:null;
                autoGaming=DevicePrefs.Auto&&sample?.Recognized==true;
                if(sample?.Fps!=null){lastFrames=sample;lastFrameTime=DateTime.Now;}
                if(sample?.Record==false)lastFrames=null;
                if(activeGame?.Fps is double value)RecordGameFrames(activeGame.Pid,activeGame.Name,value);
                refreshGaming?.Invoke();
            }finally{reading=false;}
        }
        timer.Tick+=Tick;
        Closed+=(_,_)=>{disposed=true;timer.Stop();};
        timer.Start();Tick(null,EventArgs.Empty);
    }

    void GamingPage(StackPanel page){
        var mode=Surface(page);
        var status=Text(mode,"",20,mint);
        Text(mode,L("Guard verschiebt geplante Prüfungen und unterdrückt Pop-ups. Der Echtzeitschutz von Windows bleibt unverändert.",
            "Guard defers scheduled checks and silences pop-ups. Windows real-time protection is unchanged.",
            "Guard reporte les analyses planifiées et masque les notifications. La protection en temps réel de Windows reste inchangée."),13);
        Switch(mode,L("Manuell aktivieren","Enable manually","Activation manuelle"),
            L("Bleibt bis zum Ausschalten oder Beenden von Guard aktiv.","Stays on until you switch it off or exit Guard.","Reste actif jusqu’à la désactivation ou la fermeture de Guard."),
            ()=>manualGaming,on=>{manualGaming=on;if(!on&&!DevicePrefs.Auto)activeGame=null;refreshGaming();});
        Switch(mode,L("Automatisch aktivieren","Activate automatically","Activer automatiquement"),
            L("Erkennt Direct3D-Vollbild, bekannte Spielebibliotheken und deine Spielprofile im Vordergrund.",
              "Detects full-screen Direct3D, recognized game libraries and foreground game profiles.",
              "Détecte Direct3D en plein écran, les bibliothèques de jeux connues et vos profils au premier plan."),
            ()=>DevicePrefs.Auto,on=>{
                DevicePrefs.Auto=on;autoGaming=false;
                awaitingGameSince=on?Environment.TickCount64:0;
                if(!on&&!manualGaming)activeGame=null;
                SaveDevices();refreshGaming();
            });
        var links=Add(mode,new WrapPanel());
        MonitorSmall(links,L("Spielprofile","Game profiles","Profils de jeu"),()=>OpenPerformance(1));
        MonitorSmall(links,L("Leistungsverlauf","Performance history","Historique des performances"),()=>OpenPerformance(0));

        var frameCard=Surface(page);
        var fps=Text(frameCard,"",20,white);
        Text(frameCard,L("Guard liest FPS nur aus einem bereits laufenden RivaTuner Statistics Server (RTSS v2). Ohne aktuelle Daten für das Spiel ist kein FPS-Wert verfügbar.",
            "Guard reads FPS only from an already running RivaTuner Statistics Server (RTSS v2). FPS is unavailable without current game data.",
            "Guard lit les FPS uniquement si RivaTuner Statistics Server (RTSS v2) est déjà actif et fournit des données récentes pour le jeu."),13);
        refreshGaming=()=>{
            status.Text=LookingForGame&&!manualGaming?L("Vollbild wird geprüft …","Checking full-screen apps…","Recherche en plein écran…"):
                GamingActive?L("Spielmodus aktiv","Gaming mode on","Mode jeu actif")+(activeGame==null?"":"   ·   "+activeGame.Name)
                :L("Spielmodus inaktiv","Gaming mode off","Mode jeu inactif");
            status.Foreground=C(GamingActive?mint:white);
            fps.Text=lastFrames==null||DateTime.Now-lastFrameTime>TimeSpan.FromSeconds(60)
                ?L("FPS nicht verfügbar","FPS unavailable","FPS indisponibles")
                :$"{lastFrames.Fps:N1} FPS   ·   {lastFrames.Name}   ·   {lastFrameTime:T}";
        };
        refreshGaming();
        var apps=Surface(page);
        var head=Add(apps,new DockPanel());
        var show=MonitorSmall(head,L("Alle Prozesse","All processes","Tous les processus"),()=>ShowPage(7));
        DockPanel.SetDock(show,Dock.Right);
        Text(head,L("Weitere Prozesse","Other processes","Autres processus"),19,white);
        Text(apps,L("Ohne Guard und das aktuell erkannte Spiel. CPU über alle Kerne, RAM als Arbeitssatz.",
            "Excludes Guard and the current game. CPU across all cores, RAM as working set.",
            "Hors Guard et jeu détecté. CPU sur tous les cœurs, RAM résidente."),13);
        var table=new MonitorTable<MonProcess>(apps,L("Prozess","Process","Processus"),
            [L("Name","Name","Nom"),"PID","CPU","RAM"],[3,1,1.3,1.7],
            x=>x.Name+" "+x.Id,(x,i)=>i switch{0=>x.Name,1=>x.Id,2=>x.Cpu,_=>x.Ram},
            (x,i)=>i switch{0=>x.Name,1=>x.Id.ToString(),2=>x.Cpu is double v?v.ToString("N1")+" %":"—",_=>MonitorBytes(x.Ram)},5,2,true);
        var prior=new Dictionary<int,MonProcess>();
        long saved=0;
        MonitorPolling(page,3,async()=>{
            refreshGaming();
            long time=Stopwatch.GetTimestamp();
            double elapsed=saved==0?0:Stopwatch.GetElapsedTime(saved,time).TotalSeconds;
            var data=await Task.Run(()=>ReadMonProcesses(prior,elapsed));
            if(!page.IsVisible||WindowState==WindowState.Minimized)return;
            saved=time;prior=data.ToDictionary(x=>x.Id);
            table.Replace(data.Where(x=>x.Id!=Environment.ProcessId&&x.Id!=activeGame?.Pid).ToArray());
        },()=>{saved=0;});
    }
}
