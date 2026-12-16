using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using R=System.Security.Cryptography.RandomNumberGenerator;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text;
partial class Guard:Window{
static async Task<string> Run(string script,string target=null){
var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")){
UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
foreach(var arg in new[]{"-NoLogo","-NoProfile","-NonInteractive","-Command","[Console]::OutputEncoding=[System.Text.UTF8Encoding]::new($false);$ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue';"+script})info.ArgumentList.Add(arg);
if(target!=null)info.Environment["GUARD_TARGET"]=target;
using var proc=Process.Start(info);
var output=proc.StandardOutput.ReadToEndAsync();var error=proc.StandardError.ReadToEndAsync();
await proc.WaitForExitAsync();var err=await error;
if(proc.ExitCode!=0||err.Trim()!="")throw new Exception(err.Trim()==""?L("Defender hat den Vorgang abgebrochen.","Defender canceled the operation.","Defender a annulé l’opération."):err.Trim());
return (await output).Trim();}
const string status=@"$s=Get-MpComputerStatus;if(!$s){throw 'Kein Status'};$fw=$null;$cfa=$null;$active=$null;try{$active=@(Get-MpThreat -ErrorAction Stop | Where-Object IsActive | ForEach-Object {$_.ThreatName})}catch{};try{$profiles=@(Get-NetFirewallProfile -PolicyStore ActiveStore -ErrorAction Stop);if($profiles.Count -ge 3){$fw=(@($profiles|Where-Object {$_.Enabled -ne 'True'}).Count -eq 0)}}catch{};try{$mode=(Get-MpPreference -ErrorAction Stop).EnableControlledFolderAccess;if($null -ne $mode){$cfa=([int]$mode -eq 1)}}catch{};[pscustomobject]@{fw=$fw;cfa=$cfa;av=$s.AntivirusEnabled;rt=$s.RealTimeProtectionEnabled;old=$(if($s.AntivirusSignatureVersion){$s.DefenderSignaturesOutOfDate});version=$s.AntivirusSignatureVersion;updated=[string]$(if($s.AntivirusSignatureLastUpdated){$s.AntivirusSignatureLastUpdated.ToString('dd.MM.yyyy HH:mm')});quick=$(if($s.QuickScanEndTime){$s.QuickScanEndTime.ToString('dd.MM.yyyy HH:mm')});full=$(if($s.FullScanEndTime){$s.FullScanEndTime.ToString('dd.MM.yyyy HH:mm')});active=$active} | ConvertTo-Json -Compress";
static string history=>@"Get-MpThreatDetection | Sort-Object InitialDetectionTime -Descending | Select-Object -First 12 | ForEach-Object { $_.InitialDetectionTime.ToString('dd.MM.yyyy HH:mm')+'   /   ID '+$_.ThreatID+'   /   "+L("Aktion erfolgreich","Action successful","Action réussie")+"   '+$(if($_.ActionSuccess){'"+L("Ja","Yes","Oui")+"'}else{'"+L("Nein","No","Non")+"'}) }";
const string custom="Start-MpScan -ScanType CustomScan -ScanPath $env:GUARD_TARGET";

    bool busy;
    ProgressBar progress;
    TextBlock feedback, log, stamp, heading, details, version, updated, lastQuick, lastFull;
    Border notice;
    readonly List<Button> actions = new();
    readonly DispatcherTimer fade = new() { Interval=TimeSpan.FromSeconds(9) };
    static void Launch(string uri) {
        try { Process.Start(new ProcessStartInfo(uri){UseShellExecute=true}); }
        catch { MessageBox.Show(L("Bitte Windows-Sicherheit über das Startmenü öffnen.","Open Windows Security from the Start menu.","Ouvrez Sécurité Windows dans le menu Démarrer.")); }
    }
    void ShowState(string json) {
        var j=JsonSerializer.Deserialize<JsonElement>(json);
        bool On(string name)=>j.GetProperty(name).ValueKind==JsonValueKind.True;
        string Value(string key,string alt=null) {
            alt??=L("Keine Angabe","No data","Aucune donnée");
            var raw=j.GetProperty(key);
            if(raw.ValueKind!=JsonValueKind.String)return alt;
            string v=raw.GetString();
            return string.IsNullOrWhiteSpace(v)||v.Contains(".0001 ") ? alt : v;
        }
        var active=j.GetProperty("active");
        var threats=active.ValueKind==JsonValueKind.Array?active.EnumerateArray().Select(x=>x.ToString()).ToArray():Array.Empty<string>();
        bool partial=active.ValueKind!=JsonValueKind.Array||new[]{"av","rt","old"}.Any(k=>j.GetProperty(k).ValueKind is not (JsonValueKind.True or JsonValueKind.False));
        bool ok=!partial&&On("av")&&On("rt")&&!On("old")&&threats.Length==0;
        if(!testing&&threats.Length>0&&heading.Text!=L("Aktive Bedrohungen","Active threats","Menaces actives"))
            ShowAlert(L("Defender meldet aktive Bedrohungen","Defender reports active threats","Defender signale des menaces actives"),string.Join(", ",threats));
        assistantThreats=threats;
        ApplyScore(j);ShowShield(ok);
        heading.Text=threats.Length>0?L("Aktive Bedrohungen","Active threats","Menaces actives"):ok?L("Echtzeitschutz aktiv","Real-time protection on","Protection en temps réel active"):L("Schutz überprüfen","Check protection","Vérifiez la protection");
        details.Text=threats.Length>0 ? LI($"Aktive Funde {threats.Length}   ·   Details im Schutzverlauf",$"Active threats {threats.Length}   ·   See protection history",$"Menaces actives {threats.Length}   ·   Voir l’historique")
            : partial?L("Defender hat nicht alle Schutzdaten geliefert. Öffne den Sicherheitscheck.","Some Defender data is missing. Open Security check.","Données Defender incomplètes. Ouvrez le bilan de sécurité.")
            : !On("av")?L("Antivirus ist deaktiviert.","Antivirus is turned off.","L’antivirus est désactivé.") : !On("rt")?L("Der Echtzeitschutz ist deaktiviert.","Real-time protection is turned off.","La protection en temps réel est désactivée.")
            : On("old")?L("Die Virensignaturen sind veraltet.","Signatures are out of date.","Les signatures sont obsolètes."):L("Antivirus aktiv     ·     Keine aktiven Funde","Antivirus on     ·     No active threats reported","Antivirus actif     ·     Aucune menace active signalée");
        version.Text=Value("version");
        updated.Text=Value("updated",L("Zeitpunkt unbekannt","Time unknown","Date inconnue"));
        lastQuick.Text=Value("quick");
        lastFull.Text=Value("full");
        stamp.Text=L("Stand  ","As of  ","À  ")+DateTime.Now.ToString("HH:mm:ss");RefreshWidget();AutoReport();
    }

    void Busy(bool value) {
        busy=value;
        foreach(var b in actions)b.IsEnabled=!value;
        progress.IsIndeterminate=value;
        progress.Visibility=value?Visibility.Visible:Visibility.Collapsed;
    }
    void Notify(string message,bool error=false) {
        fade.Stop();
        explainNotice.Visibility=error&&!string.IsNullOrWhiteSpace(message)?Visibility.Visible:Visibility.Collapsed;
        feedback.Text=message;
        feedback.ToolTip=message;
        feedback.Foreground=C(error?"#FFCA9B":mint);
        notice.Visibility=string.IsNullOrEmpty(message)?Visibility.Collapsed:Visibility.Visible;
        if(!busy&&!error&&message.Length>0)fade.Start();
    }
    async Task Work(string label,string script=null,string path=null,bool quiet=false) {
        if(busy)return;
        Busy(true);
        bool scan=script!=null&&script.StartsWith("Start-MpScan",StringComparison.Ordinal);
        if(!quiet)Notify(label+" …"+(scan&&path!=null?"   "+path:""));
        bool querying=script==null;
        string result="";
        try {
            if(script!=null){
                var response=await Run(script,path);
                if(script==history)log.Text=response.Length==0?L("Defender hat keine Einträge zurückgegeben.","Defender returned no entries.","Defender n’a renvoyé aucune entrée."):response;
                result=label+L(" abgeschlossen."," completed."," terminé.");
                if(scan)RecordScan(label,L("Prüfung abgeschlossen","Scan completed","Analyse terminée")+(path!=null?" · "+Path.GetFileName(path):"")+L(" · Funde im Defender-Verlauf prüfen."," · Check detections in Defender history."," · Consultez l’historique de Defender."));
            }
            querying=true;
            bool retry=heading.Text==L("Status unbekannt","Unknown status","État inconnu");
            ShowState(await Run(status));
            Busy(false);
            if(!quiet||retry)
                Notify(script==null?"":result);
        } catch(Exception e) {
            if(!querying&&scan)RecordScan(label,L("Prüfung fehlgeschlagen","Scan failed","Échec de l’analyse"));
            if(querying){
                assistantThreats=Array.Empty<string>();ApplyScore(default);ShowShield(null);
                heading.Text=L("Status unbekannt","Unknown status","État inconnu");
                details.Text=L("Keine aktuelle Rückmeldung von Microsoft Defender.","No recent response from Microsoft Defender.","Aucune réponse récente de Microsoft Defender.");
                stamp.Text=L("Keine Verbindung","Disconnected","Hors connexion");
                version.Text=updated.Text=lastQuick.Text=lastFull.Text="–";
            }
            Busy(false);
            Notify((result+" "+(querying?L("Statusabfrage","Status check","État de la protection"):label)+L(" fehlgeschlagen. "," failed. "," en échec. ")+e.Message).Trim(),true);
        }
    }

    readonly bool testing;
    Guard(bool test=false,string language=null) {
        testing=test;
        if(!testing){
            prefs=ReadSetting<Preferences>(Path.Combine(dataFolder,"Guard12.json"));
            activity=ReadSetting<List<LogEvent>>(Path.Combine(dataFolder,"Verlauf.json")).Where(e=>e?.Label!=null&&e.Description!=null).Take(250).ToList();
        }
        locale=LanguageId(language??prefs.Language);
        if(testing)prefs.Language=locale;
        SetColors();
        if(test)rulesFile=Path.Combine(Environment.CurrentDirectory,"work",Guid.NewGuid().ToString("N"),"test.json");
        BuildWindow();UpdateMotion();
        fade.Tick+=(_,_)=>{fade.Stop();notice.Visibility=Visibility.Collapsed;};
        if(test)return;
        Loaded+=(_,_)=>{Welcome();InstallTray();StartGameMonitor();RunMetrics();BeginWatches();StartProtection();StartPrivacy();StartPerformance();StartUpdates();};
        Closed+=(_,_)=>{vtStop?.Cancel();vtPassword.Clear();widget?.Close();};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMinutes(2)};
        timer.Tick+=async(_,_)=>await Work(L("Statusabfrage","Status check","État de la protection"),quiet:true);
        Loaded+=async(_,_)=>{timer.Start();await Work(L("Statusabfrage","Status check","État de la protection"),quiet:true);};
        Closing+=(_,e)=>{
            if(recoveryTask!=null){e.Cancel=true;Notify(L("Bitte warte auf Guard Recovery oder brich die Kopie ab.","Please wait for Guard Recovery or cancel the copy.","Attendez Guard Recovery ou annulez la copie."),true);return;}
            if(stop!=null) {
                e.Cancel=true;
                if(MessageBox.Show(this,L("Dateiprüfung abbrechen? Guard bleibt geöffnet.","Cancel the file check? Guard will stay open.","Annuler la vérification ? Guard restera ouvert."),"Guard",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                    stop?.Cancel();
            } else if(busy&&notice.IsVisible)
                e.Cancel=MessageBox.Show(this,L("Guard schließen? Ein Defender-Vorgang kann im Hintergrund weiterlaufen.","Close Guard? Defender may continue running in the background.","Fermer Guard ? Defender peut continuer en arrière-plan."),"Guard",MessageBoxButton.YesNo)!=MessageBoxResult.Yes;
        };
    }
[STAThread] static int Main(string[] args){
if(args.Contains("--test")){
try{
var root=Path.Combine(Environment.CurrentDirectory,"work","guardtest"+Guid.NewGuid().ToString("N"));
var dir=Directory.CreateDirectory(Path.Combine(root,"files")).FullName;
Directory.CreateDirectory(Path.Combine(dir,"a"));
var f=Path.Combine(dir,"a","example");File.WriteAllText(f,"test");File.WriteAllText(f+"2","old");
var dest=Path.Combine(root,"reports");
Walk([dir],dest,"Test",default,_=>{});
File.WriteAllText(f,"changed");File.Move(f+"2",Path.Combine(dir,"a.new"));
var result=Walk([dir],dest,"Test",default,_=>{});
try{Walk([dir],dest,"Cancel",new System.Threading.CancellationToken(true),_=>{});return 6;}catch(OperationCanceledException){}
if(!result.Contains("1 geändert · 1 neu · 1 nicht wiedergefunden"))return 5;
VerifyRules(root);
CheckSchedule();
VerifyMonitor(root);
VerifyMaintenance(root);
VerifyAnalysis(root);
VerifyProtection(root);VerifyHardware(root);VerifyPrivacy(root);VerifyRecovery(root);VerifyPerformance(root);VerifyVault(root);VerifyTimeline();
VirusTotalKey.SelfTest(root);
VirusTotalClient.SelfTest();
VtSubmission.SelfTest();
VerifyUploadGuard(f);
VirusTotalHash.SelfTest(root);
if(args.Contains("--large"))VirusTotalHash.LargeTest(root);
var w=new Guard(true);w.VerifyWatcher(root);
if(!args.Contains("--offline")){w.ShowState(Run(status).GetAwaiter().GetResult()); Run(history).GetAwaiter().GetResult();}
else{w.heading.Text="Status nicht abgefragt";w.details.Text="Offline-Vorschau · Keine Defender-Abfrage";w.stamp.Text="Vorschau";}
w.VerifyCenter(root);w.VerifyAssistant();w.VerifyLayout();
foreach(var tag in new[]{"en","fr"}){var preview=new Guard(true,tag);preview.VerifyLanguage(tag);}
VerifyExtraLanguages();return 0;}catch(Exception ex){File.WriteAllText("work/guard12-test-error.txt",ex.ToString());return 91;}}
using var mutex=new System.Threading.Mutex(true,@"Local\EviLLCFW_Guard_12",out bool first);
using var request=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,@"Local\EviLLCFW_Show_12");
if(!first){request.Set();return 0;}
var app=new Application();
var guard=new Guard();
var registered=System.Threading.ThreadPool.RegisterWaitForSingleObject(request,(_,_)=>guard.Dispatcher.InvokeAsync(()=>guard.RestoreWindow()),null,-1,false);
int exitCode=app.Run(guard);registered.Unregister(null);mutex.ReleaseMutex();mutex.Dispose();
if(guard.reopen){try{Process.Start(new ProcessStartInfo(Environment.ProcessPath){UseShellExecute=false});}catch{MessageBox.Show(L("Bitte Guard erneut öffnen.","Please reopen Guard.","Veuillez relancer Guard."));}}
return exitCode;}
}
