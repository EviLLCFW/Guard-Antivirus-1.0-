using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

partial class Guard
{
    StackPanel vtRecent;
    Button vtRecentButton;
    sealed record VtStored(Guid Id,DateTimeOffset Retrieved,string Filename,string Origin,VtReport Report);
    static string VtHistoryPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Guard","VirusTotal-Verlauf.dpapi");
    static readonly byte[] VtHistoryPurpose="Guard.VirusTotal.History.v1"u8.ToArray();
    const int VtHistoryLimit=100;

    static VtStored[] VtHistoryRead(string path) {
        byte[] cipher;
        try {
            using var input=File.OpenRead(path);
            if(input.Length is <=0 or >33554432)throw new InvalidDataException();
            cipher=new byte[(int)input.Length];
            input.ReadExactly(cipher);
        } catch(FileNotFoundException){return [];}
          catch(DirectoryNotFoundException){return [];}
        byte[] plain=ProtectedData.Unprotect(cipher,VtHistoryPurpose,DataProtectionScope.CurrentUser);
        try {
            var entries=JsonSerializer.Deserialize<VtStored[]>(plain);
            if(entries==null || entries.Length>VtHistoryLimit ||
                entries.Any(e=>e?.Report?.Hash?.Length!=64 || !e.Report.Hash.All(char.IsAsciiHexDigit) ||
                    e.Report.Stats==null || e.Report.Engines==null ||
                    e.Report.Engines.Any(x=>x?.Name==null || x.Category==null)))throw new InvalidDataException();
            return entries;
        } finally {CryptographicOperations.ZeroMemory(plain);}
    }

    static void VtHistoryWrite(string path,IEnumerable<VtStored> records) {
        var entries=records.Take(VtHistoryLimit).ToArray();
        if(entries.Length==0){if(File.Exists(path))File.Delete(path);return;}
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var plain=JsonSerializer.SerializeToUtf8Bytes(entries);
        string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            var encrypted=ProtectedData.Protect(plain,VtHistoryPurpose,DataProtectionScope.CurrentUser);
            if(encrypted.Length>33554432)throw new InvalidDataException();
            File.WriteAllBytes(temporary,encrypted);
            File.Move(temporary,path,true);
        } finally {
            CryptographicOperations.ZeroMemory(plain);
            if(File.Exists(temporary))File.Delete(temporary);
        }
    }

    void VtHistoryRemember(VtReport report,string origin) {
        if(testing)return;
        long harmful=report.Stats.GetValueOrDefault("malicious");
        long suspect=report.Stats.GetValueOrDefault("suspicious");
        try {
            var entry=new VtStored(Guid.NewGuid(),DateTimeOffset.UtcNow,ShortText(Path.GetFileName(vtPath)),origin,report);
            VtHistoryWrite(VtHistoryPath,VtHistoryRead(VtHistoryPath).Prepend(entry));
            if(vtRecent.Visibility==Visibility.Visible)VtHistoryToggle(false);
        } catch(Exception) {VtMessage(L("Bericht verfügbar. Der lokale Verlauf konnte nicht gespeichert werden.","Report ready. Could not save local history.","Rapport disponible. Échec de l’enregistrement de l’historique."),true);}
        RecordScan("VirusTotal · "+VtOriginLabel(origin),VtCounts(harmful,suspect)+" · "+report.Engines.Length+" "+L("Scannerergebnisse","engine results","résultats de moteurs"));
    }

    void VtHistoryToggle(bool open,int page=0) {
        vtRecent.Children.Clear();
        vtRecent.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        vtResults.Visibility=open?Visibility.Collapsed:Visibility.Visible;
        vtRecentButton.Content=open?L("Zurück","Back","Retour"):L("Verlauf","History","Historique");
        Mark(vtRecentButton,open?"\uE72B":"\uE81C",16);
        if(!open)return;
        var card=Surface(vtRecent);
        var titleLine=Add(card,new DockPanel());
        var clear=Btn(titleLine,L("Verlauf leeren","Clear history","Effacer l’historique"),()=>VtHistoryRemove(null));
        clear.FontSize=13;clear.Margin=new Thickness(10,0,0,0);DockPanel.SetDock(clear,Dock.Right);
        Text(titleLine,L("Gespeicherte Berichte","Saved reports","Rapports enregistrés"),19,white);
        Text(card,L("Die letzten 100 erfolgreichen Abfragen bleiben verschlüsselt in deinem Windows-Profil. Der Verlauf zeigt den damaligen Stand.","Your last 100 successful lookups are encrypted in your Windows profile. Reports show past results.","Les 100 dernières recherches réussies sont chiffrées dans votre profil Windows. Les rapports reflètent les résultats de l’époque."),13);
        Text(card,L("Zum Vergleichen brauchst du zwei gespeicherte Abfragen desselben SHA-256.",
            "Compare becomes available after two saved lookups of the same SHA-256.",
            "La comparaison nécessite deux rapports enregistrés avec la même empreinte SHA-256."),13);
        VtStored[] rows;
        try { rows=testing?[]:VtHistoryRead(VtHistoryPath); }
        catch(Exception) { Text(card,L("Der gespeicherte Verlauf ist nicht lesbar.","Cannot read saved history.","Impossible de lire l’historique."),14,amber);return; }
        clear.IsEnabled=rows.Length>0;
        if(rows.Length==0){Text(card,L("Noch keine gespeicherten Berichte.","No saved reports yet.","Aucun rapport enregistré."));return;}
        const int size=8;
        page=Math.Clamp(page,0,(rows.Length-1)/size);
        if(rows.Length>size) {
            var line=Stack(card,true);
            Btn(line,L("Zurück","Back","Retour"),()=>VtHistoryToggle(true,page-1)).IsEnabled=page>0;
            Btn(line,L("Weiter","Next","Suivant"),()=>VtHistoryToggle(true,page+1)).IsEnabled=(page+1)*size<rows.Length;
            Text(line,L("Seite","Page","Page")+$" {page+1} / {(rows.Length-1)/size+1}",13).VerticalAlignment=VerticalAlignment.Center;
        }
        foreach(var entry in rows.Skip(page*size).Take(size)) {
            var r=entry.Report;
            Add(card,new Border{Background=C(hair),Height=1,Margin=new Thickness(0,9,0,9)});
            var row=Add(card,new DockPanel());
            var controls=Stack(row,true);DockPanel.SetDock(controls,Dock.Right);
            Btn(controls,L("Bericht","Report","Rapport"),()=>VtHistoryShow(entry,page));
            var earlier=rows.Where(x=>x.Retrieved<entry.Retrieved && string.Equals(x.Report.Hash,r.Hash,StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x=>x.Retrieved).ToArray();
            if(earlier.Length>0)Btn(controls,L("Vergleich","Compare","Comparer"),()=>VtCompare(entry,earlier,0,page));
            Btn(controls,L("Löschen","Delete","Supprimer"),()=>VtHistoryRemove(entry,page));
            foreach(var b in controls.Children.OfType<Button>()){b.FontSize=13;b.Padding=new Thickness(10,8,10,8);b.VerticalAlignment=VerticalAlignment.Center;}
            var left=Stack(row);
            var name=Text(left,entry.Filename,16,white);
            name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;name.ToolTip=entry.Filename;
            long bad=r.Stats.GetValueOrDefault("malicious"),sus=r.Stats.GetValueOrDefault("suspicious");
            Text(left,$"{entry.Retrieved.ToLocalTime():g} · {VtOriginLabel(entry.Origin)} · {r.Hash[..12]}…",13);
            Text(left,VtCounts(bad,sus),13,bad>0?alert:sus>0?amber:dim);
        }
    }

    sealed record VtDifference(string Engine,VtEngine Before,VtEngine After);
    static VtDifference[] VtChanges(VtReport before,VtReport after) {
        if(!string.Equals(before.Hash,after.Hash,StringComparison.OrdinalIgnoreCase))throw new ArgumentException();
        var comparer=StringComparer.OrdinalIgnoreCase;
        Dictionary<string,VtEngine> Index(VtReport report)=>report.Engines
            .GroupBy(e=>e.Name,comparer).ToDictionary(g=>g.Key,g=>g.First(),comparer);
        var left=Index(before);
        var right=Index(after);
        return left.Keys.Union(right.Keys,comparer)
            .Select(name=>new VtDifference(name,left.GetValueOrDefault(name),right.GetValueOrDefault(name)))
            .Where(d=>d.Before==null||d.After==null||d.Before.Category!=d.After.Category||d.Before.Result!=d.After.Result)
            .OrderByDescending(d=>d.After?.Category is "malicious" or "suspicious")
            .ThenBy(d=>d.Engine,comparer).ToArray();
    }
    void VtCompare(VtStored newer,VtStored[] previous,int index,int page) {
        var older=previous[index];
        var changes=VtChanges(older.Report,newer.Report);
        vtRecent.Children.Clear();
        var card=Surface(vtRecent);
        var top=Add(card,new DockPanel());
        var back=Btn(top,L("Alle Berichte","All reports","Tous les rapports"),()=>VtHistoryToggle(true,page));
        DockPanel.SetDock(back,Dock.Right);
        Text(top,L("Berichte vergleichen","Compare reports","Comparer les rapports"),19,white);
        Text(card,newer.Filename,16,white);
        Text(card,newer.Report.Hash,12).FontFamily=new System.Windows.Media.FontFamily("Consolas");
        if(previous.Length>1) {
            var switcher=Add(card,new WrapPanel());
            Btn(switcher,L("Älter","Older","Plus ancien"),()=>VtCompare(newer,previous,index+1,page)).IsEnabled=index+1<previous.Length;
            Btn(switcher,L("Neuer","Newer","Plus récent"),()=>VtCompare(newer,previous,index-1,page)).IsEnabled=index>0;
        }
        foreach(var entry in new[]{older,newer}) {
            var stats=entry.Report.Stats;
            string stamp=entry.Retrieved.ToLocalTime().ToString("G");
            string analysed=entry.Report.Analysed?.ToLocalTime().ToString("G")??"—";
            Text(card,stamp+"  ·  "+VtCounts(stats.GetValueOrDefault("malicious"),stats.GetValueOrDefault("suspicious")),14,mint);
            Text(card,L("Analyse","Analysis","Analyse")+"  "+analysed+"  ·  "+ShortText(entry.Report.Threat),13);
        }
        Text(card,L("Scanner mit geänderten Ergebnissen","Engines with changed results","Moteurs aux résultats modifiés")+"  "+changes.Length,16,white);
        if(older.Report.Engines.Length==0||newer.Report.Engines.Length==0)
            Text(card,L("Ein Bericht enthält keine Scannerliste.","One report lacks engine details.","Un rapport ne contient pas la liste des moteurs."),13,amber);
        Text(card,L("Fehlende Scanner haben kein Urteil abgegeben.","An absent engine gave no verdict.","Les moteurs absents n’ont pas rendu de verdict."),13);
        static string Detail(VtEngine engine)=>engine==null?L("Nicht enthalten","Not listed","Absent"):
            BadgeTitle(engine.Category)+(string.IsNullOrEmpty(engine.Result)?"":" · "+ShortText(engine.Result,300));
        foreach(var diff in changes) {
            Add(card,new Border{Background=C(hair),Height=1,Margin=new Thickness(0,7,0,7)});
            Text(card,ShortText(diff.Engine),14,white);
            Text(card,Detail(diff.Before)+"   →   "+Detail(diff.After),13,BadgeTint(diff.After?.Category));
        }
        top.BringIntoView();
    }

    static string VtCounts(long bad,long sus)=>LI($"{bad} schädlich · {sus} verdächtig",$"{bad} malicious · {sus} suspicious",$"{bad} malveillants · {sus} suspects");
    static string VtOriginLabel(string origin)=>origin switch {
        "Hash-Abfrage" or "Hash lookup" or "Recherche par empreinte"=>L("Hash-Abfrage","Hash lookup","Recherche par empreinte"),
        "Dateianalyse" or "File analysis" or "Analyse de fichier"=>L("Dateianalyse","File analysis","Analyse de fichier"),
        _=>origin
    };

    void VtHistoryShow(VtStored entry,int page) {
        vtRecent.Children.Clear();
        var header=Surface(vtRecent);
        Text(header,L("Gespeichert am ","Saved on ","Enregistré le ")+entry.Retrieved.ToLocalTime().ToString("g")+" · "+VtOriginLabel(entry.Origin),13,mint);
        Text(header,entry.Filename,18,white);
        Text(header,entry.Report.Hash,12).FontFamily=new System.Windows.Media.FontFamily("Consolas");
        var controls=Stack(header,true);
        Btn(controls,L("Alle Berichte","All reports","Tous les rapports"),()=>VtHistoryToggle(true,page));
        Btn(controls,L("Löschen","Delete","Supprimer"),()=>VtHistoryRemove(entry,page));
        DrawReport(entry.Report,Stack(vtRecent));
        header.BringIntoView();
    }

    void VtHistoryRemove(VtStored entry,int page=0) {
        if(testing)return;
        var message=entry==null?L("Alle lokal gespeicherten VirusTotal-Berichte aus Guard löschen?","Delete all VirusTotal reports stored locally by Guard?","Supprimer tous les rapports VirusTotal enregistrés localement par Guard ?"):
            L("Diesen Bericht aus dem lokalen Verlauf löschen?\n\n","Delete this report from local history?\n\n","Supprimer ce rapport de l’historique local ?\n\n")+entry.Filename+"\n"+entry.Report.Hash;
        if(MessageBox.Show(this,message,"Guard · VirusTotal",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try {
            if(entry==null)VtHistoryWrite(VtHistoryPath,[]);
            else VtHistoryWrite(VtHistoryPath,VtHistoryRead(VtHistoryPath).Where(x=>x.Id!=entry.Id));
            VtHistoryToggle(true,page);
        } catch(Exception){VtMessage(L("Der Verlauf konnte nicht geändert werden.","Could not update history.","Impossible de modifier l’historique."),true);}
    }
}
