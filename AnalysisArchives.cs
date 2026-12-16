using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

partial class Guard
{
    const long AnalysisExpansionLimit=2L*1024*1024*1024;
    const int AnalysisZipEntries=30000;
    static readonly uint[] AnalysisCrcTable=Enumerable.Range(0,256).Select(n=>{
        uint value=(uint)n;
        for(int i=0;i<8;i++)value=(value&1)==1?0xEDB88320u^(value>>1):value>>1;
        return value;
    }).ToArray();

    // Read entries in memory only, without interpreting paths or writing extracted files.
    static (long Size,uint Crc) AnalysisCrc(Stream input,long max,byte[] buffer,CancellationToken token) {
        uint crc=0xFFFFFFFF;
        long total=0;
        int n;
        while((n=input.Read(buffer,0,buffer.Length))>0) {
            token.ThrowIfCancellationRequested();
            total+=n;
            if(total>max)throw new NotSupportedException(L("Mehr als 2 GiB entpackte Daten","Over 2 GiB uncompressed","Plus de 2 Gio décompressés"));
            for(int i=0;i<n;i++)crc=AnalysisCrcTable[(crc^buffer[i])&255]^(crc>>8);
        }
        return(total,~crc);
    }

    static (string Label,bool Issue) AnalysisArchiveCheck(Stream file,string ext,byte[] buffer,CancellationToken token)
    {
        try {
            switch(ext) {
                case ".zip":case ".jar":case ".apk":case ".epub":case ".nupkg":
                case ".docx":case ".xlsx":case ".pptx":case ".odt":case ".ods":
                    // Bound central directory allocation before asking ZipArchive for its entries.
                    int tail=(int)Math.Min(file.Length,65557);
                    file.Position=file.Length-tail;
                    file.ReadExactly(buffer,0,tail);
                    int pos=tail-22;
                    for(;pos>=0;pos--)
                        if(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(pos))==0x06054B50)break;
                    if(pos<0||pos+22+BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(pos+20))!=tail)return (L("ZIP-Endmarke fehlt oder ist beschädigt","Missing or damaged ZIP end record","Fin du ZIP absente ou endommagée"),true);
                    if(BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(pos+10))>AnalysisZipEntries ||
                       BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(pos+12))>16*1024*1024)
                        return (L("ZIP nicht geprüft · ZIP64 oder großes Inhaltsverzeichnis","ZIP unchecked · ZIP64 or large central directory","ZIP non vérifié · ZIP64 ou répertoire volumineux"),true);
                    int records=BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(pos+10));
                    long central=BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(pos+16));
                    long end=file.Length-tail+pos;
                    if(central+BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(pos+12))!=end ||
                       BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(pos+4))!=0 ||
                       BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(pos+8))!=records)
                        return (L("ZIP · Verzeichnis ungewöhnlich oder mehrteilig, Prüfung begrenzt",
                            "ZIP · unusual or split directory, limited check","ZIP · répertoire atypique ou fractionné, contrôle limité"),true);
                    file.Position=central;
                    for(int i=0;i<records;i++) {
                        token.ThrowIfCancellationRequested();
                        if(end-file.Position<46)throw new InvalidDataException();
                        file.ReadExactly(buffer,0,46);
                        if(BinaryPrimitives.ReadUInt32LittleEndian(buffer)!=0x02014B50)
                            return (L("ZIP · Inhaltsverzeichnis ungültig","ZIP · invalid central directory","ZIP · répertoire central invalide"),true);
                        int method=BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(10));
                        if((buffer[8]&1)!=0)return (L("ZIP verschlüsselt · Inhalt nicht vollständig geprüft","Encrypted ZIP · content not fully checked","ZIP chiffré · contenu partiellement vérifié"),true);
                        if(method is not (0 or 8))return (L("ZIP-Kompressionsverfahren nicht unterstützt","Unsupported ZIP compression method","Méthode de compression ZIP non prise en charge"),true);
                        for(int k=28;k<=32;k+=2)file.Position+=BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(k));
                    }
                    if(file.Position!=end)throw new InvalidDataException();
                    file.Position=0;
                    using(var z=new ZipArchive(file,ZipArchiveMode.Read,true)) {
                        long budget=AnalysisExpansionLimit;
                        foreach(var entry in z.Entries) {
                            token.ThrowIfCancellationRequested();
                            if(entry.IsEncrypted)return (L("ZIP verschlüsselt · Inhalt nicht vollständig geprüft","Encrypted ZIP · content not fully checked","ZIP chiffré · contenu partiellement vérifié"),true);
                            if(entry.Length>budget)return (L("ZIP-Prüfung begrenzt · über 2 GiB entpackt","ZIP check limited · over 2 GiB uncompressed","Contrôle ZIP limité · plus de 2 Gio décompressés"),true);
                            using var part=entry.Open();
                            var actual=AnalysisCrc(part,budget,buffer,token);
                            if(actual.Size!=entry.Length || actual.Crc!=entry.Crc32)
                                return (L("ZIP · Länge oder CRC-32 falsch bei ","ZIP · incorrect length or CRC-32 for ","ZIP · taille ou CRC-32 incorrect pour ")+ShortText(entry.FullName),true);
                            budget-=actual.Size;
                        }
                        string required=ext switch {
                            ".docx"=>"word/document.xml",".xlsx"=>"xl/workbook.xml",".pptx"=>"ppt/presentation.xml",
                            ".odt" or ".ods"=>"content.xml",_=>""
                        };
                        if((ext is ".docx" or ".xlsx" or ".pptx") && (z.GetEntry("[Content_Types].xml")?.Length??0)==0)
                            required="[Content_Types].xml";
                        if(required!="" && (z.GetEntry(required)?.Length??0)==0)
                            return (L("Dokument unvollständig · fehlt oder leer","Incomplete document · missing or empty","Document incomplet · élément absent ou vide")+"  "+required,true);
                        return ($"ZIP · {z.Entries.Count:N0} "+L("Einträge, CRC-32 und Länge stimmen","entries, CRC-32 and lengths match","entrées, CRC-32 et tailles conformes"),false);
                    }
                case ".gz":case ".gzip":case ".tgz":
                    if(file.Length<18)return (L("GZIP unvollständig","Incomplete GZIP","GZIP incomplet"),true);
                    file.Position=file.Length-8;
                    file.ReadExactly(buffer,0,8);
                    uint expected=BinaryPrimitives.ReadUInt32LittleEndian(buffer);
                    uint size=BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(4));
                    file.Position=0;
                    using(var gzip=new GZipStream(file,CompressionMode.Decompress,true)){
                        var actual=AnalysisCrc(gzip,AnalysisExpansionLimit,buffer,token);
                        if(actual.Size!=size||actual.Crc!=expected)
                            return (L("GZIP · Mehrfachstream oder unvollständiges Archiv","GZIP · multiple streams or incomplete archive","GZIP · flux multiples ou archive incomplète"),true);
                    }
                    return (L("GZIP · Länge und CRC-32 stimmen","GZIP · size and CRC-32 match","GZIP · taille et CRC-32 conformes"),false);
                case ".tar":
                    int count=0;
                    while(file.Position+512<=file.Length) {
                        token.ThrowIfCancellationRequested();
                        file.ReadExactly(buffer,0,512);
                        if(buffer.AsSpan(0,512).IndexOfAnyExcept((byte)0)<0) {
                            if(file.Length-file.Position<512)return (L("TAR · unvollständige Endmarke","TAR · incomplete end marker","TAR · fin incomplète"),true);
                            file.ReadExactly(buffer,0,512);
                            if(buffer.AsSpan(0,512).IndexOfAnyExcept((byte)0)>=0)return (L("TAR · Endmarke ungültig","TAR · invalid end marker","TAR · fin invalide"),true);
                            return ($"TAR · {count:N0} "+L("Header geprüft, keine Inhaltsprüfsummen","headers checked, no content checksums","en-têtes vérifiés, contenu sans somme de contrôle"),false);
                        }
                        int sum=0;
                        for(int i=0;i<512;i++)sum+=i>=148&&i<156?32:buffer[i];
                        if(sum!=AnalysisOctal(buffer.AsSpan(148,8)))return (L("TAR · Header-Prüfsumme falsch","TAR · incorrect header checksum","TAR · somme de contrôle de l’en-tête incorrecte"),true);
                        long skip=((AnalysisOctal(buffer.AsSpan(124,12))+511)/512)*512;
                        if(skip>file.Length-file.Position)return (L("TAR · Eintrag unvollständig","TAR · incomplete entry","TAR · entrée incomplète"),true);
                        file.Position+=skip;
                        count++;
                    }
                    return (L("TAR · Endmarke fehlt","TAR · missing end marker","TAR · fin absente"),true);
                case ".rar":
                    // RAR 4.x MAIN_HEAD with encrypted headers or RAR 5.0 encryption header.
                    int length=(int)Math.Min(file.Length,32);
                    file.Position=0;
                    file.ReadExactly(buffer,0,length);
                    var rar=buffer.AsSpan(0,length);
                    if(rar.StartsWith("Rar!\x1A\x07\0"u8)&&length>=14&&rar[9]==0x73&&(rar[10]&0x80)!=0)
                        return (L("RAR · verschlüsselte Header","RAR · encrypted headers","RAR · en-têtes chiffrés"),true);
                    if(rar.StartsWith("Rar!\x1A\x07\x01\0"u8)) {
                        int at=12;
                        while(at<length&&(rar[at]&128)!=0)at++;
                        if(at+1<length&&rar[at+1]==4)
                            return (L("RAR · verschlüsselte Header","RAR · encrypted headers","RAR · en-têtes chiffrés"),true);
                    }
                    goto case ".7z";
                case ".7z":case ".xz":case ".bz2":case ".zst":case ".cab":
                    return (L("Archivformat nicht unterstützt · nur Hashwerte berechnet","Unsupported archive · hashes only","Archive non prise en charge · empreintes uniquement"),true);
                default:return ("",false);
            }
        } catch(NotSupportedException){return (L("Archiv nicht vollständig prüfbar · Format oder Größenlimit","Archive check incomplete · format or size limit","Contrôle incomplet · format ou limite de taille"),true);}
          catch(Exception ex) when(ex is InvalidDataException or OverflowException or FormatException) {
              return (L("Archivdaten, Struktur oder CRC ungültig","Invalid archive data, structure or CRC","Données, structure ou CRC invalides"),true);
          }
          catch(Exception e) when(AnalysisReadError(e)){return (L("Archiv nicht vollständig lesbar","Archive not fully readable","Lecture de l’archive incomplète"),true);}
    }

    static long AnalysisOctal(ReadOnlySpan<byte> bytes) {
        long value=0;
        foreach(byte b in bytes) {
            if(b==0||b==32)continue;
            if(b<48||b>55)throw new NotSupportedException();
            value=(value<<3)+b-48;
        }
        return value;
    }
}
