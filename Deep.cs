using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
partial class Guard{
CancellationTokenSource stop;
static string reports=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Guard","Berichte");
static string Walk(string[] roots,string folder,string id,CancellationToken token,Action<string> update,Rule[] exclusions=null){
exclusions??=[];
bool Excluded(string path)=>Array.Exists(exclusions,r=>r.Matches(path));
Directory.CreateDirectory(folder);
var reference=Path.Combine(folder,id+".sha256");
var temp=reference+Guid.NewGuid().ToString("N")+".tmp";
var report=Path.Combine(folder,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+id+".txt");
using var log=new StreamWriter(new FileStream(report,FileMode.CreateNew,FileAccess.Write,FileShare.Read));
log.AutoFlush=true;
bool compare=File.Exists(reference);
log.WriteLine(LI($"{DateTime.Now}   {string.Join(", ",roots)}   SHA-256   Vergleich: {compare}",$"{DateTime.Now}   {string.Join(", ",roots)}   SHA-256   Comparison: {compare}",$"{DateTime.Now}   {string.Join(", ",roots)}   SHA-256   Comparaison : {compare}"));
foreach(var rule in exclusions)log.WriteLine(LI($"AUSSCHLUSS\t{(rule.Folder?"Ordner":"Datei")}\t{rule.Target}",$"EXCLUSION\t{(rule.Folder?L("Ordner","Folder","Dossier"):L("Datei","File","Fichier"))}\t{rule.Target}",$"EXCLUSION\t{(rule.Folder?"Dossier":"Fichier")}\t{rule.Target}"));
long excluded=0,count=0,skip=0,diff=0,added=0,missing=0,total=0;
string Summary()=>LI($"{count:N0} gelesen · {total/1073741824.0:N2} GiB · {skip:N0} ausgelassen · {excluded:N0} ausgeschlossen · {diff:N0} geändert · {added:N0} neu · {missing:N0} nicht wiedergefunden",$"{count:N0} read · {total/1073741824.0:N2} GiB · {skip:N0} skipped · {excluded:N0} excluded · {diff:N0} changed · {added:N0} new · {missing:N0} missing",$"{count:N0} lus · {total/1073741824.0:N2} Gio · {skip:N0} ignorés · {excluded:N0} exclus · {diff:N0} modifiés · {added:N0} nouveaux · {missing:N0} introuvables");
void Issue(string path,string reason){skip++;log.WriteLine(LI($"ÜBERSPRUNGEN\t{path}\t{reason}",$"SKIPPED\t{path}\t{reason}",$"IGNORÉ\t{path}\t{reason}"));}
byte[] buffer=new byte[512*1024];
var watch=Stopwatch.StartNew();
try{
using(var output=new StreamWriter(new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))){
using var old=compare?File.OpenText(reference):null;
string prior=old?.ReadLine();
void Missing(){
    token.ThrowIfCancellationRequested();
    var key=prior[65..];
    if(!Excluded(key)){missing++;log.WriteLine(L("NICHT WIEDERGEFUNDEN\t","MISSING\t","INTROUVABLE\t")+key);}
    prior=old.ReadLine();
}
var pending=new Stack<string>();void Visit(string path){
token.ThrowIfCancellationRequested();
if(Excluded(path)&&(!Directory.Exists(path)||Array.Exists(exclusions,r=>r.Folder&&r.Matches(path)))){excluded++;log.WriteLine(L("AUSGESCHLOSSEN\t","EXCLUDED\t","EXCLU\t")+path);return;}
if(string.Equals(path,folder,StringComparison.OrdinalIgnoreCase)){Issue(path,L("Eigene Prüfberichte","Guard scan reports","Rapports de Guard"));return;}
if(watch.ElapsedMilliseconds>350){update(Summary()+"\n"+path);watch.Restart();}
string[] children=null;string hash=null;
try{
var a=File.GetAttributes(path);
if((a&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0){Issue(path,L("Verknüpfung oder Offline-Datei","Link or offline file","Lien ou fichier hors connexion"));return;}
if(a.HasFlag(FileAttributes.Directory)){
children=Directory.GetFileSystemEntries(path);
Array.Sort(children,StringComparer.Ordinal);
}else{
var before=File.GetLastWriteTimeUtc(path);
using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,4096,FileOptions.SequentialScan);
long size=f.Length,read=0;
using var h=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
while(read<size){
token.ThrowIfCancellationRequested();
int n=f.Read(buffer,0,(int)Math.Min(buffer.Length,size-read));
if(n==0)throw new IOException(L("Unerwartetes Dateiende","Unexpected end of file","Fin de fichier inattendue"));
h.AppendData(buffer,0,n);read+=n;total+=n;
if(watch.ElapsedMilliseconds>=300){update(Summary()+"\n"+path+"   ·   "+(100d*read/size).ToString("0.0")+" %");watch.Restart();}}
if(f.Length!=size||File.GetLastWriteTimeUtc(path)!=before){Issue(path,L("Während des Lesens geändert","Changed while reading","Modifié pendant la lecture"));return;}
hash=Convert.ToHexString(h.GetHashAndReset());
}}
catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Security.SecurityException){Issue(path,e.Message);return;}
if(children!=null){for(int i=children.Length-1;i>=0;i--)pending.Push(children[i]);return;}
count++;
if(compare){
while(prior!=null&&string.CompareOrdinal(prior[65..].Replace('\\','\u0001'),path.Replace('\\','\u0001'))<0)Missing();
if(prior!=null&&prior[65..]==path){
if(prior[..64]!=hash){diff++;log.WriteLine(L("GEÄNDERT\t","CHANGED\t","MODIFIÉ\t")+path);}
prior=old.ReadLine();}
else{added++;log.WriteLine(L("NEU\t","NEW\t","NOUVEAU\t")+path);}}
output.WriteLine(hash+"\t"+path);}
foreach(var r in roots.OrderBy(x=>x,StringComparer.Ordinal)){pending.Push(r);while(pending.Count>0)Visit(pending.Pop());}
while(prior!=null)Missing();}
token.ThrowIfCancellationRequested();
if(count>0&&!compare)File.Move(temp,reference);
var summary=Summary()+(compare?L("\nVergleich mit der ersten Messung.","\nCompared with the first reading.","\nComparaison avec la première lecture."):count>0?L("\nErste Messung als Referenz gespeichert.","\nInitial reading saved as the baseline.","\nPremière lecture enregistrée comme référence."):L("\nKeine Referenz erstellt.","\nNo baseline created.","\nAucune référence créée."));
log.WriteLine(summary);return summary;
}catch(OperationCanceledException){log.WriteLine(L("ABGEBROCHEN ","CANCELLED ","ANNULÉ ")+Summary());throw;}
finally{if(File.Exists(temp))File.Delete(temp);}}
void Diagnostics(StackPanel parent){
var p=Surface(parent);Chip(p,icons[2],2,44).HorizontalAlignment=HorizontalAlignment.Left;Text(p,L("Dateien vergleichen","Compare files","Comparer des fichiers"),21,"White");
Text(p,L("Guard liest zugängliche Dateien und vergleicht ihre SHA-256-Prüfsummen mit der ersten Messung. Änderungen sind kein Nachweis für Schadsoftware. Berichte bleiben lokal.","Guard reads accessible files and compares their SHA-256 hashes with the first reading. Changes alone do not prove malware is present. Reports stay on this device.","Guard lit les fichiers accessibles et compare leurs empreintes SHA-256 à la première lecture. Un changement ne prouve pas la présence d’un logiciel malveillant. Les rapports restent sur cet appareil."));
var row=Stack(p,true);var info=Text(p,"",14,mint);info.MaxHeight=90;info.Visibility=Visibility.Collapsed;
var cancel=Btn(Stack(p,true),L("Abbrechen","Cancel","Annuler"),()=>stop?.Cancel());cancel.Visibility=Visibility.Collapsed;
async Task Check(string id,string[] roots){
if(busy)return;
ReloadRules();
var snapshot=rules;
var hint=ruleError==null?LI($"Aktive Guard-Ausschlüsse: {snapshot.Length}.",$"Active Guard exclusions: {snapshot.Length}.",$"Exclusions Guard actives : {snapshot.Length}."):L("Die Ausschlussliste ist nicht lesbar. Guard prüft ohne Ausschlüsse.","The exclusion list is unreadable. Guard will check all accessible files.","Liste des exclusions illisible. Guard vérifiera les fichiers sans exclusions.");
if(MessageBox.Show(this,L("Lesetest für ","Start a read test for ","Lancer une vérification en lecture de ")+string.Join(", ",roots)+L(" starten? ","? "," ? ")+hint+L(" Das kann Stunden dauern. Geschützte Pfade, Offline-Dateien und Verknüpfungen werden protokolliert. Keine Reparatur."," This may take hours. Protected paths, offline files and links will be logged. No repairs will be made."," L’opération peut durer plusieurs heures. Les chemins protégés, fichiers hors connexion et liens seront consignés. Aucune réparation ne sera effectuée."),"Guard",MessageBoxButton.YesNo)!=MessageBoxResult.Yes||busy)return;
Busy(true);row.IsEnabled=false;cancel.Visibility=Visibility.Visible;stop=new();
try{Notify(L("Dateiprüfung läuft …","Checking files…","Vérification des fichiers…"));info.Visibility=Visibility.Visible;info.Text=L("Starte …","Starting…","Démarrage…");
var token=stop.Token;
info.Text=await Task.Run(()=>Walk(roots,reports,id,token,s=>Dispatcher.Invoke(()=>info.Text=s),snapshot));
RecordScan(L("Dateiintegrität · ","File integrity · ","Intégrité des fichiers · ")+id,info.Text);Busy(false);Notify(L("Lesetest beendet. Ausnahmen im Bericht prüfen.","Read test complete. See the report for exceptions.","Lecture terminée. Consultez les exceptions dans le rapport."));}
catch(OperationCanceledException){RecordScan(L("Dateiintegrität · ","File integrity · ","Intégrité des fichiers · ")+id,L("Abgebrochen","Cancelled","Annulé"));Busy(false);Notify(L("Prüfung abgebrochen.","Check cancelled.","Vérification annulée."));}
catch(Exception ex){Busy(false);Notify(L("Prüfung unvollständig. ","Check incomplete. ","Vérification incomplète. ")+ex.Message,true);}
finally{stop.Dispose();stop=null;row.IsEnabled=true;cancel.Visibility=Visibility.Collapsed;}}
ActionButton(row,L("Alle Laufwerke","All drives","Tous les lecteurs"),async ()=>{try{var roots=DriveInfo.GetDrives().Where(d=>(d.DriveType is DriveType.Fixed or DriveType.Removable) && d.IsReady).Select(d=>d.Name).ToArray();if(roots.Length>0)await Check("Lokal",roots);}catch(Exception e){Notify(e.Message,true);}},true);
ActionButton(row,"System32",async()=>await Check("System32",[Environment.SystemDirectory]));
ActionButton(row,"SysWOW64",async()=>await Check("SysWOW64",[Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"SysWOW64")]));
var reportRow=Stack(p,true);
Btn(reportRow,L("Berichte öffnen","Open reports","Ouvrir les rapports"),()=>{try{Directory.CreateDirectory(reports);Launch(reports);}catch(Exception e){Notify(e.Message,true);}});
exclusionLink=Btn(reportRow,L("Ausschlüsse","Exclusions","Exclusions"),()=>ShowPage(4));
var windows=Surface(parent);Chip(windows,"\uE770",3,44).HorizontalAlignment=HorizontalAlignment.Left;Text(windows,L("Windows-Systemdateien","Windows system files","Fichiers système Windows"),21,"White");
Btn(Stack(windows,true),L("Windows prüfen (SFC)","Verify Windows (SFC)","Vérifier Windows (SFC)"),()=>{
try{Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /k sfc.exe /verifyonly"){WorkingDirectory=Environment.SystemDirectory,UseShellExecute=true,Verb="runas"});}
catch(Exception e){Notify(e.Message,true);}});
Text(windows,L("SFC prüft geschützte Windows-Dateien ohne Reparatur. Das Ergebnis erscheint im eigenen Administratorfenster.","SFC verifies protected Windows files without repairing them. Results appear in a separate administrator window.","SFC vérifie les fichiers Windows protégés sans les réparer. Le résultat apparaît dans une fenêtre administrateur séparée."),13);
}
}
