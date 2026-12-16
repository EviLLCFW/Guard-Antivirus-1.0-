using System;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

partial class Guard {
    // Defender's detection history includes both successful and failed quarantine actions.
    // Keep remediation inside Windows Security.
    const string QuarantineQuery="""
    $names=@{}
    Get-MpThreat | ForEach-Object { $names[[string]$_.ThreatID]=[string]$_.ThreatName }
    $entries=@(Get-MpThreatDetection |
        Where-Object { $_.ThreatStatusID -in 3,102 } |
        Sort-Object InitialDetectionTime -Descending |
        Select-Object -First 100 |
        ForEach-Object {
            [pscustomobject]@{
                Threat=[string]$names[[string]$_.ThreatID]
                Id=[string]$_.ThreatID
                State=[int]$_.ThreatStatusID
                Resources=@($_.Resources | ForEach-Object { [string]$_ })
                Date=if($_.InitialDetectionTime){$_.InitialDetectionTime.ToString('yyyy-MM-dd HH:mm')}else{''}
            }
        })
    ConvertTo-Json -InputObject $entries -Depth 4 -Compress
    """;
    sealed record QuarantineEntry(string Threat,string Id,int State,string[] Resources,string Date);

    void QuarantinePanel(StackPanel page){
        var box=ProtectionCard(page,L("Defender-Quarantäne","Defender quarantine","Quarantaine Defender"),"\uE72E");
        Text(box,L("Bis zu 100 Quarantäneereignisse aus dem Schutzverlauf. Den aktuellen Bestand und alle Aktionen findest du in Windows-Sicherheit.",
                   "Up to 100 quarantine events from protection history. Check Windows Security for current items and actions.",
                   "Jusqu’à 100 événements de quarantaine de l’historique de protection. Consultez Sécurité Windows pour les éléments actuels et les actions."));
        var actions=Add(box,new WrapPanel());
        var output=Stack(box);
        Button load=null;
        load=Btn(actions,L("Ereignisse laden","Load events","Charger les événements"),async ()=>{
            if(testing)return;
            load.IsEnabled=false;
            output.Children.Clear();
            Text(output,L("Defender wird abgefragt …","Querying Defender…","Interrogation de Defender…"));
            try{
                var items=JsonSerializer.Deserialize<QuarantineEntry[]>(await Run(QuarantineQuery));
                output.Children.Clear();
                if(items.Length==0)Text(output,L("Keine Quarantäneereignisse gemeldet.","No quarantine events reported.","Aucun événement de quarantaine signalé."));
                foreach(var entry in items){
                    bool failed=entry.State==102;
                    var state=failed?L("Quarantäne fehlgeschlagen","Quarantine failed","Échec de la mise en quarantaine"):
                        L("In Quarantäne verschoben","Quarantined","Mis en quarantaine");
                    var line=Add(output,new StackPanel{Margin=new Thickness(0,10,0,0)});
                    var header=Add(line,new DockPanel());
                    var explain=ExplainButton(header,()=>
                        OpenAdvice(ExplainDefender(string.IsNullOrWhiteSpace(entry.Threat)?"ID "+entry.Id:entry.Threat,!failed)));
                    explain.Margin=new Thickness(10,0,0,0);
                    DockPanel.SetDock(explain,Dock.Right);
                    Text(header,state+"   ·   "+entry.Date,14,failed?alert:amber).VerticalAlignment=VerticalAlignment.Center;
                    Text(line,(string.IsNullOrWhiteSpace(entry.Threat)?"Defender":entry.Threat)+"   ·   ID "+entry.Id,16,white);
                    Text(line,entry.Resources.Length>0?string.Join(Environment.NewLine,entry.Resources):
                        L("Kein Pfad verfügbar","Path unavailable","Chemin indisponible"),13);
                }
            }catch{
                output.Children.Clear();
                Text(output,L("Kein Zugriff auf den Defender-Verlauf. Öffne Windows-Sicherheit.",
                              "Defender history is unavailable. Open Windows Security.",
                              "Historique Defender inaccessible. Ouvrez Sécurité Windows."),14,amber);
            }finally{load.IsEnabled=true;}
        },true);
        Mark(load,"\uE72C");
        Mark(Btn(actions,L("Windows-Sicherheit","Windows Security","Sécurité Windows"),()=>{if(!testing)Launch("windowsdefender://history/");}),"\uE8A7");
    }
}
