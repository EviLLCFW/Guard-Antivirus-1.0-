using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

partial class Guard
{
    sealed record InstalledEntry(string Id,string Name,string Publisher,string Version,DateTime Date);
    sealed record HardwareDriver(string Name,string Vendor,string Version,bool? Signed,string Date=null);
    sealed record HardwareEvent(long When,int Code,string Details);
    static string HwValue(string value)=>string.IsNullOrWhiteSpace(value)?"—":ShortText(value);
    static DateTime InstallDay(string value)=>DateTime.TryParseExact(value,"yyyyMMdd",CultureInfo.InvariantCulture,
        DateTimeStyles.None,out var date)?date:DateTime.MinValue;

    // Read the uninstall catalogue directly. Win32_Product can trigger MSI repair.
    static (InstalledEntry[] Apps,bool Complete) ReadInstalls() {
        var entries=new Dictionary<string,InstalledEntry>(StringComparer.OrdinalIgnoreCase);
        bool complete=true;
        foreach(var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
            try{
                using var root=RegistryKey.OpenBaseKey(hive,view);
                using var catalog=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                if(catalog==null)continue;
                foreach(string key in catalog.GetSubKeyNames())try{
                    using var app=catalog.OpenSubKey(key);
                    if(app==null||app.GetValue("SystemComponent") is 1)continue;
                    string Value(string label)=>(app.GetValue(label,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string)?.Trim()??"";
                    string name=Value("DisplayName");
                    if(name.Length==0)continue;
                    string id=hive+"\0"+key+"\0"+name;
                    entries.TryAdd(id,new(id,ShortText(name),HwValue(Value("Publisher")),HwValue(Value("DisplayVersion")),InstallDay(Value("InstallDate"))));
                }catch{complete=false;}
            }catch{complete=false;}
        }
        return (entries.Values.OrderBy(x=>x.Name).ToArray(),complete);
    }

    static InstalledEntry[] AddedInstalls(HashSet<string> previous,InstalledEntry[] now)=>
        previous==null?[]:now.Where(item=>!previous.Contains(item.Id)).ToArray();

    const string driverQuery="""
        $data=@(Get-CimInstance -ClassName Win32_PnPSignedDriver -Property DeviceName,DriverProviderName,DriverVersion,IsSigned,DriverDate -OperationTimeoutSec 20 |
            Where-Object {$_.DeviceName} | ForEach-Object {
                $day=if($_.DriverDate -is [datetime]){$_.DriverDate.ToString('yyyyMMdd',[cultureinfo]::InvariantCulture)}else{''}
                [pscustomobject]@{Name=[string]$_.DeviceName;Vendor=[string]$_.DriverProviderName;Version=[string]$_.DriverVersion;Signed=$_.IsSigned;Date=$day}
            })
        ConvertTo-Json -InputObject $data -Compress
        """;
    // Restrict system event IDs to their providers. Event 1001 in particular
    // has other meanings. Never display raw event messages or dump paths.
    const string crashQuery="""
        $events=@()
        $failed=0
        foreach($filter in @(
            @{LogName='Application';ProviderName='Application Error';Id=1000},
            @{LogName='System';ProviderName='Microsoft-Windows-WER-SystemErrorReporting';Id=1001},
            @{LogName='System';ProviderName='Microsoft-Windows-Kernel-Power';Id=41},
            @{LogName='System';ProviderName='EventLog';Id=6008}
        )){
            $filter.StartTime=(Get-Date).AddDays(-30)
            try {
                foreach($e in Get-WinEvent -FilterHashtable $filter -MaxEvents 100) {
                    $detail=''
                    if($e.Id -eq 1000 -and $e.Properties.Count){$detail=[string]$e.Properties[0].Value}
                    $events+=[pscustomobject]@{When=$e.TimeCreated.Ticks;Code=$e.Id;Details=$detail}
                }
            }catch{
                if($_.FullyQualifiedErrorId -notlike 'NoMatchingEventsFound*'){$failed++}
            }
        }
        [pscustomobject]@{Events=$events;Failed=$failed} | ConvertTo-Json -Depth 4 -Compress
        """;
    sealed record EventResults(HardwareEvent[] Events,int Failed);
    static string HwEventKind(int code)=>code switch{
        41=>L("Unerwarteter Neustart","Unexpected restart","Redémarrage inattendu"),
        6008=>L("Unerwartetes Herunterfahren","Unexpected shutdown","Arrêt inattendu"),
        1001=>L("Windows-Stoppfehler","Windows stop error","Erreur d’arrêt Windows"),
        1000=>L("App-Absturz","Application crash","Plantage d’application"),
        _=>"—"
    };
    static string HwSigned(bool? value)=>value switch{
        true=>L("Signiert","Signed","Signé"),
        false=>L("Unsigniert","Unsigned","Non signé"),
        null=>L("Unbekannt","Unknown","Inconnu")
    };

    void SystemPage(StackPanel page){
        var apps=Surface(page);
        Text(apps,L("Installierte Programme","Installed programs","Logiciels installés"),19,white);
        Text(apps,L("Neueste Einträge zuerst. Windows kann das letzte Update als Datum melden. Manche Programme haben keinen Deinstallationseintrag in der Registry.",
            "Newest entries first. Windows may report the last update as the date. Some programs have no uninstall entry in the registry.",
            "Les entrées les plus récentes figurent en premier. La date peut être celle de la dernière mise à jour. Certains logiciels ne figurent pas dans le registre."),13);
        HashSet<string> previous=null;
        Action setPolling=null;
        Switch(apps,L("Neue Programme melden","Notify about new programs","Signaler les nouveaux logiciels"),
            L("Vergleicht die Registry jede Minute, solange Guard läuft. Der erste Abruf setzt den Vergleichsstand.",
              "Compares registry entries every minute while Guard is running. The first reading sets the baseline.",
              "Compare les entrées du registre chaque minute pendant que Guard est ouvert. La première lecture sert de référence."),
            ()=>DevicePrefs.Install,on=>{DevicePrefs.Install=on;previous=null;SaveDevices();setPolling?.Invoke();});
        var installStatus=Text(apps,"",13);
        var programs=new MonitorTable<InstalledEntry>(apps,L("Suche","Search","Recherche"),
            [L("Datum","Date","Date"),L("Programm","Program","Logiciel"),"Version",L("Anbieter","Publisher","Éditeur")],[1.35,3.2,1.7,2.1],
            x=>x.Name+" "+x.Publisher+" "+x.Version,
            (x,i)=>i switch{0=>x.Date,1=>x.Name,2=>x.Version,_=>x.Publisher},
            (x,i)=>i switch{0=>x.Date==DateTime.MinValue?"—":x.Date.ToString("d"),1=>x.Name,2=>x.Version,_=>x.Publisher},6,0,true);
        setPolling=MonitorPolling(page,60,async()=>{
            var result=await Task.Run(ReadInstalls);
            programs.Replace(result.Apps);
            installStatus.Text=DateTime.Now.ToString("T")+"   ·   "+(result.Complete?
                L("Registry gelesen","Registry checked","Registre consulté"):
                L("Zugriff teilweise eingeschränkt","Access partially restricted","Accès partiellement restreint"));
            if(!DevicePrefs.Install)return;
            var fresh=AddedInstalls(previous,result.Apps);
            if(result.Complete||previous==null)previous=new(StringComparer.OrdinalIgnoreCase);
            previous.UnionWith(result.Apps.Select(x=>x.Id));
            if(fresh.Length>0)ShowAlert(L("Neue Programme","New programs","Nouveaux logiciels")+" ("+fresh.Length+")",
                string.Join(", ",fresh.Take(5).Select(x=>x.Name)));
        },()=>{previous=null;},()=>DevicePrefs.Install);

        var crashes=Surface(page);
        MonitorSmall(Add(crashes,new WrapPanel()),L("Bluescreens auswerten","Explain blue screens","Analyser les écrans bleus"),()=>OpenPerformance(2));
        Text(crashes,L("Abstürze und Neustarts","Crashes and restarts","Plantages et redémarrages"),19,white);
        Text(crashes,L("Windows-Ereignisse der letzten 30 Tage, bis zu 100 je Typ. Mehrere Einträge können zum selben Vorfall gehören.",
            "Windows events over the last 30 days, up to 100 per type. Multiple entries may describe the same incident.",
            "Événements Windows des 30 derniers jours, jusqu’à 100 par type. Plusieurs entrées peuvent décrire le même incident."),13);
        var eventInfo=Text(crashes,"",13);
        var events=new MonitorTable<HardwareEvent>(crashes,L("Suche","Search","Recherche"),
            [L("Zeitpunkt","Time","Date et heure"),"ID",L("Ereignis","Event","Événement"),"App"],[2,0.8,2.55,2],
            x=>x.Details+" "+x.Code+" "+HwEventKind(x.Code),
            (x,i)=>i switch{0=>x.When,1=>x.Code,2=>HwEventKind(x.Code),_=>x.Details},
            (x,i)=>i switch{0=>new DateTime(x.When).ToString("g"),1=>x.Code.ToString(),2=>HwEventKind(x.Code),_=>HwValue(x.Details)},5,0,true);
        MonitorPolling(page,300,async()=>{
            eventInfo.Text=L("Ereignisse werden geladen …","Loading events…","Chargement des événements…");
            try{
                var result=JsonSerializer.Deserialize<EventResults>(await Run(crashQuery));
                events.Replace(result.Events);
                eventInfo.Text=result.Failed>0?
                    L("Nicht alle Ereignisquellen verfügbar.","Some event sources are unavailable.","Certaines sources sont indisponibles."):
                    result.Events.Length==0?L("Keine passenden Ereignisse.","No matching events.","Aucun événement correspondant."):"";
            }catch{events.Replace([]);eventInfo.Text=L("Ereignisprotokoll nicht verfügbar.","Event log unavailable.","Journal des événements indisponible.");}
        },()=>{});

        var drivers=Surface(page);
        MonitorSmall(Add(drivers,new WrapPanel()),L("Treiberaltersübersicht","Driver age","Ancienneté des pilotes"),()=>OpenPerformance(3));
        Text(drivers,L("Gerätetreiber","Device drivers","Pilotes de périphériques"),19,white);
        Text(drivers,L("Windows meldet den Signaturstatus der Plug-and-Play-Treiber. Die Dateien werden hier nicht erneut geprüft.",
            "Windows reports Plug and Play driver signature status. Files are not reverified here.",
            "Windows indique la signature des pilotes Plug-and-Play. Les fichiers ne sont pas revérifiés ici."),13);
        var driverInfo=Text(drivers,"",13);
        var grid=new MonitorTable<HardwareDriver>(drivers,L("Suche","Search","Recherche"),
            [L("Gerät","Device","Périphérique"),L("Anbieter","Provider","Fournisseur"),"Version",L("Signatur","Signature","Signature")],[3.1,2.05,1.95,1.55],
            x=>x.Name+" "+x.Vendor+" "+x.Version+" "+HwSigned(x.Signed),
            (x,i)=>i switch{0=>x.Name,1=>x.Vendor,2=>x.Version,_=>x.Signed},
            (x,i)=>i switch{0=>HwValue(x.Name),1=>HwValue(x.Vendor),2=>HwValue(x.Version),_=>HwSigned(x.Signed)},7);
        MonitorPolling(page,600,async()=>{
            driverInfo.Text=L("Treiber werden geladen …","Loading drivers…","Chargement des pilotes…");
            try{
                var result=JsonSerializer.Deserialize<HardwareDriver[]>(await Run(driverQuery));
                grid.Replace(result);
                driverInfo.Text=result.Length==0?L("Keine Treiberdaten verfügbar.","No driver data available.","Aucune donnée de pilote disponible."):
                    L("Unsigniert","Unsigned","Non signés")+"  "+result.Count(x=>x.Signed==false);
            }catch{grid.Replace([]);driverInfo.Text=L("Treiberdaten nicht verfügbar.","Driver data unavailable.","Pilotes indisponibles.");}
        },()=>{});
    }

    internal static void VerifyHardware(string root) {
        static void Assert(bool ok,string key){if(!ok)throw new InvalidOperationException("Hardware / "+key);}
        ChipTemp[] chips=[new("/intelcpu/0/temp/0","Package",68),new("/gpu-nvidia/0/temp/1","GPU",72),
            new("/gpu-nvidia/0/temp/2","Hotspot",87),new("/intelcpu/0/temp/1","Bad",255)];
        Assert(Hottest(chips,"cpu")?.Value==68&&Hottest(chips,"gpu")?.Value==87&&Hottest([],"cpu")==null,"sensors");
        Assert(WaitingForGame(1200,3200)&&!WaitingForGame(0,3200)&&!WaitingForGame(1200,7200),"startup schedule");
        Assert(IsGameFolder(@"D:\SteamApps\Common\Test\Run.exe")&&!IsGameFolder(@"D:\Common\Run.exe"),"games");
        var data=new uint[80];
        uint Word(long offset)=>data[offset/4];
        data[0]=0x52545353;data[1]=0x20001;data[2]=280;data[3]=40;data[4]=1;
        data[10]=48;data[77]=1000;data[78]=2000;data[79]=90;
        Assert(FrameSample(Word,320,48,2100)==90&&FrameSample(Word,320,47,2100)==null&&
               FrameSample(Word,319,48,2100)==null&&FrameSample(Word,320,48,9800)==null,"fps");
        data[77]=2000;Assert(FrameSample(Word,320,48,2100)==null,"empty interval");
        data[77]=uint.MaxValue-499;data[78]=500;
        Assert(FrameSample(Word,320,48,900)==90,"tick counter wrap");
        data[4]=uint.MaxValue;Assert(FrameSample(Word,320,48,2100)==null,"invalid bounds");
        InstalledEntry[] apps=[new("test","Game","","",InstallDay("20240229"))];
        Assert(apps[0].Date.Day==29&&InstallDay("20230229")==DateTime.MinValue&&AddedInstalls(null,apps).Length==0&&
            AddedInstalls(new(),apps).Length==1&&AddedInstalls(new(){"test"},apps).Length==0,"registry");
        Assert(JsonSerializer.Deserialize<StorageSample>("""{"Disks":[{"Name":"SSD","State":"Healthy","Wear":5}],"SmartCount":null,"Predicted":null}""")
            ?.Disks[0].Wear==5,"drives");
        Assert(JsonSerializer.Deserialize<EventResults>("""{"Events":[{"When":638766432000000000,"Code":1000,"Details":"app.exe"}],"Failed":0}""")
            ?.Events[0].Code==1000,"events");
        Assert(JsonSerializer.Deserialize<HardwareDriver[]>("""[{"Name":"Mock","Vendor":"Example","Version":"1.0","Signed":false}]""")
            ?[0].Signed==false,"drivers");
    }
}
