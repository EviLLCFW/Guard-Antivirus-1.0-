using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Guard {
    // IDs stay in this window only, to let the user resume without re-uploading.
    string submittedHash,submissionId;
    void ShowUnknown(string hash,long size){
        vtResults.Children.Clear();
        bool resume=submittedHash==hash && !string.IsNullOrEmpty(submissionId);
        bool eligible=size>0 && size<=VtSubmission.MaxBytes;
        var card=Surface(vtResults);
        var header=Add(card,new DockPanel());
        Chip(header,"\uE9CE",3,40).Margin=new Thickness(0,0,13,0);
        VtExplainButton(header,()=>submittedHash==hash&&!string.IsNullOrEmpty(submissionId)?VtPendingAdvice():ExplainVt(null));
        Text(header,resume?L("Analyse angefordert","Analysis requested","Analyse demandée"):L("Kein Bericht für diese Datei","No report for this file","Aucun rapport pour ce fichier"),20,amber);
        Text(card,resume?L("VirusTotal hat die Datei erhalten. Du kannst den Analysestatus ohne neuen Upload abrufen.","VirusTotal received the file. Check analysis status without uploading again.","VirusTotal a reçu le fichier. Consultez l’état de l’analyse sans renvoyer le fichier."):
            L("VirusTotal hat für diesen Hash keinen Bericht geliefert. Die Abfrage hat keine Datei übertragen. Ob die Datei sicher ist, bleibt offen.","VirusTotal returned no report for this hash. The file was not uploaded. Its safety remains unknown.","VirusTotal n’a fourni aucun rapport pour cette empreinte. Aucun fichier n’a été envoyé. Sa sécurité reste incertaine."));
        Text(card,hash,12,dim).FontFamily=new System.Windows.Media.FontFamily("Consolas");
        var local=Add(card,new DockPanel{Margin=new Thickness(0,12,0,0)});
        var check=Btn(local,L("Mit Defender prüfen","Scan with Defender","Analyser avec Defender"),()=>{});
        Mark(check,"\uEA18",16);
        check.Margin=new Thickness(0,0,14,0);
        DockPanel.SetDock(check,Dock.Left);
        Text(local,L("Windows prüft die gewählte Datei nach deinen Defender-Einstellungen.","Windows scans the selected file using your Defender settings.","Windows analyse le fichier sélectionné selon vos paramètres Defender."),13).VerticalAlignment=VerticalAlignment.Center;
        var verdict=Text(card,"",14,mint);
        verdict.Visibility=Visibility.Collapsed;
        var cloud=Surface(vtResults);
        Text(cloud,L("VirusTotal-Analyse","VirusTotal analysis","Analyse VirusTotal"),18,white);
        var hint=Text(cloud,resume?L("Du kannst die Abfrage fortsetzen, solange dieses Fenster geöffnet bleibt.","You can resume the lookup while this window is open.","Vous pouvez reprendre la recherche tant que cette fenêtre reste ouverte."):
            !eligible ? size==0?L("Für eine leere Datei ist kein Upload verfügbar.","Empty files cannot be uploaded.","Impossible d’envoyer un fichier vide."):
            LI($"Die Datei ist {VtSize(size)} groß. VirusTotal akzeptiert Uploads bis 650 MB. Die Hash-Abfrage und die Defender-Prüfung bleiben verfügbar.",$"This file is {VtSize(size)}. VirusTotal accepts uploads up to 650 MB. You can still look up the hash or scan with Defender.",$"Ce fichier fait {VtSize(size)}. VirusTotal accepte les envois jusqu’à 650 Mo. La recherche par empreinte et l’analyse Defender restent disponibles."):
            L("Ein Upload übermittelt die komplette Datei. VirusTotal kann sie mit Dritten teilen. Lade keine vertraulichen Dateien hoch.","Uploading sends the entire file. VirusTotal may share it with third parties. Do not upload confidential files.","L’envoi transmet le fichier complet. VirusTotal peut le partager avec des tiers. N’envoyez aucun fichier confidentiel."));
        Button upload=null;
        if(eligible||resume){
            upload=Btn(Stack(cloud,true),resume?L("Status abrufen","Check status","Voir l’état"):L("Datei hochladen …","Upload file …","Envoyer le fichier …"),async()=>{
                if(vtStop!=null||testing)return;
                using(var pending=vtPassword.SecurePassword)
                    if(pending.Length>0){VtMessage(L("Bitte speichere zuerst deinen Schlüssel.","Save your key first.","Enregistrez d’abord votre clé."),true);return;}
                if(submittedHash!=hash || submissionId==null){
                    var prompt=L("Diese vollständige Datei an VirusTotal senden?\n\n","Send this entire file to VirusTotal?\n\n","Envoyer ce fichier complet à VirusTotal ?\n\n")+vtPath+"\n"+VtSize(size)+
                        "\nSHA-256  "+hash+L("\n\nDer Bericht ist öffentlich. VirusTotal kann die Datei an Dritte weitergeben. Sende nur Dateien, die du teilen darfst. Ein Abbruch holt übertragene Daten nicht zurück.","\n\nThe report is public. VirusTotal may share the file with third parties. Only send files you have permission to share. Cancelling cannot recall data already sent.","\n\nLe rapport est public. VirusTotal peut partager le fichier avec des tiers. Envoyez uniquement les fichiers que vous avez le droit de partager. L’annulation ne récupère pas les données déjà transmises.");
                    if(MessageBox.Show(this,prompt,L("Guard · Öffentlicher Upload","Guard · Public upload","Guard · Envoi public"),MessageBoxButton.YesNo,
                        MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                }
                check.IsEnabled=upload.IsEnabled=false;
                try{await AnalyseUnknown(hash,size,upload,hint);}
                finally{check.IsEnabled=upload.IsEnabled=true;}
            },true);
            Mark(upload,resume?"\uE72C":"\uE898",16);
        }
        check.Click+=async(_,_)=>{
            if(testing||vtStop!=null)return;
            if(busy){VtMessage(L("Defender ist beschäftigt. Bitte gleich erneut versuchen.","Defender is busy. Try again shortly.","Defender est occupé. Réessayez dans un instant."),true);return;}
            if(MessageBox.Show(this,L("Datei mit Microsoft Defender prüfen?\n\n","Scan this file with Microsoft Defender?\n\n","Analyser ce fichier avec Microsoft Defender ?\n\n")+vtPath+
                L("\n\nDefender kann Funde entsprechend deinen Einstellungen in Quarantäne verschieben.","\n\nDefender may quarantine detections according to your settings.","\n\nDefender peut mettre les éléments détectés en quarantaine selon vos paramètres."),
                L("Guard · Dateiprüfung","Guard · File scan","Guard · Analyse de fichier"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes||busy)return;
            check.IsEnabled=vtPick.IsEnabled=vtGo.IsEnabled=vtControl.IsEnabled=false;
            if(upload!=null)upload.IsEnabled=false;
            vtKeyCard.Visibility=Visibility.Collapsed;
            VtMessage("");
            verdict.Visibility=Visibility.Visible;verdict.Foreground=C(dim);
            verdict.Text=L("Defender prüft die ausgewählte Datei …","Defender is scanning the selected file …","Defender analyse le fichier sélectionné …");
            Busy(true);
            try{
                var results=await CheckLocalFileAsync(vtPath);
                verdict.Foreground=C(results.Length>0?alert:mint);
                verdict.Text=results.Length==0?L("Defender hat für diesen Pfad keinen neuen Fund gemeldet. Das ist keine Sicherheitsgarantie.","Defender reported no new detection for this path. This does not guarantee safety.","Defender n’a signalé aucune nouvelle détection à cet emplacement. La sécurité n’est pas garantie."):
                    L("Defender meldet  ·  ","Defender reports  ·  ","Defender signale  ·  ")+string.Join(", ",results.Select(name=>ShortText(name)));
            }catch(InvalidOperationException e){
                verdict.Foreground=C(amber);verdict.Text=e.Message;
            }catch(Exception){
                verdict.Foreground=C(amber);verdict.Text=L("Defender konnte die Datei nicht prüfen. Öffne den Schutzverlauf.","Defender could not scan the file. Open protection history.","Defender n’a pas pu analyser le fichier. Ouvrez l’historique de protection.");
            }finally{
                Busy(false);check.IsEnabled=vtPick.IsEnabled=vtGo.IsEnabled=vtControl.IsEnabled=true;
                if(upload!=null)upload.IsEnabled=true;
            }
            await Work("Statusabfrage",quiet:true);
        };
    }

    // Only the opened and re-verified stream is sent. Never re-open a path after verification.
    static async Task VerifySelection(FileStream file,long expectedSize,string hash,CancellationToken token){
        if(file.Length!=expectedSize||file.Length<=0||file.Length>VtSubmission.MaxBytes)
            throw new InvalidOperationException(L("Dateigröße geändert oder Upload-Limit überschritten. Bitte den Bericht neu abrufen.","File size changed or upload limit exceeded. Retrieve the report again.","Taille modifiée ou limite d’envoi dépassée. Récupérez à nouveau le rapport."));
        var actual=Convert.ToHexStringLower(await SHA256.HashDataAsync(file,token).ConfigureAwait(false));
        if(!string.Equals(actual,hash,StringComparison.Ordinal))
            throw new InvalidOperationException(L("Die Datei hat sich geändert. Kein Upload. Bitte den Bericht neu abrufen.","File changed. Upload stopped. Retrieve the report again.","Fichier modifié. Envoi interrompu. Récupérez à nouveau le rapport."));
        file.Position=0;
    }
    static void VerifyUploadGuard(string path){
        using var f=File.OpenRead(path);
        string h=Convert.ToHexStringLower(SHA256.HashData(f));
        f.Position=0;
        VerifySelection(f,f.Length,h,default).GetAwaiter().GetResult();
        if(f.Position!=0)throw new Exception("Testfehler: Position");
        try{VerifySelection(f,f.Length,new string('0',64),default).GetAwaiter().GetResult();throw new Exception("Testfehler: Hashabweichung");}
        catch(InvalidOperationException){}
    }
    async Task AnalyseUnknown(string hash,long size,Button button,TextBlock hint){
        using var cts=new CancellationTokenSource();
        var token=cts.Token;
        vtStop=cts;
        vtKeyCard.Visibility=Visibility.Collapsed;
        vtControl.IsEnabled=vtGo.IsEnabled=vtPick.IsEnabled=false;
        vtProgress.IsIndeterminate=true;
        vtProgress.Visibility=vtCancel.Visibility=Visibility.Visible;
        VtMessage("");
        bool sending=false, uploadAttempt=false;
        try{
            string key=VirusTotalKey.Load();
            if(key.Length==0)throw new InvalidOperationException(L("Bitte zuerst den API-Schlüssel speichern.","Save the API key first.","Enregistrez d’abord la clé API."));
            if(submittedHash!=hash || submissionId==null){
                vtFileInfo.Text=L("Datei wird vor dem Upload erneut geprüft …","Rechecking file before upload …","Nouvelle vérification du fichier avant envoi …");
                await using var file=new FileStream(vtPath,FileMode.Open,FileAccess.Read,FileShare.Read,
                    65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
                await VerifySelection(file,size,hash,token);
                token.ThrowIfCancellationRequested();
                sending=true;
                vtFileInfo.Text=L("Upload wird vorbereitet …","Preparing upload …","Préparation de l’envoi …");
                var progress=new Progress<long>(done=>{
                    if(!sending||vtStop!=cts||token.IsCancellationRequested)return;
                    vtProgress.IsIndeterminate=false;
                    vtProgress.Value=100d*done/size;
                    vtFileInfo.Text=LI($"Upload  ·  {VtSize(done)} von {VtSize(size)}",$"Upload  ·  {VtSize(done)} of {VtSize(size)}",$"Envoi  ·  {VtSize(done)} sur {VtSize(size)}");
                });
                uploadAttempt=true;
                submissionId=await VtSubmission.UploadAsync(file,key,progress,token);
                submittedHash=hash;
                sending=false;
                vtProgress.IsIndeterminate=true;
                button.Content=L("Status abrufen","Check status","Voir l’état");
                hint.Text=L("Datei übertragen. Ein Abbruch beendet nur die Statusabfrage.","File sent. Cancelling only stops status checks.","Fichier envoyé. L’annulation arrête uniquement le suivi.");
                vtFileInfo.Text=L("Übertragen  ·  Analyse wird vorbereitet","Uploaded  ·  Preparing analysis","Envoyé  ·  Préparation de l’analyse");
                await Task.Delay(TimeSpan.FromSeconds(20),token);
            }
            for(int i=0;i<15;i++){
                token.ThrowIfCancellationRequested();
                vtFileInfo.Text=L("Analysestatus wird abgerufen …","Checking analysis status …","Consultation de l’état de l’analyse …");
                var (state,result)=await VtSubmission.CheckAsync(submissionId,hash,key,token);
                token.ThrowIfCancellationRequested();
                if(result!=null&&state=="completed"){
                    vtFileInfo.Text=L("Analyse abgeschlossen  ·  ","Analysis complete  ·  ","Analyse terminée  ·  ")+VtSize(size);
                    vtFileInfo.ToolTip=hash;
                    DrawReport(result);
                    VtHistoryRemember(result,"Dateianalyse");
                    submittedHash=submissionId=null;
                    return;
                }
                vtFileInfo.Text=state=="queued"?L("In der VirusTotal-Warteschlange","Queued at VirusTotal","En attente chez VirusTotal"):L("VirusTotal analysiert die Datei …","VirusTotal is analysing the file …","VirusTotal analyse le fichier …");
                if(i<14)await Task.Delay(TimeSpan.FromSeconds(20),token);
            }
            VtMessage(L("Die Analyse dauert noch an. Mit „Status abrufen“ kannst du später weiterprüfen.","Analysis is still running. Select “Check status” to resume later.","L’analyse continue. Sélectionnez « Voir l’état » pour reprendre plus tard."));
        }catch(OperationCanceledException){
            vtFileInfo.Text=submittedHash==hash?L("Warten beendet  ·  Upload abgeschlossen","Stopped waiting  ·  Upload complete","Attente arrêtée  ·  Envoi terminé"):L("Abgebrochen","Cancelled","Annulé");
            if(uploadAttempt&&submittedHash!=hash)VtMessage(L("Ein Teil der Datei kann bereits übertragen worden sein.","Part of the file may already have been sent.","Une partie du fichier a peut-être déjà été envoyée."),true);
        }catch(InvalidOperationException e){
            vtFileInfo.Text=submittedHash==hash?L("Status derzeit nicht verfügbar","Status currently unavailable","État actuellement indisponible"):L("Vorgang angehalten","Operation paused","Opération suspendue");
            VtMessage(e.Message,true);
        }catch(Exception){
            vtFileInfo.Text=L("Vorgang nicht abgeschlossen","Operation incomplete","Opération inachevée");
            VtMessage(L("Dateizugriff oder Verbindung fehlgeschlagen. Prüfe den Bericht vor einem erneuten Upload.","File access or connection failed. Check the report before uploading again.","Échec de l’accès au fichier ou de la connexion. Consultez le rapport avant tout nouvel envoi."),true);
        }finally{
            sending=false;vtStop=null;
            vtProgress.IsIndeterminate=false;
            vtProgress.Visibility=vtCancel.Visibility=Visibility.Collapsed;
            vtControl.IsEnabled=vtPick.IsEnabled=vtGo.IsEnabled=true;
        }
    }
}
