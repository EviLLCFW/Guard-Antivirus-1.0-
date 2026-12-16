using System;
using System.Text.RegularExpressions;

partial class Guard {
    // Match the type before the colon, not arbitrary words in family names or file paths.
    // The assistant receives only a Defender identifier, never the resource list.
    static string DefenderIdentifier(string input){
        if(string.IsNullOrWhiteSpace(input)||input.Length>256)return null;
        string name=input.Trim();
        if(Regex.IsMatch(name,@"\A(?:ID |Defender-ID )?[0-9]{1,20}\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
            return name;
        if(!Regex.IsMatch(name,@"\A[A-Za-z][A-Za-z0-9_-]{1,40}(?::[A-Za-z0-9_-]{1,32}/[A-Za-z0-9][A-Za-z0-9.!@_()+~-]{0,135})?\z"))
            return null;
        return name;
    }

    static Advice ExplainDefender(string name,bool? quarantine=null){
        string context=DefenderIdentifier(name);
        string type=context?.Split(':')[0].ToUpperInvariant()??"";
        (string title,string meaning) = type switch {
            "BACKDOOR" => (
                L("Hintertür","Backdoor","Porte dérobée"),
                L("Diese Art von Software kann Fremden Fernzugriff auf ein Gerät ermöglichen.",
                  "Software in this category can give someone remote access to a device.",
                  "Ce type de programme peut donner à un tiers un accès à distance à l’appareil.")),
            "RANSOM" or "RANSOMWARE" => (
                L("Erpressungssoftware","Ransomware","Rançongiciel"),
                L("Solche Programme können Dateien verschlüsseln oder den Zugriff auf das Gerät sperren.",
                  "These programs can encrypt files or lock you out of a device.",
                  "Ces programmes peuvent chiffrer des fichiers ou bloquer l’accès à l’appareil.")),
            "TROJANDOWNLOADER" or "TROJANDROPPER" or "DOWNLOADER" => (
                L("Trojaner mit Nachladefunktion","Trojan downloader","Cheval de Troie téléchargeur"),
                L("Ein solches Programm kann weitere Schadsoftware herunterladen oder installieren.",
                  "This kind of program can download or install additional malware.",
                  "Ce type de programme peut télécharger ou installer d’autres logiciels malveillants.")),
            "PWS" or "TROJANSPY" or "SPYWARE" or "STEALER" or "INFOSTEALER" or "KEYLOGGER" => (
                L("Spähsoftware","Spyware","Logiciel espion"),
                L("Solche Programme können persönliche Daten wie Passwörter auslesen. Ein Datendiebstahl ist damit nicht belegt.",
                  "This software can collect personal data such as passwords. The alert alone does not establish that data was stolen.",
                  "Ce type de programme peut collecter des données comme les mots de passe. L’alerte seule ne prouve aucun vol de données.")),
            "TROJAN" or "TROJANCLICKER" or "TROJANPROXY" or "TROJANNOTIFIER" => (
                L("Trojaner","Trojan","Cheval de Troie"),
                L("Trojaner wirken oft wie gewöhnliche Programme und können nach dem Start schädliche Aktionen ausführen.",
                  "Trojans often look like ordinary programs and can perform harmful actions when run.",
                  "Un cheval de Troie peut ressembler à un programme ordinaire et agir de manière nuisible après son lancement.")),
            "HACKTOOL" => (
                L("Werkzeug für unbefugten Zugriff","Hack tool","Outil de piratage"),
                L("Defender erkennt ein Werkzeug, das für unbefugte Zugriffe genutzt werden kann. Die Meldung sagt nichts darüber aus, wer es benutzt hat.",
                  "Defender identified a tool that could enable unauthorized access. The alert does not show who used it.",
                  "Defender a identifié un outil pouvant permettre un accès non autorisé. L’alerte ne dit pas qui l’a utilisé.")),
            "VIRTOOL" or "TAMPERING" => (
                L("Sicherheitskritisches Werkzeug","Security risk tool","Outil à risque"),
                L("Defender ordnet dieses Werkzeug einer Kategorie zu, die Schadsoftware unterstützen oder den Geräteschutz beeinträchtigen kann.",
                  "Defender groups this tool with software that can assist malware or weaken device protection.",
                  "Defender classe cet outil parmi les logiciels qui peuvent faciliter l’action de programmes malveillants ou affaiblir la protection.")),
            "ADWARE" or "PUAADVERTISING" => (
                L("Werbesoftware","Adware","Logiciel publicitaire"),
                L("Die App kann unerwartete Werbung einblenden. Prüfe, ob du sie bewusst installiert hast.",
                  "The app may display unexpected ads. Check whether you installed it intentionally.",
                  "Cette application peut afficher des publicités inattendues. Vérifiez si vous l’avez installée volontairement.")),
            "PUP" or "APP" or "UWS" or "SOFTWAREBUNDLER" or "BROWSERMODIFIER" or "PROGRAM"
                or "PUA" or "PUATORRENT" or "PUAMINER" or "PUAMARKETING" or "PUABUNDLER" or "PUADLMANAGER" => (
                L("Potenziell unerwünschte App","Potentially unwanted app","Application potentiellement indésirable"),
                L("Diese App kann unerwünschte Funktionen enthalten, etwa weitere Programme mitinstallieren. Das ist kein Beleg für einen Virus.",
                  "This app may do things you did not ask for, such as installing extra programs. This does not establish that a virus is present.",
                  "Cette application peut installer des programmes supplémentaires ou avoir d’autres effets indésirables. Cela ne prouve pas la présence d’un virus.")),
            "WORM" => (
                L("Computerwurm","Computer worm","Ver informatique"),
                L("Ein Wurm kann sich selbstständig auf andere Geräte ausbreiten. Ob das passiert ist, bleibt offen.",
                  "A worm can spread to other devices on its own. The alert does not establish that it spread.",
                  "Un ver peut se propager à d’autres appareils de lui-même. Cette alerte ne confirme aucune propagation.")),
            "VIRUS" => (
                L("Dateivirus","File virus","Virus de fichier"),
                L("Diese Art von Schadsoftware kann weitere Dateien verändern und sich über sie verbreiten.",
                  "A file virus can change other files and spread through them.",
                  "Un virus de fichier peut modifier d’autres fichiers et se propager par leur intermédiaire.")),
            "EXPLOIT" => (
                L("Mögliche Ausnutzung einer Schwachstelle","Potential exploit","Exploitation possible d’une faille"),
                L("Dieser Eintrag weist auf einen möglichen Versuch hin, einen Softwarefehler auszunutzen. Ob er Erfolg hatte, ist offen.",
                  "This entry suggests an attempt to exploit a software flaw. It does not show whether it succeeded.",
                  "Cette alerte suggère une tentative d’exploitation d’une faille. Elle ne confirme pas que la tentative a réussi.")),
            "BEHAVIOR" or "BEHAVIOUR" => (
                L("Auffälliges Verhalten","Suspicious behavior","Comportement suspect"),
                L("Die Meldung bezieht sich auf ein auffälliges Verhalten. Der Name allein erklärt nicht, was genau passiert ist.",
                  "This alert concerns unusual behavior. Its name alone does not show exactly what happened.",
                  "Cette alerte concerne un comportement inhabituel. Son nom seul ne précise pas ce qui s’est produit.")),
            _ => (
                L("Defender-Meldung","Defender alert","Alerte Defender"),
                L("Aus diesem Eintrag lässt sich die Art des Fundes nicht zuverlässig bestimmen.",
                  "This entry does not provide enough information to identify the type of detection.",
                  "Cette entrée ne suffit pas pour déterminer le type de détection."))
        };
        var state=quarantine switch{
            true=>L("Defender hat das Element damals isoliert. Der heutige Status kann sich geändert haben.",
                    "Defender isolated the item at the time. Its status may have changed since then.",
                    "Defender a isolé l’élément à ce moment-là. Son état a pu changer depuis."),
            false=>L("Defender konnte das Element bei diesem Versuch nicht isolieren. Spätere Maßnahmen sind hier nicht erfasst.",
                     "Defender could not isolate the item on this attempt. This entry does not show later actions.",
                     "Defender n’a pas pu isoler l’élément lors de cette tentative. Les actions ultérieures ne figurent pas dans cette entrée."),
            null=>L("Die Meldung allein bestätigt weder eine Infektion noch eine erfolgreiche Bereinigung.",
                    "The alert alone confirms neither an infection nor successful cleanup.",
                    "L’alerte seule ne confirme ni infection ni nettoyage réussi.")
        };
        var next=quarantine switch{
            true=>L("Prüfe den aktuellen Eintrag im Schutzverlauf von Windows-Sicherheit. Lass das Element bei Unsicherheit in Quarantäne.",
                    "Check the latest entry in Windows Security’s Protection history. If unsure, leave the item in quarantine.",
                    "Consultez la dernière entrée de l’historique de protection dans Sécurité Windows. En cas de doute, laissez l’élément en quarantaine."),
            false=>L("Öffne die Datei nicht. Prüfe jetzt in Windows-Sicherheit den neuesten Eintrag und führe die empfohlenen Schutzmaßnahmen aus.",
                     "Do not open the file. Check the latest entry in Windows Security now and follow its recommended protective actions.",
                     "N’ouvrez pas le fichier. Consultez maintenant la dernière entrée dans Sécurité Windows et suivez les mesures de protection recommandées."),
            null=>L("Öffne die Datei vorerst nicht. Prüfe im Schutzverlauf von Windows-Sicherheit, ob noch eine Aktion empfohlen wird.",
                    "Leave the file unopened. Check Protection history in Windows Security for any recommended action.",
                    "N’ouvrez pas le fichier pour le moment. Consultez l’historique de protection dans Sécurité Windows pour connaître les actions recommandées.")
        };
        return new Advice(title,state+" "+meaning,next,quarantine.HasValue?16:3,quarantine==true?1:2,context);
    }

    internal static void VerifyDefenderAdvice(){
        static void Check(bool ok,string test){
            if(!ok)throw new InvalidOperationException("Defender advice · "+test);
        }
        const string id="Trojan:Win32/Example.A!ml";
        var unknown=ExplainDefender(id);
        var isolated=ExplainDefender(id,true);
        var failed=ExplainDefender(id,false);
        Check(unknown.Context==id && unknown.Page==3 && unknown.Level==2,"name");
        Check(isolated.Level==1 && isolated.Page==16 && failed.Page==16 && failed.Level==2,"quarantine");
        Check(isolated.Meaning!=failed.Meaning && failed.Next!=isolated.Next && unknown.Meaning!=isolated.Meaning,"state");
        Check(ExplainDefender("ID 123").Context=="ID 123","ID");
        Check(ExplainDefender("pUa:Win32/Trojan").Title==ExplainDefender("PUA").Title,"type precedes family");
        var fallback=ExplainDefender(null);
        foreach(var type in new[]{"Trojan","Backdoor","Ransom","HackTool","PUA","VirTool","Adware","Worm","PWS","TrojanDownloader","Behavior"})
            Check(ExplainDefender(type+":Win32/Example.A").Title!=fallback.Title,type);
        foreach(var unsafeText in new[]{@"C:\Users\private\test.exe","C:/Users/test","Trojan:Win32/Test\nC:/secret.txt","file:_C:\\secret.exe","/private/file","https://example.org"})
            Check(ExplainDefender(unsafeText).Context==null,"context");
    }
}
