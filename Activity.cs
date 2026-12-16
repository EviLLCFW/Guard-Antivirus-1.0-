using System;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Shapes;
using System.Diagnostics;
partial class Guard {
    [StructLayout(LayoutKind.Sequential)]struct LiveMemory{
        public uint Size,Used;
        public ulong Total,Available,Page,FreePage,Virtual,FreeVirtual,FreeExtended;
    }
    [DllImport("kernel32.dll",EntryPoint="GlobalMemoryStatusEx")] static extern bool LiveMem(ref LiveMemory mem);
    [DllImport("kernel32.dll",EntryPoint="GetSystemTimes")] static extern bool LiveCpu(out long idle,out long kernel,out long user);
    record Metric(long Idle,long All,double Memory,long Bytes,long Ms);
    static Metric ReadMetric(){
        var memory=new LiveMemory{Size=(uint)Marshal.SizeOf<LiveMemory>()};
        LiveMem(ref memory);
        LiveCpu(out var idle,out var kernel,out var user);
        long bytes=0;
        try{
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                if(nic.OperationalStatus!=OperationalStatus.Up||nic.NetworkInterfaceType==NetworkInterfaceType.Loopback)continue;
                var data=nic.GetIPStatistics();bytes+=data.BytesReceived+data.BytesSent;
            }
        }catch{bytes=-1;}
        return new Metric(idle,kernel+user,memory.Total==0?-1:100.0*(1.0-memory.Available/(double)memory.Total),bytes,Environment.TickCount64);
    }
    TextBlock[] metrics=new TextBlock[3];
    Polyline[] traces=new Polyline[3];
    Polygon[] fills=new Polygon[3];
    List<double>[] samples={new(),new(),new()};
    Metric previous;
    void BuildCharts(Panel tiles){
        for(int i=0;i<3;i++){
            int index=i;
            var b=Btn(tiles,new[]{L("Prozessor","Processor","Processeur"),L("Arbeitsspeicher","Memory","Mémoire"),L("Netzwerk","Network","Réseau")}[i],()=>ShowPage(index==2?8:7));
            b.Background=C(panel);b.BorderBrush=C(hair);b.Margin=new Thickness(6,0,6,0);
            b.Padding=new Thickness(16,11,16,8);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var body=tileBodies[i]=new StackPanel();b.Content=body;
            var top=Add(body,new DockPanel());
            var glyph=Add(top,Glyph("\uE72A",14));
            DockPanel.SetDock(glyph,Dock.Right);glyph.Foreground=C(dim);
            var col=C(new[]{mint,"#BCA9FF","#85BEFF"}[i]);
            var symbol=Add(top,Glyph(new[]{"\uE950","\uE964","\uE968"}[i],16));
            symbol.Foreground=col;symbol.Margin=new Thickness(0,0,9,0);
            Text(top,new[]{"CPU","RAM",L("Netzwerk","Network","Réseau")}[i],14,dim).Margin=new Thickness(0);
            metrics[i]=Text(body,"–",22,white);metrics[i].Margin=new Thickness(0,4,0,4);
            var area=new Canvas{Width=240,Height=34};
            Add(body,new Viewbox{Child=area,Height=32,Stretch=Stretch.Fill});
            fills[i]=Add(area,new Polygon{Fill=col,Opacity=.11});
            traces[i]=Add(area,new Polyline{Stroke=col,StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round});
            b.ToolTip=i==2?L("Empfang und Versand über aktive Adapter pro Sekunde","Bytes sent and received per second across active adapters","Données reçues et envoyées par seconde sur les cartes actives"):L("Auslastung der letzten Minute","Usage over the last minute","Utilisation au cours de la dernière minute");
        }
    }
    void Present(Metric m){
        var old=previous;previous=m;
        if(old==null)return;
        long diff=m.All-old.All;
        double cpu=diff<=0?-1:Math.Clamp(100d*(1-(m.Idle-old.Idle)/(double)diff),0,100);
        double speed=m.Bytes<0||old.Bytes<0||m.Bytes<old.Bytes?-1:(m.Bytes-old.Bytes)*1000d/Math.Max(1,m.Ms-old.Ms);
        double[] values={cpu,m.Memory,speed};
        for(int i=0;i<3;i++){
            double val=values[i];
            metrics[i].Text=val<0?"–":i==2?VtSize((long)val)+"/s":val.ToString("0.#")+" %";
            if(val<0)continue;
            var data=samples[i];data.Add(val);if(data.Count>60)data.RemoveAt(0);
            var pts=new PointCollection();
            double max=i==2?Math.Max(1024,data.Max()):100;
            for(int j=0;j<data.Count;j++)pts.Add(new Point(240d*j/Math.Max(data.Count-1,1),32-30*data[j]/max));
            traces[i].Points=pts;
            if(data.Count>1)fills[i].Points=new PointCollection(pts){new Point(240,34),new Point(0,34)};
        }
        RefreshWidget();
    }
    void CaptureDashboardTest(){
        for(int i=0;i<16;i++){Present(ReadMetric());System.Threading.Thread.Sleep(100);}
    }
    void RunMetrics(){
        bool reading=false;
        var ticker=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        ticker.Tick+=async(_,_)=>{
            if(reading||widget==null&&(!IsVisible||WindowState==WindowState.Minimized))return;
            reading=true;
            try{Present(await Task.Run(ReadMetric));}catch{}finally{reading=false;}
        };
        ticker.Start();Closed+=(_,_)=>ticker.Stop();
    }
    sealed record LogEvent(DateTimeOffset When,string Label,string Description,bool Scan);
    List<LogEvent> activity=new();
    int unread;
    StackPanel eventsList,scanRows;
    void SetBell(){
        if(bell==null)return;
        var row=new StackPanel{Orientation=Orientation.Horizontal};
        Add(row,Glyph("\uEA8F",16));
        if(unread>0)Text(row," "+(unread>99?"99+":unread.ToString()),12,mint).Margin=new Thickness(3,0,0,0);
        bell.Content=row;bell.ToolTip=L("Meldungen öffnen","Open notifications","Ouvrir les notifications");
    }
    void ShowAlert(string title,string text)=>Journal(title,text,false);
    void RecordScan(string title,string summary)=>Journal(title,summary,true);
    void Journal(string label,string description,bool scan){
        if(testing||Dispatcher.HasShutdownStarted)return;
        if(!Dispatcher.CheckAccess()){Dispatcher.InvokeAsync(()=>Journal(label,description,scan));return;}
        activity.Insert(0,new LogEvent(DateTimeOffset.Now,ShortText(label,100),ShortText(description.Replace('\n',' '),320),scan));
        if(activity.Count>250)activity.RemoveRange(250,activity.Count-250);
        SaveSetting("Verlauf",activity);
        if(currentPage!=13||!IsVisible)unread++;else RenderEvents();
        if(currentPage==3&&scan)RenderScanHistory();
        SetBell();
        if(currentPage==AssistantIndex)RefreshAssistant();
        if(currentPage==26)RenderDays();
        if(!GamingActive&&prefs.Popups)PlayNotice(false);
        if(!GamingActive&&trayIcon!=null&&prefs.Popups&&trayIcon.Visible){
            try{trayIcon.ShowBalloonTip(4000,"Guard 1.0",scan?L("Prüfung beendet. Details im Schutzverlauf.","Scan finished. See protection history for details.","Analyse terminée. Consultez l’historique."):ShortText(label,140),System.Windows.Forms.ToolTipIcon.Info);}catch{}
        }
    }
    void EventsPage(StackPanel page){
        eventsList=Stack(page);RenderEvents();
    }
    void RenderEvents(){SetBell();RenderJournal(eventsList,false);}
    void RenderScanHistory()=>RenderJournal(scanRows,true);
    void RenderJournal(StackPanel host,bool scans){
        if(host==null)return;
        host.Children.Clear();
        var rows=activity.Where(e=>!scans||e.Scan).ToList();
        var body=Surface(host);
        var header=Add(body,new DockPanel());
        if(rows.Count>0){
            var clear=Btn(header,L("Leeren","Clear","Effacer"),()=>{
                if(MessageBox.Show(this,scans?L("Lokale Scan-Einträge aus dem Guard-Verlauf entfernen?","Remove local scan entries from Guard’s history?","Effacer les analyses de l’historique local de Guard ?"):L("Alle lokalen Guard-Meldungen einschließlich Scan-Einträgen entfernen?","Clear all local Guard notifications including scan entries?","Effacer toutes les notifications locales et les analyses de Guard ?"),
                    "Guard 1.0",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                activity.RemoveAll(e=>!scans||e.Scan);SaveSetting("Verlauf",activity);
                RenderEvents();RenderScanHistory();
            });
            DockPanel.SetDock(clear,Dock.Right);clear.Margin=new Thickness(0);
        }
        Text(header,scans?L("Scanverlauf","Scan history","Historique des analyses"):L("Benachrichtigungen","Notifications","Notifications"),19,white);
        Text(body,rows.Count==0?(scans?L("Noch keine Prüfungen mit Guard 1.0.","No scans recorded in Guard yet.","Aucune analyse enregistrée dans Guard."):L("Keine Meldungen vorhanden.","No notifications yet.","Aucune notification.")):
            L("Auf diesem PC gespeichert   ·   ","Stored on this PC   ·   ","Sur ce PC   ·   ")+rows.Count+L(" Einträge"," entries"," entrées"),13);
        int next=0;
        void More(){
            int end=Math.Min(rows.Count,next+20);
            for(;next<end;next++){
                var e=rows[next];
                Add(body,new Border{Height=1,Background=C(hair),Margin=new Thickness(0,10,0,10)});
                var head=Add(body,new DockPanel());
                var explain=ExplainButton(head,()=>OpenAdvice(ExplainEntry(e)));
                DockPanel.SetDock(explain,Dock.Right);explain.Margin=new Thickness(10,0,0,0);
                var time=Text(head,e.When.ToLocalTime().ToString("dd.MM.yyyy   HH:mm:ss"),12);
                DockPanel.SetDock(time,Dock.Right);
                Text(head,e.Label,16,e.Scan?mint:white);
                Text(body,e.Description,13);
            }
            if(next<rows.Count){
                Button more=null;
                more=Btn(body,L("Weitere anzeigen","Show more","Afficher plus"),()=>{body.Children.Remove(more);More();});
            }
        }
        More();
    }
}
