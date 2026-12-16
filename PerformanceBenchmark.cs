using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Guard
{
    const int PerfMiB=1024*1024;
    static double PerfRate(long bytes,TimeSpan elapsed)=>elapsed.Ticks<=0?0:bytes/elapsed.TotalSeconds/PerfMiB;
    static double TestThroughput(int bytes,int limit,Action action,CancellationToken cancel){
        int count=0;
        var clock=Stopwatch.StartNew();
        do {
            cancel.ThrowIfCancellationRequested();
            action();count++;
        }while(count<limit&&clock.ElapsedMilliseconds<650);
        return PerfRate((long)count*bytes,clock.Elapsed);
    }

    static async Task<(double Write,double Read)> TestTransfer(Stream file,Memory<byte> chunk,int repeats,CancellationToken cancel){
        long total=(long)chunk.Length*repeats;
        if(chunk.Length==0||repeats<1||total>16L*PerfMiB)throw new ArgumentOutOfRangeException(nameof(repeats));
        var clock=Stopwatch.StartNew();
        for(int i=0;i<repeats;i++){
            cancel.ThrowIfCancellationRequested();
            await file.WriteAsync(chunk,cancel).ConfigureAwait(false);
        }
        await file.FlushAsync(cancel).ConfigureAwait(false);
        var write=PerfRate(total,clock.Elapsed);
        file.Position=0;clock.Restart();
        for(int i=0;i<repeats;i++){
            cancel.ThrowIfCancellationRequested();
            await file.ReadExactlyAsync(chunk,cancel).ConfigureAwait(false);
        }
        return (write,PerfRate(total,clock.Elapsed));
    }

    static async Task<(string Drive,double Write,double Read)> TestTempDrive(CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        string folder=Path.GetFullPath(Path.GetTempPath());
        if(!MaintenancePlainDirectory(folder))throw new IOException();
        var drive=new DriveInfo(Path.GetPathRoot(folder));
        if(drive.AvailableFreeSpace<256L*PerfMiB)throw new IOException();
        string path=Path.Combine(folder,"Guard-Perf-"+Guid.NewGuid().ToString("N")+".tmp");
        byte[] chunk=RandomNumberGenerator.GetBytes(PerfMiB);
        cancel.ThrowIfCancellationRequested();
        // A new exclusive handle owns the temporary file. No existing file is
        // ever opened for writing, even if a filename collision occurs.
        await using var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,
            65536,FileOptions.Asynchronous|FileOptions.WriteThrough|FileOptions.SequentialScan|FileOptions.DeleteOnClose);
        var transfer=await TestTransfer(file,chunk,16,cancel).ConfigureAwait(false);
        return (drive.Name,transfer.Write,transfer.Read);
    }
    void PerformanceBenchmark(StackPanel page){
        var box=Surface(page);
        Text(box,L("Leistung kurz testen","Quick benchmark","Test rapide des performances"),19,white);
        Text(box,L("Ein CPU-Thread, zwei 8-MiB-Puffer und eine neue 16-MiB-Datei auf dem lokalen Temp-Laufwerk. Die Datei wird beim Schließen entfernt. Guard fordert nach 15 Sekunden den Abbruch an.",
            "One CPU thread, two 8 MiB buffers and a new 16 MiB file on your local temporary drive. The file is deleted on close. Guard requests cancellation after 15 seconds.",
            "Un thread CPU, deux tampons de 8 Mio et un nouveau fichier de 16 Mio sur le disque temporaire local. Ce fichier est supprimé à la fermeture. Guard demande l’arrêt après 15 secondes."),13);
        var bar=Add(box,new WrapPanel());
        var state=Text(box,"",13,mint);
        var results=Surface(page);
        Text(results,L("Durchsatz","Throughput","Débit"),19,white);
        TextBlock Score(string label){
            var row=Add(results,new DockPanel{Margin=new Thickness(0,12,0,6)});
            var value=Text(row,"—",15,mint);DockPanel.SetDock(value,Dock.Right);
            Text(row,label,15,white);
            return value;
        }
        var cpu=Score("CPU   ·   SHA-256");
        var ram=Score(L("RAM   ·   Kopieren","RAM   ·   Copy","RAM   ·   Copie"));
        var write=Score(L("Laufwerk   ·   Schreiben","Drive   ·   Write","Disque   ·   Écriture"));
        var read=Score(L("Laufwerk   ·   Lesen","Drive   ·   Read","Disque   ·   Lecture"));
        Text(results,L("Cache und Hintergrundlast beeinflussen die Ergebnisse. Der Lesewert kann aus dem Windows-Cache stammen. Vergleiche nur Tests unter ähnlichen Bedingungen.",
            "Caching and background activity affect the results. Reads can come from the Windows cache. Compare runs under similar conditions.",
            "Le cache et les tâches de fond influencent les résultats. Les lectures peuvent provenir du cache Windows. Comparez les tests dans des conditions similaires."),13)
            .Margin=new Thickness(0,14,0,0);
        static string Format(double value)=>value.ToString("N1")+" MiB/s";
        CancellationTokenSource running=null;
        Button run=null,stopTest=null;
        bool closed=false;
        run=Btn(bar,L("Test starten","Run benchmark","Lancer le test"),async()=>{
            if(testing||running!=null||closed)return;
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var source=CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
            var token=source.Token;
            running=source;run.IsEnabled=false;stopTest.Visibility=Visibility.Visible;
            cpu.Text=ram.Text=write.Text=read.Text="—";
            try{
                state.Text="1 / 3   ·   CPU";
                var data=new byte[8*PerfMiB];
                var target=new byte[8*PerfMiB];
                var cpuRate=await Task.Run(()=>{
                    RandomNumberGenerator.Fill(data);
                    byte[] digest=new byte[32];
                    return TestThroughput(PerfMiB,2048,()=>SHA256.HashData(data.AsSpan(0,PerfMiB),digest),token);
                },token);
                token.ThrowIfCancellationRequested();
                cpu.Text=Format(cpuRate);
                state.Text="2 / 3   ·   RAM";
                var ramRate=await Task.Run(()=>TestThroughput(data.Length,2048,
                    ()=>Buffer.BlockCopy(data,0,target,0,data.Length),token),token);
                token.ThrowIfCancellationRequested();
                ram.Text=Format(ramRate);
                state.Text="3 / 3   ·   "+L("Laufwerk","Drive","Disque");
                var disk=await Task.Run(()=>TestTempDrive(token),token);
                token.ThrowIfCancellationRequested();
                write.Text=disk.Drive+"   "+Format(disk.Write);read.Text=disk.Drive+"   "+Format(disk.Read);
                state.Text=L("Test beendet","Benchmark complete","Test terminé")+"   ·   "+DateTime.Now.ToString("T");
            }catch(OperationCanceledException){
                state.Text=timeout.IsCancellationRequested?
                    L("Zeitlimit erreicht.","Time limit reached.","Durée limite atteinte."):
                    L("Test abgebrochen.","Benchmark canceled.","Test annulé.");
            }catch(Exception e) when(MaintenanceIO(e)){
                state.Text=L("Laufwerkstest nicht verfügbar. Guard benötigt einen lokalen Temp-Ordner ohne Verknüpfungen und 256 MiB freien Speicher.",
                    "Drive test unavailable. Guard requires a local temporary folder without links and 256 MiB free.",
                    "Test du disque indisponible. Guard nécessite un dossier temporaire local sans liens et 256 Mio disponibles.");
            }catch{
                state.Text=L("Test nicht abgeschlossen.","Benchmark incomplete.","Test incomplet.");
            }finally{
                running=null;run.IsEnabled=true;stopTest.Visibility=Visibility.Collapsed;
            }
        },true);
        stopTest=Btn(bar,L("Abbrechen","Cancel","Annuler"),()=>running?.Cancel());
        stopTest.Visibility=Visibility.Collapsed;
        Closed+=(_,_)=>{closed=true;running?.Cancel();};
    }
}
