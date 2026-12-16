using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

partial class Guard {
    sealed record ProtectedItem(string Path, bool Folder);
    sealed class ProtectionSettings {
        public List<ProtectedItem> Items { get; set; } = new();
        public bool ClipboardAlerts { get; set; }
    }
    ProtectionSettings protection = new();
    readonly Dictionary<ProtectedItem, FileSystemWatcher> listeners = new();
    readonly Dictionary<string,WatcherChangeTypes> changes = new(StringComparer.OrdinalIgnoreCase);
    // Per-folder window. Count distinct changed paths, not repeated writes to the same file.
    sealed class RapidChanges {
        readonly Dictionary<string,long> seen=new(StringComparer.OrdinalIgnoreCase);
        long quietUntil;
        public bool Observe(string path,long now){
            if(now<quietUntil)return false;
            seen[path]=now;
            if(seen.Count<30)return false;
            foreach(var stale in seen.Where(x=>now-x.Value>10000).Select(x=>x.Key).ToArray())seen.Remove(stale);
            if(seen.Count<30)return false;
            seen.Clear();
            quietUntil=now+120000;
            return true;
        }
    }
    bool changesOverflow;
    uint clipboardSequence;
    bool clipboardChanged;
    int protectionTick;
    StackPanel protectionList;
    Button clipboardSwitch;
    [DllImport("user32.dll")]
    static extern uint GetClipboardSequenceNumber();

    static bool CoversItem(ProtectedItem item,string path) =>
        item.Path.Equals(path,StringComparison.OrdinalIgnoreCase) ||
        item.Folder && path.StartsWith(item.Path+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);

    static bool CanWatch(string path,string ownFolder){
        if(string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") ||
           Path.GetPathRoot(path)==path || CoversItem(new(ownFolder,true),path))return false;
        try{
            return Path.GetFullPath(path)==path && new DriveInfo(Path.GetPathRoot(path)).DriveType is DriveType.Fixed or DriveType.Removable
                && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
        }catch{return false;}
    }
    void StartProtection(){
        if(testing)return;
        protection=ReadSetting<ProtectionSettings>(Path.Combine(dataFolder,"Protection.json"));
        protection.Items=(protection.Items??new()).Where(x=>!string.IsNullOrWhiteSpace(x?.Path)).Distinct().Take(32).ToList();
        if(protection.ClipboardAlerts)clipboardSequence=GetClipboardSequenceNumber();
        foreach(var item in protection.Items)Listen(item);
        DrawProtection();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=(_,_)=>ProtectionPulse();
        timer.Start();
        Closed+=(_,_)=>{
            timer.Stop();
            foreach(var listener in listeners.Values)listener.Dispose();
            listeners.Clear();
        };
    }

    void Listen(ProtectedItem item){
        if(testing||listeners.ContainsKey(item)||!CanWatch(item.Path,dataFolder))return;
        FileSystemWatcher listener=null;
        try{
            listener=new FileSystemWatcher(item.Folder?item.Path:Path.GetDirectoryName(item.Path)){
                IncludeSubdirectories=item.Folder,
                NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.Size|NotifyFilters.LastWrite
            };
            var ownFolder=new ProtectedItem(dataFolder,true);
            var rapid=new RapidChanges();
            void Record(string path,WatcherChangeTypes kind,bool oldName=false){
                if(!CoversItem(item,path)||CoversItem(ownFolder,path))return;
                lock(changes){
                    if(item.Folder&&!oldName&&kind!=WatcherChangeTypes.Created&&rapid.Observe(path,Environment.TickCount64)
                        &&!Dispatcher.HasShutdownStarted){
                        Dispatcher.InvokeAsync(()=>{
                            if(!listeners.TryGetValue(item,out var current)||current!=listener)return;
                            ShowAlert(L("Viele Dateiänderungen · Ransomware möglich","Rapid file changes · Possible ransomware","Modifications rapides · Rançongiciel possible"),
                                L("Mindestens 30 Pfade in 10 Sekunden. Auch Updates können das auslösen. Prüfe den Ordner und Windows-Sicherheit.",
                                  "At least 30 paths in 10 seconds. Updates can also cause this. Check the folder and Windows Security.",
                                  "Au moins 30 chemins en 10 secondes. Une mise à jour peut aussi en être la cause. Vérifiez le dossier et Sécurité Windows.")+"   ·   "+item.Path);
                        });
                    }
                    if(changes.Count>=100&&!changes.ContainsKey(path)){changesOverflow=true;return;}
                    changes.TryGetValue(path,out var previous);
                    changes[path]=previous|kind;
                }
            }
            void OnChange(object sender,FileSystemEventArgs e)=>Record(e.FullPath,e.ChangeType);
            listener.Changed+=OnChange;
            listener.Created+=OnChange;
            listener.Deleted+=OnChange;
            listener.Renamed+=(_,e)=>{Record(e.OldFullPath,e.ChangeType,true);Record(e.FullPath,e.ChangeType);};
            listener.Error+=(_,_)=>Dispatcher.InvokeAsync(()=>{
                if(!listeners.TryGetValue(item,out var current)||current!=listener)return;
                listeners.Remove(item);
                listener.Dispose();
                DrawProtection();
                ShowAlert(L("Überwachung unterbrochen","Monitoring interrupted","Surveillance interrompue"),item.Path);
            });
            listener.EnableRaisingEvents=true;
            listeners.Add(item,listener);
        }catch{listener?.Dispose();}
    }

    static string ChangeLabel(WatcherChangeTypes type){
        if(type.HasFlag(WatcherChangeTypes.Renamed))return L("Umbenannt","Renamed","Renommé");
        if(type.HasFlag(WatcherChangeTypes.Deleted))return L("Gelöscht","Deleted","Supprimé");
        if(type.HasFlag(WatcherChangeTypes.Created))return L("Erstellt","Created","Créé");
        return L("Geändert","Changed","Modifié");
    }
    void ProtectionPulse(){
        if(protection.ClipboardAlerts){
            uint current=GetClipboardSequenceNumber();
            if(current!=0 && clipboardSequence!=0 && current!=clipboardSequence)clipboardChanged=true;
            clipboardSequence=current;
        }
        protectionTick=(protectionTick+1)%10;
        if(protectionTick%5==0){
            string summary=null;
            lock(changes){
                // Discard pending events when the user has stopped watching a path.
                foreach(var path in changes.Keys.Where(p=>!protection.Items.Any(item=>CoversItem(item,p))).ToArray())
                    changes.Remove(path);
                if(changes.Count>0){
                    summary=string.Join("  •  ",changes.Take(5).Select(p=>ChangeLabel(p.Value)+"  "+p.Key));
                    if(changes.Count>5)summary+="  •  +"+(changes.Count-5)+(changesOverflow?"+":"");
                    changes.Clear();
                }
                changesOverflow=false;
            }
            if(summary!=null)ShowAlert(L("Dateiaktivität","File activity","Activité des fichiers"),summary);
        }
        if(protectionTick==0&&clipboardChanged){
            clipboardChanged=false;
            ShowAlert(L("Zwischenablage geändert","Clipboard changed","Presse-papiers modifié"),
                L("Prüfe vor dem Einfügen den Inhalt.","Check the content before pasting.","Vérifiez le contenu avant de coller."));
        }
    }

    static StackPanel ProtectionCard(StackPanel page,string title,string icon){
        var box=Surface(page);
        var header=Stack(box,true);
        var symbol=Add(header,Glyph(icon,19));
        symbol.Foreground=C(mint);
        symbol.Margin=new Thickness(0,0,11,0);
        Text(header,title,19,white);
        return box;
    }
    void ChooseProtectedItem(bool folder){
        if(testing)return;
        if(protection.Items.Count>=32){
            Notify(L("Maximal 32 Einträge.","Limit of 32 items.","Maximum de 32 éléments."),true);
            return;
        }
        string path;
        if(folder){
            var picker=new OpenFolderDialog();
            if(picker.ShowDialog(this)!=true)return;
            path=Path.TrimEndingDirectorySeparator(picker.FolderName);
        }else{
            var picker=new OpenFileDialog();
            if(picker.ShowDialog(this)!=true)return;
            path=picker.FileName;
        }
        if(!CanWatch(path,dataFolder)){
            Notify(L("Bitte eine lokale Datei oder einen Unterordner außerhalb der Guard-Daten wählen.",
                "Choose a local file or subfolder outside Guard data.","Choisissez un fichier ou sous-dossier local hors des données de Guard."),true);
            return;
        }
        var item=new ProtectedItem(path,folder);
        if(protection.Items.Any(i=>CoversItem(i,path)||CoversItem(item,i.Path))){
            Notify(L("Ein Eintrag deckt diesen Pfad ganz oder teilweise ab.","A watched path overlaps this selection.","Un chemin surveillé recoupe cette sélection."),true);
            return;
        }
        protection.Items.Add(item);
        SaveSetting("Protection",protection);
        Listen(item);
        DrawProtection();
    }
    void DrawProtection(){
        if(protectionList==null)return;
        clipboardSwitch.Content=protection.ClipboardAlerts?
            L("Aktiv · Deaktivieren","On · Disable","Actif · Désactiver"):
            L("Aus · Aktivieren","Off · Enable","Inactif · Activer");
        protectionList.Children.Clear();
        if(protection.Items.Count==0)
            Text(protectionList,L("Keine Pfade ausgewählt.","No paths selected.","Aucun chemin sélectionné."),13);
        foreach(var item in protection.Items){
            var row=Add(protectionList,new DockPanel{Margin=new Thickness(0,5,0,0)});
            var remove=Btn(row,L("Entfernen","Remove","Retirer"),()=>{
                if(listeners.Remove(item,out var listener))listener.Dispose();
                protection.Items.Remove(item);
                SaveSetting("Protection",protection);
                DrawProtection();
            });
            DockPanel.SetDock(remove,Dock.Right);
            bool active=listeners.ContainsKey(item);
            if(!active)DockPanel.SetDock(Btn(row,L("Erneut versuchen","Retry","Réessayer"),()=>{Listen(item);DrawProtection();}),Dock.Right);
            var info=Stack(row);
            string kind=item.Folder?L("Ordner","Folder","Dossier"):L("Datei","File","Fichier");
            Text(info,kind+"   ·   "+(active?L("Aktiv","Active","Actif"):L("Inaktiv","Inactive","Inactif")),13,active?mint:amber);
            Text(info,item.Path,14,white);
        }
    }
    void ProtectionPage(StackPanel page){
        var box=ProtectionCard(page,L("Dateiwächter","File monitor","Surveillance des fichiers"),"\uE7C3");
        Text(box,L("Guard meldet Änderungen an ausgewählten Dateien und in Unterordnern, solange es läuft. Meldungen werden gebündelt und mit Pfaden lokal gespeichert. Das verhindert keine Änderungen.",
            "While running, Guard reports changes to selected files and folders including subfolders. Alerts are grouped and saved locally with paths. This does not prevent changes.",
            "Tant que Guard est ouvert, il signale les changements des fichiers et dossiers choisis, sous-dossiers compris. Les alertes sont regroupées et enregistrées localement avec les chemins. Les changements restent possibles."));
        var actions=Add(box,new WrapPanel());
        Mark(Btn(actions,L("Datei wählen","Choose file","Choisir un fichier"),()=>ChooseProtectedItem(false),true),"\uE8A5");
        Mark(Btn(actions,L("Ordner wählen","Choose folder","Choisir un dossier"),()=>ChooseProtectedItem(true)),"\uE8B7");
        protectionList=Stack(box);
        Text(box,L("Ransomware-Hinweis ab 30 geänderten, umbenannten oder gelöschten Pfaden in 10 Sekunden je Ordner. Auch normale Updates können die Warnung auslösen.",
            "Ransomware warning at 30 changed, renamed or deleted paths in 10 seconds per folder. Normal updates may also trigger the warning.",
            "Alerte de rançongiciel dès 30 chemins modifiés, renommés ou supprimés en 10 secondes par dossier. Une mise à jour normale peut aussi la déclencher."),13);

        var clip=ProtectionCard(page,L("Zwischenablage","Clipboard","Presse-papiers"),"\uE77F");
        Text(clip,L("Meldet Änderungen gesammelt alle zehn Sekunden, auch beim normalen Kopieren. Guard prüft nur den Windows-Zähler. Inhalte werden weder gelesen noch gespeichert.",
            "Groups alerts every ten seconds, including ordinary copies. Guard checks only the Windows counter. It never reads or saves clipboard content.",
            "Regroupe les alertes toutes les dix secondes, même pour les copies ordinaires. Guard consulte uniquement le compteur Windows sans lire ni enregistrer le contenu."));
        clipboardSwitch=Btn(clip,"",()=>{
            if(testing)return;
            protection.ClipboardAlerts=!protection.ClipboardAlerts;
            clipboardSequence=protection.ClipboardAlerts?GetClipboardSequenceNumber():0;
            clipboardChanged=false;
            SaveSetting("Protection",protection);
            DrawProtection();
        });
        clipboardSwitch.HorizontalAlignment=HorizontalAlignment.Left;
        DrawProtection();
        QuarantinePanel(page);
    }
}
