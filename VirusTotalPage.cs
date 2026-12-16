using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using Microsoft.Win32;

partial class Guard {
    Button vtControl, vtRemove, vtPick, vtGo, vtCancel;
    PasswordBox vtPassword;
    Border vtKeyCard;
    TextBlock vtFile, vtFileInfo, vtNote, vtKeyLabel;
    StackPanel vtResults;
    ProgressBar vtProgress;
    CancellationTokenSource vtStop;
    string vtPath;
    bool vtHasKey;

    static string VtSize(long n){
        string[] units={"B","KiB","MiB","GiB","TiB","PiB","EiB"};
        double amount=n;
        int i=0;
        while(i<units.Length-1 && amount>=1024){amount/=1024;i++;}
        return $"{amount:0.##} {units[i]}";
    }
    void VtMessage(string message,bool warning=false){
        if(explainVtNote!=null)explainVtNote.Visibility=warning&&!string.IsNullOrWhiteSpace(message)?Visibility.Visible:Visibility.Collapsed;
        vtNote.Text=message;
        vtNote.Foreground=C(warning?"#FFC389":mint);
        vtNote.Visibility=message==""?Visibility.Collapsed:Visibility.Visible;
    }
    static void OpenVt(string suffix){
        try {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "https://www.virustotal.com/gui/"+suffix){UseShellExecute=true});
        } catch {MessageBox.Show(L("VirusTotal konnte im Browser nicht geöffnet werden.","Could not open VirusTotal in the browser.","Impossible d’ouvrir VirusTotal dans le navigateur."),"Guard");}
    }
    void UpdateKeyState(bool edit) {
        vtPassword.Clear();
        vtHasKey=!testing && VirusTotalKey.Exists;
        vtControl.Content=vtHasKey?L("API-Schlüssel gespeichert","API key saved","Clé API enregistrée"):L("API-Schlüssel","API key","Clé API");
        AutomationProperties.SetName(vtControl,vtHasKey?L("Gespeicherten API-Schlüssel verwalten","Manage saved API key","Gérer la clé API enregistrée"):L("API-Schlüssel einrichten","Set up API key","Configurer la clé API"));
        vtControl.ToolTip=vtHasKey?L("Gespeicherten Schlüssel ändern oder entfernen","Change or remove saved key","Modifier ou supprimer la clé enregistrée"):L("Persönlichen VirusTotal-Schlüssel einrichten","Set up your VirusTotal key","Configurer votre clé VirusTotal");
        vtControl.Foreground=C(vtHasKey?mint:white);
        Mark(vtControl,"\uE8D7",15);
        vtRemove.Visibility=vtHasKey?Visibility.Visible:Visibility.Collapsed;
        vtKeyLabel.Text=vtHasKey?L("API-Schlüssel ersetzen","Replace API key","Remplacer la clé API"):L("API-Schlüssel einrichten","Set up API key","Configurer la clé API");
        vtKeyCard.Visibility=edit||!vtHasKey ? Visibility.Visible:Visibility.Collapsed;
        vtGo.IsEnabled=vtStop==null && vtPath!=null && vtHasKey;
    }
    void ToggleKey(){
        UpdateKeyState(!vtKeyCard.IsVisible);
        viewer.ScrollToTop();
        if(vtKeyCard.Visibility==Visibility.Visible)vtPassword.Focus();
    }
    void StoreKey(bool remove){
        if(vtStop!=null||testing)return;
        try{
            if(remove){
                if(MessageBox.Show(this,L("Gespeicherten Schlüssel aus Guard entfernen?","Remove the saved key from Guard?","Supprimer la clé enregistrée dans Guard ?"),"VirusTotal",MessageBoxButton.YesNo,
                    MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                VirusTotalKey.Delete();
                vtResults.Children.Clear();
            }else{
                var entered=vtPassword.Password.Trim();
                VirusTotalKey.Save(entered);
                if(!string.Equals(VirusTotalKey.Load(),entered,StringComparison.Ordinal))
                    throw new InvalidOperationException(L("Der Schlüssel konnte nicht erneut geladen werden. Bitte nochmals speichern.","Could not reload the key. Save it again.","Impossible de recharger la clé. Enregistrez-la de nouveau."));
            }
            UpdateKeyState(false);
            VtMessage(remove?L("Schlüssel entfernt.","Key removed.","Clé supprimée."):L("Schlüssel dauerhaft gespeichert. VirusTotal prüft ihn bei der nächsten Abfrage.","Key saved for future sessions. VirusTotal will check it on the next lookup.","Clé enregistrée pour les prochaines sessions. VirusTotal la vérifiera lors de la prochaine recherche."));
        }catch(InvalidOperationException e){VtMessage(e.Message,true);}
        finally{vtPassword.Clear();}
    }
    void VirusTotalPage() {
        var page=pages[5];
        var key=Surface(page);
        vtKeyCard=(Border)key.Parent;
        var keyBar=Add(key,new DockPanel());
        var get=Btn(keyBar,L("Schlüssel bei VirusTotal ↗","Get key at VirusTotal ↗","Obtenir une clé VirusTotal ↗"),()=>OpenVt("my-apikey"));
        get.Padding=new Thickness(10,7,10,7);get.FontSize=13;get.Margin=new Thickness(0);
        DockPanel.SetDock(get,Dock.Right);
        vtKeyLabel=Text(keyBar,"",19,white);
        Text(key,L("Guard speichert den Schlüssel verschlüsselt für dein Windows-Konto und lädt ihn nach jedem Neustart automatisch.","Guard encrypts the key for your Windows account and loads it automatically at startup.","Guard chiffre la clé pour votre compte Windows et la charge automatiquement au démarrage."));
        var row=Add(key,new DockPanel{Margin=new Thickness(0,9,0,4)});
        vtRemove=Btn(row,L("Entfernen","Remove","Supprimer"),()=>StoreKey(true));
        vtRemove.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(vtRemove,Dock.Right);
        var save=Btn(row,L("Speichern","Save","Enregistrer"),()=>StoreKey(false),true);
        save.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(save,Dock.Right);
        var entry=Add(row,new Border{Background=C(ink),BorderBrush=C("#485D77"),
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(12,0,10,0)});
        var holder=new DockPanel();entry.Child=holder;
        var symbol=Add(holder,Glyph("\uE8D7",16));symbol.Foreground=C(dim);symbol.Margin=new Thickness(0,0,10,0);
        var input=Add(holder,new Grid());
        var hint=Text(input,L("API-Schlüssel einfügen","Paste API key","Coller la clé API"),14);hint.IsHitTestVisible=false;hint.VerticalAlignment=VerticalAlignment.Center;
        vtPassword=Add(input,new PasswordBox{Background=Brushes.Transparent,Foreground=C(white),CaretBrush=C(white),
            BorderThickness=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center,ContextMenu=null});
        AutomationProperties.SetName(vtPassword,L("VirusTotal-API-Schlüssel","VirusTotal API key","Clé API VirusTotal"));
        vtPassword.PasswordChanged+=(_,_)=>{using var value=vtPassword.SecurePassword;hint.Visibility=value.Length>0?Visibility.Collapsed:Visibility.Visible;};
        vtPassword.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;StoreKey(false);}};
        var noteLine=Add(page,new DockPanel());
        explainVtNote=ExplainButton(noteLine,()=>OpenAdvice(Interpret("VirusTotal "+vtNote.Text)));
        DockPanel.SetDock(explainVtNote,Dock.Right);explainVtNote.Visibility=Visibility.Collapsed;
        vtNote=Text(noteLine,"",14,mint);vtNote.Margin=new Thickness(2,7,2,9);
        VtMessage("");
        var target=Surface(page);
        var pickLine=Add(target,new DockPanel());
        vtPick=Btn(pickLine,L("Datei wählen","Choose file","Choisir un fichier"),PickVtFile);
        vtPick.VerticalAlignment=VerticalAlignment.Center;vtPick.Margin=new Thickness(12,0,0,0);
        Mark(vtPick,"\uE8B7",16);
        DockPanel.SetDock(vtPick,Dock.Right);
        var badge=Chip(pickLine,"\uE774",3,46);
        badge.Margin=new Thickness(0,0,14,0);
        var file=Stack(pickLine);
        vtFile=Text(file,L("Datei prüfen","Check file","Vérifier le fichier"),19,white);
        vtFile.TextWrapping=TextWrapping.NoWrap;vtFile.TextTrimming=TextTrimming.CharacterEllipsis;
        vtFileInfo=Text(file,L("Alle Dateitypen · Hash-Abfrage ohne Größenlimit","All file types · Hash lookup with no size limit","Tous les formats · Recherche par empreinte sans limite de taille"),13);
        Text(target,L("„Bericht abrufen“ sendet nur den SHA-256-Wert und deinen API-Schlüssel. Ein Datei-Upload erfordert eine separate Bestätigung.","“Get report” sends only the SHA-256 value and your API key. Uploading a file requires separate confirmation.","« Obtenir le rapport » envoie uniquement l’empreinte SHA-256 et votre clé API. L’envoi du fichier nécessite une confirmation distincte."),13)
            .Margin=new Thickness(0,10,0,8);
        var buttons=Stack(target,true);
        vtGo=Btn(buttons,L("Bericht abrufen","Get report","Obtenir le rapport"),async()=>await QueryVt(),true);
        Mark(vtGo,"\uE721",16);
        vtCancel=Btn(buttons,L("Abbrechen","Cancel","Annuler"),()=>vtStop?.Cancel());vtCancel.Visibility=Visibility.Collapsed;
        vtRecentButton=Btn(buttons,L("Verlauf","History","Historique"),()=>VtHistoryToggle(vtRecent.Visibility!=Visibility.Visible));
        Mark(vtRecentButton,"\uE81C",16);
        vtProgress=Add(target,new ProgressBar{Maximum=100,Height=4,BorderThickness=new Thickness(0),
            Foreground=C(mint),Background=C(hair),Margin=new Thickness(0,8,0,1),Visibility=Visibility.Collapsed});
        vtRecent=Stack(page);vtRecent.Visibility=Visibility.Collapsed;
        vtResults=Stack(page);
        UpdateKeyState(false);
        var guide=Surface(vtResults);
        Text(guide,L("Was wurde erkannt?","What was detected?","Quelles sont les détections ?"),18,white);
        Text(guide,L("Falls VirusTotal die Datei kennt, siehst du hier den Analysezeitpunkt, die Bewertung jedes Scanners und die gemeldeten Bedrohungsnamen. Fehlt ein Bericht, kannst du die Datei mit Defender prüfen oder einen Upload separat bestätigen.","If VirusTotal knows the file, you’ll see the analysis time, each engine’s verdict and the reported threat names. If no report exists, scan with Defender or confirm a separate upload.","Si VirusTotal connaît ce fichier, vous verrez la date de l’analyse, le verdict de chaque moteur et les noms des menaces signalées. Sans rapport, lancez une analyse Defender ou confirmez séparément l’envoi."));
    }
    void PickVtFile(){
        if(vtStop!=null)return;
        var picker=new OpenFileDialog{Title=L("Datei für den VirusTotal-Bericht wählen","Choose a file for the VirusTotal report","Choisir un fichier pour le rapport VirusTotal"),Filter=L("Alle Dateien|*.*","All files|*.*","Tous les fichiers|*.*"),CheckFileExists=true,DereferenceLinks=false};
        try{
            if(picker.ShowDialog(this)!=true)return;
            var file=new FileInfo(picker.FileName);
            long length=file.Length;
            VtHistoryToggle(false);
            vtPath=file.FullName;vtFileInfo.ToolTip=null;submissionId=null;submittedHash=null;
            vtFile.Text=file.Name;vtFile.ToolTip=file.FullName;
            vtFileInfo.Text=VtSize(length)+L("  ·  Bereit zur Abfrage","  ·  Ready for lookup","  ·  Recherche prête");
            vtGo.IsEnabled=vtHasKey;
            vtResults.Children.Clear();
            VtMessage(vtHasKey?"":L("Speichere zuerst deinen API-Schlüssel.","Save your API key first.","Enregistrez d’abord votre clé API."));
        }catch(Exception){VtMessage(L("Datei konnte nicht ausgewählt werden. Prüfe den Zugriff.","Could not select file. Check access permissions.","Sélection impossible. Vérifiez les droits d’accès."),true);}
    }

    async Task QueryVt(){
        if(vtStop!=null||vtPath==null||testing)return;
        string key;
        try{
            key=VirusTotalKey.Load();
            if(key.Length==0){UpdateKeyState(true);VtMessage(L("Bitte einen API-Schlüssel einrichten.","Set up an API key first.","Configurez une clé API."),true);return;}
        }catch(InvalidOperationException e){UpdateKeyState(true);VtMessage(e.Message,true);return;}
        using(var pending=vtPassword.SecurePassword)
        if(pending.Length>0){
            VtMessage(L("Speichere zuerst den neuen Schlüssel oder schließe die Eingabe.","Save the new key first or close the input panel.","Enregistrez d’abord la nouvelle clé ou fermez le panneau de saisie."),true);return;
        }
        VtMessage("");
        VtHistoryToggle(false);
        vtKeyCard.Visibility=Visibility.Collapsed;
        vtControl.IsEnabled=vtGo.IsEnabled=vtPick.IsEnabled=false;
        vtCancel.Visibility=vtProgress.Visibility=Visibility.Visible;
        vtProgress.Value=0;vtFileInfo.ToolTip=null;
        vtResults.Children.Clear();
        using var source=new CancellationTokenSource();
        vtStop=source;
        var token=source.Token;
        bool hashing=true;
        try {
            vtFileInfo.Text=L("SHA-256 wird berechnet …","Calculating SHA-256 …","Calcul de l’empreinte SHA-256 …");
            var progress=new Progress<(long Done,long Total)>(p=>{
                if(vtStop!=source||!hashing||token.IsCancellationRequested)return;
                double ratio=p.Total==0?1:(double)p.Done/p.Total;
                vtProgress.Value=100*ratio;
                vtFileInfo.Text=LI($"{ratio:P0}  ·  {VtSize(p.Done)} von {VtSize(p.Total)} gelesen",$"{ratio:P0}  ·  {VtSize(p.Done)} of {VtSize(p.Total)} read",$"{ratio:P0}  ·  {VtSize(p.Done)} sur {VtSize(p.Total)} lus");
            });
            string hash=await VirusTotalHash.ComputeAsync(vtPath,progress,token);
            token.ThrowIfCancellationRequested();
            hashing=false;
            vtFileInfo.Text=L("Bericht wird bei VirusTotal abgerufen …","Retrieving report from VirusTotal …","Récupération du rapport VirusTotal …");
            vtProgress.IsIndeterminate=true;
            var result=await VirusTotalClient.FetchAsync(hash,key,token);
            token.ThrowIfCancellationRequested();
            vtFileInfo.Text="SHA-256  ·  "+hash[..12]+"…"+hash[^12..];
            vtFileInfo.ToolTip=hash;
            if(result==null) {
                ShowUnknown(hash,new FileInfo(vtPath).Length);
            } else {
                submissionId=null;submittedHash=null;
                DrawReport(result);
                VtHistoryRemember(result,"Hash-Abfrage");
            }
        } catch(OperationCanceledException){
            vtFileInfo.Text=L("Abfrage abgebrochen","Lookup cancelled","Recherche annulée");
        } catch(InvalidOperationException e){
            vtFileInfo.Text=L("Abfrage fehlgeschlagen","Lookup failed","Échec de la recherche");VtMessage(e.Message,true);
        } catch(Exception){
            vtFileInfo.Text=L("Abfrage fehlgeschlagen","Lookup failed","Échec de la recherche");
            VtMessage(hashing?L("Die Datei konnte nicht vollständig gelesen werden. Bitte Dateizugriff prüfen.","Could not read the entire file. Check file permissions.","Impossible de lire le fichier en entier. Vérifiez les droits d’accès."):L("Bericht konnte nicht verarbeitet werden.","Could not process report.","Impossible de traiter le rapport."),true);
        } finally{
            vtStop=null;
            vtProgress.IsIndeterminate=false;
            vtProgress.Visibility=vtCancel.Visibility=Visibility.Collapsed;
            vtControl.IsEnabled=vtPick.IsEnabled=vtGo.IsEnabled=true;
        }
    }
}
