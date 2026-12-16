using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

partial class Guard
{
    static void MonitorGraph(Grid canvas,IEnumerable<MonData> history)
    {
        canvas.Children.Clear();
        var values=history.ToArray();
        double maximum=Math.Max(1024,values.Select(x=>Math.Max(x.Down,x.Up)).DefaultIfEmpty().Max()*1.08);
        // Fixed-size viewbox keeps the samples aligned at any window width.
        var art=new Canvas{Width=760,Height=78,ClipToBounds=true};
        Add(canvas,new Viewbox{Stretch=Stretch.Fill,Child=art});
        foreach(int y in new[]{7,40,73})Add(art,new System.Windows.Shapes.Line{
            X1=0,X2=760,Y1=y,Y2=y,Stroke=C(hair),StrokeThickness=1});
        foreach(bool down in new[]{true,false}){
            var points=new PointCollection();
            for(int i=0;i<values.Length;i++){
                double v=down?values[i].Down:values[i].Up;
                points.Add(new Point(758-(values.Length-1-i)*26,73-67*v/maximum));
            }
            if(points.Count==0)continue;
            var color=C(down?mint:"#AD9AFF");
            if(points.Count>1)Add(art,new Polyline{Points=points,Stroke=color,StrokeThickness=2.2,StrokeLineJoin=PenLineJoin.Round});
            var dot=Add(art,new Ellipse{Width=5,Height=5,Fill=color});
            Canvas.SetLeft(dot,points[^1].X-3);Canvas.SetTop(dot,points[^1].Y-3);
        }
    }

    void MonitorShieldCard(Panel page)
    {
        var card=Surface(page);
        var head=Add(card,new DockPanel());
        Button refresh=null;
        var fire=Text(card,L("Firewallprofile · Noch nicht abgefragt","Firewall profiles · Not checked yet","Profils de pare-feu · En attente"));
        var cfa=Text(card,L("Ransomware-Schutz · Noch nicht abgefragt","Ransomware protection · Not checked yet","Protection contre les rançongiciels · En attente"));
        var state=Text(card,"",12);
        bool polling=false;
        refresh=MonitorSmall(head,L("Status laden","Check status","Afficher l’état"),async()=>await Read());
        DockPanel.SetDock(refresh,Dock.Right);
        Text(head,L("Windows-Schutz","Windows protection","Protection Windows"),18,white);
        async Task Read(){
            if(polling)return;
            refresh.IsEnabled=false;polling=true;
            state.Text=L("Windows wird abgefragt …","Checking Windows…","Vérification de Windows…");
            try{
                var raw=await Run(@"$d=@{};try{Get-NetFirewallProfile -PolicyStore ActiveStore -WarningAction SilentlyContinue | ForEach-Object {$d[[string]$_.Name]=[string]$_.Enabled}}catch{}
                    try{$x=(Get-MpPreference -WarningAction SilentlyContinue).EnableControlledFolderAccess;if($null -ne $x){$d['CFA']=[int]$x}}catch{}
                    $d | ConvertTo-Json -Compress");
                var items=JsonSerializer.Deserialize<JsonElement>(raw);
                string Get(string id)=>items.TryGetProperty(id,out var val)?val.ToString():"";
                string Flag(string id)=>Get(id).ToLowerInvariant() switch{"true" or "1"=>L("An","On","Activé"),"false" or "0"=>L("Aus","Off","Désactivé"),_=>L("Unbekannt","Unknown","Inconnu")};
                string folder=Get("CFA") switch{
                    "0"=>L("Aus","Off","Désactivé"),"1"=>L("An","On","Activé"),"2"=>L("Überwachungsmodus","Audit mode","Mode audit"),"3"=>L("Nur Datenträgeränderungen blockieren","Block disk changes only","Bloquer uniquement les modifications des disques"),
                    "4"=>L("Nur Datenträgeränderungen protokollieren","Audit disk changes only","Auditer uniquement les modifications des disques"),_=>L("Unbekannt","Unknown","Inconnu")};
                fire.Text=LI($"Firewall   ·   Privat: {Flag("Private")}   ·   Öffentlich: {Flag("Public")}   ·   Domäne: {Flag("Domain")}",$"Firewall   ·   Private: {Flag("Private")}   ·   Public: {Flag("Public")}   ·   Domain: {Flag("Domain")}",$"Pare-feu   ·   Privé : {Flag("Private")}   ·   Public : {Flag("Public")}   ·   Domaine : {Flag("Domain")}");
                cfa.Text=L("Ransomware-Schutz   ·   Überwachter Ordnerzugriff: ","Ransomware protection   ·   Controlled folder access: ","Protection contre les rançongiciels   ·   Accès contrôlé aux dossiers : ")+folder;
                state.Text=L("Konfiguration laut Windows   ·   ","Windows configuration   ·   ","Configuration Windows   ·   ")+DateTime.Now.ToString("HH:mm:ss");
            }catch{
                fire.Text=L("Firewallprofile · Nicht abrufbar","Firewall profiles · Unavailable","Profils de pare-feu · Indisponibles");cfa.Text=L("Überwachter Ordnerzugriff · Nicht abrufbar","Controlled folder access · Unavailable","Accès contrôlé aux dossiers · Indisponible");
                state.Text=L("Windows hat keinen Status geliefert.","Windows did not report a status.","Windows n’a fourni aucun état.");
            }finally{refresh.IsEnabled=true;polling=false;}
        }
        if(!testing)page.IsVisibleChanged+=async(_,_)=>{if(page.IsVisible)await Read();};
    }

    void NetworkPage(StackPanel page)
    {
        var speeds=Surface(page);
        var bar=Add(speeds,new DockPanel());
        var alerts=MonitorSmall(bar,L("Neue Verbindungen melden","Alert on new connections","Signaler les connexions"),()=>{});
        alerts.ToolTip=L("Während dieser Sitzung auch bei geschlossener Netzwerkansicht neue TCP-Verbindungen melden.","Report new TCP connections throughout this session, even with the network view closed.","Signaler les nouvelles connexions TCP pendant cette session, même si la vue réseau est fermée.");
        DockPanel.SetDock(alerts,Dock.Right);
        Text(bar,L("Netzwerkaktivität","Network activity","Activité réseau"),19,white);
        var legend=Stack(speeds,true);
        var down=Text(legend,L("↓ Empfang   –","↓ Received   –","↓ Réception   –"),15,mint);down.Margin=new Thickness(0,7,26,3);
        var up=Text(legend,L("↑ Senden   –","↑ Sent   –","↑ Envoi   –"),15,"#BBABFF");
        var chart=Add(speeds,new Grid{Height=78,Margin=new Thickness(0,5,0,3)});
        var samples=new Queue<MonData>();
        MonitorGraph(chart,samples);
        var clock=Text(speeds,L("Alle aktiven Adapter ohne Loopback · Messung alle 2 Sekunden","All active adapters except loopback · Every 2 seconds","Toutes les cartes actives hors bouclage · Toutes les 2 secondes"),12);
        var sockets=Surface(page);
        var tools=Stack(sockets,true);
        var connections=Stack(sockets);
        var usage=Stack(sockets);
        Button connTab=null,appTab=null;
        void Tab(bool apps){
            connections.Visibility=apps?Visibility.Collapsed:Visibility.Visible;
            usage.Visibility=apps?Visibility.Visible:Visibility.Collapsed;
            connTab.Foreground=C(apps?dim:mint);appTab.Foreground=C(apps?mint:dim);
        }
        connTab=MonitorSmall(tools,L("TCP-Verbindungen","TCP connections","Connexions TCP"),()=>Tab(false));
        appTab=MonitorSmall(tools,L("Nach App","By app","Par appli"),()=>Tab(true));
        MonitorSmall(tools,L("Datennutzung in Windows ↗","Windows data usage ↗","Données Windows ↗"),()=>Launch("ms-settings:datausage"));
        Tab(false);
        var state=Text(connections,L("Aktive TCP-Verbindungen über IPv4 und IPv6","Active IPv4 and IPv6 TCP connections","Connexions TCP actives en IPv4 et IPv6"),13);
        var grid=new MonitorTable<MonSocketView>(connections,"App / IP",
            [L("Prozess","Process","Processus"),"PID",L("Lokal","Local","Local"),L("Gegenstelle","Remote address","Adresse distante")],[2.2,1.05,2.7,3.2],
            x=>x.App+" "+x.Row.Pid+" "+x.Row.Local+" "+x.Row.Remote,
            (x,i)=>i switch{0=>x.App,1=>x.Row.Pid,2=>x.Row.Local,_=>x.Row.Remote},
            (x,i)=>i switch{0=>x.App,1=>x.Row.Pid.ToString(),2=>x.Row.Local,_=>x.Row.Remote},7);
        var note=Text(usage,L("TCP-Datenzähler werden geprüft …","Checking TCP data counters…","Vérification des compteurs TCP…"),13);
        var appsGrid=new MonitorTable<MonApp>(usage,"App",
            ["App",L("Verbindungen","Connections","Connexions"),L("Empfang","Received","Reçu"),L("Gesendet","Sent","Envoyé")],[2.5,2,1.8,1.8],
            x=>x.Name,
            (x,i)=>i switch{0=>x.Name,1=>x.Count,2=>x.Available==0?-1d:x.Total.Down,_=>x.Available==0?-1d:x.Total.Up},
            (x,i)=>i switch{
                0=>x.Name,1=>x.Count.ToString(),
                _=>x.Available==0?"–":(x.Available<x.Count?"≥ ":"")+MonitorBytes(i==2?x.Total.Down:x.Total.Up)
            },7,1,true);
        Text(usage,L("Gleichnamige Prozesse sind zusammengefasst. Zähler umfassen nur aktuell offene TCP-Verbindungen, auch lokale. Den Verlauf pro App zeigt die Windows-Datennutzung.","Processes with the same name are grouped. Counters only include open TCP connections, including local ones. For app history, see Windows data usage.","Les processus de même nom sont regroupés. Les compteurs couvrent les connexions TCP ouvertes, y compris locales. Windows affiche l’historique par application."),12);
        MonitorShieldCard(page);

        bool listen=false;
        Dictionary<string,MonData> previous=null;
        long lastSample=0;
        HashSet<(int,string,string)> known=null;
        int pending=0;string example="";
        long sent=0;
        void Clear(){
            lastSample=0;previous=null;known=null;pending=0;sent=0;samples.Clear();
        }
        void Report(List<MonSocketView> rows){
            var ids=new HashSet<(int,string,string)>();
            foreach(var x in rows){
                var id=(x.Row.Pid,x.Row.Local,x.Row.Remote);
                if(ids.Add(id)&&known!=null&&!known.Contains(id)){
                    if(pending==0)example=$"{x.App} · {x.Row.Remote}";
                    pending++;
                }
            }
            known=ids;
            if(pending>0&&(sent==0||Stopwatch.GetElapsedTime(sent).TotalSeconds>=20)){
                int total=pending;pending=0;sent=Stopwatch.GetTimestamp();
                ShowAlert(total==1?L("Neue TCP-Verbindung","New TCP connection","Nouvelle connexion TCP"):LI($"{total} neue TCP-Verbindungen",$"{total} new TCP connections",$"{total} nouvelles connexions TCP"),
                    total==1?example:example+L(" und "," and "," et ")+(total-1)+L(" weitere"," more"," autres"));
            }
        }
        bool Visible()=>page.IsVisible&&IsVisible&&WindowState!=WindowState.Minimized;
        async Task Sample(){
            bool details=Visible();
            var data=await Task.Run(()=>MonitorReadNetwork(details));
            if(listen){
                if(data.Errors==0)Report(data.Connections);
                else known=null;
            }
            if(!details||!Visible()){previous=null;lastSample=0;samples.Clear();return;}
            var seconds=lastSample==0?0:Stopwatch.GetElapsedTime(lastSample,data.Time).TotalSeconds;
            var value=MonitorRate(previous,data.Adapters,seconds);
            previous=data.Adapters;lastSample=data.Time;
            if(value is MonData rate){
                samples.Enqueue(rate);
                while(samples.Count>30)samples.Dequeue();
                down.Text=L("↓ Empfang   ","↓ Received   ","↓ Réception   ")+MonitorBytes(rate.Down)+"/s";
                up.Text=L("↑ Senden   ","↑ Sent   ","↑ Envoi   ")+MonitorBytes(rate.Up)+"/s";
            }else{
                samples.Clear();down.Text=L("↓ Empfang   –","↓ Received   –","↓ Réception   –");up.Text=L("↑ Senden   –","↑ Sent   –","↑ Envoi   –");
            }
            MonitorGraph(chart,samples);
            clock.Text=LI($"{data.Adapters.Count} aktive Adapter ohne Loopback   ·   2-s-Takt   ·   {DateTime.Now:HH:mm:ss}",$"{data.Adapters.Count} active adapters except loopback   ·   Every 2 s   ·   {DateTime.Now:HH:mm:ss}",$"{data.Adapters.Count} cartes actives hors bouclage   ·   Toutes les 2 s   ·   {DateTime.Now:HH:mm:ss}");
            state.Text=data.Errors==0?L("Aktive TCP-Verbindungen über IPv4 und IPv6","Active IPv4 and IPv6 TCP connections","Connexions TCP actives en IPv4 et IPv6"):
                data.Errors==1?L("Nur eine IP-Version lesbar. Meldungen pausiert.","Only one IP version available. Alerts paused.","Une seule version IP accessible. Alertes suspendues."):L("Verbindungsdaten nicht lesbar. Meldungen pausiert.","Connection data unavailable. Alerts paused.","Données de connexion indisponibles. Alertes suspendues.");
            grid.Replace(data.Connections);
            int measured=data.Connections.Count(x=>x.Row.Counter.HasValue);
            note.Text=data.Errors==2?L("Verbindungsdaten nicht lesbar.","Connection data unavailable.","Données de connexion indisponibles."):
                data.Connections.Count==0?L("Keine aktiven TCP-Verbindungen.","No active TCP connections.","Aucune connexion TCP active."):
                measured==0?L("Windows liefert keine Byte-Zähler pro Verbindung. Öffne die Windows-Datennutzung für Verbrauchswerte.","Windows does not provide byte counts per connection. Open Windows data usage to view totals.","Windows ne fournit aucun compteur d’octets par connexion. Consultez la consommation des données Windows."):
                LI($"Messwerte für {measured} von {data.Connections.Count} Verbindungen. „≥“ markiert unvollständige Summen.",$"Readings for {measured} of {data.Connections.Count} connections. “≥” indicates incomplete totals.",$"Mesures pour {measured} connexions sur {data.Connections.Count}. « ≥ » indique un total partiel.");
            appsGrid.Replace(MonitorGroup(data.Connections));
        }
        var update=MonitorPolling(page,2,Sample,Clear,()=>listen);
        alerts.Click+=(_,_)=>{
            listen=!listen;known=null;pending=0;sent=0;
            alerts.Content=listen?L("Meldungen aktiv · Ausschalten","Alerts on · Disable","Alertes actives · Désactiver"):L("Neue Verbindungen melden","Alert on new connections","Signaler les connexions");
            alerts.Foreground=C(listen?mint:white);
            update();
        };
    }
}
