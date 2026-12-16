using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

partial class Guard {
    StackPanel vaultPanel;
    VaultStore vault;
    long vaultActivity,vaultClipUntil;
    uint vaultClipSequence;
    int vaultGeneration;
    CancellationTokenSource vaultJob;
    string VaultFolder=>Path.Combine(dataFolder,"Vault");

    [DllImport("user32.dll",EntryPoint="GetClipboardSequenceNumber")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint VaultClipboardNumber();

    void VaultPage(StackPanel page) {
        vaultPanel=page;
        VaultLocked();
        if(testing)return;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=(_,_)=>{
            long now=Environment.TickCount64;
            if(vaultClipSequence!=0&&now>=vaultClipUntil)VaultClearClipboard();
            if(vault!=null&&now-vaultActivity>=300000)VaultLock();
        };
        timer.Start();
        page.PreviewKeyDown+=(_,e)=>{
            vaultActivity=Environment.TickCount64;
            if(e.Key==Key.Escape){e.Handled=true;VaultLock();}
        };
        page.PreviewMouseDown+=(_,_)=>vaultActivity=Environment.TickCount64;
        page.PreviewMouseWheel+=(_,_)=>vaultActivity=Environment.TickCount64;
        page.IsVisibleChanged+=(_,_)=>{if(!page.IsVisible)VaultLock();};
        StateChanged+=(_,_)=>{if(WindowState==WindowState.Minimized)VaultLock();};
        Closed+=(_,_)=>{timer.Stop();VaultLock();};
    }

    void VaultClearClipboard() {
        if(vaultClipSequence==0)return;
        try {
            if(VaultClipboardNumber()==vaultClipSequence)Clipboard.Clear();
            vaultClipSequence=0;
        } catch { }
    }
    void VaultCopy(string value) {
        if(vault==null||testing)return;
        try {
            var item=new DataObject();
            item.SetText(value,TextDataFormat.UnicodeText);
            item.SetData("ExcludeClipboardContentFromMonitorProcessing",new MemoryStream(new byte[4]));
            Clipboard.SetDataObject(item,true);
            vaultClipSequence=VaultClipboardNumber();
            vaultClipUntil=Environment.TickCount64+20000;
            Notify(L("Kopiert · Zwischenablage wird nach 20 Sekunden geleert.","Copied · Clipboard clears in 20 seconds.","Copié · Presse-papiers effacé dans 20 secondes."));
        } catch {Notify(L("Kopieren fehlgeschlagen.","Copy failed.","Échec de la copie."),true);}
    }

    void VaultLock() {
        vaultGeneration++;
        VaultClearClipboard();
        // An active transfer owns the key until its next cancellation point.
        if(vaultJob!=null)vaultJob.Cancel();
        else vault?.Dispose();
        vault=null;
        VaultLocked();
    }
    static T VaultField<T>(Panel panel,string title,T input) where T:Control {
        Text(panel,title,13);
        input.Background=C(ink);input.Foreground=C(white);input.BorderBrush=C(hair);
        input.Padding=new Thickness(11,8,11,8);input.Margin=new Thickness(0,0,0,5);
        input.ContextMenu=null;
        AutomationProperties.SetName(input,title);
        return Add(panel,input);
    }
    static PasswordBox VaultSecret(Panel panel,string label)=>VaultField(panel,label,new PasswordBox{MaxLength=1024,CaretBrush=C(white)});
    static TextBox VaultText(Panel panel,string label,string value="")=>VaultField(panel,label,
        new TextBox{Text=value,MaxLength=2048,CaretBrush=C(white),IsUndoEnabled=false});
    static string VaultScore(string secret)=>VaultStrength(secret) switch {
        2=>L("Stark","Strong","Fort"),
        1=>L("Mittel","Moderate","Moyen"),
        _=>L("Schwach","Weak","Faible")
    };
    void VaultLocked() {
        vaultPanel.Children.Clear();
        bool create=testing||!File.Exists(VaultStore.IndexFile(VaultFolder));
        var intro=Surface(vaultPanel);
        var head=Add(intro,new DockPanel());
        Chip(head,"\uE72E",1,46).Margin=new Thickness(0,0,14,0);
        var labels=Stack(head);
        Text(labels,L("Privater Tresor","Private vault","Coffre privé"),21,white);
        Text(labels,L("Passwörter und persönliche Dateien · Lokal verschlüsselt","Passwords and personal files · Encrypted locally","Mots de passe et fichiers privés · Chiffrement local"),13,mint);
        var card=Surface(vaultPanel);
        Text(card,create?L("Tresor erstellen","Create vault","Créer le coffre"):L("Tresor entsperren","Unlock vault","Déverrouiller le coffre"),18,white);
        if(create)Text(card,L("Wähle mindestens 14 Zeichen. Bewahre das Masterpasswort getrennt auf. Ohne dieses Passwort können die Daten nicht wiederhergestellt werden.",
            "Use at least 14 characters. Keep the master password separately. You cannot recover your data without it.",
            "Utilisez au moins 14 caractères. Conservez le mot de passe principal séparément. Sans lui, vos données seront irrécupérables."),14,amber);
        var password=VaultSecret(card,L("Masterpasswort","Master password","Mot de passe principal"));
        var repeat=create?VaultSecret(card,L("Masterpasswort wiederholen","Repeat master password","Confirmer le mot de passe principal")):null;
        var feedback=Text(card,"",13,amber);
        if(create)password.PasswordChanged+=(_,_)=>feedback.Text=password.Password.Length==0?"":
            L("Geschätzte Stärke","Estimated strength","Robustesse estimée")+" · "+VaultScore(password.Password);
        var submit=Btn(card,create?L("Tresor erstellen","Create vault","Créer le coffre"):L("Entsperren","Unlock","Déverrouiller"),async()=>{
            if(testing||vault!=null||vaultJob!=null)return;
            if(password.Password.Length<14||create&&password.Password!=repeat.Password) {
                feedback.Text=L("Mindestens 14 Zeichen. Beide Eingaben müssen übereinstimmen.","Use at least 14 characters. Both entries must match.","Minimum 14 caractères. Les deux saisies doivent correspondre.");
                return;
            }
            int generation=vaultGeneration;
            card.IsEnabled=false;
            string secret=password.Password;
            password.Clear();repeat?.Clear();
            feedback.Text=L("Tresor wird geöffnet …","Opening vault …","Ouverture du coffre …");
            try {
                var store=await Task.Run(()=>VaultStore.Open(VaultFolder,secret,create));
                if(generation!=vaultGeneration){store.Dispose();return;}
                vault=store;
                vaultActivity=Environment.TickCount64;
                VaultHome();
            } catch {
                feedback.Text=L("Passwort falsch oder Tresor nicht verfügbar. Prüfe den Speicherort und schließe andere geöffnete Instanzen.",
                    "Incorrect password or vault unavailable. Check storage and close other instances.",
                    "Mot de passe incorrect ou coffre indisponible. Vérifiez le stockage et fermez les autres instances.");
            } finally {secret=null;card.IsEnabled=true;}
        },true);
        submit.HorizontalAlignment=HorizontalAlignment.Left;
        Mark(submit,"\uE8D7",15);
        submit.IsEnabled=!testing&&vaultJob==null;
        Text(card,L("AES-256-GCM · Sperre bei Seitenwechsel, Minimieren oder nach 5 Minuten ohne Eingabe.",
            "AES-256-GCM · Locks when switching pages, minimising or after 5 minutes of inactivity.",
            "AES-256-GCM · Verrouillage au changement de page, à la réduction ou après 5 minutes d’inactivité."),13);
    }

    StackPanel VaultHeader(string heading) {
        vaultPanel.Children.Clear();
        viewer?.ScrollToTop();
        var top=Surface(vaultPanel);
        var line=Add(top,new DockPanel());
        var lockNow=Btn(line,L("Sperren","Lock","Verrouiller"),VaultLock);
        Mark(lockNow,"\uE72E",15);
        DockPanel.SetDock(lockNow,Dock.Right);
        Text(line,heading,20,white).VerticalAlignment=VerticalAlignment.Center;
        return top;
    }

    void VaultHome(bool documents=false) {
        if(vault==null)return;
        var model=vault.Index;
        var card=VaultHeader(L("Mein Tresor","My vault","Mon coffre"));
        var nav=Add(card,new WrapPanel());
        Btn(nav,L("Passwörter","Passwords","Mots de passe")+$"  {model.Accounts.Length}",()=>VaultHome(),!documents);
        Btn(nav,L("Dateien","Files","Fichiers")+$"  {model.Documents.Length}",()=>VaultHome(true),documents);
        if(documents) {
            Btn(nav,L("Datei importieren","Import file","Importer un fichier"),async()=>await VaultTransfer(null));
            Text(card,L("Guard prüft die verschlüsselte Kopie. Das Original bleibt unverändert. Ein Export erstellt eine neue, unverschlüsselte Datei.",
                "Guard verifies the encrypted copy. The original stays unchanged. Export creates a new, unencrypted file.",
                "Guard vérifie la copie chiffrée. L’original reste intact. L’export crée un nouveau fichier non chiffré."),13);
        } else {
            Btn(nav,L("Neuer Zugang","New login","Nouvel accès"),()=>VaultEdit(null));
            int reused=model.Accounts.GroupBy(a=>a.Secret).Where(g=>g.Count()>1).Sum(g=>g.Count());
            int weak=model.Accounts.Count(a=>VaultStrength(a.Secret)==0);
            Text(card,LI($"{weak} schwach · {reused} mehrfach verwendet",$"{weak} weak · {reused} reused",$"{weak} faibles · {reused} réutilisés"),13,weak+reused>0?amber:mint);
        }
        var filter=VaultText(card,documents?L("Dateiname suchen","Find a file","Rechercher un fichier"):
            L("App, Website oder E-Mail suchen","Find an app, website or email","Rechercher une application, un site ou un e-mail"));
        var list=Stack(vaultPanel);
        void Draw(int start) {
            list.Children.Clear();
            bool Matches(string value)=>value.Contains(filter.Text,StringComparison.OrdinalIgnoreCase);
            const int size=12;
            int total;
            if(documents) {
                var files=model.Documents.Where(f=>Matches(f.Name)).OrderBy(f=>f.Name).ToArray();
                total=files.Length;
                foreach(var doc in files.Skip(start).Take(size)) {
                    var p=Surface(list);
                    Text(p,doc.Name,16,white);
                    Text(p,VtSize(doc.Size),13);
                    var buttons=Add(p,new WrapPanel());
                    Btn(buttons,L("Exportieren","Export","Exporter"),async()=>await VaultTransfer(doc));
                    Btn(buttons,L("Kopie löschen","Delete copy","Supprimer la copie"),()=>VaultDelete(doc.Id,true));
                }
            } else {
                var rows=model.Accounts.Where(a=>Matches(a.App)||Matches(a.Login)||Matches(a.Url)).OrderBy(a=>a.App).ToArray();
                total=rows.Length;
                foreach(var account in rows.Skip(start).Take(size)) {
                    var p=Surface(list);
                    Text(p,account.App,16,white);
                    if(account.Login!="")Text(p,account.Login);
                    bool duplicate=VaultReused(model.Accounts,account.Id,account.Secret);
                    Text(p,VaultScore(account.Secret)+(duplicate?L(" · Wiederverwendet"," · Reused"," · Réutilisé"):""),13,
                        duplicate||VaultStrength(account.Secret)==0?amber:dim);
                    var buttons=Add(p,new WrapPanel());
                    Btn(buttons,L("Passwort kopieren","Copy password","Copier le mot de passe"),()=>VaultCopy(account.Secret),true);
                    if(account.Login!="")Btn(buttons,L("Login kopieren","Copy login","Copier l’identifiant"),()=>VaultCopy(account.Login));
                    Btn(buttons,L("Bearbeiten","Edit","Modifier"),()=>VaultEdit(account));
                }
            }
            if(total==0)Text(Surface(list),L("Keine passenden Einträge.","No matching entries.","Aucun résultat correspondant."));
            if(total>size) {
                var buttons=Add(list,new WrapPanel());
                Btn(buttons,L("Zurück","Back","Retour"),()=>{Draw(start-size);viewer.ScrollToTop();}).IsEnabled=start>0;
                Btn(buttons,L("Weiter","Next","Suivant"),()=>{Draw(start+size);viewer.ScrollToTop();}).IsEnabled=start+size<total;
            }
        }
        filter.TextChanged+=(_,_)=>Draw(0);
        Draw(0);
    }

    void VaultDelete(Guid id,bool file) {
        var question=file?L("Verschlüsselte Kopie endgültig löschen?","Permanently delete the encrypted copy?","Supprimer définitivement la copie chiffrée ?"):
            L("Diesen Zugang endgültig löschen?","Permanently delete this login?","Supprimer définitivement cet accès ?");
        if(MessageBox.Show(this,question,"Guard",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes||vault==null)return;
        try {
            if(file)vault.RemoveDocument(id);
            else vault.RemoveAccount(id);
            VaultHome(file);
        } catch {Notify(L("Löschen fehlgeschlagen.","Deletion failed.","Échec de la suppression."),true);VaultHome(file);}
    }

    void VaultEdit(VaultLogin old) {
        if(vault==null)return;
        var card=VaultHeader(old==null?L("Neuer Zugang","New login","Nouvel accès"):L("Zugang bearbeiten","Edit login","Modifier l’accès"));
        var app=VaultText(card,L("App oder Website","App or website","Application ou site"),old?.App??"");
        var login=VaultText(card,L("E-Mail oder Benutzername","Email or username","E-mail ou identifiant"),old?.Login??"");
        var pass=VaultSecret(card,L("Passwort","Password","Mot de passe"));
        pass.Password=old?.Secret??"";
        var strength=Text(card,"",13);
        void Update() {
            if(vault==null)return;
            bool reuse=VaultReused(vault.Index.Accounts,old?.Id??Guid.Empty,pass.Password);
            strength.Text=L("Schätzung","Estimate","Estimation")+" · "+VaultScore(pass.Password)+
                (reuse?L(" · Bereits verwendet"," · Already used"," · Déjà utilisé"):"");
            strength.Foreground=C(reuse||VaultStrength(pass.Password)==0?amber:mint);
        }
        pass.PasswordChanged+=(_,_)=>Update();
        Update();
        var generator=Add(card,new WrapPanel());
        var length=Add(generator,new ComboBox{ItemsSource=new[]{12,16,20,24,32,48,64},SelectedIndex=3,
            Width=65,Margin=new Thickness(0,6,12,6),VerticalContentAlignment=VerticalAlignment.Center});
        AutomationProperties.SetName(length,L("Länge","Length","Longueur"));
        var symbols=Add(generator,new CheckBox{Content=L("Sonderzeichen","Symbols","Symboles"),IsChecked=true,
            Foreground=C(white),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)});
        Btn(generator,L("Generieren","Generate","Générer"),()=>pass.Password=VaultGenerate((int)length.SelectedItem,symbols.IsChecked==true));
        Btn(generator,L("Kopieren","Copy","Copier"),()=>{if(pass.Password.Length>0)VaultCopy(pass.Password);});
        var url=VaultText(card,L("Webadresse (optional)","URL (optional)","Adresse web (facultative)"),old?.Url??"");
        var notes=VaultText(card,L("Notizen","Notes","Notes"),old?.Notes??"");
        notes.AcceptsReturn=true;notes.TextWrapping=TextWrapping.Wrap;
        var controls=Add(card,new WrapPanel());
        Btn(controls,L("Speichern","Save","Enregistrer"),()=>{
            if(vault==null)return;
            if(string.IsNullOrWhiteSpace(app.Text)||pass.Password.Length==0){
                Notify(L("Name und Passwort eingeben.","Enter a name and password.","Saisissez un nom et un mot de passe."),true);return;
            }
            try {
                vault.SaveAccount(new(old?.Id??Guid.NewGuid(),app.Text.Trim(),login.Text,pass.Password,url.Text,notes.Text));
                pass.Clear();VaultHome();
            } catch {Notify(L("Speichern fehlgeschlagen. Prüfe Speicherplatz und Tresorgröße.","Save failed. Check free space and vault size.","Échec de l’enregistrement. Vérifiez l’espace disponible et la taille du coffre."),true);}
        },true);
        Btn(controls,L("Abbrechen","Cancel","Annuler"),()=>VaultHome());
        if(old!=null)Btn(controls,L("Löschen","Delete","Supprimer"),()=>VaultDelete(old.Id,false));
    }
}
