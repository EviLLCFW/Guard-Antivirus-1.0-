using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;

partial class Guard {
    [DllImport("shell32.dll",EntryPoint="SHGetKnownFolderPath")]
    static extern int DownloadDirectory(in Guid id,uint flags,IntPtr user,out IntPtr path);
    static string DefaultDownloads(){
        var downloads=new Guid("374DE290-123F-4565-9164-39C4925E467B");
        if(DownloadDirectory(downloads,0,IntPtr.Zero,out var ptr)==0){
            try{return Marshal.PtrToStringUni(ptr);}finally{Marshal.FreeCoTaskMem(ptr);}
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");
    }
    readonly Dictionary<string,long> queuedDownloads=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,long> downloadLimits=new(StringComparer.OrdinalIgnoreCase);
    FileSystemWatcher downloads;
    TextBlock watchStatus,planStatus,folderLabel;
    StackPanel mediaList;
    string[] removable=[];
    bool readingDevices;
    static bool IsPartial(string file){
        string ext=Path.GetExtension(file).ToLowerInvariant();
        return ext is ".crdownload" or ".part" or ".download" or ".opdownload" or ".tmp" or ".partial" or ".filepart" or ".aria2";
    }
    void UpdateWatchStatus(){
        if(watchStatus==null)return;
        watchStatus.Text=!prefs.WatchDownloads?L("Wächter ausgeschaltet","Monitor off","Surveillance désactivée"):downloads==null?L("Ordner nicht verfügbar","Folder unavailable","Dossier indisponible"):
            L("Wächter aktiv   ·   ","Monitor active   ·   ","Surveillance active   ·   ")+queuedDownloads.Count+L(" in der Warteschlange"," queued"," en attente");
        watchStatus.Foreground=C(downloads!=null?mint:!prefs.WatchDownloads?dim:amber);
        folderLabel.Text=prefs.Folder;
        planStatus.Text=prefs.Planned?LI($"Täglich um {prefs.Time} Uhr   ·   ",$"Daily at {prefs.Time}   ·   ",$"Chaque jour à {prefs.Time}   ·   ")+(prefs.Full?L("Vollscan","Full scan","Analyse complète"):L("Schnellscan","Quick scan","Analyse rapide")):L("Kein Scan geplant","No scan scheduled","Aucune analyse planifiée");
    }
    void StartWatch(){
        downloads?.Dispose();downloads=null;
        queuedDownloads.Clear();downloadLimits.Clear();
        if(prefs.WatchDownloads){
            try{
                var listener=new FileSystemWatcher(prefs.Folder){IncludeSubdirectories=false,
                    NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size};
                downloads=listener;
                void Queue(object sender,FileSystemEventArgs e){
                    if(Dispatcher.HasShutdownStarted)return;
                    Dispatcher.InvokeAsync(()=>{
                        if(downloads!=sender)return;
                        if(e is RenamedEventArgs r){queuedDownloads.Remove(r.OldFullPath);downloadLimits.Remove(r.OldFullPath);}
                        string file=e.FullPath;
                        if(IsPartial(file)||e.ChangeType==WatcherChangeTypes.Changed&&!queuedDownloads.ContainsKey(file))return;
                        if(queuedDownloads.Count>=1000&&!queuedDownloads.ContainsKey(file)){
                            if(!queueWarning){queueWarning=true;ShowAlert(L("Download-Wächter","Download monitor","Surveillance des téléchargements"),L("Zu viele neue Dateien. Prüfe den Ordner mit einem Ordnerscan.","Too many new files. Run a folder scan.","Trop de nouveaux fichiers. Lancez une analyse du dossier."));}
                            return;
                        }
                        queuedDownloads[file]=Environment.TickCount64+4500;
                        downloadLimits.TryAdd(file,Environment.TickCount64+1800000);
                        UpdateWatchStatus();
                    });
                }
                listener.Created+=Queue;listener.Renamed+=(o,e)=>Queue(o,e);listener.Changed+=Queue;
                listener.Error+=(_,_)=>Dispatcher.InvokeAsync(()=>{
                    if(downloads!=listener)return;
                    downloads.Dispose();downloads=null;
                    ShowAlert(L("Download-Wächter","Download monitor","Surveillance des téléchargements"),L("Überwachung unterbrochen. Prüfe den Ordner und aktiviere den Wächter erneut.","Monitoring interrupted. Check the folder and enable monitoring again.","Surveillance interrompue. Vérifiez le dossier et réactivez la surveillance."));
                    UpdateWatchStatus();
                });
                listener.EnableRaisingEvents=true;
            }catch{
                downloads?.Dispose();downloads=null;
                ShowAlert(L("Download-Wächter","Download monitor","Surveillance des téléchargements"),L("Der gewählte Ordner kann nicht überwacht werden.","The selected folder cannot be monitored.","Impossible de surveiller le dossier choisi."));
            }
        }
        UpdateWatchStatus();
    }
    bool queueWarning;
    static bool Due(Preferences settings,DateTime now){
        if(!settings.Planned||!TimeOnly.TryParseExact(settings.Time,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var time))return false;
        return TimeOnly.FromDateTime(now)>=time && settings.Ran!=now.ToString("yyyyMMdd",CultureInfo.InvariantCulture);
    }
    static string[] MediaRoots(){
        var found=new List<string>();
        foreach(var drive in DriveInfo.GetDrives()){
            try{if(drive.DriveType==DriveType.Removable&&drive.IsReady)found.Add(drive.Name);}catch{}
        }
        return found.ToArray();
    }
    async Task ReadMedia(bool force=false){
        if(testing||readingDevices||!force&&!prefs.USB)return;
        readingDevices=true;
        try{
            var devices=await Task.Run(MediaRoots);
            if(!force&&devices.SequenceEqual(removable))return;
            foreach(var d in devices.Except(removable)){
                if(prefs.USB&&!force)ShowAlert(L("Wechseldatenträger erkannt","Removable drive detected","Lecteur amovible détecté"),d+L(" ist bereit. Unter „Automatik & USB“ kannst du die Prüfung starten."," is ready. Start the scan in “Automation & USB”."," est prêt. Lancez l’analyse dans « Automatisation et USB »."));
            }
            removable=devices;mediaList.Children.Clear();
            if(devices.Length==0)Text(mediaList,L("Keine verfügbaren Wechseldatenträger.","No removable drives available.","Aucun lecteur amovible disponible."),13);
            foreach(string drive in devices){
                var row=Stack(mediaList,true);Text(row,drive+"   ",16,white).VerticalAlignment=VerticalAlignment.Center;
                Btn(row,L("Mit Defender prüfen","Scan with Defender","Analyser avec Defender"),async()=>{
                    if(busy){Notify(L("Eine andere Prüfung läuft.","Another scan is running.","Une autre analyse est en cours."),true);return;}
                    if(Directory.Exists(drive)&&MessageBox.Show(this,drive+L(" mit Defender prüfen? Windows kann Funde in Quarantäne verschieben."," · Scan with Defender? Windows may quarantine detected items."," · Analyser avec Defender ? Windows peut isoler les éléments détectés."),L("USB-Prüfung","USB scan","Analyse USB"),MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                        await Work(L("USB-Prüfung ","USB scan ","Analyse USB ")+drive,custom,drive);
                });
            }
        }catch{if(force)Notify(L("Datenträger konnten nicht gelesen werden.","Could not read drives.","Impossible de lire les lecteurs."),true);}finally{readingDevices=false;}
    }
    static bool DownloadNameRisk(string name){
        if(name.Any(c=>c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069'))return true;
        var ext=Path.GetExtension(name).ToLowerInvariant();
        if(ext is not (".exe" or ".scr" or ".msi" or ".lnk" or ".cmd" or ".bat" or ".com" or ".js" or ".ps1" or ".vbs" or ".hta"))return false;
        var stem=Path.GetFileNameWithoutExtension(name).TrimEnd();
        return Path.GetExtension(stem).ToLowerInvariant() is ".txt" or ".pdf" or ".doc" or ".docx" or ".xlsx" or ".pptx"
            or ".jpg" or ".jpeg" or ".gif" or ".png" or ".mp4" or ".zip" or ".mp3";
    }
    async Task PollGuard(){
        if(busy||testing)return;
        var now=DateTime.Now;
        if(!GamingActive&&Due(prefs,now)){
            prefs.Ran=now.ToString("yyyyMMdd",CultureInfo.InvariantCulture);SavePrefs();
            await Work(prefs.Full?L("Geplanter Vollscan","Scheduled full scan","Analyse complète planifiée"):L("Geplanter Schnellscan","Scheduled quick scan","Analyse rapide planifiée"),prefs.Full?"Start-MpScan -ScanType FullScan":"Start-MpScan -ScanType QuickScan");
            return;
        }
        if(downloads==null||queuedDownloads.Count==0)return;
        long tick=Environment.TickCount64;
        var next=queuedDownloads.FirstOrDefault(e=>e.Value<=tick);
        if(next.Key==null)return;
        string path=next.Key;
        long expiry=downloadLimits[path];
        queuedDownloads.Remove(path);downloadLimits.Remove(path);queueWarning=false;
        try{
            if(!File.Exists(path))return;
            if((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Directory))!=0){
                RecordScan(L("Download übersprungen","Download skipped","Téléchargement ignoré"),Path.GetFileName(path)+L(" · Verknüpfung oder Offline-Datei"," · Link or offline file"," · Lien ou fichier hors connexion"));return;
            }
            using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        } catch{
            if(tick>expiry)RecordScan(L("Download nicht geprüft","Download not scanned","Téléchargement non analysé"),Path.GetFileName(path)+L(" · Datei gesperrt"," · File locked"," · Fichier verrouillé"));
            else{queuedDownloads[path]=tick+5000;downloadLimits[path]=expiry;}
            return;
        }finally{UpdateWatchStatus();}
        Busy(true);
        var name=Path.GetFileName(path);
        try{
            if(DownloadNameRisk(name))ShowAlert(
                L("Auffälliger Downloadname","Unusual download name","Nom de téléchargement inhabituel"),
                L("Doppelte Endung oder geänderte Leserichtung. Prüfe den Dateityp vor dem Öffnen.",
                  "Double extension or changed text direction. Check the file type before opening.",
                  "Double extension ou sens de lecture modifié. Vérifiez le type de fichier avant de l’ouvrir.")+"   ·   "+ShortText(name));
            var hits=await CheckLocalFileAsync(path);
            RecordScan(L("Download · ","Download · ","Téléchargement · ")+name,hits.Length>0?string.Join(", ",hits):L("Kein neuer Defender-Fund gemeldet","No new Defender detection reported","Aucune nouvelle détection signalée par Defender"));
            if(hits.Length>0)Notify(L("Defender meldet einen Fund. Prüfe den Schutzverlauf.","Defender reported a detection. Check protection history.","Defender signale une détection. Consultez l’historique de protection."),true);
        }catch{RecordScan(L("Download nicht bestätigt","Download unverified","Téléchargement non vérifié"),name+L(" · Bitte manuell prüfen."," · Please check manually."," · Vérifiez manuellement."));}
        finally{Busy(false);}
    }
    void BeginWatches(){
        StartWatch();
        var pulse=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        var usb=new DispatcherTimer{Interval=TimeSpan.FromSeconds(7)};
        pulse.Tick+=async(_,_)=>{try{await PollGuard();}catch{ShowAlert(L("Automatik","Automation","Automatisation"),L("Automatische Prüfung konnte nicht starten.","The automatic check could not start.","Le contrôle automatique n’a pas pu démarrer."));}};
        usb.Tick+=async(_,_)=>await ReadMedia();
        pulse.Start();usb.Start();_=ReadMedia(true);
        Closed+=(_,_)=>{pulse.Stop();usb.Stop();downloads?.Dispose();downloads=null;};
    }
    void WatchPage(StackPanel page){
        if(string.IsNullOrWhiteSpace(prefs.Folder))prefs.Folder=DefaultDownloads();
        var watch=Surface(page);
        Text(watch,L("Download-Wächter","Download monitor","Surveillance des téléchargements"),20,white);
        Text(watch,L("Der Wächter warnt zusätzlich bei irreführenden Doppelendungen und Zeichen, die die Leserichtung ändern.",
            "The monitor also flags misleading double extensions and characters that change text direction.",
            "La surveillance signale aussi les doubles extensions trompeuses et les caractères qui changent le sens de lecture."),13);
        Switch(watch,L("Neue Dateien prüfen","Scan new files","Analyser les nouveaux fichiers"),L("Defender prüft fertig geschriebene Dateien im gewählten Ordner, ohne Unterordner. Windows kann Funde isolieren.","Defender scans completed files in the selected folder, excluding subfolders. Windows may quarantine detections.","Defender analyse les fichiers entièrement écrits dans le dossier choisi, sans ses sous-dossiers. Windows peut isoler les éléments détectés."),
            ()=>prefs.WatchDownloads,v=>{prefs.WatchDownloads=v;StartWatch();});
        folderLabel=Text(watch,"",14,white);
        var row=Stack(watch,true);
        Btn(row,L("Ordner wählen","Choose folder","Choisir un dossier"),()=>{
            var d=new OpenFolderDialog{Title=L("Lokalen Download-Ordner wählen","Choose a local download folder","Choisir un dossier de téléchargement local")};
            if(d.ShowDialog(this)!=true)return;
            var path=Path.TrimEndingDirectorySeparator(d.FolderName);
            if(path.StartsWith(@"\\")||path==Path.GetPathRoot(path)){Notify(L("Bitte einen lokalen Unterordner wählen.","Choose a local subfolder.","Choisissez un sous-dossier local."),true);return;}
            prefs.Folder=path;SavePrefs();StartWatch();
        });
        watchStatus=Text(row,"",13);watchStatus.VerticalAlignment=VerticalAlignment.Center;
        var schedule=Surface(page);
        Text(schedule,L("Scanplan","Scan schedule","Planification des analyses"),20,white);
        Text(schedule,L("Guard muss geöffnet oder im Infobereich sein. Eine verpasste Uhrzeit wird beim nächsten Start am selben Tag nachgeholt.","Keep Guard open or in the system tray. Missed scans run the next time you start Guard on the same day.","Gardez Guard ouvert ou dans la zone de notification. Une analyse manquée démarrera à la prochaine ouverture de Guard le jour même."));
        var scheduleBar=Add(schedule,new WrapPanel());
        var time=Add(scheduleBar,new TextBox{Text=prefs.Time,Width=75,MaxLength=5,Background=C(ink),Foreground=C(white),
            CaretBrush=C(white),BorderBrush=C(hair),Padding=new Thickness(10,9,10,9),Margin=new Thickness(0,6,9,6)});
        time.ToolTip=L("Uhrzeit im Format HH:mm","Time in HH:mm format","Heure au format HH:mm");
        bool full=prefs.Full;
        Button kind=null;
        kind=Btn(scheduleBar,full?L("Vollscan","Full scan","Analyse complète"):L("Schnellscan","Quick scan","Analyse rapide"),()=>{full=!full;kind.Content=full?L("Vollscan","Full scan","Analyse complète"):L("Schnellscan","Quick scan","Analyse rapide");});
        Btn(scheduleBar,L("Täglich planen","Schedule daily","Planifier chaque jour"),()=>{
            if(!TimeOnly.TryParseExact(time.Text,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var t)){
                Notify(L("Uhrzeit bitte als HH:mm eingeben, z. B. 18:30.","Enter the time as HH:mm, e.g. 18:30.","Entrez l’heure au format HH:mm, par exemple 18:30."),true);return;
            }
            if(full&&MessageBox.Show(this,L("Ein täglicher Vollscan kann mehrere Stunden dauern. Aktivieren?","A daily full scan may take several hours. Enable it?","Une analyse complète quotidienne peut durer plusieurs heures. L’activer ?"),"Guard",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            prefs.Planned=true;prefs.Full=full;prefs.Time=time.Text;
            var today=DateTime.Now;
            prefs.Ran=t<TimeOnly.FromDateTime(today)?today.ToString("yyyyMMdd",CultureInfo.InvariantCulture):"";
            SavePrefs();UpdateWatchStatus();
            Notify(prefs.Ran.Length>0?L("Erste Prüfung morgen um ","First scan tomorrow at ","Première analyse demain à ")+prefs.Time+L(" Uhr.",".","."):L("Erste Prüfung heute um ","First scan today at ","Première analyse aujourd’hui à ")+prefs.Time+L(" Uhr.",".","."));
        },true);
        Btn(scheduleBar,L("Deaktivieren","Disable","Désactiver"),()=>{prefs.Planned=false;SavePrefs();UpdateWatchStatus();});
        planStatus=Text(schedule,"",14,mint);
        var usb=Surface(page);
        Text(usb,L("USB-Scanner","USB scanner","Analyse USB"),20,white);
        Switch(usb,L("Neue Wechseldatenträger melden","Notify me of new removable drives","Signaler les nouveaux lecteurs amovibles"),L("Guard bietet die Prüfung an. Du entscheidest, wann der Scan startet.","Guard offers a scan. You choose when to start it.","Guard propose une analyse. Vous décidez quand la lancer."),()=>prefs.USB,v=>{prefs.USB=v;if(v)_=ReadMedia(true);});
        mediaList=Stack(usb);
        Btn(Stack(usb,true),L("Laufwerke aktualisieren","Refresh drives","Actualiser les lecteurs"),async()=>await ReadMedia(true));
        UpdateWatchStatus();
    }
    void VerifyWatcher(string testRoot){
        if(!testing)throw new InvalidOperationException();
        string dir=Directory.CreateDirectory(Path.Combine(testRoot,"Watch")).FullName;
        var old=prefs.Folder;
        try{
            prefs.Folder=dir;prefs.WatchDownloads=true;
            StartWatch();
            if(downloads==null)throw new Exception("Test-Wächter konnte nicht starten.");
            string part=Path.Combine(dir,"Beispiel.bin.part");
            string done=Path.Combine(dir,"Beispiel.bin");
            File.WriteAllText(part,"guard-file-watcher-test");
            File.Move(part,done);
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
            long start=Environment.TickCount64;
            timer.Tick+=(_,_)=>{
                if(queuedDownloads.ContainsKey(done)||Environment.TickCount64-start>5000)frame.Continue=false;
            };
            timer.Start();Dispatcher.PushFrame(frame);timer.Stop();
            if(queuedDownloads.Count!=1||!queuedDownloads.ContainsKey(done))throw new Exception("Dateiersetzung im Testordner wurde nicht erkannt.");
        }finally{
            prefs.WatchDownloads=false;prefs.Folder=old;StartWatch();
        }
    }
    static void CheckSchedule(){
        var s=new Preferences{Planned=true,Time="18:30"};
        var t=new DateTime(2026,1,1,18,30,0);
        if(Due(s,t.AddSeconds(-1))||!Due(s,t)||!IsPartial("a.crdownload")||IsPartial("a.exe"))throw new Exception("Zeitplantest");
        s.Ran="20260101";
        if(Due(s,t)||!Due(s,t.AddDays(1)))throw new Exception("Zeitplantest: Wiederholung");
    }
}
