using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

partial class Guard
{
    internal static void VerifyAnalysis(string tempDirectory) {
        static void Assert(bool ok,string title){if(!ok)throw new Exception("Testfehler Dateianalyse · "+title);}
        string root=Directory.CreateDirectory(Path.Combine(tempDirectory,"Analyse-"+Guid.NewGuid().ToString("N"))).FullName;
        string original=Path.Combine(root,"eins.bin");
        File.WriteAllBytes(original,"abc"u8.ToArray());
        File.Copy(original,Path.Combine(root,"zwei.bin"));
        string zip=Path.Combine(root,"archiv.zip");
        using(var z=ZipFile.Open(zip,ZipArchiveMode.Create)){
            using var content=z.CreateEntry("Ordner/data",CompressionLevel.NoCompression).Open();
            content.Write("Testdaten-CRC"u8);
        }
        byte[] raw=File.ReadAllBytes(zip);
        int index=raw.AsSpan().IndexOf("Testdaten-CRC"u8);
        Assert(index>=0,"ZIP-Testdaten");
        raw[index]^=1;
        File.WriteAllBytes(Path.Combine(root,"abweichung.zip"),raw);
        using(var g=new GZipStream(File.Create(Path.Combine(root,"test.gz")),CompressionLevel.Fastest))
            g.Write("Testdaten-Gzip"u8);
        File.WriteAllBytes(Path.Combine(root,"leer.tar"),new byte[1024]);
        File.WriteAllBytes(Path.Combine(root,"leer.7z"),new byte[5]);
        var rows=AnalysisScan([root,original],default,_=>{});
        AnalysisItem Item(string name)=>rows.Single(r=>Path.GetFileName(r.Path)==name);
        var first=Item("eins.bin");
        Assert(rows.Length==7&&first.Copies==2,"Mehrfachauswahl und Duplikate");
        Assert(first.Sha256=="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad" &&
            first.Sha1=="a9993e364706816aba3e25717850c26c9cd0d89d" && first.Md5=="900150983cd24fb0d6963f7d28e17f72","Hashwerte");
        Assert(!Item("archiv.zip").Attention&&Item("abweichung.zip").Attention&&Item("abweichung.zip").Archive.Contains("CRC"),"ZIP und CRC");
        Assert(!Item("test.gz").Attention&&!Item("leer.tar").Attention&&Item("leer.7z").Attention,"GZIP, TAR und nicht unterstützte Formate");
        try {AnalysisScan([root],new CancellationToken(true),_=>{});throw new Exception("Testfehler Abbruch");}
        catch(OperationCanceledException){}
        AnalysisItem Inspect(string name,byte[] content) {
            string path=Path.Combine(root,name);
            File.WriteAllBytes(path,content);
            return AnalysisInspect(path,default,_=>{});
        }
        byte[] zipData=File.ReadAllBytes(zip);
        Assert(Inspect("falsch.docx",zipData).Attention,"fehlende Dokumentstruktur");
        int header=zipData.AsSpan().IndexOf("PK\x01\x02"u8);
        Assert(header>=0,"ZIP-Zentralverzeichnis");
        zipData[header+8]|=1;
        Assert(Inspect("geheim.zip",zipData).Archive.Contains("verschlüsselt"),"ZIP verschlüsselt");
        var png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=");
        Assert(!Inspect("gut.png",png).Attention && Inspect("abbruch.png",png[..^1]).Attention,"PNG");
        var renamed=Inspect("falsch.jpg",png);
        Assert(renamed.Attention && renamed.Format.Contains("PNG"),"falsche Erweiterung");
        byte[] mp4=Convert.FromHexString("0000000C6674797069736F6D000000096D6F6F7601000000096D64617401");
        Assert(!Inspect("test.mp4",mp4).Attention&&Inspect("abbruch.mp4",mp4[..^1]).Attention,"MP4-Struktur");
        Assert(Inspect("abbruch.pdf","%PDF-1.6"u8.ToArray()).Attention,"PDF");
        Assert(Inspect("fehler.dll",new byte[128]).Attention,"PE-Kopf");
        Assert(!Inspect("foto.avif",Convert.FromHexString("0000000C6674797061766966")).Attention,
            "AVIF ist kein beschädigtes Video");
        Assert(!Inspect("notiz.txt","BMW"u8.ToArray()).Attention,"Text ist keine BMP-Datei");
        Assert(Inspect("geschützt.rar",Convert.FromHexString("526172211A070100000000000104")).Archive.Contains("verschlüsselt"),
            "verschlüsselter RAR-Header");
        Assert(Inspect("gekürzt.zip",zipData[..^12]).Attention,"ZIP-Endmarke");
        Assert(Inspect("überlauf.mp4",Convert.FromHexString("0000000166747970FFFFFFFFFFFFFFFF")).Attention,
            "MP4-Längenüberlauf");
        Assert(Inspect("leer.pdf",[]).Attention,"leer");
        Assert(Inspect("falsch.exe",Convert.FromHexString("4D5A")).Attention,"MZ ohne PE");
        string hist=Path.Combine(root,"verlauf.dpapi");
        var report=new VtReport(first.Sha256,"test.bin","Test",3,DateTimeOffset.UtcNow,"Beispiel",
            [new VtEngine("Demo","malicious","Test.Treffer","1","20250101")],new(){["malicious"]=1});
        var sample=new VtStored(Guid.NewGuid(),DateTimeOffset.UtcNow,"test.bin","Hash-Abfrage",report);
        var changed=report with {Engines=[new VtEngine("Demo","malicious","Other","2","20250303"),
            new VtEngine("New","undetected","","1","20250303")]};
        Assert(VtChanges(report,report).Length==0&&VtChanges(report,changed).Length==2&&
            VtChanges(changed,report).Any(x=>x.After==null),"Vergleich der Scannerergebnisse");
        try {VtChanges(report,changed with {Hash=new string('a',64)});throw new Exception("Testfehler SHA-256");}
        catch(ArgumentException){}
        VtHistoryWrite(hist,Enumerable.Repeat(sample,101));
        var entries=VtHistoryRead(hist);
        Assert(entries.Length==100&&entries[0].Report.Engines.Single().Result=="Test.Treffer"&&
            entries[0].Retrieved==sample.Retrieved,"VirusTotal-Verlauf");
        Assert(File.ReadAllBytes(hist).AsSpan().IndexOf("Test.Treffer"u8)==-1,"Verlauf verschlüsselt");
        VtHistoryWrite(hist,entries.Take(1));
        Assert(VtHistoryRead(hist).Length==1,"Verlauf kürzen");
        VtHistoryWrite(hist,[]);
        Assert(!File.Exists(hist),"Verlauf löschen");
    }
}
