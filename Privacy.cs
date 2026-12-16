using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

partial class Guard {
    readonly Dictionary<string,string> privacyBaseline=new();
    StackPanel consentRows;
    TextBlock privacyTimestamp;
    const string ConsentKey=@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
    static string ReadPrivacyValue(RegistryKey hive,string path,string field){
        try{
            using var k=hive.OpenSubKey(path,false);
            return k?.GetValue(field,null,RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString();
        }catch{return null;}
    }
    static string PrivacyLabel(string raw)=>raw switch{
        "Allow"=>L("Erlaubt","Allowed","Autorisé"),
        "Deny"=>L("Gesperrt","Blocked","Bloqué"),
        _=>L("Unbekannt","Unknown","Inconnu")
    };
    void ReadPermissions(){
        if(testing)return;
        consentRows.Children.Clear();
        void AddRow(string capability,string label,string settings){
            string key=ConsentKey+capability;
            var row=Add(consentRows,new DockPanel{Margin=new Thickness(0,7,0,6)});
            var go=Btn(row,L("Verwalten","Manage","Gérer"),()=>Launch("ms-settings:privacy-"+settings));
            go.VerticalAlignment=VerticalAlignment.Center;
            DockPanel.SetDock(go,Dock.Right);
            var info=Stack(row);
            string device=PrivacyLabel(ReadPrivacyValue(Registry.LocalMachine,key,"Value"));
            string apps=PrivacyLabel(ReadPrivacyValue(Registry.CurrentUser,key,"Value"));
            string desktop=PrivacyLabel(ReadPrivacyValue(Registry.CurrentUser,key+@"\NonPackaged","Value"));
            Text(info,label,16,white);
            Text(info,L("Gerät","Device","Appareil")+" · "+device+"     /     Apps · "+apps+
                "     /     "+L("Desktop-Apps","Desktop apps","Applications de bureau")+" · "+desktop,13);
        }
        AddRow("webcam",L("Kamera","Camera","Caméra"),"webcam");
        AddRow("microphone",L("Mikrofon","Microphone","Microphone"),"microphone");
        AddRow("location",L("Standort","Location","Localisation"),"location");
    }

    // Only the names of Run entries are compared. Never read or store command lines.
    static string StartupNameDigest(IEnumerable<string> names){
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach(var name in names.OrderBy(n=>n,StringComparer.OrdinalIgnoreCase))
            hash.AppendData(Encoding.UTF8.GetBytes(name.ToUpperInvariant()+"\0"));
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    static string StartupNames(){
        try{
            var names=new List<string>();
            foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})
            foreach(var leaf in new[]{@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"}){
                using var key=hive.OpenSubKey(leaf,false);
                if(key!=null)names.AddRange(key.GetValueNames().Select(v=>hive.Name+"\\"+leaf+"\\"+v));
            }
            return StartupNameDigest(names);
        }catch{return null;}
    }
    static bool NewPrivacyValue(Dictionary<string,string> baseline,string key,string now){
        if(now==null)return false;
        bool changed=baseline.TryGetValue(key,out var previous)&&previous!=now;
        baseline[key]=now;
        return changed;
    }
    void ObserveFlag(string label,bool? value){
        if(!NewPrivacyValue(privacyBaseline,label,value?.ToString()))return;
        ShowAlert(L("Schutzeinstellung geändert","Protection setting changed","Réglage de protection modifié"),
            label+"   ·   "+(value==true?L("Aktiv","Enabled","Actif"):L("Nicht vollständig aktiv. Bitte prüfen.","Not fully enabled. Please review.","Activation incomplète. À vérifier.")));
    }
    static bool? PrivacyFlag(JsonElement j,string field)=>
        j.ValueKind==JsonValueKind.Object&&j.TryGetProperty(field,out var v)&&v.ValueKind is JsonValueKind.True or JsonValueKind.False?v.GetBoolean():null;
    void ObserveProtection(JsonElement j){
        if(testing)return;
        ObserveFlag(L("Echtzeitschutz","Real-time protection","Protection en temps réel"),PrivacyFlag(j,"rt"));
        ObserveFlag(L("Firewall in allen Profilen","Firewall in all profiles","Pare-feu sur tous les profils"),PrivacyFlag(j,"fw"));
        ObserveFlag(L("Überwachter Ordnerzugriff","Controlled folder access","Accès contrôlé aux dossiers"),PrivacyFlag(j,"cfa"));
    }
    void CheckPrivacySettings(){
        if(testing)return;
        string uac=ReadPrivacyValue(Registry.LocalMachine,@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System","EnableLUA");
        ObserveFlag(L("Benutzerkontensteuerung (UAC)","User Account Control (UAC)","Contrôle de compte d’utilisateur (UAC)"),
            uac switch{"1"=>true,"0"=>false,_=>(bool?)null});
        if(NewPrivacyValue(privacyBaseline,"Run",StartupNames()))
            ShowAlert(L("Autostart geändert","Startup changed","Démarrage modifié"),
                L("Ein Name in den Run-Einträgen hat sich geändert. Prüfe neue oder entfernte Einträge im Autostart.",
                  "A Run entry name changed. Review startup entries for additions or removals.",
                  "Un nom a changé dans les clés Run. Vérifiez les ajouts ou suppressions au démarrage."));
        privacyTimestamp.Text=L("UAC und Autostart zuletzt abgefragt","UAC and startup last checked","Dernier contrôle UAC et démarrage")+
            "   ·   "+DateTime.Now.ToString("T");
    }
    void StartPrivacy(){
        if(testing)return;
        ReadPermissions();
        CheckPrivacySettings();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMinutes(2)};
        timer.Tick+=(_,_)=>{CheckPrivacySettings();if(currentPage==24)ReadPermissions();};
        timer.Start();
        Closed+=(_,_)=>timer.Stop();
    }
    void PrivacyPage(StackPanel page){
        var box=ProtectionCard(page,L("Windows-Berechtigungen","Windows permissions","Autorisations Windows"),"\uE72E");
        Text(box,L("Gespeicherte Schalter für Gerät, Apps und Desktop-Apps. Richtlinien und App-Ausnahmen können abweichen. Die Anzeige sagt nicht, ob Kamera oder Mikrofon gerade verwendet werden.",
            "Saved device, app and desktop app switches. Policies and app-specific settings may differ. These values do not show whether the camera or microphone is in use.",
            "Réglages enregistrés pour l’appareil et les applications. Les stratégies et exceptions peuvent différer. Ces valeurs n’indiquent pas si la caméra ou le micro est en cours d’utilisation."),13);
        consentRows=Stack(box);
        var actions=Add(box,new WrapPanel());
        Mark(Btn(actions,L("Neu einlesen","Refresh","Actualiser"),()=>{ReadPermissions();CheckPrivacySettings();},true),"\uE72C");
        Mark(Btn(actions,L("Windows-Datenschutz","Windows privacy","Confidentialité Windows"),()=>Launch("ms-settings:privacy")),"\uE8A7");
        BrowserPermissionPanel(page);

        var alerts=ProtectionCard(page,L("Änderungen am Schutz","Protection changes","Changements de protection"),"\uEA8F");
        Text(alerts,L("Solange Guard läuft, vergleicht es erfolgreiche Abfragen zu Echtzeitschutz, Firewall, überwachtem Ordnerzugriff, UAC und den Namen der Autostart-Einträge unter Run. Änderungen werden gemeldet. Die erste Messung pro Start dient als Referenz.",
            "While running, Guard compares available readings for real-time protection, firewall, controlled folder access, UAC and names of startup entries under Run. Changes trigger alerts. The first reading after each launch is the reference.",
            "Guard compare les valeurs disponibles pour la protection en temps réel, le pare-feu, l’accès contrôlé aux dossiers, l’UAC et les noms de démarrage sous Run. Les changements déclenchent une alerte. La première mesure à chaque lancement sert de référence."),13);
        privacyTimestamp=Text(alerts,"",13,mint);
        Text(alerts,L("Die Ransomware-Warnung gilt nur für Ordner, die du im Dateiwächter auswählst.",
            "Ransomware alerts only cover folders you select in the file monitor.",
            "Les alertes de rançongiciel couvrent uniquement les dossiers choisis dans la surveillance des fichiers."),13);
        var row=Add(alerts,new WrapPanel());
        Btn(row,L("Dateiwächter","File monitor","Surveillance des fichiers"),()=>ShowPage(16));
        Btn(row,L("Autostart","Startup","Démarrage"),()=>ShowPage(9));
        Btn(row,L("Meldungen","Notifications","Notifications"),()=>ShowPage(13));
    }
}
