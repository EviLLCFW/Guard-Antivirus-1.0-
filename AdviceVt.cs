using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

partial class Guard {
    void VtExplainButton(DockPanel header,Func<Advice> answer) {
        var explain=Btn(header,L("Erklären","Explain","Expliquer"),()=>OpenAdvice(answer()));
        explain.FontSize=13;
        explain.VerticalAlignment=VerticalAlignment.Center;
        explain.Padding=new Thickness(11,7,11,7);
        explain.Margin=new Thickness(10,0,0,0);
        DockPanel.SetDock(explain,Dock.Right);
    }

    static Advice VtPendingAdvice()=>new(
        L("Analyse noch offen","Analysis pending","Analyse en attente"),
        L("VirusTotal hat die Datei erhalten. Bis ein Ergebnis vorliegt, bleibt das Risiko unklar.",
          "VirusTotal received the file. The risk remains unclear while results are pending.",
          "VirusTotal a reçu le fichier. Le risque reste incertain en attendant les résultats."),
        L("Lass die Datei geschlossen. Wähle in VirusTotal „Status abrufen“, um die Analyse ohne erneuten Upload zu verfolgen.",
          "Keep the file closed. Select “Check status” in VirusTotal to follow the analysis without uploading again.",
          "N’ouvrez pas le fichier. Choisissez « Voir l’état » dans VirusTotal pour suivre l’analyse sans nouvel envoi."),5,1);

    // Only show short engine and detection labels. External fields can contain paths or IDs.
    static string VtAdviceLabel(string raw,VtReport report,int max) {
        if(string.IsNullOrWhiteSpace(raw)||raw.Length>256)return "";
        string label=ShortText(raw,256).Trim();
        if((!string.IsNullOrWhiteSpace(report.Name)&&label.Contains(report.Name,StringComparison.OrdinalIgnoreCase))||
           label.Contains('\\')||label.StartsWith('/')||label.Contains("../")||
           Regex.IsMatch(label,@"[a-fA-F0-9]{32}|[a-zA-Z]:/|\.(exe|dll|sys|bat|cmd|js|ps1|pdf|zip|rar|7z|msi|bin|docx?|xlsx?|jpe?g|png)(\b|$)",
               RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking))return "";
        return ShortText(label,max);
    }

    static Advice ExplainVt(VtReport report) {
        if(report==null)return new(
            L("Kein VirusTotal-Bericht","No VirusTotal report","Aucun rapport VirusTotal"),
            L("VirusTotal hat zu dieser Prüfsumme keinen Bericht geliefert. Das kann bei neuen oder geänderten Dateien vorkommen. Ob die Datei sicher ist, bleibt offen.",
              "VirusTotal returned no report for this hash. This can happen with new or modified files. Their safety remains unknown.",
              "VirusTotal n’a fourni aucun rapport pour cette empreinte. Cela peut arriver avec des fichiers nouveaux ou modifiés. Leur sécurité reste incertaine."),
            L("Öffne die Datei noch nicht. Prüfe sie lokal mit Microsoft Defender und kontrolliere ihre Herkunft. Lade keine vertraulichen Dateien hoch.",
              "Keep the file closed. Scan it locally with Microsoft Defender and verify its source. Do not upload confidential files.",
              "N’ouvrez pas le fichier. Analysez-le localement avec Microsoft Defender et vérifiez sa provenance. N’envoyez aucun fichier confidentiel."),1,1);

        // A report may only have aggregate statistics or only per-engine verdicts.
        var engines=report.Engines??[];
        var stats=new Dictionary<string,int>(report.Stats??new(),StringComparer.OrdinalIgnoreCase);
        foreach(var group in engines.GroupBy(e=>e.Category))
            stats[group.Key]=Math.Max(group.Count(),stats.GetValueOrDefault(group.Key));
        long bad=stats.GetValueOrDefault("malicious"),sus=stats.GetValueOrDefault("suspicious");
        long rated=bad+sus+stats.GetValueOrDefault("undetected")+stats.GetValueOrDefault("harmless");
        long missing=stats.Values.Sum(n=>(long)n)-rated;
        long timedOut=(long)stats.GetValueOrDefault("timeout")+stats.GetValueOrDefault("confirmed-timeout");
        string context=VtCounts(bad,sus)+LI($" · {rated} Urteile · {missing} ohne Urteil",
            $" · {rated} verdicts · {missing} unrated",$" · {rated} verdicts · {missing} sans verdict");
        if(timedOut>0)context+=LI($" ({timedOut} Zeitüberschreitungen)",$" ({timedOut} timeouts)",$" ({timedOut} délais dépassés)");
        var examples=engines.Where(e=>e.Category is "malicious" or "suspicious")
            .OrderByDescending(e=>e.Category=="malicious")
            .Select(e=>string.Join(" – ",new[]{VtAdviceLabel(e.Name,report,20),VtAdviceLabel(e.Result,report,42)}
                .Where(s=>s!=""))).Where(s=>s!="").Distinct().Take(3);
        foreach(string example in examples) {
            if(context.Length+example.Length+3>240)break;
            context+=" · "+example;
        }
        if(bad>0)return new(
            L("Schadsoftware gemeldet","Malware reported","Logiciel malveillant signalé"),
            L("Mindestens ein Scanner stuft die Datei als schädlich ein. Die Namen können je nach Anbieter abweichen. Ein Fehlalarm ist möglich.",
              "At least one engine marked the file as malicious. Detection names vary by vendor. A false positive is possible.",
              "Au moins un moteur classe le fichier comme malveillant. Les noms varient selon le fournisseur. Un faux positif reste possible."),
            L("Öffne die Datei nicht. Prüfe sie mit Microsoft Defender. Falls du sie bereits ausgeführt hast, starte einen vollständigen Scan.",
              "Do not open the file. Scan it with Microsoft Defender. If you already ran it, start a full scan.",
              "N’ouvrez pas le fichier. Analysez-le avec Microsoft Defender. Si vous l’avez déjà exécuté, lancez une analyse complète."),1,2,context);
        if(sus>0)return new(
            L("Verdächtige Einstufung","Suspicious verdict","Verdict suspect"),
            L("Mindestens ein Scanner meldet verdächtige Merkmale. Die Meldung allein belegt keine Infektion.",
              "At least one engine flagged suspicious characteristics. This alone does not establish an infection.",
              "Au moins un moteur signale des caractéristiques suspectes. Ce signalement seul ne prouve pas une infection."),
            L("Prüfe die Quelle und scanne die Datei mit Microsoft Defender, bevor du sie öffnest.",
              "Verify the source and scan the file with Microsoft Defender before opening it.",
              "Vérifiez la provenance et analysez le fichier avec Microsoft Defender avant de l’ouvrir."),1,1,context);
        if(rated==0||missing>0)return new(
            L("Bewertung unvollständig","Incomplete verdict","Évaluation incomplète"),
            L("Ein fehlendes Urteil kann an einem Zeitlimit, einem Fehler oder dem Dateityp liegen. Ein solcher Scanner hat die Datei nicht als sicher bestätigt.",
              "Missing verdicts can result from timeouts, errors or unsupported file types. Those engines have not confirmed the file is safe.",
              "Un délai dépassé, une erreur ou un format non pris en charge peuvent empêcher un verdict. Ces moteurs n’ont pas confirmé la sécurité du fichier."),
            L("Prüfe die Datei vor dem Öffnen lokal mit Microsoft Defender. Rufe den Bericht später erneut ab.",
              "Scan the file locally with Microsoft Defender before opening it. Look up the report again later.",
              "Analysez le fichier localement avec Microsoft Defender avant de l’ouvrir. Consultez à nouveau le rapport plus tard."),1,1,context);
        return new(
            L("Kein Treffer im Bericht","No detections in this report","Aucune détection dans ce rapport"),
            L("Zum Analysezeitpunkt hat kein Scanner eine Bedrohung gemeldet. Neue Bedrohungen können unerkannt bleiben. Das Ergebnis ist keine Sicherheitsgarantie.",
              "No engine reported a threat at the time of analysis. New threats can go undetected. The result does not guarantee safety.",
              "Aucun moteur n’a signalé de menace lors de l’analyse. De nouvelles menaces peuvent passer inaperçues. Ce résultat ne garantit pas la sécurité."),
            L("Prüfe die Quelle und das Datum des Berichts. Scanne unbekannte Dateien vor dem Öffnen mit Microsoft Defender.",
              "Check the source and report date. Scan unfamiliar files with Microsoft Defender before opening them.",
              "Vérifiez la provenance et la date du rapport. Analysez les fichiers inconnus avec Microsoft Defender avant de les ouvrir."),1,0,context);
    }

    internal static void VerifyVtAdvice() {
        static void Check(bool ok){if(!ok)throw new Exception("Testfehler · VirusTotal Assistant");}
        var empty=new VtReport(new string('f',64),"private.exe","",null,null,"",[],new());
        Check(ExplainVt(null).Level==1 && ExplainVt(empty).Level==1 && VtPendingAdvice().Page==5);
        var timeout=ExplainVt(empty with {Stats=new(){["timeout"]=2,["confirmed-timeout"]=3,["undetected"]=62}});
        Check(timeout.Level==1 && timeout.Context.Contains("5") && timeout.Context.Contains("62"));
        Check(ExplainVt(empty with {Stats=new(){["undetected"]=2}}).Level==0);
        Check(ExplainVt(empty with {Stats=new(){["suspicious"]=1}}).Level==1);
        Check(ExplainVt(empty with {Stats=new(){["malicious"]=7}}).Level==2);
        var findings=ExplainVt(empty with {Engines=[
            new VtEngine("Scanner A","malicious","Sample.Test","",""),
            new VtEngine("Scanner B","suspicious",empty.Hash,"",""),
            new VtEngine(@"C:\Temp\sample.log","malicious",empty.Name,"","")]});
        Check(findings.Level==2 && findings.Page==1 && findings.Context.Length<=240 &&
            findings.Context.Contains("Scanner A") && findings.Context.Contains("Sample.Test") &&
            findings.Context.Contains("Scanner B") && !findings.Context.Contains("Temp") &&
            !findings.Context.Contains("ffffffff") && !findings.Context.Contains("private.exe"));
    }
}
