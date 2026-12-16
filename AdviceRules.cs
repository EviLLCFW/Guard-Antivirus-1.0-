using System;
using System.Linq;
using System.Text.RegularExpressions;
partial class Guard {
    Advice Interpret(string input,bool scan=false){
        string raw=input.Trim();if(raw.Length>4096)raw=raw[..4096];
        string s=raw.ToLowerInvariant();
        if(dictionary.IsValueCreated||locale is "it" or "tr" or "es" or "pl"){
            // Compare known localized status strings with their English lookup keys.
            // Avoid displaying or forwarding any free-form input.
            var known=dictionary.Value.FirstOrDefault(x=>x.Value.Contains(raw,StringComparer.OrdinalIgnoreCase));
            if(known.Key!=null)s=known.Key.ToLowerInvariant();
        }
        bool Has(params string[] values)=>values.Any(v=>s.Contains(v,StringComparison.Ordinal));
        var code=Regex.Match(s,@"\b0x[0-9a-f]{8}\b").Value;
        Advice A(string title,string meaning,string step,int page,int level=1)=>new(title,meaning,step,page,level,code==""?null:code);
        if(code=="0x80070005"||Has("zugriff verweigert","zugriff wurde verweigert","access denied","access is denied","accès refusé","acceso denegado","accesso negato","erişim reddedildi","odmowa dostępu","unauthorizedaccess","file permissions","droits d’accès","dateizugriff"))
            return A(L("Zugriff verweigert","Access denied","Accès refusé"),
                L("Windows hat den Zugriff auf eine Datei oder Funktion verweigert. Der betroffene Teil der Prüfung kann fehlen.",
                  "Windows denied access to a file or feature. Part of the check may be missing.",
                  "Windows a refusé l’accès à un fichier ou une fonction. Le contrôle peut être incomplet."),
                L("Prüfe Pfad und Zugriffsrechte. Lass den Schutz eingeschaltet und frage bei einem verwalteten Gerät die IT.",
                  "Check the path and permissions. Keep protection enabled and contact IT on managed devices.",
                  "Vérifiez le chemin et les droits. Gardez la protection activée et consultez le service informatique si nécessaire."),2);
        if(code is "0x80070002" or "0x80070003"||Has("nicht gefunden","file not found","no se encuentra","non trovato","bulunamadı","nie znaleziono","could not find","introuvable"))
            return A(L("Pfad nicht gefunden","Path not found","Chemin introuvable"),
                L("Eine Datei oder ein Ordner war beim Zugriff nicht mehr am angegebenen Ort.","The file or folder was unavailable at that location.","Le fichier ou dossier n’était plus disponible à cet emplacement."),
                L("Prüfe Laufwerk und Pfad sowie den Schutzverlauf, falls Defender die Datei verschoben hat.","Check the drive, path and protection history in case Defender moved the file.","Vérifiez le lecteur, le chemin et l’historique si Defender a déplacé le fichier."),3);
        if(code=="0x80070020"||Has("gesperrt","file locked","being used","verrouillé"))
            return A(L("Datei belegt","File in use","Fichier utilisé"),
                L("Eine andere Anwendung kann den Zugriff blockieren.","Another app may be blocking access.","Une autre application peut bloquer l’accès."),
                L("Warte, bis der Schreibvorgang beendet ist, und prüfe die Datei erneut.","Wait for writing to finish and check the file again.","Attendez la fin de l’écriture puis vérifiez à nouveau le fichier."),1);
        if(code=="0x80508007")return A(L("Arbeitsspeicher knapp","Low memory","Mémoire insuffisante"),
            L("Defender konnte möglicherweise nicht genug Arbeitsspeicher reservieren.","Defender may have run short of memory.","Defender peut avoir manqué de mémoire."),
            L("Speichere deine Arbeit, schließe ungenutzte Programme und wiederhole den Scan.","Save your work, close unused apps and retry the scan.","Enregistrez votre travail, fermez les applications inutilisées et relancez l’analyse."),7);
        if(code is "0x800106ba" or "0x80070422"||Has("status unbekannt","statusabfrage","unknown status","état inconnu","echtzeitschutz","real-time protection","temps réel"))
            return A(L("Defender-Status prüfen","Check Defender status","Vérifier l’état de Defender"),
                L("Ein Dienst kann inaktiv oder die Statusabfrage unvollständig sein. Ein anderer Virenschutz kann die Aufgabe übernehmen.",
                    "A service may be inactive or the status check incomplete. Another antivirus may be active.",
                    "Un service peut être inactif ou la vérification incomplète. Un autre antivirus peut être actif."),
                L("Prüfe in Windows-Sicherheit den aktiven Anbieter und aktualisiere die Übersicht.","Check your active provider in Windows Security and refresh Overview.","Vérifiez le fournisseur dans Sécurité Windows puis actualisez la vue d’ensemble."),0);
        if(Has("schutzwertung","score","sicherheitscheck","bilan de sécurité"))return ExplainScore();
        if(Has("quarantäne fehlgeschlagen","quarantine failed","échec de la mise en quarantaine"))return ExplainDefender("",false);
        if(Has("quarantäne","quarantine","quarantaine","cuarentena","quarantena","karantina","kwarantanna"))return A(L("Quarantäne","Quarantine","Quarantaine"),
            L("Defender isoliert verdächtige Dateien. Der Verlauf zeigt auch ältere Aktionen.","Defender isolates suspicious files. History also shows past actions.","Defender isole les fichiers suspects. L’historique inclut des actions anciennes."),
            L("Prüfe den aktuellen Status in Windows-Sicherheit. Stelle unbekannte Dateien nicht wieder her.","Check current status in Windows Security. Do not restore unfamiliar files.","Consultez Sécurité Windows. Ne restaurez pas les fichiers inconnus."),16);
        if(Has("unusual download name","auffälliger downloadname","nom de téléchargement inhabituel"))
            return A(names[6],L("Doppelte Endung oder geänderte Leserichtung. Prüfe den Dateityp vor dem Öffnen.","Double extension or changed text direction. Check the file type before opening.","Double extension ou sens de lecture modifié. Vérifiez le type de fichier avant de l’ouvrir."),
            L("Prüfe die Datei mit Defender und der Dateianalyse.","Scan the file with Defender and run File analysis.","Analysez le fichier avec Defender et lancez l’analyse de fichiers."),6);
        if(Has("ransomware","massenänderung","mass changes","rançongiciel"))return ExplainDefender("Ransomware");
        var name=Regex.Match(raw,@"(?i)\b(?:trojan\w*|backdoor|adware|hacktool|pua|pup|virtool|ransom|worm|spyware|virus|behavior|exploit|stealer):[A-Z0-9_-]+/[A-Z0-9.!@_()+~-]{1,136}\b");
        if(name.Success)return ExplainDefender(name.Value);
        if(Regex.IsMatch(s,@"^(trojan|backdoor|adware|hacktool|pua|pup|virtool|ransom|worm|spyware|virus|behavior|exploit|stealer)$"))return ExplainDefender(raw);
        if(Has("trojaner","trojan horse","cheval de troie","troyano","cavallo di troia","truva atı","koń trojański"))return ExplainDefender("Trojan");
        if(Has("phishing","verdächtiger link","suspicious link","lien suspect"))
            return A("Phishing",L("Eine imitierte Webseite kann dich zur Eingabe von Zugangsdaten verleiten.","A look-alike site may trick you into disclosing credentials.","Un site imitant un autre peut vous inciter à saisir vos identifiants."),
                L("Öffne den Dienst über deine eigenen Lesezeichen. Prüfe nur öffentliche Links mit VirusTotal.","Use your own bookmark to reach the service. Only check public links with VirusTotal.","Utilisez vos favoris. Ne vérifiez que les liens publics avec VirusTotal."),17,2);
        if(Has("virustotal","api-schlüssel","api key","clé api","kein bericht","no report","aucun rapport","http 429","http 401","http 403")){
            if(Has("429","anfragelimit","request limit","limite de requêtes"))
                return A(L("Anfragelimit erreicht","Request limit reached","Limite de requêtes atteinte"),
                    L("VirusTotal begrenzt die Anfragen pro Konto und Zeitraum. Diese Meldung bewertet die Datei nicht.","VirusTotal limits requests per account and time period. This message does not rate the file.","VirusTotal limite les requêtes par compte et par période. Cette réponse ne juge pas le fichier."),
                    L("Prüfe dein Kontingent und frage den Bericht später erneut ab.","Check your quota and retry later.","Vérifiez votre quota et réessayez plus tard."),5);
            if(Has("404","kein bericht","no report","aucun rapport","unbekannt","unknown","inconnu"))return A(
                L("Kein VirusTotal-Bericht","No VirusTotal report","Aucun rapport VirusTotal"),
                L("Für den abgefragten Wert liegt kein Bericht vor. Das Risiko bleibt offen.","There is no report for this identifier. Risk is unknown.","Aucun rapport pour cet identifiant. Le risque reste inconnu."),
                L("Lass die Datei geschlossen. Prüfe ihre Herkunft und starte einen lokalen Dateiscan.","Keep the file closed. Check its source and run a local file scan.","Gardez le fichier fermé. Vérifiez sa source et lancez une analyse locale."),1);
            if(Has("401","403","schlüssel","key","clé","berechtigung","account","compte"))return A(
                L("Zugang zu VirusTotal","VirusTotal access","Accès à VirusTotal"),
                L("Die Abfrage braucht einen gültigen Schlüssel und eine passende Kontoberechtigung.","A valid key and sufficient account permissions are required.","La recherche nécessite une clé valide et des autorisations suffisantes."),
                L("Prüfe dein Konto. Gib den Schlüssel nur im VirusTotal-Schlüsselfeld ein.","Check your account. Enter the key only in the VirusTotal key field.","Vérifiez le compte. Saisissez la clé uniquement dans le champ dédié de VirusTotal."),5);
            return A("VirusTotal",L("Die Scanner können zu unterschiedlichen Ergebnissen kommen. Eine fehlgeschlagene Abfrage liefert keine neue Bewertung.",
                "Engines may disagree. A failed request provides no new assessment.","Les moteurs peuvent diverger. Une requête échouée ne fournit aucune nouvelle évaluation."),
                L("Öffne den passenden Bericht und wähle „Erklären“. Bei Verbindungsfehlern später erneut versuchen.","Open the report and choose Explain. Retry connection failures later.","Ouvrez le rapport et choisissez Expliquer. En cas d’erreur réseau, réessayez plus tard."),5,0);
        }
        if(Has("zwischenablage","clipboard","presse-papiers","portapapeles","appunti","pano değiş","schowek"))return A(names[16],
            L("Auch normales Kopieren ändert den Windows-Zähler. Guard liest den Inhalt nicht.","Normal copying also changes the Windows counter. Guard does not read the contents.","Une copie normale modifie aussi le compteur Windows. Guard ne lit pas le contenu."),
            L("Vergleiche eingefügte Adressen vor dem Bestätigen mit der Quelle.","Compare pasted addresses with their source before confirming.","Comparez les adresses collées avec la source avant de confirmer."),16,0);
        if(Has("dateiintegrität","datei geändert","geändert","file changed","archivo modificado","file modificato","dosya değiş","zmieniono plik","file integrity","dateiaktivität","file activity","fichier modifié","intégrité","activité des fichiers","sha-256"))
            return A(names[2],L("Änderungen können von Updates oder eigener Arbeit stammen. Eine andere SHA-256-Prüfsumme bedeutet, dass sich der Inhalt unterscheidet.",
            "Updates or edits may change files. A different SHA-256 digest indicates different contents.","Les mises à jour ou modifications peuvent changer un fichier. Une empreinte SHA-256 différente indique un contenu différent."),
            L("Prüfe den Zeitpunkt und den Integritätsbericht. Scanne unerwartet geänderte Dateien, bevor du sie öffnest.","Check the time and integrity report. Scan unexpected changes before opening files.","Vérifiez l’heure et le rapport d’intégrité. Analysez les fichiers modifiés de façon inattendue avant ouverture."),2,0);
        if(Has("tcp","verbindung erkannt"))return A(names[8],L("Guard hat eine Netzwerkverbindung beobachtet. Auch Updates öffnen Verbindungen.","Guard observed a network connection. Updates also use connections.","Guard a observé une connexion réseau. Les mises à jour en utilisent aussi."),
            L("Prüfe die zugehörige Anwendung und das Ziel in der Netzwerkansicht.","Review the application and destination on the Network page.","Vérifiez l’application et la destination dans Réseau."),8,0);
        if(Has("neue programme","new programs","nouveaux logiciels"))return A(names[20],L("Windows hat einen neuen Registrierungseintrag für Software gemeldet. Auch Updates kommen infrage.","Windows reported a new software entry, possibly from an update.","Windows signale une nouvelle entrée logicielle, parfois liée à une mise à jour."),
            L("Vergleiche Hersteller und Zeitpunkt mit deinen Installationen.","Compare the publisher and time with your installations.","Comparez l’éditeur et la date avec vos installations."),20,0);
        if(Has("scan failed","fehlgeschlagen","abgebrochen","unterbrochen","échec","interrupted","interrompue","download","téléchargement","usb","wechseldatenträger","removable drive","amovible")||scan)
            return A(names[3],L("Ein Scan-Eintrag dokumentiert einen Vorgang. Auch ein abgeschlossener Scan allein sagt nichts über einzelne Funde aus.",
                "A scan entry records an operation. Completion alone does not describe any detections.","Une analyse enregistrée décrit une opération. Sa fin ne renseigne pas sur les détections."),
                L("Prüfe die Funde im Schutzverlauf. Wiederhole eine ausgefallene Prüfung, sobald die Datei verfügbar ist.","Check protection history for detections. Repeat an incomplete scan when the file is available.","Consultez les détections dans l’historique. Relancez une analyse incomplète dès que le fichier est disponible."),3,0);
        return A(L("Keine eindeutige Zuordnung","No clear match","Aucune correspondance claire"),
            L("Dafür ist keine passende lokale Erklärung hinterlegt. Ich kann die Ursache nicht bestimmen.","No matching local explanation is available. I cannot identify the cause.","Aucune explication locale correspondante. Je ne peux pas établir la cause."),
            L("Gib den genauen Fehlercode oder Fundnamen ein oder wähle „Erklären“ direkt an einer Meldung.","Enter the exact error code or detection name, or choose Explain on a notification.","Indiquez le code exact ou la menace, ou choisissez Expliquer sur une notification."),-1,0);
    }
}
