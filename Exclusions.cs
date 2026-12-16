using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

partial class Guard {
    // These are literal paths for Guard's hash comparisons, never system-wide rules.
    sealed record Rule(string Target,bool Folder) {
        public static Rule Create(string path,bool folder) {
            if(string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
               path.IndexOfAny(['*','?','\r','\n','\t'])>=0 || path.StartsWith(@"\\.\"))
                throw new InvalidDataException(L("Bitte einen vollständigen Dateipfad auswählen.","Select a full file path.","Sélectionnez un chemin de fichier complet."));
            string full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if(string.Equals(full,Path.GetPathRoot(full),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(L("Bitte einen Unterordner statt des gesamten Laufwerks auswählen.","Select a subfolder instead of the entire drive.","Sélectionnez un sous-dossier au lieu d’un lecteur entier."));
            return new Rule(full,folder);
        }
        public bool Matches(string path) {
            if(path.Length==Target.Length)return string.Equals(Target,path,StringComparison.OrdinalIgnoreCase);
            return Folder && path.Length>Target.Length && path[Target.Length]==Path.DirectorySeparatorChar
                   && path.StartsWith(Target,StringComparison.OrdinalIgnoreCase);
        }
    }

    static Rule[] LoadList(string file) {
        string json;
        try{json=File.ReadAllText(file);}
        catch(FileNotFoundException){return [];}
        catch(DirectoryNotFoundException){return [];}
        var read=JsonSerializer.Deserialize<Rule[]>(json);
        if(read==null||read.Any(x=>x==null))throw new InvalidDataException(L("Ungültige Ausschlussliste.","Invalid exclusion list.","Liste d’exclusions non valide."));
        return read.Select(x=>Rule.Create(x.Target,x.Folder))
                   .DistinctBy(x=>x.Target,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    static void WriteList(string file,Rule[] next) {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                JsonSerializer.Serialize(output,next);
            File.Move(temp,file,true);
        } finally { if(File.Exists(temp))File.Delete(temp); }
    }

    string rulesFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Guard","Ausschluesse.json");
    Rule[] rules=[];
    string ruleError;
    StackPanel list, ruleButtons;
    TextBlock ruleCount;
    Button exclusionLink;

    void ReloadRules() {
        try{rules=LoadList(rulesFile);ruleError=null;}
        catch(Exception ex){rules=[];ruleError=ex.Message;}
        DrawRules();
    }
    void DrawRules() {
        list.Children.Clear();
        ruleCount.Text=ruleError!=null?L("Nicht verfügbar","Unavailable","Indisponible"):rules.Length==1?L("1 Eintrag","1 entry","1 entrée"):rules.Length+L(" Einträge"," entries"," entrées");
        exclusionLink.Content=ruleError!=null?L("Ausschlüsse prüfen","Review exclusions","Vérifier les exclusions"):LI($"Ausschlüsse ({rules.Length})",$"Exclusions ({rules.Length})",$"Exclusions ({rules.Length})");
        ruleButtons.IsEnabled=ruleError==null;
        if(ruleError!=null) {
            Text(list,L("Liste nicht lesbar. Guard prüft ohne Ausschlüsse. ","The list is unreadable. Guard will check files without exclusions. ","Liste illisible. Guard vérifiera les fichiers sans exclusions. ")+ruleError,13,"#FFCA9B");
            Btn(Stack(list,true),L("Erneut versuchen","Try again","Réessayer"),ReloadRules);
            return;
        }
        if(rules.Length==0){
            Text(list,L("Für den Dateivergleich sind keine Ausschlüsse gespeichert.","No exclusions saved for file comparison.","Aucune exclusion enregistrée pour la comparaison des fichiers."),14);
            return;
        }
        foreach(var entry in rules.OrderByDescending(r=>r.Folder).ThenBy(r=>r.Target,StringComparer.OrdinalIgnoreCase)) {
            var row=Add(list,new DockPanel{Margin=new Thickness(0,7,0,7)});
            var remove=Btn(row,L("Entfernen","Remove","Retirer"),()=>ChangeRule(entry,false));
            remove.FontSize=13;remove.Padding=new Thickness(12,8,12,8);
            remove.Margin=new Thickness(12,0,0,0);remove.VerticalAlignment=VerticalAlignment.Center;
            AutomationProperties.SetName(remove,L("Ausschluss entfernen für ","Remove exclusion for ","Retirer l’exclusion de ")+entry.Target);
            DockPanel.SetDock(remove,Dock.Right);
            var icon=Chip(row,entry.Folder?"\uE8B7":"\uE8A5",entry.Folder?3:2,36);
            icon.Margin=new Thickness(0,0,13,0);
            var labels=Stack(row);
            string type=entry.Folder?L("Ordner","Folder","Dossier"):entry.Target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?"EXE":L("Datei","File","Fichier");
            var name=Text(labels,type+"   ·   "+Path.GetFileName(entry.Target),14,white);
            name.FontWeight=FontWeights.SemiBold;name.Margin=new Thickness(0,0,0,2);
            var path=Text(labels,entry.Target,13);
            path.Margin=new Thickness(0);path.ToolTip=entry.Target;
        }
    }
    void ChangeRule(Rule entry,bool adding) {
        try{
            var old=LoadList(rulesFile);
            if(adding && old.Any(r=>r.Matches(entry.Target))) {
                ReloadRules();
                MessageBox.Show(this,L("Der Pfad ist bereits direkt oder über einen Ordner ausgeschlossen.","This path is already excluded directly or through a parent folder.","Ce chemin est déjà exclu directement ou via un dossier parent."),"Guard");
                return;
            }
            if(adding) {
                string scope=entry.Folder?L("Diesen Ordner inklusive aller Unterordner","Skip this folder and all subfolders","Ignorer ce dossier et tous ses sous-dossiers"):L("Diese Datei","Skip this file","Ignorer ce fichier");
                if(MessageBox.Show(this,scope+L(" bei künftigen Guard-Dateivergleichen überspringen?\n\n"," in future Guard file comparisons?\n\n"," lors des prochaines comparaisons de Guard ?\n\n")+
                    entry.Target+L("\n\nMicrosoft Defender bleibt unverändert.","\n\nMicrosoft Defender settings will stay unchanged.","\n\nLes paramètres de Microsoft Defender resteront inchangés."),L("Guard · Ausschluss bestätigen","Guard · Confirm exclusion","Guard · Confirmer l’exclusion"),
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            }
            var next=adding?old.Append(entry).ToArray():old.Where(r=>r!=entry).ToArray();
            if(!LoadList(rulesFile).SequenceEqual(old)) {
                ReloadRules();
                Notify(L("Die Liste wurde inzwischen geändert. Bitte nochmals auswählen.","The list has changed. Please select again.","La liste a changé. Faites une nouvelle sélection."),true);return;
            }
            WriteList(rulesFile,next);
            ReloadRules();
            if(ruleError!=null)return;
            Notify(adding?L("Ab dem nächsten Guard-Dateivergleich ausgeschlossen.","Excluded starting with the next Guard file comparison.","Exclusion active dès la prochaine comparaison de Guard."):
                rules.Any(r=>r.Matches(entry.Target))?L("Eintrag entfernt. Der übergeordnete Ordner bleibt ausgeschlossen.","Entry removed. The parent folder is still excluded.","Entrée retirée. Le dossier parent reste exclu."):
                L("Ausschluss entfernt. Die Änderung gilt ab dem nächsten Dateivergleich.","Exclusion removed. The change applies to the next file comparison.","Exclusion retirée. La modification s’appliquera à la prochaine comparaison."));
        }catch(Exception e){Notify(L("Änderung nicht gespeichert. ","Change could not be saved. ","Modification non enregistrée. ")+e.Message,true);}
    }
    void Choose(bool folder) {
        try{
            if(folder){
                var d=new OpenFolderDialog{Title=L("Ordner vom Guard-Dateivergleich ausschließen","Exclude folder from Guard file comparisons","Exclure un dossier de la comparaison de Guard")};
                if(d.ShowDialog(this)==true)ChangeRule(Rule.Create(d.FolderName,true),true);
            } else {
                var d=new OpenFileDialog{Title=L("Datei vom Guard-Dateivergleich ausschließen","Exclude file from Guard file comparisons","Exclure un fichier de la comparaison de Guard"),
                    Filter=L("Alle Dateien (*.*)|*.*|Programme (*.exe)|*.exe","All files (*.*)|*.*|Programs (*.exe)|*.exe","Tous les fichiers (*.*)|*.*|Programmes (*.exe)|*.exe"),CheckFileExists=true,DereferenceLinks=false};
                if(d.ShowDialog(this)==true)ChangeRule(Rule.Create(d.FileName,false),true);
            }
        } catch(Exception e){Notify(e.Message,true);}
    }
    void ExclusionsPage() {
        var page=pages[4];
        var defender=Surface(page);
        var head=Add(defender,new DockPanel());
        Chip(head,"\uEA18",1,38).Margin=new Thickness(0,0,12,0);
        Text(head,"Microsoft Defender",20,white);
        Text(defender,L("Virenscan-Ausschlüsse verwaltest du in Windows-Sicherheit. Ausgeschlossene Dateien und Ordner können unentdeckt Schadsoftware enthalten.","Manage antivirus scan exclusions in Windows Security. Excluded files and folders can contain undetected malware.","Gérez les exclusions antivirus dans Sécurité Windows. Les fichiers et dossiers exclus peuvent contenir des logiciels malveillants non détectés."));
        var open=Btn(Stack(defender,true),L("Defender-Ausschlüsse öffnen","Open Defender exclusions","Ouvrir les exclusions Defender"),()=>Launch("windowsdefender://exclusions/"));
        Mark(open,"\uE8A7",15);

        var local=Surface(page);
        var line=Add(local,new DockPanel());
        ruleCount=Text(line,"",13,mint);ruleCount.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(ruleCount,Dock.Right);
        Text(line,L("Guard-Dateivergleich","Guard file comparison","Comparaison de fichiers Guard"),20,white);
        Text(local,L("Diese Liste gilt nur für Guards SHA-256-Prüfung. Ordner schließen alle Unterordner ein. Eine EXE gilt als einzelne Datei.","This list applies only to Guard’s SHA-256 comparison. Folders include all subfolders. An EXE counts as a single file.","Cette liste s’applique uniquement à la vérification SHA-256 de Guard. Les dossiers incluent tous leurs sous-dossiers. Un EXE compte comme un seul fichier."));
        ruleButtons=Stack(local,true);
        Mark(Btn(ruleButtons,L("Datei oder EXE","File or EXE","Fichier ou EXE"),()=>Choose(false),true),"\uE8A5",16);
        Mark(Btn(ruleButtons,L("Ordner","Folder","Dossier"),()=>Choose(true),true),"\uE8B7",16);
        Add(local,new Border{Height=1,Background=C(hair),Margin=new Thickness(0,12,0,9)});
        list=Stack(local);
        ReloadRules();
    }
}
