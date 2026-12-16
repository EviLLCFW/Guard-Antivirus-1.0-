using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

partial class Guard {
    StackPanel dayRows;
    TextBox searchLog;
    int eventFilter;
    int visibleRows=40;
    static LogEvent[] EventsFor(LogEvent[] events,int kind,string search)=>
        events.Where(e=>(kind==0||e.Scan==(kind==1))&&(e.Label.Contains(search,StringComparison.OrdinalIgnoreCase)||e.Description.Contains(search,StringComparison.OrdinalIgnoreCase)))
        .OrderByDescending(e=>e.When).ToArray();
    void RenderDays(){
        if(dayRows==null)return;
        dayRows.Children.Clear();
        var rows=EventsFor(activity.ToArray(),eventFilter,searchLog.Text.Trim());
        if(rows.Length==0){Text(dayRows,L("Keine passenden Ereignisse.","No matching events.","Aucun événement correspondant."));return;}
        foreach(var day in rows.Take(visibleRows).GroupBy(e=>e.When.LocalDateTime.Date)){
            var box=Surface(dayRows);
            Text(box,day.Key.ToString("dd.MM.yyyy"),17,white);
            foreach(var e in day){
                var row=Add(box,new DockPanel{Margin=new Thickness(0,7,0,6)});
                var time=Stack(row);time.Width=86;
                Text(time,e.When.LocalDateTime.ToString("HH:mm:ss"),13,e.Scan?mint:"#85BEFF");
                var glyph=Add(time,Glyph(icons[e.Scan?1:13],15));glyph.Foreground=C(dim);glyph.HorizontalAlignment=HorizontalAlignment.Left;
                var go=ExplainButton(row,()=>OpenAdvice(ExplainEntry(e)));DockPanel.SetDock(go,Dock.Right);
                var body=Stack(row);Text(body,e.Label,16,white);Text(body,e.Description,13);
            }
        }
        if(rows.Length>visibleRows)Btn(dayRows,L("Weitere anzeigen","Show more","Afficher plus"),()=>{visibleRows+=40;RenderDays();});
    }
    void TimelinePage(Panel page){
        var box=Surface(page);
        Text(box,L("Sicherheitsereignisse","Security events","Événements de sécurité"),20,white);
        Text(box,L("Die letzten 250 von Guard protokollierten Ereignisse. Änderungen in „Meldungen“ gelten auch hier.",
            "The last 250 events logged by Guard. Changes in Notifications apply here too.",
            "Les 250 derniers événements enregistrés par Guard. Les modifications des notifications s’appliquent aussi ici."),13);
        searchLog=Add(box,new TextBox{MaxLength=120,Foreground=C(white),Background=C(ink),BorderBrush=C(hair),Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,9,0,5)});
        var label=L("Ereignisse durchsuchen","Search events","Rechercher des événements");
        searchLog.ToolTip=label;System.Windows.Automation.AutomationProperties.SetName(searchLog,label);
        searchLog.TextChanged+=(_,_)=>{visibleRows=40;RenderDays();};
        var filters=Add(box,new WrapPanel());
        Button[] buttons=new Button[3];
        void Select(int kind){
            eventFilter=kind;visibleRows=40;
            for(int i=0;i<3;i++){buttons[i].Background=C(i==kind?mint:"#253249");buttons[i].Foreground=C(i==kind?ink:white);}
            RenderDays();
        }
        string[] labels={L("Alle","All","Tous"),L("Prüfungen","Scans","Analyses"),names[13]};
        for(int i=0;i<3;i++){int j=i;buttons[i]=Btn(filters,labels[i],()=>Select(j),i==0);}
        Btn(filters,L("Suche löschen","Clear search","Effacer la recherche"),()=>{searchLog.Clear();Select(0);});
        dayRows=Stack(page);
    }
    string ReportFolder=>Path.Combine(dataFolder,"PDF");
    DateTime lastPdf;
    void AutoReport(){
        if(testing||!prefs.DailyPdf||!checkedAt.HasValue||lastPdf.Date==DateTime.Today)return;
        lastPdf=DateTime.Today;
        try{
            Directory.CreateDirectory(ReportFolder);
            var file=Path.Combine(ReportFolder,"Guard-"+DateTime.Now.ToString("yyyy-MM-dd")+".pdf");
            if(File.Exists(file))return;
            byte[] data=ScorePdf();
            var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            using(var output=File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))output.Write(data);
            File.Move(temp,file);
            Journal(L("Tagesbericht gespeichert","Daily report saved","Rapport du jour enregistré"),Path.GetFileName(file),false);
        }catch{Notify(L("Tagesbericht nicht gespeichert.","Daily report could not be saved.","Échec de l’enregistrement du rapport."),true);}
    }
    const string PendingUpdates="""
    $session=New-Object -ComObject Microsoft.Update.Session
    $searcher=$session.CreateUpdateSearcher()
    $searcher.Online=$false
    $result=$searcher.Search("IsInstalled=0 and IsHidden=0")
    if($result.ResultCode -ne 2){throw 'Incomplete'}
    $titles=@($result.Updates | ForEach-Object { [string]$_.Title })
    ConvertTo-Json -InputObject $titles -Compress
    """;
    void ReportControls(Panel parent){
        var card=Surface(parent);
        Text(card,L("Berichte und Windows Update","Reports and Windows Update","Rapports et Windows Update"),19,white);
        Switch(card,L("Täglicher PDF-Bericht","Daily PDF report","Rapport PDF quotidien"),
            L("Speichert bei laufendem Guard einmal täglich die erste verfügbare Schutzwertung lokal.",
            "When Guard is running, save the first available score each day locally.",
            "Si Guard est ouvert, enregistrez en local le premier bilan disponible chaque jour."),
            ()=>prefs.DailyPdf,v=>{prefs.DailyPdf=v;if(v)AutoReport();});
        var row=Add(card,new WrapPanel());
        Btn(row,L("PDF-Ordner","PDF folder","Dossier PDF"),()=>{try{Directory.CreateDirectory(ReportFolder);Launch(ReportFolder);}catch(Exception e){Notify(e.Message,true);}});
        Btn(row,L("Windows Update ↗","Windows Update ↗","Windows Update ↗"),()=>Launch("ms-settings:windowsupdate"));
        var result=Stack(card);
        Button button=null;
        button=Btn(row,L("Ausstehende Updates prüfen","Check pending updates","Vérifier les mises à jour"),async()=>{
            if(testing)return;
            result.Children.Clear();button.IsEnabled=false;Text(result,"…");
            try{
                var titles=JsonSerializer.Deserialize<string[]>(await Run(PendingUpdates));
                result.Children.Clear();
                Text(result,titles.Length+"   ·   "+L("Lokaler Windows-Stand. Für die neueste Liste öffne Windows Update.","Cached Windows results. For a fresh list open Windows Update.","Résultats Windows en cache. Ouvrez Windows Update pour les actualiser."),14,mint);
                foreach(var name in titles.Take(50))Text(result,"•  "+name,13);
            }catch{result.Children.Clear();Text(result,L("Keine Daten verfügbar. Öffne Windows Update.","No data available. Open Windows Update.","Aucune donnée. Ouvrez Windows Update."),14,"#FFC389");}
            finally{button.IsEnabled=true;}
        });
    }
    internal static void VerifyTimeline(){
        LogEvent[] entries={new(DateTimeOffset.Now,"A","fa",false),new(DateTimeOffset.Now.AddMinutes(-3),"B","FB",true)};
        if(EventsFor(entries,2,"A").Length!=1||EventsFor(entries,1,"fb").Single().Label!="B")throw new Exception("Timeline");
    }
}
