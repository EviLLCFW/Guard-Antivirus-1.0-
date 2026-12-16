using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Guard
{
    // Only the bug-check value from the first event field leaves PowerShell.
    // Event 41 (lost power) and application errors alone do not prove a BSOD.
    const string stopQuery="""
        $data=@()
        try {
            $filter=@{LogName='System';ProviderName='Microsoft-Windows-WER-SystemErrorReporting';Id=1001;StartTime=(Get-Date).AddDays(-30)}
            foreach($e in Get-WinEvent -FilterHashtable $filter -MaxEvents 100) {
                $code=''
                if($e.Properties.Count -and [string]$e.Properties[0].Value -match '^\s*0x([0-9a-f]{1,8})\b'){$code=$Matches[1]}
                $data+=[pscustomobject]@{When=$e.TimeCreated.Ticks;Hex=$code}
            }
        } catch { if($_.FullyQualifiedErrorId -notlike 'NoMatchingEventsFound*'){throw} }
        ConvertTo-Json -InputObject $data -Compress
        """;
    sealed record StopEvent(long When,string Hex);
    static uint StopCode(string hex)=>hex?.Length is >0 and <=8&&
        uint.TryParse(hex,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out var code)?code:0;

    static string StopExplanation(uint code)=>code switch{
        0xA or 0xD1=>L("Ein Treiber oder Windows hat auf einen unzulässigen Speicherbereich zugegriffen. Prüfe zuletzt aktualisierte Treiber.",
            "A driver or Windows accessed memory incorrectly. Review recently updated drivers.",
            "Un pilote ou Windows a effectué un accès mémoire incorrect. Vérifiez les pilotes récemment mis à jour."),
        0x1A or 0x50=>L("Windows hat einen Speicherfehler erkannt. Prüfe Treiber und führe die Windows-Speicherdiagnose aus.",
            "Windows reported a memory error. Check drivers and run Windows Memory Diagnostic.",
            "Windows a signalé une erreur mémoire. Vérifiez les pilotes et utilisez le diagnostic de mémoire Windows."),
        0x3B=>L("Ein Systemdienst ist bei einem Aufruf fehlgeschlagen. Prüfe zuletzt installierte Software und Treiber.",
            "A system service call failed. Review recently installed software and drivers.",
            "Un appel de service système a échoué. Vérifiez les logiciels et pilotes récemment installés."),
        0x9F=>L("Ein Treiber hatte Probleme beim Wechsel des Energiezustands. Prüfe Geräte, die beim Aufwachen oder Herunterfahren auffallen.",
            "A driver encountered a power transition problem. Check devices that have trouble waking up or shutting down.",
            "Un pilote a rencontré un problème d’alimentation. Vérifiez les périphériques lors du réveil ou de l’arrêt."),
        0x116=>L("Windows konnte den Grafiktreiber nach einer Zeitüberschreitung nicht wiederherstellen. Prüfe Grafiktreiber und GPU-Temperatur.",
            "Windows could not recover the graphics driver after a timeout. Check the display driver and GPU temperature.",
            "Windows n’a pas pu rétablir le pilote graphique après un délai d’attente. Vérifiez ce pilote et la température du GPU."),
        0x124=>L("Windows meldet einen schwerwiegenden Hardwarefehler. Prüfe die Hardwarediagnose des Herstellers und die Kühlung.",
            "Windows reported a serious hardware error. Check the manufacturer’s hardware diagnostics and cooling.",
            "Windows a signalé une grave erreur matérielle. Vérifiez le refroidissement et utilisez le diagnostic du fabricant."),
        0x133=>L("Eine Systemroutine hat zu lange gedauert. Prüfe kürzlich geänderte Geräte und Treiber.",
            "A system routine took too long. Review recent device and driver changes.",
            "Une routine système a pris trop de temps. Vérifiez les modifications récentes des appareils et pilotes."),
        0xEF=>L("Ein kritischer Windows-Prozess wurde beendet. Prüfe Windows-Systemdateien und den Ereignisverlauf.",
            "A critical Windows process ended. Check Windows system files and event history.",
            "Un processus Windows critique s’est arrêté. Vérifiez les fichiers système et le journal des événements."),
        0=>L("Im Ereignis fehlt ein lesbarer Stoppcode.","This event has no readable stop code.","Aucun code d’arrêt lisible dans cet événement."),
        _=>L("Details zu diesem Code stehen in der Microsoft-Referenz.","See Microsoft’s reference for this code.","Consultez la référence Microsoft pour ce code.")
    };
    void PerformanceStops(StackPanel page){
        var box=Surface(page);
        Text(box,L("Windows-Stoppfehler","Windows stop errors","Erreurs d’arrêt Windows"),19,white);
        Text(box,L("Bis zu 100 Systemereignisse mit ID 1001 aus 30 Tagen. Die Erklärung gibt Hinweise zum Stoppcode. Für eine genaue Ursache kann eine Speicherabbildanalyse nötig sein.",
            "Up to 100 system events with ID 1001 from the last 30 days. Stop codes provide clues. Finding the exact cause may require a memory dump analysis.",
            "Jusqu’à 100 événements système d’ID 1001 sur 30 jours. Les codes donnent des indices. Une analyse du vidage mémoire peut être nécessaire."),13);
        var links=Add(box,new WrapPanel());
        MonitorSmall(links,L("Microsoft-Referenz ↗","Microsoft reference ↗","Référence Microsoft ↗"),
            ()=>Launch("https://learn.microsoft.com/windows-hardware/drivers/debugger/bug-check-code-reference2"));
        MonitorSmall(links,L("Windows prüfen","Check Windows","Vérifier Windows"),()=>ShowPage(11));
        var state=Text(box,"",13,mint);
        var output=Stack(page);
        MonitorPolling(page,300,async()=>{
            state.Text=L("Ereignisse werden geladen …","Loading events…","Chargement des événements…");
            try{
                var entries=JsonSerializer.Deserialize<StopEvent[]>(await Run(stopQuery))??[];
                output.Children.Clear();
                state.Text=entries.Length==0?L("Keine passenden Stoppfehler im Protokoll.","No matching stop errors in the log.","Aucune erreur d’arrêt correspondante dans le journal."):
                    L("Ereignisse","Events","Événements")+"  "+entries.Length;
                foreach(var group in entries.OrderByDescending(x=>x.When).GroupBy(x=>StopCode(x.Hex))){
                    var item=Surface(output);
                    var head=Add(item,new DockPanel());
                    var when=Text(head,L("Zuletzt","Last seen","Dernière fois")+"  "+new DateTime(group.First().When).ToString("g"),13);
                    DockPanel.SetDock(when,Dock.Right);
                    Text(head,(group.Key==0?"—":"0x"+group.Key.ToString("X8"))+"   ·   "+group.Count()+"×",18,"#FFB47A");
                    Text(item,StopExplanation(group.Key),14,white);
                }
            }catch{
                output.Children.Clear();
                state.Text=L("Systemprotokoll nicht verfügbar.","System log unavailable.","Journal système indisponible.");
            }
        },()=>{});
    }

    static bool ReviewDriver(HardwareDriver driver,DateTime today){
        var date=InstallDay(driver.Date);
        return date!=DateTime.MinValue&&date<=today.Date.AddYears(-3);
    }
    void PerformanceDrivers(StackPanel page){
        var box=Surface(page);
        Text(box,L("Treiber nach Datum","Drivers by date","Pilotes par date"),19,white);
        Text(box,L("Die Liste markiert Treiberdaten ab drei Jahren. Ältere Datumsangaben sind bei Windows-Treibern üblich und belegen kein verfügbares Update. Prüfe Windows Update oder den Hersteller für dein Modell.",
            "The list flags driver dates at least three years old. Older dates are common for Windows drivers and do not prove an update exists. Check Windows Update or your device manufacturer.",
            "La liste signale les pilotes datés d’au moins trois ans. Les dates anciennes sont courantes sous Windows et ne prouvent pas qu’une mise à jour existe. Consultez Windows Update ou le fabricant."),13);
        var links=Add(box,new WrapPanel());
        MonitorSmall(links,"Windows Update ↗",()=>Launch("ms-settings:windowsupdate"));
        MonitorSmall(links,L("Signaturen anzeigen","Show signatures","Afficher les signatures"),()=>ShowPage(20));
        bool includeAll=false;
        HardwareDriver[] entries=[];
        Action refresh=null;
        Switch(box,L("Alle Treiber anzeigen","Show all drivers","Afficher tous les pilotes"),
            L("Auch neuere Einträge und Treiber ohne Datum einblenden.","Include newer entries and drivers without a date.","Inclure les entrées récentes et les pilotes sans date."),
            ()=>includeAll,value=>{includeAll=value;refresh();});
        var info=Text(box,"",13,mint);
        var grid=new MonitorTable<HardwareDriver>(box,L("Suche","Search","Recherche"),
            [L("Treiberdatum","Driver date","Date du pilote"),L("Gerät","Device","Périphérique"),
                L("Anbieter","Provider","Fournisseur"),"Version"],[1.4,2.7,1.9,1.8],
            x=>x.Name+" "+x.Vendor+" "+x.Version,
            (x,i)=>i switch{0=>InstallDay(x.Date),1=>x.Name,2=>x.Vendor,_=>x.Version},
            (x,i)=>i switch{0=>InstallDay(x.Date)==DateTime.MinValue?"—":InstallDay(x.Date).ToString("d"),
                1=>HwValue(x.Name),2=>HwValue(x.Vendor),_=>HwValue(x.Version)},10);
        refresh=()=>{
            var today=DateTime.Today;
            var older=entries.Where(x=>ReviewDriver(x,today)).ToArray();
            grid.Replace(includeAll?entries:older);
            info.Text=entries.Length==0?L("Keine Treiberdaten verfügbar.","No driver data available.","Aucune donnée de pilote disponible."):
                L("Mindestens drei Jahre","At least three years","Au moins trois ans")+"  "+older.Length+" / "+entries.Length+
                "   ·   "+L("Ohne Datum","No date","Sans date")+"  "+entries.Count(x=>InstallDay(x.Date)==DateTime.MinValue);
        };
        MonitorPolling(page,600,async()=>{
            info.Text=L("Treiber werden geladen …","Loading drivers…","Chargement des pilotes…");
            try{entries=JsonSerializer.Deserialize<HardwareDriver[]>(await Run(driverQuery))??[];}
            catch{entries=[];}
            refresh();
        },()=>{});
    }
}
