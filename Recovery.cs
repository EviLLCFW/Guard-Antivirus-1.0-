using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Linq;
using System.Text.Json;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

partial class Guard {
    sealed record CopyEntry(string Path,long Length,string Digest);
    sealed record RestoreInfo(int Id,string Name,string Date);
    CancellationTokenSource recoveryTask;
    static bool IsInside(string parent,string child){
        var relative=Path.GetRelativePath(Path.GetFullPath(parent),Path.GetFullPath(child));
        return relative!=".."&&!relative.StartsWith(@"..\",StringComparison.Ordinal)&&!Path.IsPathRooted(relative);
    }
    static string SafeChild(string root,string relative){
        if(string.IsNullOrEmpty(relative)||Path.IsPathRooted(relative)||relative.Split('\\','/').Any(p=>p.Length==0||p.EndsWith('.')||p.EndsWith(' ')||
            p.IndexOfAny(Path.GetInvalidFileNameChars())!=-1||System.Text.RegularExpressions.Regex.IsMatch(p,@"(?i)^(con|prn|aux|nul|com\d|lpt\d)(\.|$)")))throw new InvalidDataException();
        var path=Path.GetFullPath(Path.Combine(root,relative));
        if(!IsInside(root,path))throw new InvalidDataException();
        return path;
    }
    static void CheckParents(string root,string path){
        while(!string.IsNullOrEmpty(path)&&IsInside(root,path)){
            if((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)throw new IOException(L("Verknüpfung oder Offline-Datei","Link or offline file","Lien ou fichier hors connexion"));
            if(string.Equals(root,path,StringComparison.OrdinalIgnoreCase))break;
            path=Path.GetDirectoryName(path);
        }
    }
    static string SafeCopy(string from,string destination,bool restore,CancellationToken cancel,Action<string> progress){
        string source=Path.TrimEndingDirectorySeparator(Path.GetFullPath(from));
        string target=Path.GetFullPath(destination);
        CheckParents(Path.GetPathRoot(source),source);CheckParents(Path.GetPathRoot(target),target);
        if(IsInside(source,target))throw new IOException(L("Wähle ein Ziel außerhalb des Quellordners.","Choose a destination outside the source folder.","Choisissez une destination hors du dossier source."));
        var name=(restore?"Guard-Restore-":"Guard-Backup-")+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..8];
        string stage=Path.Combine(target,name+".partial");
        string input=restore?Path.Combine(source,"Data"):source;
        string output=restore?stage:Path.Combine(stage,"Data");
        string manifest="Guard-Backup.jsonl";
        IEnumerable<CopyEntry> ReadIndex(){
            string index=Path.Combine(source,manifest);
            CheckParents(source,index);
            using var file=new StreamReader(index);
            if(file.ReadLine()!="Guard Backup 1")throw new InvalidDataException();
            int count=0;
            while(file.ReadLine() is string line){
                cancel.ThrowIfCancellationRequested();
                if(line=="END "+count&&file.EndOfStream)yield break;
                if(line.Length>65536)throw new InvalidDataException();
                var item=JsonSerializer.Deserialize<CopyEntry>(line);
                if(item?.Digest?.Length!=64||item.Length<0)throw new InvalidDataException();
                count++;yield return item;
            }
            throw new InvalidDataException();
        }
        IEnumerable<CopyEntry> Files(){
            var pending=new Stack<string>();pending.Push(input);
            while(pending.Count>0){
                string dir=pending.Pop();
                CheckParents(source,dir);
                foreach(var path in Directory.EnumerateFileSystemEntries(dir)){
                    cancel.ThrowIfCancellationRequested();CheckParents(source,path);
                    if(Directory.Exists(path)){pending.Push(path);continue;}
                    yield return new(Path.GetRelativePath(input,path),new FileInfo(path).Length,null);
                }
            }
        }
        if(Directory.Exists(stage))throw new IOException();
        Directory.CreateDirectory(output);
        int copied=0;var buffer=new byte[128*1024];
        using(var index=restore?null:new StreamWriter(new FileStream(Path.Combine(stage,manifest),FileMode.CreateNew,FileAccess.Write,FileShare.None))){
            index?.WriteLine("Guard Backup 1");
            var throttle=Stopwatch.StartNew();
            foreach(var item in restore?ReadIndex():Files()){
                cancel.ThrowIfCancellationRequested();
                string src=SafeChild(input,item.Path),dest=SafeChild(output,item.Path);
                CheckParents(source,src);
                using var file=new FileStream(src,FileMode.Open,FileAccess.Read,FileShare.Read);
                if(file.Length!=item.Length)throw new InvalidDataException();
                Directory.CreateDirectory(Path.GetDirectoryName(dest));CheckParents(stage,Path.GetDirectoryName(dest));
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                using(var writer=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    int n;while((n=file.Read(buffer))>0){
                        cancel.ThrowIfCancellationRequested();hash.AppendData(buffer,0,n);writer.Write(buffer,0,n);
                        if(throttle.ElapsedMilliseconds>250){progress(copied+"   ·   "+item.Path);throttle.Restart();}
                    }
                }
                var digest=Convert.ToHexString(hash.GetHashAndReset());
                if(restore&&digest!=item.Digest)throw new InvalidDataException(L("Prüfsumme stimmt nicht.","Checksum mismatch.","Empreinte différente."));
                index?.WriteLine(JsonSerializer.Serialize(item with { Digest=digest }));copied++;
            }
            if(copied==0)throw new InvalidDataException(L("Keine Dateien gefunden.","No files found.","Aucun fichier trouvé."));
            index?.WriteLine("END "+copied);
        }
        cancel.ThrowIfCancellationRequested();
        string final=Path.Combine(target,name);
        Directory.Move(stage,final);return final;
    }
    void RecoveryPage(Panel page){
        var backup=Surface(page);
        Text(backup,L("Ordnersicherung","Folder backup","Sauvegarde de dossier"),20,white);
        Text(backup,L("Kopiert reguläre Dateien mit SHA-256 in einen neuen Ordner. Sicherungen sind unverschlüsselt. Wähle einen vertrauenswürdigen Speicherort auf einem anderen Laufwerk.",
            "Copies regular files with SHA-256 into a new folder. Backups are unencrypted. Use a trusted location on another drive.",
            "Copie les fichiers avec SHA-256 dans un nouveau dossier. Les sauvegardes sont en clair. Choisissez un autre disque fiable."));
        var row=Add(backup,new WrapPanel());
        Button cancel=null;
        var state=Text(backup,"",13,mint);
        async Task Copy(bool restore){
            if(recoveryTask!=null||testing)return;
            var picker=new OpenFolderDialog{Title=restore?L("Guard-Backup-Ordner wählen","Choose Guard backup folder","Choisir une sauvegarde Guard"):L("Quellordner wählen","Choose source folder","Choisir la source")};
            if(picker.ShowDialog(this)!=true)return;
            string source=picker.FolderName;
            if(restore&&!File.Exists(Path.Combine(source,"Guard-Backup.jsonl"))){state.Text=L("Keine Guard-Sicherung.","Not a Guard backup.","Sauvegarde Guard introuvable.");return;}
            picker=new OpenFolderDialog{Title=L("Zielordner wählen","Choose destination","Choisir la destination")};
            if(picker.ShowDialog(this)!=true)return;
            string target=picker.FolderName;
            if(MessageBox.Show(this,source+"\n   ↓\n"+target+"\n\n"+L("In einen neuen Unterordner kopieren?","Copy to a new subfolder?","Copier dans un nouveau sous-dossier ?"),"Guard Recovery",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            using var cts=new CancellationTokenSource();recoveryTask=cts;
            cancel.Visibility=Visibility.Visible;row.IsEnabled=false;
            state.Text=L("Kopiervorgang läuft …","Copying …","Copie en cours…");
            try{
                var result=await Task.Run(()=>SafeCopy(source,target,restore,cts.Token,msg=>Dispatcher.Invoke(()=>state.Text=msg)));
                state.Text="✓  "+result;ShowAlert("Guard Recovery",Path.GetFileName(result));
            }catch(Exception e){
                state.Text=(e is OperationCanceledException?L("Abgebrochen.","Cancelled.","Annulé."):e.Message)+" "+
                    L("Unvollständige Kopien können im Ziel unter .partial liegen. Nicht verwenden.","Incomplete copies may remain in a .partial folder. Do not use them.","Une copie incomplète peut rester dans un dossier .partial. Ne l’utilisez pas.");
            }finally{cancel.Visibility=Visibility.Collapsed;recoveryTask=null;row.IsEnabled=true;}
        }
        Btn(row,L("Ordner sichern","Back up folder","Sauvegarder"),async()=>await Copy(false),true);
        Btn(row,L("Kopie wiederherstellen","Restore a copy","Restaurer une copie"),async()=>await Copy(true));
        cancel=Btn(backup,L("Abbrechen","Cancel","Annuler"),()=>recoveryTask?.Cancel());cancel.Visibility=Visibility.Collapsed;
        Text(backup,L("Beim Wiederherstellen wählst du den Guard-Backup-Ordner. Guard prüft die gespeicherten Prüfsummen und überschreibt keine Originale.",
        "Select the Guard backup folder to restore. Guard verifies the saved checksums and leaves originals untouched.",
        "Choisissez le dossier de sauvegarde. Guard vérifie les empreintes et conserve les originaux."),13);
        var win=Surface(page);
        Text(win,L("Windows-Wiederherstellung","Windows recovery","Restauration Windows"),20,white);
        Text(win,L("Windows verwaltet Systemwiederherstellungspunkte. Erstellen erfordert Systemschutz und Administratorrechte. Windows kann weitere Punkte innerhalb von 24 Stunden ablehnen.",
            "Windows manages restore points. Creating one requires system protection and administrator rights. Windows may limit creation to once per 24 hours.",
            "Windows gère les points de restauration. Leur création nécessite la protection système et des droits administrateur. Windows peut limiter la création à un point par jour."),13);
        var commands=Add(win,new WrapPanel());
        var status=Text(win,"",13,mint);
        var rows=Stack(win);
        Btn(commands,L("Punkte anzeigen","Show points","Afficher les points"),async()=>{
            if(testing)return;commands.IsEnabled=false;rows.Children.Clear();status.Text="…";
            try{
                var json=await Run(@"$r=@(Get-ComputerRestorePoint | Sort-Object SequenceNumber -Descending | Select-Object -First 30 | ForEach-Object {[pscustomobject]@{Id=[int]$_.SequenceNumber;Name=[string]$_.Description;Date=$_.ConvertToDateTime($_.CreationTime).ToString('dd.MM.yyyy HH:mm')}});ConvertTo-Json -InputObject $r -Compress");
                var items=JsonSerializer.Deserialize<RestoreInfo[]>(json);
                status.Text=items.Length==0?L("Keine Einträge.","No entries.","Aucune entrée."):"";
                foreach(var item in items)Text(rows,item.Date+"    ·    "+item.Name);
            }catch{status.Text=L("Öffne die Windows-Verwaltung, um die Punkte anzuzeigen.","Open Windows recovery to view the points.","Ouvrez la restauration Windows pour voir les points.");}
            finally{commands.IsEnabled=true;}
        });
        Btn(commands,L("Punkt erstellen","Create point","Créer un point"),async()=>{
            if(testing||MessageBox.Show(this,L("Jetzt einen Windows-Wiederherstellungspunkt erstellen?","Create a Windows restore point now?","Créer un point de restauration Windows ?"),"Guard Recovery",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            commands.IsEnabled=false;
            try{
                const string script="$ErrorActionPreference='Stop';try{$id='Guard '+[guid]::NewGuid().ToString('N').Substring(0,8);Checkpoint-Computer -Description $id -RestorePointType MODIFY_SETTINGS -WarningAction Stop;if(Get-ComputerRestorePoint | Where-Object Description -eq $id){exit 0};exit 2}catch{exit 1}";
                var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")){
                    UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory,Arguments="-NoProfile -NonInteractive -Command \""+script+"\""};
                using var p=Process.Start(start);status.Text="…";await p.WaitForExitAsync();
                if(p.ExitCode!=0)throw new IOException();
                status.Text=L("Wiederherstellungspunkt erstellt.","Restore point created.","Point de restauration créé.");ShowAlert("Guard Recovery",status.Text);
            }catch{status.Text=L("Erstellung nicht bestätigt. Prüfe den Windows-Systemschutz.","Creation not confirmed. Check Windows system protection.","Création non confirmée. Vérifiez la protection système.");}
            finally{commands.IsEnabled=true;}
        });
        Btn(commands,L("Windows-Verwaltung ↗","Manage in Windows ↗","Gérer dans Windows ↗"),()=>Launch(Path.Combine(Environment.SystemDirectory,"SystemPropertiesProtection.exe")));
    }
    internal static void VerifyRecovery(string root){
        string src=Directory.CreateDirectory(Path.Combine(root,"recovery","a")).Parent.FullName;
        File.WriteAllText(Path.Combine(src,"a","test.bin"),"original");
        var backup=SafeCopy(src,root,false,default,_=>{});
        var result=SafeCopy(backup,root,true,default,_=>{});
        if(File.ReadAllText(Path.Combine(result,"a","test.bin"))!="original")throw new Exception("Recovery");
        File.WriteAllText(Path.Combine(backup,"Data","a","test.bin"),"modified");
        try{SafeCopy(backup,root,true,default,_=>{});throw new Exception("Digest");}catch(InvalidDataException){}
        foreach(var path in new[]{@"..\outside","C:\\system",@"x\NUL","folder/file:ads"})try{SafeChild(root,path);throw new Exception("Unsafe path");}catch(InvalidDataException){}
    }
}
