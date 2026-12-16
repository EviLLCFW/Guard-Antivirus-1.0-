using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

partial class Guard
{
    sealed record AnalysisItem(string Path, long Size, string Sha256, string Sha1, string Md5,
        string Signature, string Archive, string Problem, string Certificate, bool Attention)
    {
        public string Format { get; init; }="";
        public string Metadata { get; init; }="";
        public int Copies { get; set; }
        public string Key => Sha256.Length==0 ? "" : $"{Size}/{Sha256}";
        public static AnalysisItem Error(string path,string reason) =>
            new(path,0,"","","","","",reason,"",true);
    }
    sealed record AnalysisPulse(int Count,int Total,long Bytes,string Path);

    static bool AnalysisReadError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Security.SecurityException
           or NotSupportedException or CryptographicException or ArgumentException;

    static AnalysisItem[] AnalysisScan(string[] roots, CancellationToken token, Action<AnalysisPulse> notify)
    {
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();
        var output = new ConcurrentQueue<AnalysisItem>();
        long bytes=0, signal=0;
        int count=0;
        void Pulse(string path,int total) {
            var now=Environment.TickCount64;
            var then=Interlocked.Read(ref signal);
            if(now-then<180 || Interlocked.CompareExchange(ref signal,now,then)!=then)return;
            notify(new AnalysisPulse(Volatile.Read(ref count),total,Interlocked.Read(ref bytes),path));
        }
        var pending=new Stack<string>(roots);
        while(pending.TryPop(out var path)) {
            token.ThrowIfCancellationRequested();
            try {
                path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
                if(!unique.Add(path))continue;
                Pulse(path,0);
                var attr=File.GetAttributes(path);
                if((attr&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)
                    output.Enqueue(AnalysisItem.Error(path,L("Verknüpfung oder Offline-Datei übersprungen","Link or offline file skipped","Lien ou fichier hors connexion ignoré")));
                else if(attr.HasFlag(FileAttributes.Directory)) {
                    foreach(var next in Directory.EnumerateFileSystemEntries(path)) {
                        token.ThrowIfCancellationRequested();
                        pending.Push(next);
                    }
                }
                else files.Add(path);
            } catch(Exception e) when(AnalysisReadError(e)) { output.Enqueue(AnalysisItem.Error(path,e.Message)); }
        }
        int workers=Math.Clamp(Environment.ProcessorCount/2,2,4);
        Parallel.ForEach(files,new ParallelOptions{MaxDegreeOfParallelism=workers,CancellationToken=token},path=>{
            try {
                output.Enqueue(AnalysisInspect(path,token,n=>{
                    Interlocked.Add(ref bytes,n); Pulse(path,files.Count);
                }));
            } catch(Exception e) when(AnalysisReadError(e)){
                output.Enqueue(AnalysisItem.Error(path,e.Message));
            }
            Interlocked.Increment(ref count);
            Pulse(path,files.Count);
        });
        token.ThrowIfCancellationRequested();
        var rows=output.ToArray();
        foreach(var group in rows.Where(x=>x.Sha256!="").GroupBy(x=>(x.Size,x.Sha256))) {
            token.ThrowIfCancellationRequested();
            int number=group.Count();
            if(number>1)foreach(var row in group)row.Copies=number;
        }
        return rows.OrderByDescending(x=>x.Attention).ThenByDescending(x=>x.Copies)
            .ThenBy(x=>x.Sha256,StringComparer.Ordinal).ThenBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).ToArray();
    }

    static AnalysisItem AnalysisInspect(string path,CancellationToken token,Action<int> progress)
    {
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan);
        long size=file.Length;
        using var strong=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var legacy=IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        using var md=IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        var bytes=ArrayPool<byte>.Shared.Rent(256*1024);
        try {
            int n;
            while((n=file.Read(bytes,0,bytes.Length))>0) {
                token.ThrowIfCancellationRequested();
                strong.AppendData(bytes,0,n);legacy.AppendData(bytes,0,n);md.AppendData(bytes,0,n);
                progress(n);
            }
            if(file.Position!=size || file.Length!=size)throw new IOException(L("Die Dateigröße hat sich geändert.","The file size changed.","La taille du fichier a changé."));
            token.ThrowIfCancellationRequested();
            string sha256=Convert.ToHexStringLower(strong.GetHashAndReset());
            string sha1=Convert.ToHexStringLower(legacy.GetHashAndReset());
            string md5=Convert.ToHexStringLower(md.GetHashAndReset());
            string ext=Path.GetExtension(path).ToLowerInvariant();
            string signature="", certificate="";
            bool issue=false;
            var format=CheckFormat(file,ext,bytes,token);
            if(format.Pe) {
                file.Position=0;
                (signature,certificate,issue)=AnalysisSignature(file);
            }
            token.ThrowIfCancellationRequested();
            file.Position=0;
            var archive=AnalysisArchiveCheck(file,format.ArchiveExtension,bytes,token);
            return new(path,size,sha256,sha1,md5,signature,archive.Label,"",certificate,issue||archive.Issue||format.Issue)
                {Format=format.Label,Metadata=format.Metadata};
        } finally { ArrayPool<byte>.Shared.Return(bytes,clearArray:true); }
    }

    // WINTRUST_ACTION_GENERIC_VERIFY_V2 checks the embedded Authenticode signature,
    // with no prompts or network retrieval. A catalog signature is a separate check.
    [StructLayout(LayoutKind.Sequential)]
    struct AnalysisTrustFile {
        public uint Size;
        public IntPtr Path, File, Subject;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct AnalysisTrustData {
        public uint Size;
        public IntPtr Context,Client;
        public uint Ui,Revocation,Choice;
        public IntPtr Info;
        public uint StateAction;
        public IntPtr State,Url;
        public uint Flags,UiContext;
        public IntPtr Settings;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int WinVerifyTrust(IntPtr window,ref Guid action,ref AnalysisTrustData data);

    static (string Label,string Certificate,bool Issue) AnalysisSignature(FileStream file)
    {
        var action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        IntPtr path=IntPtr.Zero,info=IntPtr.Zero;
        try {
            path=Marshal.StringToCoTaskMemUni(file.Name);
            info=Marshal.AllocHGlobal(Marshal.SizeOf<AnalysisTrustFile>());
            var item=new AnalysisTrustFile{Size=(uint)Marshal.SizeOf<AnalysisTrustFile>(),Path=path,
                File=file.SafeFileHandle.DangerousGetHandle()};
            Marshal.StructureToPtr(item,info,false);
            var data=new AnalysisTrustData{Size=(uint)Marshal.SizeOf<AnalysisTrustData>(),
                Ui=2, Choice=1, Info=info, StateAction=1, Flags=0x1000|0x10};
            int result;
            try { result=WinVerifyTrust(new IntPtr(-1),ref action,ref data); }
            finally {
                data.StateAction=2;
                WinVerifyTrust(new IntPtr(-1),ref action,ref data);
                GC.KeepAlive(file);
            }
            if(result==unchecked((int)0x800B0100)) return (L("Keine eingebettete Signatur gefunden","No embedded signature found","Aucune signature intégrée"),"",false);
            string verdict=result switch {
                0=>L("Signatur gültig (lokale Prüfung)","Signature valid (local check)","Signature valide (contrôle local)"),
                unchecked((int)0x80096010)=>L("Signatur stimmt nicht mit der Datei überein","Signature does not match file","Signature incompatible avec le fichier"),
                unchecked((int)0x800B0101)=>L("Zertifikat nicht im Gültigkeitszeitraum","Certificate outside validity period","Certificat hors période de validité"),
                unchecked((int)0x800B0109)=>L("Zertifikatskette nicht vertrauenswürdig","Untrusted certificate chain","Chaîne de certificats non approuvée"),
                _=>L("Signatur nicht bestätigt","Unconfirmed signature","Signature non confirmée")+$" (0x{result:X8})"
            };
            try {
                // This overload extracts the embedded PE signer, not a .cer or PFX.
                #pragma warning disable SYSLIB0057
                using var signer=X509Certificate.CreateFromSignedFile(file.Name);
                #pragma warning restore SYSLIB0057
                using var cert=X509CertificateLoader.LoadCertificate(signer.GetRawCertData());
                string publisher=ShortText(cert.GetNameInfo(X509NameType.SimpleName,false));
                string details=L("Aussteller","Issuer","Émetteur")+"  "+ShortText(cert.Issuer,220)+
                    "\n"+L("Gültigkeit","Validity","Validité")+$"  {cert.NotBefore:d} – {cert.NotAfter:d}"+
                    "\n"+L("Zertifikat","Certificate","Certificat")+" (SHA-256)  "+cert.GetCertHashString(HashAlgorithmName.SHA256);
                return (verdict+" · "+publisher,details,result!=0);
            } catch(Exception ex) when(AnalysisReadError(ex)) {
                return (verdict,L("Zertifikatsdaten nicht verfügbar","Certificate data unavailable","Données du certificat indisponibles"),result!=0);
            }
        } catch(Exception ex) when(AnalysisReadError(ex)||ex is DllNotFoundException or EntryPointNotFoundException) {
            return (L("Signaturprüfung nicht verfügbar","Signature check unavailable","Vérification de la signature indisponible"),"",true);
        } finally {
            if(path!=IntPtr.Zero)Marshal.FreeCoTaskMem(path);
            if(info!=IntPtr.Zero)Marshal.FreeHGlobal(info);
        }
    }
}
