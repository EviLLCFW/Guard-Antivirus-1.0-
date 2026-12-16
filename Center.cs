using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using Microsoft.Win32;

partial class Guard {
    Button rating;
    TextBlock scoreValue,scoreHint;
    StackPanel checks;
    ProgressBar scoreBar;
    record Criterion(string Label,int Points,bool? Ok,string Advice);
    Criterion[] criteria=Array.Empty<Criterion>();
    DateTime? checkedAt;
    static Criterion[] Assess(JsonElement j){
        bool? Flag(string name)=>j.ValueKind==JsonValueKind.Object&&j.TryGetProperty(name,out var v)&&v.ValueKind is JsonValueKind.True or JsonValueKind.False?v.GetBoolean():null;
        bool? empty=j.ValueKind==JsonValueKind.Object&&j.TryGetProperty("active",out var a)&&a.ValueKind==JsonValueKind.Array?a.GetArrayLength()==0:null;
        return new Criterion[]{
            new(L("Antivirus","Antivirus","Antivirus"),20,Flag("av"),
                L("Prüfe in Windows-Sicherheit, welcher Virenschutz aktiv ist.","Check which antivirus is active in Windows Security.","Vérifiez l’antivirus actif dans Sécurité Windows.")),
            new(L("Echtzeitschutz","Real-time protection","Protection en temps réel"),25,Flag("rt"),
                L("Prüfe den Echtzeitschutz in den Virenschutzeinstellungen.","Review the real-time protection settings.","Vérifiez les paramètres de protection en temps réel.")),
            new(L("Aktuelle Signaturen","Up-to-date signatures","Signatures à jour"),15,!Flag("old"),
                L("Aktualisiere die Virensignaturen in der Übersicht.","Update the signatures from Overview.","Actualisez les signatures dans la vue d’ensemble.")),
            new(L("Keine aktiven Funde","No active detections","Aucune détection active"),15,empty,
                L("Öffne den Schutzverlauf und prüfe die offenen Funde.","Open protection history and review unresolved threats.","Consultez les menaces en attente dans l’historique.")),
            new(L("Firewall in allen Profilen","Firewall in every profile","Pare-feu sur tous les profils"),20,Flag("fw"),
                L("Prüfe die Firewall für Domäne, private und öffentliche Netzwerke.","Review the domain, private and public firewall profiles.","Vérifiez les profils de domaine, privé et public du pare-feu.")),
            new(L("Überwachter Ordnerzugriff","Controlled folder access","Accès contrôlé aux dossiers"),5,Flag("cfa"),
                L("Prüfe den optionalen Ordnerschutz unter Ransomware-Schutz.","Review this optional setting under ransomware protection.","Vérifiez cette option dans la protection contre les rançongiciels."))
        };
    }
    static string ResultFor(Criterion item)=>item.Ok switch{
        true=>L("Erfüllt","Passed","Validé"),
        false=>L("Prüfen","Review","À vérifier"),
        _=>L("Unbekannt","Unknown","Inconnu")};
    static string AdviceFor(Criterion item)=>item.Ok switch{
        false=>item.Advice,
        null=>L("Windows hat keinen Wert geliefert.","Windows did not return a value.","Windows n’a fourni aucune valeur."),
        _=>""};
    static string ScoreDetail=>L("Eigene Guard-Wertung nach Windows-Angaben. Fehlende Werte geben keine Punkte. Auch 100 Punkte garantieren keine Virenfreiheit.",
        "Guard’s own rating based on Windows data. Missing values earn no points. Even 100 points cannot guarantee a malware-free PC.",
        "Note de Guard basée sur les données Windows. Les valeurs inconnues ne donnent aucun point. Même 100 points ne garantissent pas l’absence de virus.");
    void ApplyScore(JsonElement j){
        criteria=Assess(j);
        int score=criteria.Where(x=>x.Ok==true).Sum(x=>x.Points);
        int count=criteria.Count(x=>x.Ok!=null);
        checkedAt=count==0?null:DateTime.Now;
        scoreValue.Text=(count==0?"–":score.ToString())+" / 100";
        scoreHint.Text=count==0?L("Noch keine Messung","No measurements yet","Aucune mesure"):
            $"{count} / {criteria.Length} "+L("Werte verfügbar","values available","valeurs disponibles")+"     ·     "+checkedAt?.ToString("dd.MM.yyyy   HH:mm");
        rating.Content=L("Schutz","Score","Bilan")+"   "+scoreValue.Text+(count is >0 and <6?" *":"");
        rating.ToolTip=names[15]+"   ·   "+scoreHint.Text;
        scoreBar.Value=score;
        checks.Children.Clear();
        foreach(var item in criteria){
            var row=Add(checks,new DockPanel{Margin=new Thickness(0,5,0,5)});
            var points=Text(row,$"{(item.Ok==true?item.Points:0)} / {item.Points}",14,white);
            points.Width=67;points.TextAlignment=TextAlignment.Right;DockPanel.SetDock(points,Dock.Right);
            var state=Text(row,ResultFor(item),14,item.Ok==true?mint:item.Ok==false?"#FFCA9B":dim);
            state.Width=110;state.TextAlignment=TextAlignment.Right;DockPanel.SetDock(state,Dock.Right);
            var left=Stack(row);
            Text(left,item.Label,16,white);
            if(item.Ok==false)Text(left,AdviceFor(item),13);
            if(item!=criteria[^1])Add(checks,new Border{Background=C(hair),Height=1});
        }
        if(currentPage==AssistantIndex)RefreshAssistant();
        if(!testing)ObserveProtection(j);
    }
    void SecurityPage(Panel page){
        var summary=Surface(page);
        var row=Add(summary,new DockPanel());
        var pdf=Btn(row,L("PDF speichern","Save PDF","Enregistrer le PDF"),SaveScore,true);
        Mark(pdf,"\uE74E",16);pdf.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(pdf,Dock.Right);
        var stat=Stack(row);
        scoreValue=Text(stat,"",31,mint);scoreHint=Text(stat,"",13);
        scoreBar=Add(summary,new ProgressBar{Minimum=0,Maximum=100,Height=5,Foreground=C(mint),Background=C(hair),BorderThickness=new Thickness(0),Margin=new Thickness(0,13,0,10)});
        Text(summary,ScoreDetail,13);
        checks=Surface(page);
        var links=Add(page,new WrapPanel());
        Btn(links,L("Windows-Sicherheit","Windows Security","Sécurité Windows"),()=>Launch("windowsdefender:"));
        ExplainButton(links,()=>OpenAdvice(ExplainScore()));
        Btn(links,names[3],()=>ShowPage(3));
        Btn(links,names[0],()=>ShowPage(0));
        ReportControls(page);
        ApplyScore(default);
    }
    void SaveScore(){
        var dialog=new SaveFileDialog{FileName="Guard-1.0-"+DateTime.Now.ToString("yyyy-MM-dd")+".pdf",Filter="PDF|*.pdf",DefaultExt=".pdf"};
        if(dialog.ShowDialog(this)!=true)return;
        try{
            File.WriteAllBytes(dialog.FileName,ScorePdf());
            Notify(L("PDF gespeichert.","PDF saved.","PDF enregistré."));
        }catch(Exception e){Notify(e.Message,true);}
    }
    void VerifyCenter(string folder){
        if(TileOrder("201")!="201"||TileOrder("112")!="012"||!ValidColor(AdjustAccent("#331264",false)))throw new Exception("Appearance");
        ApplyScore(JsonSerializer.Deserialize<JsonElement>("""{"av":true,"rt":true,"old":false,"active":[],"fw":true,"cfa":true}"""));
        if(scoreBar.Value!=100)throw new Exception("Score 100");
        ApplyScore(JsonSerializer.Deserialize<JsonElement>("""{"av":true,"rt":false,"old":false,"active":["Test"],"fw":null,"cfa":false}"""));
        if(scoreBar.Value!=35||!rating.Content.ToString().EndsWith("*"))throw new Exception("Partial score");
        byte[] report=ScorePdf();
        if(report.Length<1600||!report.AsSpan().StartsWith("%PDF-"u8)||!report.AsSpan().EndsWith("%%EOF\n"u8))throw new Exception("PDF");
        File.WriteAllBytes(Path.Combine(folder,"test.pdf"),report);
        ApplyScore(default);
        if(checkedAt!=null||scoreBar.Value!=0)throw new Exception("Unknown score");
        VerifyUpdates();
    }
    void VerifyLanguage(string tag){
        VerifyAssistantLanguage();
        if(prefs.Language!=tag||locale!=tag||names[0]!=(tag=="en"?"Overview":"Vue d’ensemble"))throw new Exception("Language");
        ShowState("""{"fw":true,"cfa":true,"av":true,"rt":true,"old":false,"version":"test","updated":"","quick":null,"full":null,"active":[]}""");
        if(scoreBar.Value!=100||heading.Text!=L("Echtzeitschutz aktiv","Real-time protection on","Protection en temps réel active"))throw new Exception("Clean");
        ShowState("""{"fw":null,"cfa":null,"av":false,"rt":null,"old":null,"version":null,"updated":null,"quick":null,"full":null,"active":null}""");
        if(scoreBar.Value!=0||criteria.Count(c=>c.Ok==null)!=5)throw new Exception("Unavailable");
        ApplyScore(default);ShowShield(null);
        stamp.Text=L("Vorschau","Preview","Aperçu");
        heading.Text=L("Status nicht abgefragt","Status not queried","État non vérifié");
        details.Text=L("Offline-Vorschau · Keine Defender-Abfrage","Offline preview · Defender not queried","Aperçu hors connexion · Defender non interrogé");
        CaptureDashboardTest();
        var size=new Size(1100,780);
        Fit(size);
        for(int i=0;i<names.Length;i++){
            ShowPage(i);root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
            if(viewer.ScrollableWidth>0)throw new Exception($"Width {tag} {i}");
            if(i==14||i==0||i==16){
                var bmp=new RenderTargetBitmap(1100,780,96,96,PixelFormats.Pbgra32);
                bmp.Render(root);
                var img=new PngBitmapEncoder();img.Frames.Add(BitmapFrame.Create(bmp));
                using var fs=File.Create($"work/{tag}-{i}.png");img.Save(fs);
            }
        }
        if(ScorePdf().Length<1600)throw new Exception("PDF "+tag);
        Fit(new Size(900,650));foreach(int i in new[]{1,2,4,5,6,12,15,16,19,20}){
            ShowPage(i);root.Measure(new Size(900,650));root.Arrange(new Rect(0,0,900,650));root.UpdateLayout();
            if(viewer.ScrollableWidth>0)throw new Exception($"Width compact {tag} {i}");
        }
    }
}
