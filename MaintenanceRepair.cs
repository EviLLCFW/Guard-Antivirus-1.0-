using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

partial class Guard
{
    [StructLayout(LayoutKind.Sequential)]
    struct MaintenanceMemory
    {
        public uint Size,Load;
        public ulong Total,Available,Page,AvailablePage,Virtual,AvailableVirtual,Extended;
    }

    [DllImport("kernel32.dll", EntryPoint="GlobalMemoryStatusEx", ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool MaintenanceReadMemory(ref MaintenanceMemory memory);

    void RepairPage(StackPanel page)
    {
        var top=Surface(page);
        var row=Add(top,new DockPanel());
        var result=Stack(top);
        void Diagnose(){
            if(testing)return;
            result.Children.Clear();
            var uptime=TimeSpan.FromMilliseconds(Environment.TickCount64);
            Text(result,LI($"Windows {Environment.OSVersion.Version}    ·    Laufzeit {uptime.Days} T. {uptime.Hours} Std.    ·    {DateTime.Now:HH:mm:ss}",$"Windows {Environment.OSVersion.Version}    ·    Uptime {uptime.Days} d {uptime.Hours} h    ·    {DateTime.Now:HH:mm:ss}",$"Windows {Environment.OSVersion.Version}    ·    En marche depuis {uptime.Days} j {uptime.Hours} h    ·    {DateTime.Now:HH:mm:ss}"),13);
            try{
                var drive=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                var available=drive.AvailableFreeSpace;
                MaintenanceBar(result,L("Windows-Laufwerk ","Windows drive ","Lecteur Windows ")+drive.Name,MaintenanceSize(available)+L(" verfügbar"," available"," disponibles"),1d-(double)available/drive.TotalSize);
                if(available<10L*1024*1024*1024)Text(result,L("Weniger als 10 GiB frei. Prüfe die Speicherbelegung vor einer Reparatur.","Less than 10 GiB free. Check storage before repairs.","Moins de 10 Gio disponibles. Vérifiez l’espace disque avant toute réparation."),13,"#FFBC8F");
            }catch{Text(result,L("Laufwerksdaten nicht verfügbar.","Drive data unavailable.","Données des disques indisponibles."),13);}
            var memory=new MaintenanceMemory{Size=(uint)Marshal.SizeOf<MaintenanceMemory>()};
            if(MaintenanceReadMemory(ref memory))
                MaintenanceBar(result,L("Arbeitsspeicher","Memory","Mémoire vive"),LI($"{memory.Load} % belegt   ·   {MaintenanceSize((long)memory.Available)} frei",$"{memory.Load}% used   ·   {MaintenanceSize((long)memory.Available)} free",$"{memory.Load} % utilisés   ·   {MaintenanceSize((long)memory.Available)} libres"),memory.Load/100d);
            else Text(result,L("Arbeitsspeicher konnte nicht abgefragt werden.","Memory data unavailable.","Données de mémoire indisponibles."),13);
            try{
                using var pending=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
                using var windows=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
                bool reboot=pending!=null||windows!=null;
                Text(result,reboot?L("Windows meldet einen ausstehenden Neustart. Speichere deine Arbeit vor dem Neustart.","Windows reports a pending restart. Save your work before restarting.","Windows demande un redémarrage. Enregistrez votre travail au préalable."):
                    L("Kein Neustarthinweis von Windows Update oder Komponentenwartung gefunden.","No restart pending from Windows Update or component servicing.","Aucun redémarrage demandé par Windows Update ou la maintenance des composants."),13,reboot?"#FFBC8F":dim);
            }catch{Text(result,L("Neustarthinweise nicht verfügbar.","Restart status unavailable.","État de redémarrage indisponible."),13);}
        }
        var refresh=Btn(row,L("Erneut prüfen","Check again","Revérifier"),Diagnose);
        refresh.Margin=new Thickness(0);refresh.FontSize=13;
        DockPanel.SetDock(refresh,Dock.Right);
        Text(row,L("Automatische Kurzdiagnose","Automatic quick check","Diagnostic rapide automatique"),19,white);
        if(!testing)page.IsVisibleChanged+=(_,_)=>{if(page.IsVisible)Diagnose();};

        var checks=Surface(page);
        Text(checks,L("Windows prüfen","Check Windows","Vérifier Windows"),19,white);
        Text(checks,L("Untersuche den Komponentenspeicher mit DISM oder geschützte Systemdateien mit SFC. Beide Prüfungen laufen ohne Reparatur.","Check the component store with DISM or protected system files with SFC. Neither check performs repairs.","Vérifiez le magasin de composants avec DISM ou les fichiers système protégés avec SFC. Ces vérifications n’effectuent aucune réparation."),13);
        var checkButtons=Add(checks,new WrapPanel());
        var repairs=Surface(page);
        Text(repairs,L("Windows reparieren","Repair Windows","Réparer Windows"),19,white);
        Text(repairs,L("Repariere zuerst das Windows-Abbild. Danach kann SFC beschädigte Systemdateien ersetzen. Windows kann für DISM Ersatzdateien herunterladen.","Repair the Windows image first. SFC can then replace damaged system files. Windows may download replacement files for DISM.","Réparez d’abord l’image Windows. SFC pourra ensuite remplacer les fichiers système endommagés. Windows peut télécharger des fichiers de remplacement pour DISM."),13);
        var repairButtons=Add(repairs,new WrapPanel());
        var resultLine=Text(page,L("Jeder Start erfordert deine Bestätigung und Administratorrechte.","Each action requires confirmation and administrator rights.","Chaque action nécessite votre confirmation et les droits d’administrateur."),13);
        async Task RunTool(bool dism,bool repair){
            if(busy||testing)return;
            string exe=dism?"DISM.exe":"sfc.exe";
            string args=dism?"/Online /Cleanup-Image "+(repair?"/RestoreHealth":"/ScanHealth"):
                repair?"/scannow":"/verifyonly";
            string what=repair?(dism?L("Windows-Komponentenspeicher reparieren? Windows Update kann dafür Dateien herunterladen.","Repair the Windows component store? Windows Update may download files.","Réparer le magasin de composants Windows ? Windows Update peut télécharger des fichiers."):
                L("Geschützte Windows-Systemdateien prüfen und fehlerhafte Dateien ersetzen?","Check protected Windows system files and replace damaged files?","Vérifier les fichiers système protégés de Windows et remplacer les fichiers endommagés ?")):
                L("Windows ohne Reparatur überprüfen?","Check Windows without repairing it?","Vérifier Windows sans effectuer de réparation ?");
            if(MessageBox.Show(this,LI($"{what}\n\n{exe} {args}\n\nWindows fragt nach Administratorrechten. Der Vorgang kann mehrere Minuten dauern.",$"{what}\n\n{exe} {args}\n\nWindows will request administrator rights. This may take several minutes.",$"{what}\n\n{exe} {args}\n\nWindows demandera les droits d’administrateur. Cette opération peut prendre plusieurs minutes."),
                L("Guard · Windows-Wartung","Guard · Windows maintenance","Guard · Maintenance Windows"),MessageBoxButton.YesNo,repair?MessageBoxImage.Warning:MessageBoxImage.Question,
                MessageBoxResult.No)!=MessageBoxResult.Yes||busy)return;
            Busy(true);
            try{
                var dir=Environment.SystemDirectory;
                resultLine.Text=LI($"{exe} läuft im eigenen Fenster. Bitte dort den Befund prüfen.",$"{exe} is running in its own window. Check the results there.",$"{exe} s’exécute dans sa propre fenêtre. Consultez-y les résultats.");
                using var process=Process.Start(new ProcessStartInfo(Path.Combine(dir,exe),args){
                    UseShellExecute=true,Verb="runas",WorkingDirectory=dir,WindowStyle=ProcessWindowStyle.Normal
                });
                if(process==null)throw new InvalidOperationException();
                await process.WaitForExitAsync();
                string log=dism?@"Logs\DISM\dism.log":@"Logs\CBS\CBS.log";
                resultLine.Text=LI($"{exe} beendet   ·   Rückgabecode {process.ExitCode}. Details im Protokoll unter ",$"{exe} finished   ·   Exit code {process.ExitCode}. See the log at ",$"{exe} terminé   ·   Code de sortie {process.ExitCode}. Consultez le journal dans ")+
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),log);
                Diagnose();
            } catch(System.ComponentModel.Win32Exception e) when(e.NativeErrorCode==1223){
                resultLine.Text=L("Start abgebrochen.","Launch canceled.","Lancement annulé.");
            } catch {resultLine.Text=L("Windows konnte den Vorgang nicht starten oder das Ergebnis nicht abfragen.","Windows could not start the action or retrieve its result.","Windows n’a pas pu démarrer l’opération ou récupérer le résultat.");}
            finally{Busy(false);}
        }
        ActionButton(checkButtons,L("Abbild prüfen","Check image","Vérifier l’image"),async()=>await RunTool(true,false),true);
        ActionButton(checkButtons,L("Systemdateien prüfen","Check system files","Vérifier les fichiers système"),async()=>await RunTool(false,false));
        ActionButton(repairButtons,L("Abbild reparieren","Repair image","Réparer l’image"),async()=>await RunTool(true,true));
        ActionButton(repairButtons,L("Systemdateien reparieren","Repair system files","Réparer les fichiers système"),async()=>await RunTool(false,true));
    }
}
