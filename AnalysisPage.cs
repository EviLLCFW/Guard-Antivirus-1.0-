using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

partial class Guard
{
    readonly List<string> analysisTargets=new();
    CancellationTokenSource analysisCancel;
    Button analysisStart,analysisAbort,analysisClear;
    WrapPanel analysisPick;
    ProgressBar analysisBar;
    TextBlock analysisStatus,analysisInfo;
    StackPanel analysisItems,analysisSelection;
    AnalysisItem[] analysisAll=[];
    const int AnalysisPageSize=12;
    int analysisFilter,analysisOffset;
    void AnalysisPage(StackPanel page)
    {
        page.AllowDrop=true;
        page.DragOver+=(_,e)=>{
            e.Effects=analysisCancel==null&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
            e.Handled=true;
        };
        page.Drop+=(_,e)=>{
            e.Handled=true;
            if(e.Data.GetData(DataFormats.FileDrop) is string[] paths)AcceptAnalysisDrop(paths);
        };
        var intro=Surface(page);
        var head=Add(intro,new DockPanel());
        Chip(head,"\uE9D9",2,42).Margin=new Thickness(0,0,14,0);
        Text(head,L("Dateien und Ordner analysieren","Analyse files and folders","Analyser les fichiers et dossiers"),20,white);
        Text(intro,L("Ziehe Dateien und Ordner hierher oder wähle mehrere aus. Die Analyse läuft lokal, einschließlich aller zugänglichen Unterordner.","Drop files and folders here or select several. Analysis runs locally and includes all accessible subfolders.","Déposez des fichiers et dossiers ici ou sélectionnez-en plusieurs. L’analyse locale inclut tous les sous-dossiers accessibles."));
        analysisPick=Add(intro,new WrapPanel());
        void Pick(bool folders) {
            try {
                if(folders) {
                    var dialog=new OpenFolderDialog{Title=L("Ordner zur Analyse hinzufügen","Add folders to analyse","Ajouter des dossiers à analyser"),Multiselect=true};
                    if(dialog.ShowDialog(this)==true)AcceptAnalysisDrop(dialog.FolderNames);
                } else {
                    var dialog=new OpenFileDialog{Title=L("Dateien zur Analyse hinzufügen","Add files to analyse","Ajouter des fichiers à analyser"),Multiselect=true,CheckFileExists=true,DereferenceLinks=false};
                    if(dialog.ShowDialog(this)==true)AcceptAnalysisDrop(dialog.FileNames);
                }
            } catch(Exception ex){analysisStatus.Text=L("Auswahl nicht möglich. ","Selection unavailable. ","Sélection impossible. ")+ShortText(ex.Message);}
        }
        Mark(Btn(analysisPick,L("Dateien","Files","Fichiers"),()=>Pick(false)),"\uE8A5",16);
        Mark(Btn(analysisPick,L("Ordner","Folders","Dossiers"),()=>Pick(true)),"\uE8B7",16);
        analysisClear=Btn(analysisPick,L("Liste leeren","Clear list","Vider la liste"),()=>{analysisTargets.Clear();AcceptAnalysisDrop([]);});
        analysisSelection=Stack(intro);
        var actions=Add(intro,new WrapPanel());
        analysisStart=Btn(actions,L("Analyse starten","Start analysis","Lancer l’analyse"),async()=>await AnalysisRun(),true);
        Mark(analysisStart,"\uE768",15);
        analysisAbort=Btn(actions,L("Abbrechen","Cancel","Annuler"),()=>{analysisCancel?.Cancel();analysisAbort.IsEnabled=false;});
        analysisAbort.Visibility=Visibility.Collapsed;
        analysisBar=Add(intro,new ProgressBar{Minimum=0,Maximum=100,Height=4,BorderThickness=new Thickness(0),
            Foreground=C(mint),Background=C(hair),Margin=new Thickness(0,7,0,5),Visibility=Visibility.Collapsed});
        analysisStatus=Text(intro,"",14,mint);
        analysisInfo=Text(intro,"",13);
        analysisInfo.TextWrapping=TextWrapping.NoWrap;analysisInfo.TextTrimming=TextTrimming.CharacterEllipsis;
        analysisItems=Stack(page);
        AcceptAnalysisDrop([]);
        Closed+=(_,_)=>analysisCancel?.Cancel();
    }

    void AcceptAnalysisDrop(string[] paths) {
        if(analysisCancel!=null||paths==null)return;
        var seen=new HashSet<string>(analysisTargets,StringComparer.OrdinalIgnoreCase);
        foreach(var path in paths)
            if(!string.IsNullOrWhiteSpace(path)&&seen.Add(path))analysisTargets.Add(path);
        analysisAll=[];
        analysisItems.Children.Clear();
        analysisSelection.Children.Clear();
        analysisClear.IsEnabled=analysisStart.IsEnabled=analysisTargets.Count>0;
        analysisInfo.Visibility=Visibility.Collapsed;
        analysisStatus.Text=analysisTargets.Count==0?L("Noch keine Auswahl","Nothing selected yet","Aucune sélection"):$"{analysisTargets.Count:N0} "+L("Pfade ausgewählt","paths selected","chemins sélectionnés");
        foreach(string path in analysisTargets.Take(5)) {
            var row=Add(analysisSelection,new DockPanel());
            var remove=Btn(row,L("Entfernen","Remove","Retirer"),()=>{analysisTargets.Remove(path);AcceptAnalysisDrop([]);});
            remove.FontSize=12;remove.Padding=new Thickness(9,5,9,5);remove.Margin=new Thickness(8,2,0,2);
            AutomationProperties.SetName(remove,L("Entfernen · ","Remove · ","Retirer · ")+path);
            DockPanel.SetDock(remove,Dock.Right);
            var text=Text(row,path,13,white);
            text.TextWrapping=TextWrapping.NoWrap;text.TextTrimming=TextTrimming.CharacterEllipsis;text.ToolTip=path;
        }
        if(analysisTargets.Count>5)Text(analysisSelection,$"+ {analysisTargets.Count-5:N0} "+L("weitere Pfade","more paths","autres chemins"));
        var about=Surface(analysisItems);
        Text(about,L("Umfang der Prüfung","What is checked","Étendue du contrôle"),18,white);
        Text(about,L("SHA-256, SHA-1 und MD5 in einem Lesedurchgang. Duplikate werden anhand von Größe und SHA-256 gruppiert.","SHA-256, SHA-1 and MD5 in one pass. Duplicates are grouped by size and SHA-256.","SHA-256, SHA-1 et MD5 en une lecture. Les doublons sont regroupés par taille et SHA-256."));
        Text(about,L("EXE und DLL · Version, Herstellerangabe, Signatur und Zertifikat mit lokalem Vertrauensspeicher, ohne Online-Sperrprüfung.","EXE and DLL · Version, company, embedded signature and certificate using local trust, without online revocation checks.","EXE et DLL · Version, fabricant, signature intégrée et certificat selon le magasin local, sans vérification de révocation en ligne."));
        Text(about,L("ZIP und GZIP · CRC-32 und Länge bis 2 GiB entpackt. TAR · Header und Struktur. Keine Extraktion auf die Festplatte, keine Ausführung.","ZIP and GZIP · CRC-32 and size up to 2 GiB uncompressed. TAR · headers and structure. No files extracted to disk or executed.","ZIP et GZIP · CRC-32 et taille jusqu’à 2 Gio décompressés. TAR · en-têtes et structure. Aucun fichier extrait sur disque ou exécuté."));
        Text(about,L("Dateikopf und Endung für bekannte Formate. Stichproben an PNG, JPEG, GIF, BMP, WebP, MP4/MOV, AVI, WAV, PDF und Office-Dateien können Schäden übersehen. Keine vollständige Dekodierung.",
            "Headers and extensions for known formats. Basic PNG, JPEG, GIF, BMP, WebP, MP4/MOV, AVI, WAV, PDF and Office checks may miss damage. No full decoding.",
            "En-têtes et extensions des formats connus. Contrôles sommaires des fichiers PNG, JPEG, GIF, BMP, WebP, MP4/MOV, AVI, WAV, PDF et Office. Des défauts peuvent échapper à ces tests sans décodage complet."));
        Text(about,L("Diese Analyse ist unabhängig vom Guard-Dateivergleich und dessen Ausschlüssen. Sie ersetzt keinen Virenscan.","This analysis is independent of Guard’s file comparison and its exclusions. It does not replace a virus scan.","Cette analyse est indépendante de la comparaison de fichiers de Guard et de ses exclusions. Elle ne remplace pas une analyse antivirus."),13);
    }

    async Task AnalysisRun() {
        if(analysisCancel!=null||analysisTargets.Count==0||testing)return;
        var input=analysisTargets.ToArray();
        using var cts=new CancellationTokenSource();
        analysisCancel=cts;
        analysisStart.IsEnabled=analysisPick.IsEnabled=analysisSelection.IsEnabled=false;
        analysisAbort.IsEnabled=true;
        analysisAbort.Visibility=analysisBar.Visibility=analysisInfo.Visibility=Visibility.Visible;
        analysisBar.IsIndeterminate=true;analysisBar.Value=0;
        analysisStatus.Text=L("Dateiliste wird erstellt …","Building file list …","Préparation de la liste …");analysisInfo.Text="";
        analysisAll=[];
        analysisItems.Children.Clear();
        var report=new Progress<AnalysisPulse>(s=>{
            if(analysisCancel!=cts||cts.IsCancellationRequested)return;
            analysisInfo.Text=s.Path;analysisInfo.ToolTip=s.Path;
            if(s.Total<=0)return;
            analysisBar.IsIndeterminate=false;
            analysisBar.Value=100d*s.Count/s.Total;
            analysisStatus.Text=$"{s.Count:N0} / {s.Total:N0} "+L("Dateien","files","fichiers")+" · "+VtSize(s.Bytes)+" "+L("gelesen","read","lus");
        });
        try {
            var rows=await Task.Run(()=>AnalysisScan(input,cts.Token,((IProgress<AnalysisPulse>)report).Report),cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            analysisAll=rows;
            int read=rows.Count(x=>x.Sha256!="");
            int groups=rows.Where(x=>x.Copies>1).Select(x=>x.Key).Distinct().Count();
            string summary=LI($"{read:N0} Dateien analysiert · {rows.Length-read:N0} ausgelassen · {groups:N0} Duplikatgruppen",
                $"{read:N0} files analysed · {rows.Length-read:N0} skipped · {groups:N0} duplicate groups",
                $"{read:N0} fichiers analysés · {rows.Length-read:N0} ignorés · {groups:N0} groupes de doublons");
            analysisStatus.Text=summary;
            analysisFilter=analysisOffset=0;
            AnalysisDraw();
            RecordScan(L("Dateianalyse","File analysis","Analyse de fichiers"),summary);
        } catch(OperationCanceledException){analysisStatus.Text=L("Analyse abgebrochen.","Analysis cancelled.","Analyse annulée.");}
          catch(Exception e){analysisStatus.Text=L("Analyse unvollständig. ","Analysis incomplete. ","Analyse incomplète. ")+ShortText(e.GetBaseException().Message);}
        finally {
            analysisCancel=null;
            analysisBar.IsIndeterminate=false;
            analysisAbort.Visibility=analysisBar.Visibility=analysisInfo.Visibility=Visibility.Collapsed;
            analysisStart.IsEnabled=analysisPick.IsEnabled=analysisSelection.IsEnabled=true;
        }
    }

    void AnalysisDraw() {
        analysisItems.Children.Clear();
        var box=Surface(analysisItems);
        var filters=Add(box,new WrapPanel());
        int count=analysisAll.Count(x=>x.Copies>1);
        string[] names={L("Alle","All","Tous"),L("Duplikate","Duplicates","Doublons")+$" ({count})",L("Hinweise","Notes","Remarques")+$" ({analysisAll.Count(x=>x.Attention)})",L("Archive","Archives","Archives"),L("Signaturen","Signatures","Signatures")};
        for(int i=0;i<names.Length;i++) {
            int value=i;
            var filter=Btn(filters,names[i],()=>{analysisFilter=value;analysisOffset=0;AnalysisDraw();},analysisFilter==value);
            filter.FontSize=13;filter.Padding=new Thickness(10,8,10,8);
        }
        var rows=analysisAll.Where(r=>analysisFilter switch {
            1=>r.Copies>1,2=>r.Attention,3=>r.Archive!="",4=>r.Signature!="",_=>true
        }).ToArray();
        if(rows.Length==0){Text(box,L("Keine passenden Einträge.","No matching entries.","Aucun résultat correspondant."));return;}
        var bar=Add(box,new DockPanel());
        var arrows=Stack(bar,true);DockPanel.SetDock(arrows,Dock.Right);
        Btn(arrows,L("Zurück","Back","Retour"),()=>{analysisOffset-=AnalysisPageSize;AnalysisDraw();}).IsEnabled=analysisOffset>0;
        Btn(arrows,L("Weiter","Next","Suivant"),()=>{analysisOffset+=AnalysisPageSize;AnalysisDraw();}).IsEnabled=analysisOffset+AnalysisPageSize<rows.Length;
        var label=Text(bar,$"{analysisOffset+1:N0}–{Math.Min(rows.Length,analysisOffset+AnalysisPageSize):N0} / {rows.Length:N0}");
        label.VerticalAlignment=VerticalAlignment.Center;
        foreach(var row in rows.Skip(analysisOffset).Take(AnalysisPageSize)) {
            Add(box,new Border{Height=1,Margin=new Thickness(0,8,0,8),Background=C(hair)});
            var head=Add(box,new DockPanel());
            var detail=Stack(box);
            detail.Visibility=Visibility.Collapsed;
            var toggle=Btn(head,L("Details","Details","Détails"),()=>{detail.Visibility=detail.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;});
            toggle.Margin=new Thickness(10,0,0,0);toggle.Padding=new Thickness(10,7,10,7);toggle.FontSize=13;
            DockPanel.SetDock(toggle,Dock.Right);
            var left=Stack(head);
            Text(left,ShortText(Path.GetFileName(row.Path)),16,white);
            if(row.Problem!="")Text(left,ShortText(row.Problem),13,amber);
            else {
                string dup=row.Copies>1?$" · {row.Copies:N0} "+L("identische Dateien","identical files","fichiers identiques")+$" · {row.Sha256[..10]}…":"";
                Text(left,VtSize(row.Size)+dup,13,row.Copies>1?mint:dim);
                if(row.Format!="")Text(left,row.Format,13,row.Attention?amber:dim);
                if(row.Signature!="")Text(left,row.Signature,13,row.Attention?amber:dim);
                if(row.Archive!="")Text(left,row.Archive,13,row.Attention?amber:dim);
            }
            Text(detail,row.Path,13,white);
            if(row.Metadata!="")Text(detail,row.Metadata,13);
            if(row.Certificate!="")Text(detail,row.Certificate,13);
            if(row.Problem!="")continue;
            foreach(var pair in new[]{("SHA-256",row.Sha256),("SHA-1",row.Sha1),("MD5",row.Md5)}) {
                var value=Add(detail,new DockPanel());
                var copy=Btn(value,L("Kopieren","Copy","Copier"),()=>{
                    try{Clipboard.SetText(pair.Item2);Notify(pair.Item1+L(" kopiert."," copied."," copié."));}
                    catch{Notify(L("Zwischenablage nicht verfügbar.","Clipboard unavailable.","Presse-papiers indisponible."),true);}
                });
                copy.FontSize=12;copy.Padding=new Thickness(9,5,9,5);copy.Margin=new Thickness(8,2,0,2);
                AutomationProperties.SetName(copy,pair.Item1+L(" kopieren"," copy"," copier"));
                DockPanel.SetDock(copy,Dock.Right);
                Text(value,pair.Item1+"  "+pair.Item2,12).FontFamily=new System.Windows.Media.FontFamily("Consolas");
            }
        }
    }
}
