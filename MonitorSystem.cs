using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

partial class Guard
{
    sealed record MonProcess(int Id,string Name,long Ram,long Start,double? Total,double? Cpu);
    static double? MonitorCpu(double? previous,double? current,double elapsed,int cores)
        =>previous.HasValue&&current.HasValue&&current>=previous&&elapsed>0&&cores>0
            ?Math.Clamp((current.Value-previous.Value)*100/(elapsed*cores),0,100):null;

    static MonProcess[] ReadMonProcesses(Dictionary<int,MonProcess> old,double elapsed)
    {
        var list=new List<MonProcess>();
        foreach(var p in Process.GetProcesses())using(p){
            try{
                if(p.Id==0)continue;
                int id=p.Id;string name=p.ProcessName;long ram=p.WorkingSet64;
                long start=0;double? total=null,cpu=null;
                try{start=p.StartTime.Ticks;total=p.TotalProcessorTime.TotalSeconds;}catch{}
                if(start!=0&&old.TryGetValue(id,out var prior)&&prior.Start==start)
                    cpu=MonitorCpu(prior.Total,total,elapsed,Environment.ProcessorCount);
                list.Add(new(id,name,ram,start,total,cpu));
            }catch{ /* Process terminated or inaccessible. */ }
        }
        return list.ToArray();
    }
    static string SignMonitorProcess(MonProcess entry)
    {
        using var p=Process.GetProcessById(entry.Id);
        if(entry.Start==0||p.StartTime.Ticks!=entry.Start)throw new InvalidOperationException();
        return p.MainModule?.FileName??throw new InvalidOperationException();
    }
    void ProcessesPage(StackPanel page)
    {
        var card=Surface(page);
        var bar=Add(card,new DockPanel());
        Button pause=null;
        bool paused=false;
        var prior=new Dictionary<int,MonProcess>();
        long saved=0;
        pause=MonitorSmall(bar,L("Pausieren","Pause","Pause"),()=>{
            paused=!paused;saved=0;
            pause.Content=paused?L("Fortsetzen","Resume","Reprendre"):L("Pausieren","Pause","Pause");
        });
        DockPanel.SetDock(pause,Dock.Right);
        var info=Text(bar,L("Laufende Prozesse","Running processes","Processus en cours"),19,white);
        Text(card,L("CPU-Anteil über alle Kerne · RAM als Arbeitssatz · Aktualisierung alle 3 Sekunden","CPU across all cores · RAM as working set · Refreshes every 3 seconds","CPU sur tous les cœurs · RAM résidente · Actualisation toutes les 3 secondes"),13);
        var result=Text(card,"",13,mint);result.Visibility=Visibility.Collapsed;
        int request=0;
        async void Inspect(MonProcess selected){
            int turn=++request;
            result.Visibility=Visibility.Visible;
            string label=selected.Name+" · PID "+selected.Id;
            result.Text=label+L(" · Signatur wird geprüft …"," · Verifying signature…"," · Vérification de la signature…");
            try{
                string path=await Task.Run(()=>SignMonitorProcess(selected));
                string json=await Run(@"$s=Get-AuthenticodeSignature -LiteralPath $env:GUARD_TARGET;
                    $subject=if($s.SignerCertificate){$s.SignerCertificate.GetNameInfo('SimpleName',$false)}else{''};
                    [pscustomobject]@{state=[string]$s.Status;publisher=$subject} | ConvertTo-Json -Compress",path);
                if(turn!=request)return;
                using var doc=JsonDocument.Parse(json);
                string publisher=doc.RootElement.GetProperty("publisher").GetString();
                string description=doc.RootElement.GetProperty("state").GetString() switch{
                    "Valid"=>L("Signatur gültig","Valid signature","Signature valide"),"NotSigned"=>L("Nicht signiert","Unsigned","Non signé"),"HashMismatch"=>L("Datei verändert","File changed","Fichier modifié"),
                    "NotTrusted"=>L("Nicht vertrauenswürdig","Untrusted","Non fiable"),"NotSupportedFileFormat"=>L("Format nicht unterstützt","Unsupported format","Format non pris en charge"),
                    _=>L("Status unbekannt","Unknown status","État inconnu")};
                result.Text=label+" · "+description+L(" · Herausgeber: "," · Publisher: "," · Éditeur : ")+(string.IsNullOrWhiteSpace(publisher)?L("unbekannt","unknown","inconnu"):publisher)+"\n"+path;
            }catch{if(turn==request)result.Text=label+L(" · Nicht prüfbar. Der Prozess wurde beendet oder der Zugriff ist eingeschränkt."," · Verification unavailable. The process exited or access is restricted."," · Vérification impossible. Processus terminé ou accès restreint.");}
        }
        var grid=new MonitorTable<MonProcess>(card,L("Name / PID","Name / PID","Nom / PID"),
            [L("Prozess","Process","Processus"),"PID","CPU","RAM"],[3,1.15,1.1,1.6,1.3],
            x=>x.Name+" "+x.Id,
            (x,i)=>i switch{0=>x.Name,1=>x.Id,2=>x.Cpu,_=>x.Ram},
            (x,i)=>i switch{0=>x.Name,1=>x.Id.ToString(),2=>x.Cpu is double v?v.ToString("N1")+" %":"–",_=>MonitorBytes(x.Ram)},
            10,2,true,Inspect);
        Text(card,L("Ein Strich bedeutet, dass noch kein Messwert vorliegt. Vor der Signaturwahl kannst du die Sortierung pausieren.","A dash means no reading yet. Pause sorting before selecting a signature.","Un tiret indique une valeur indisponible. Vous pouvez suspendre le tri avant de sélectionner une signature."),12);
        MonitorPolling(page,3,async()=>{
            if(paused)return;
            long time=Stopwatch.GetTimestamp();
            var before=prior;
            double seconds=saved==0?0:Stopwatch.GetElapsedTime(saved,time).TotalSeconds;
            var data=await Task.Run(()=>ReadMonProcesses(before,seconds));
            if(!page.IsVisible||paused||WindowState==WindowState.Minimized)return;
            saved=time;prior=data.ToDictionary(x=>x.Id);
            info.Text=LI($"{data.Length} Prozesse   ·   {DateTime.Now:HH:mm:ss}",$"{data.Length} processes   ·   {DateTime.Now:HH:mm:ss}",$"{data.Length} processus   ·   {DateTime.Now:HH:mm:ss}");
            grid.Replace(data);
        },()=>{saved=0;});
    }

    sealed record MonStartup(string Name,string Scope,string Source,string Target);
    // Keep launch arguments out of the list: they sometimes include private data.
    static string MonitorExecutable(string command)
    {
        string text=command.Trim();
        if(text.StartsWith('"')){
            var end=text.IndexOf('"',1);return end>1?text[1..end]:"–";
        }
        int ext=text.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);
        int split=text.IndexOfAny([' ','\t']);
        if(ext>=0&&(split<0||ext<split||text.StartsWith(@"C:\Program Files",StringComparison.OrdinalIgnoreCase)))
            return text[..(ext+4)];
        return split<0?text:text[..split];
    }
    static (List<MonStartup> Items,int Errors) ReadMonStartup()
    {
        List<MonStartup> list=[];int errors=0;
        foreach(var scope in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
        foreach(var view in scope==RegistryHive.CurrentUser?new[]{RegistryView.Registry64}:new[]{RegistryView.Registry64,RegistryView.Registry32})
        foreach(string area in new[]{"Run","RunOnce"}){
            try{
                using var rootKey=RegistryKey.OpenBaseKey(scope,view);
                using var key=rootKey.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\"+area,false);
                if(key==null)continue;
                foreach(string id in key.GetValueNames()){
                    string raw=key.GetValue(id) as string;
                    if(string.IsNullOrWhiteSpace(raw))continue;
                    list.Add(new(id,scope==RegistryHive.CurrentUser?L("Mein Konto","My account","Mon compte"):L("Alle Konten","All accounts","Tous les comptes"),
                        area+(view==RegistryView.Registry32?L(" (32 Bit)"," (32-bit)"," (32 bits)"):""),MonitorExecutable(raw)));
                }
            }catch{errors++;}
        }
        foreach(var location in new[]{Environment.SpecialFolder.Startup,Environment.SpecialFolder.CommonStartup}){
            try{
                string folder=Environment.GetFolderPath(location);
                if(folder.Length==0)continue;
                foreach(var f in Directory.EnumerateFiles(folder)){
                    if(string.Equals(Path.GetFileName(f),"desktop.ini",StringComparison.OrdinalIgnoreCase))continue;
                    list.Add(new(Path.GetFileName(f),location==Environment.SpecialFolder.Startup?L("Mein Konto","My account","Mon compte"):L("Alle Konten","All accounts","Tous les comptes"),L("Startordner","Startup folder","Démarrage"),f));
                }
            }catch{errors++;}
        }
        return (list,errors);
    }

    void StartupPage(StackPanel page)
    {
        var card=Surface(page);
        var head=Add(card,new DockPanel());
        DockPanel.SetDock(MonitorSmall(head,L("In Windows verwalten ↗","Manage in Windows ↗","Gérer dans Windows ↗"),()=>Launch("ms-settings:startupapps")),Dock.Right);
        var info=Text(head,L("Autostarteinträge","Startup entries","Entrées de démarrage"),19,white);
        Text(card,L("Run, RunOnce und die Autostartordner für dein Konto und alle Benutzer. Den Aktivierungsstatus und weitere Apps findest du in Windows.","Run, RunOnce and startup folders for your account and all users. Check Windows for enabled apps and additional entries.","Run, RunOnce et dossiers de démarrage de votre compte et de tous les utilisateurs. Consultez Windows pour voir les applications activées et les autres entrées."),13);
        var grid=new MonitorTable<MonStartup>(card,L("Suchen","Search","Rechercher"),[L("Name","Name","Nom"),L("Konto","Account","Compte"),L("Quelle","Source","Source"),L("Datei / Verknüpfung","File / shortcut","Fichier / raccourci")],
            [2.4,1.5,1.7,3.3],x=>x.Name+" "+x.Target+" "+x.Scope+" "+x.Source,
            (x,i)=>i switch{0=>x.Name,1=>x.Scope,2=>x.Source,_=>x.Target},
            (x,i)=>i switch{0=>x.Name,1=>x.Scope,2=>x.Source,_=>x.Target});
        bool loading=false;
        async Task Read(){
            if(loading)return;
            loading=true;
            try{
                var found=await Task.Run(ReadMonStartup);
                info.Text=LI($"{found.Items.Count} Einträge",$"{found.Items.Count} entries",$"{found.Items.Count} entrées")+(found.Errors>0?LI($" · {found.Errors} Quellen nicht lesbar",$" · {found.Errors} sources unavailable",$" · {found.Errors} sources indisponibles"):"");
                grid.Replace(found.Items);
            }catch{info.Text=L("Autostart nicht lesbar","Startup entries unavailable","Entrées de démarrage indisponibles");}
            finally{loading=false;}
        }
        MonitorSmall(Stack(card,true),L("Neu laden","Reload","Actualiser"),async()=>await Read());
        if(!testing)page.IsVisibleChanged+=async(_,_)=>{if(page.IsVisible)await Read();};
    }
}
