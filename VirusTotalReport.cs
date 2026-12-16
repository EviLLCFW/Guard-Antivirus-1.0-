using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;

partial class Guard {
    const string alert="#FF8E9B", amber="#FFD08B";
    static string ShortText(string value,int length=160) {
        if(string.IsNullOrWhiteSpace(value))return "";
        var printable=string.Concat(value.Take(length).Where(c=>!char.IsControl(c)&&
            char.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.Format));
        return value.Length>length?printable+"…":printable;
    }
    static string BadgeTitle(string category)=>category switch {
        "malicious"=>L("Schädlich","Malicious","Malveillant"),"suspicious"=>L("Verdächtig","Suspicious","Suspect"),"undetected"=>L("Kein Fund","Undetected","Non détecté"),
        "harmless"=>L("Harmlos","Harmless","Inoffensif"),"timeout" or "confirmed-timeout"=>L("Zeitüberschreitung","Timed out","Délai dépassé"),
        "failure"=>L("Fehler","Failed","Échec"),"type-unsupported"=>L("Nicht unterstützt","Unsupported","Non pris en charge"),_=>L("Unbekannt","Unknown","Inconnu")
    };
    static string BadgeTint(string category)=>category switch {
        "malicious"=>alert,"suspicious"=>amber,"harmless"=>mint,_=>dim
    };
    void DrawReport(VtReport r,StackPanel destination=null){
        destination??=vtResults;
        destination.Children.Clear();
        var report=Surface(destination);
        long Stat(string name)=>r.Stats.GetValueOrDefault(name);
        long bad=Stat("malicious"),sus=Stat("suspicious");
        long rated=bad+sus+Stat("undetected")+Stat("harmless");
        long all=r.Stats.Values.Sum(x=>(long)x);
        string accent=bad>0?alert:sus>0?amber:dim;
        var line=Add(report,new DockPanel());
        if(!testing){
            var online=Btn(line,"Original ↗",()=>OpenVt("file/"+r.Hash+"/detection"));
            online.FontSize=13;online.VerticalAlignment=VerticalAlignment.Center;
            online.Margin=new Thickness(10,0,0,0);DockPanel.SetDock(online,Dock.Right);
        }
        VtExplainButton(line,()=>ExplainVt(r));
        var ratio=Stack(line);ratio.VerticalAlignment=VerticalAlignment.Center;
        ratio.Margin=new Thickness(0,0,23,0);
        Text(ratio,all>0?$"{bad} / {all}":"–",26,accent).Margin=new Thickness(0);
        Text(ratio,L("schädlich","malicious","malveillants"),13).Margin=new Thickness(0);
        var summary=Stack(line);
        string label=bad>0?L("Als schädlich gemeldet","Reported as malicious","Signalé comme malveillant"):sus>0?L("Verdächtige Meldungen","Suspicious results","Résultats suspects"):rated==0?L("Keine Bewertung verfügbar","No verdict available","Aucun verdict disponible"):L("Keine Erkennung gemeldet","No detection reported","Aucune détection signalée");
        if(r.Threat!=""&&(bad+sus)>0)label=ShortText(r.Threat);
        Text(summary,label,19,white);
        Text(summary,LI($"{sus} verdächtig   ·   {Stat("undetected")} ohne Fund   ·   {Stat("harmless")} harmlos   ·   {all-rated} ohne Urteil",$"{sus} suspicious   ·   {Stat("undetected")} undetected   ·   {Stat("harmless")} harmless   ·   {all-rated} no verdict",$"{sus} suspects   ·   {Stat("undetected")} sans détection   ·   {Stat("harmless")} inoffensifs   ·   {all-rated} sans verdict"),13);
        string when=r.Analysed?.ToLocalTime().ToString("dd.MM.yyyy HH:mm")??L("unbekannt","unknown","inconnu");
        Text(report,string.Join("   ·   ",new[]{L("Letzte Analyse ","Last analysis ","Dernière analyse ")+when,ShortText(r.FileType,55),
            r.Size.HasValue?VtSize(r.Size.Value):""}.Where(x=>x!="")),13);
        if(bad+sus==0)Text(report,L("Ein fehlender Treffer ist keine Garantie für eine sichere Datei.","No detections does not guarantee a safe file.","Une absence de détection ne garantit pas la sécurité du fichier."),13,amber);
        if(r.Engines.Length==0){
            Text(report,L("VirusTotal liefert für diesen Bericht keine einzelnen Scannerergebnisse.","VirusTotal provides no individual engine results for this report.","VirusTotal ne fournit aucun résultat détaillé par moteur pour ce rapport."),14);
            return;
        }
        var section=Add(report,new DockPanel{Margin=new Thickness(0,9,0,6)});
        var filter=Stack(section,true);DockPanel.SetDock(filter,Dock.Right);
        Text(section,L("Scannerergebnisse","Engine results","Résultats par moteur"),17,white).VerticalAlignment=VerticalAlignment.Center;
        var rows=Stack(report);
        void Row(string engine,string category,string result,string color,string hint=null,bool header=false){
            var band=Add(rows,new Border{BorderBrush=C(hair),BorderThickness=new Thickness(0,1,0,0),
                Padding=new Thickness(0,8,0,8)});
            var grid=new Grid();band.Child=grid;
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(151)});
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.7,GridUnitType.Star)});
            void Cell(int i,string value,string tint){
                var txt=Text(grid,value,header?12:14,tint);
                txt.Margin=new Thickness(0,0,8,0);Grid.SetColumn(txt,i);
                if(!header&&i==0){txt.ToolTip=hint;txt.FontWeight=FontWeights.SemiBold;}
            }
            Cell(0,engine,header?dim:white);
            Cell(1,category,color);
            Cell(2,result,header?dim:color);
        }
        Button allRows=null,hits=null;
        void Show(bool flagged){
            foreach(var b in new[]{allRows,hits}){
                bool selected=b==(flagged?hits:allRows);
                b.Background=C(selected?"#1D4244":ink);
                b.Foreground=C(selected?mint:dim);
            }
            rows.Children.Clear();
            Row(L("Scanner","Engine","Moteur"),L("Bewertung","Verdict","Verdict"),L("Erkennungsname","Detection name","Nom de la détection"),dim,null,true);
            foreach(var e in r.Engines){
                if(flagged && e.Category is not ("malicious" or "suspicious"))continue;
                string result=ShortText(e.Result,300);
                if(result=="")result=e.Category is "malicious" or "suspicious"?L("Kein Name gemeldet","No name reported","Aucun nom signalé"):"–";
                Row(ShortText(e.Name),BadgeTitle(e.Category),result,BadgeTint(e.Category),
                    "Version "+(e.Version==""?L("unbekannt","unknown","inconnu"):ShortText(e.Version))+L("  ·  Stand ","  ·  Updated ","  ·  Mise à jour ")+(e.Update==""?L("unbekannt","unknown","inconnu"):ShortText(e.Update)));
            }
            if(rows.Children.Count==1)Text(rows,L("Keine einzelnen Treffer im Bericht.","No individual detections in this report.","Aucune détection individuelle dans ce rapport."));
        }
        allRows=Btn(filter,L("Alle","All","Tous"),()=>Show(false));
        hits=Btn(filter,L("Nur Treffer","Detections only","Détections seules"),()=>Show(true));
        foreach(var b in new[]{allRows,hits}){
            b.FontSize=12;b.Margin=new Thickness(6,0,0,0);b.Padding=new Thickness(12,7,12,7);
        }
        Show(false);
    }
    void VerifyVtView(){
        if(!testing)throw new InvalidOperationException();
        vtKeyCard.Visibility=Visibility.Collapsed;
        vtFile.Text="Testdatei.bin";
        vtFileInfo.Text=L("700 MiB  ·  Fiktiver Bericht","700 MiB  ·  Sample report","700 Mio  ·  Rapport fictif");
        VtMessage(L("Vorschau mit Beispieldaten · Keine echte VirusTotal-Abfrage","Sample data preview · No live VirusTotal lookup","Aperçu de démonstration · Aucune recherche VirusTotal réelle"),true);
        vtGo.IsEnabled=true;
        var demo=VirusTotalClient.Parse(new string('b',64),"""
        {"data":{"type":"file","attributes":{
          "type_description":"Beispieldatei","size":734003200,"last_analysis_date":1767286800,
          "popular_threat_classification":{"suggested_threat_label":"Demo.Testdatei"},
          "last_analysis_results":{
            "Scanner A":{"category":"malicious","result":"Demo.Testdatei.A"},
            "Scanner B":{"category":"malicious","result":"Test.Sample.Generic"},
            "Scanner C":{"category":"suspicious","result":"Suspicious.Test"},
            "Scanner D":{"category":"undetected","result":null},
            "Scanner F":{"category":"timeout","result":null}
          }
        }}}
        """);
        DrawReport(demo);
    }
}
