using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Guard
{
    sealed record ChipTemp(string Id,string Name,double Value);
    sealed record DriveVitals(string Name,string State,int? Temp,int? Wear,long? ReadErrors,long? WriteErrors,long? Hours);
    sealed record StorageSample(DriveVitals[] Disks,int? SmartCount,int? Predicted);

    // Query only published temperature sensors. ACPI thermal zones do not identify
    // the CPU or GPU reliably. Keep optional storage counters separate from SMART.
    const string sensorQuery="""
        $samples=@()
        foreach($source in 'root\LibreHardwareMonitor','root\OpenHardwareMonitor') {
            try {
                $values=Get-CimInstance -Namespace $source -ClassName Sensor -Filter "SensorType='Temperature'" -OperationTimeoutSec 4
                $samples=@($values | Where-Object {$null -ne $_.Value} | ForEach-Object {
                    [pscustomobject]@{Id=[string]$_.Identifier;Name=[string]$_.Name;Value=[double]$_.Value}
                })
                if($samples.Count){break}
            } catch {}
        }
        ConvertTo-Json -InputObject $samples -Compress
        """;
    const string driveQuery="""
        $WarningPreference='SilentlyContinue'
        $count=$null; $bad=$null
        try {
            $smart=@(Get-CimInstance -Namespace root\wmi -ClassName MSStorageDriver_FailurePredictStatus -OperationTimeoutSec 5 | Where-Object {$null -ne $_.PredictFailure})
            if($smart.Count){ $count=$smart.Count; $bad=@($smart | Where-Object PredictFailure).Count }
        } catch {}
        $drives=@()
        try {
            foreach($d in Get-PhysicalDisk) {
                $r=$null
                try { $r=Get-StorageReliabilityCounter -PhysicalDisk $d } catch {}
                $drives+=[pscustomobject]@{Name=[string]$d.FriendlyName;State=[string]$d.HealthStatus;
                    Temp=$r.Temperature;Wear=$r.Wear;Hours=$r.PowerOnHours;
                    ReadErrors=$r.ReadErrorsUncorrected;WriteErrors=$r.WriteErrorsUncorrected}
            }
        } catch {}
        [pscustomobject]@{Disks=$drives;SmartCount=$count;Predicted=$bad} | ConvertTo-Json -Depth 4 -Compress
        """;
    static ChipTemp Hottest(ChipTemp[] data,string kind)=>
        data.Where(x=>x!=null&&x.Value is >0 and <200&&
            (x.Id??"").TrimStart('/').Split('/')[0].Contains(kind,StringComparison.OrdinalIgnoreCase))
            .MaxBy(x=>x.Value);

    static string DriveState(string state)=>state switch {
        "Healthy" or "0"=>L("In Ordnung","Healthy","Bon état"),
        "Warning" or "1"=>L("Warnung","Warning","Avertissement"),
        "Unhealthy" or "2"=>L("Fehler","Unhealthy","Défaillance"),
        _=>L("Unbekannt","Unknown","Inconnu")
    };
    void HardwarePage(StackPanel page)
    {
        var card=Surface(page);
        var title=Add(card,new DockPanel());
        var ram=MonitorSmall(title,L("RAM nach App","RAM by app","RAM par appli"),()=>ShowPage(7));
        DockPanel.SetDock(ram,Dock.Right);
        var curves=MonitorSmall(title,L("Verlauf","History","Historique"),()=>OpenPerformance(0));
        DockPanel.SetDock(curves,Dock.Right);
        Text(title,L("Temperaturen","Temperatures","Températures"),19,white);
        var band=Add(card,new WrapPanel{Margin=new Thickness(0,12,0,8)});
        TextBlock Chip(string label) {
            var box=Stack(band);box.Width=232;
            Text(box,label,13);
            return Text(box,"—",24,mint);
        }
        var cpu=Chip("CPU");var gpu=Chip("GPU");
        var info=Text(card,"",13);
        Text(card,L("Höchster Sensorwert je Typ, alle 15 s. Erfordert einen aktiven WMI-Anbieter von LibreHardwareMonitor oder OpenHardwareMonitor. „—“ bedeutet kein Messwert.",
            "Highest sensor reading per type, every 15 s. Requires the LibreHardwareMonitor or OpenHardwareMonitor WMI provider. “—” means no reading.",
            "Valeur maximale par type toutes les 15 s. Le fournisseur WMI de LibreHardwareMonitor ou OpenHardwareMonitor doit être actif. « — » signifie aucune mesure."),13);
        MonitorPolling(page,15,async()=>{
            ChipTemp[] samples=[];
            try{samples=JsonSerializer.Deserialize<ChipTemp[]>(await Run(sensorQuery))??[];}catch{}
            if(activeGame?.Record!=false)SaveTemperatures(samples);
            void Render(TextBlock field,string type){
                var value=Hottest(samples,type);
                field.Text=value==null?"—":$"{value.Value:0.#} °C";
                field.ToolTip=value==null?null:ShortText(value.Name??value.Id);
            }
            Render(cpu,"cpu");Render(gpu,"gpu");
            info.Text=DateTime.Now.ToString("T")+"   ·   "+(cpu.Text=="—"&&gpu.Text=="—"
                ?L("Keine kompatiblen Sensoren erreichbar","No compatible sensors available","Aucun capteur compatible accessible")
                :L("WMI-Sensoren","WMI sensors","Capteurs WMI"));
        },()=>{cpu.Text=gpu.Text="—";info.Text="";});

        var disks=Surface(page);
        var header=Add(disks,new DockPanel());
        var statusLine=Text(disks,"",14);
        var list=Stack(disks);
        bool reading=false;
        async Task RefreshDisks(){
            if(testing||reading)return;
            reading=true;list.Children.Clear();
            statusLine.Text=L("Laufwerke werden gelesen …","Reading drives…","Lecture des disques…");
            try{
                var result=JsonSerializer.Deserialize<StorageSample>(await Run(driveQuery));
                statusLine.Foreground=C(result.Predicted>0?"#FF8E9B":dim);
                statusLine.Text= result.SmartCount>0
                    ?string.Format(L("S.M.A.R.T. meldet Ausfallrisiko bei {0} von {1} Laufwerken.",
                        "S.M.A.R.T. predicts failure for {0} of {1} drives.",
                        "S.M.A.R.T. prévoit une panne pour {0} disque(s) sur {1}."),result.Predicted,result.SmartCount)
                    :L("Keine S.M.A.R.T.-Prognose vom Treiber.","No S.M.A.R.T. prediction from the driver.","Aucune prévision S.M.A.R.T. du pilote.");
                foreach(var d in result.Disks){
                    var row=Add(list,new DockPanel{Margin=new Thickness(0,14,0,0)});
                    var badge=Text(row,DriveState(d.State),14,d.State is "Healthy" or "0"?mint:"#FFCB91");
                    DockPanel.SetDock(badge,Dock.Right);
                    Text(row,ShortText(d.Name),16,white);
                    var metrics=Add(list,new WrapPanel());
                    void Stat(string label,string value){
                        Text(metrics,label+"  "+value,13).Margin=new Thickness(0,4,22,0);
                    }
                    Stat(L("Temperatur","Temperature","Température"),d.Temp is >0 and <200?d.Temp+" °C":"—");
                    Stat(L("Verschleiß","Wear","Usure"),d.Wear is >=0 and <=100?d.Wear+" %":"—");
                    Stat(L("Laufzeit","Power-on time","Durée de marche"),d.Hours.HasValue?d.Hours+" h":"—");
                    Stat(L("Unkorrigierte Fehler (Lesen / Schreiben)","Uncorrected errors (read / write)","Erreurs non corrigées (lecture / écriture)"),
                        (d.ReadErrors?.ToString()??"—")+" / "+(d.WriteErrors?.ToString()??"—"));
                }
                if(result.Disks.Length==0)Text(list,L("Windows liefert keinen Laufwerksstatus.","No drive health data from Windows.","Aucun état de disque fourni par Windows."),14);
            }catch{statusLine.Text=L("Laufwerksdaten nicht verfügbar.","Drive data unavailable.","Données des disques indisponibles.");}
            finally{reading=false;}
        }
        var refresh=MonitorSmall(header,L("Aktualisieren","Refresh","Actualiser"),async()=>await RefreshDisks());
        DockPanel.SetDock(refresh,Dock.Right);
        Text(header,L("Laufwerke und S.M.A.R.T.","Drives and S.M.A.R.T.","Disques et S.M.A.R.T."),19,white);
        Text(disks,L("Der Status kommt von Windows. Fehlende Werte hängen vom Treiber und den Zugriffsrechten ab.",
            "Windows reports drive health. Available readings depend on drivers and permissions.",
            "Windows fournit l’état des disques. Les valeurs disponibles dépendent des pilotes et des autorisations."),13)
            .Margin=new Thickness(0,14,0,0);
        MonitorPolling(page,300,RefreshDisks,()=>{});
    }
}
