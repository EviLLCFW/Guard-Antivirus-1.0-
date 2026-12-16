using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Threading;

partial class Guard
{
    // These are structural checks. Never decode media, execute a file or load it as an assembly.
    sealed record FormatCheck(string Label, string Metadata, bool Issue, bool Pe, string ArchiveExtension);

    static FormatCheck CheckFormat(FileStream file,string ext,byte[] buffer,CancellationToken token)
    {
        file.Position=0;
        var h=buffer.AsSpan(0,(int)Math.Min(512,file.Length));
        file.ReadExactly(h);
        string expected=ext switch {
            ".exe" or ".dll" or ".scr" or ".ocx" or ".sys" or ".cpl"=>"PE",
            ".png"=>"PNG",".jpg" or ".jpeg" or ".jfif"=>"JPEG",".gif"=>"GIF",".bmp"=>"BMP",".webp"=>"WebP",
            ".avif" or ".heic" or ".heif"=>"HEIF/AVIF", ".pdf"=>"PDF",".mp4" or ".mov" or ".m4v" or ".m4a"=>"MP4/MOV",".avi"=>"AVI",".wav"=>"WAV",
            ".zip" or ".jar" or ".apk" or ".epub" or ".nupkg" or ".docx" or ".xlsx" or ".pptx" or ".odt" or ".ods"=>"ZIP",
            ".doc" or ".xls" or ".ppt"=>"OLE",".gz" or ".gzip" or ".tgz"=>"GZIP",".rar"=>"RAR",".7z"=>"7z",_=>""
        };
        bool office=ext is ".docx" or ".xlsx" or ".pptx";
        string actual=h.StartsWith("MZ"u8)?"MZ":
            h.StartsWith("\x50\x4b\x03\x04"u8)||h.StartsWith("\x50\x4b\x05\x06"u8)?"ZIP":
            h.StartsWith("Rar!\x1A\x07"u8)?"RAR":
            h.StartsWith((ReadOnlySpan<byte>)[0x37,0x7A,0xBC,0xAF,0x27,0x1C])?"7z":
            h.StartsWith((ReadOnlySpan<byte>)[0x1F,0x8B])?"GZIP":
            h.StartsWith((ReadOnlySpan<byte>)[0xD0,0xCF,0x11,0xE0,0xA1,0xB1,0x1A,0xE1])?"OLE":
            h.StartsWith((ReadOnlySpan<byte>)[137,80,78,71,13,10,26,10])?"PNG":
            h.StartsWith((ReadOnlySpan<byte>)[0xFF,0xD8,0xFF])?"JPEG":
            h.StartsWith("GIF89a"u8)||h.StartsWith("GIF87a"u8)?"GIF":
            h.StartsWith("BM"u8)&&(ext==".bmp"||h.Length>=26&&BinaryPrimitives.ReadUInt32LittleEndian(h[2..])==file.Length)?"BMP":
            h.StartsWith("%PDF-"u8)?"PDF":
            h.Length>=12 && h[4..].StartsWith("ftyp"u8) &&
                (h[8..].StartsWith("avif"u8)||h[8..].StartsWith("avis"u8)||h[8..].StartsWith("hei"u8)||
                 h[8..].StartsWith("hev"u8)||h[8..].StartsWith("mif1"u8)||h[8..].StartsWith("msf1"u8))?"HEIF/AVIF":
            h.Length>=12 && (h[4..].StartsWith("ftyp"u8)||ext==".mov"&&
                (h[4..].StartsWith("moov"u8)||h[4..].StartsWith("mdat"u8)))?"MP4/MOV":
            h.Length>=12 && h.StartsWith("RIFF"u8)?
                h[8..].StartsWith("AVI "u8)?"AVI":h[8..].StartsWith("WEBP"u8)?"WebP":h[8..].StartsWith("WAVE"u8)?"WAV":"":"";

        string meta="",info="";
        bool issue=false;
        if(actual=="MZ" && h.Length>=64) {
            long offset=BinaryPrimitives.ReadUInt32LittleEndian(h[60..]);
            if(offset>=64 && offset<=file.Length-24) {
                file.Position=offset;
                file.ReadExactly(h[..24]);
                long optional=BinaryPrimitives.ReadUInt16LittleEndian(h[20..]);
                long sections=BinaryPrimitives.ReadUInt16LittleEndian(h[6..]);
                if(h.StartsWith("PE\0\0"u8) && optional>=2 && sections>0 &&
                   optional+40*sections<=file.Length-file.Position) {
                    actual="PE";
                    bool dll=(h[23]&0x20)!=0;
                    info=dll?"DLL":ext==".sys"?"SYS":"EXE";
                    issue=(ext==".dll"&&!dll)||(ext==".exe"&&dll);
                    meta=AnalysisMetadata(file);
                }
            }
        }
        if(actual=="" && expected=="")return new("","",false,false,ext);
        string archive=actual switch {
            "ZIP" when expected!="ZIP"=>".zip","GZIP"=>".gz","RAR"=>".rar","7z"=>".7z",
            _ when actual!="" && actual!=expected=>"",_=>ext
        };
        if(office && actual=="OLE")
            return new(L("OLE · möglicherweise verschlüsseltes Office-Dokument, Inhalt ungeprüft",
                "OLE · possibly encrypted Office document, content unchecked",
                "OLE · document Office potentiellement chiffré, contenu non vérifié"),"",true,false,"");
        bool mismatch=issue || (expected!="" && actual!=expected) ||
            (actual=="PE" && ext is ".png" or ".txt" or ".rtf" or ".csv" or ".html" or ".xml" or ".json" or ".mp3" or ".bat" or ".ps1");
        string label=actual==""?L("Unbekannter Dateikopf","Unknown file header","En-tête inconnu"):actual;
        if(info!="")label+=" · "+info;
        if(actual=="MZ"&&expected=="PE")
            label+=" · "+L("PE-Struktur unvollständig oder älteres Format","Incomplete PE structure or legacy format","Structure PE incomplète ou ancien format");
        else if(mismatch)label+=" · "+L("Endung passt nicht zum Dateikopf","Extension does not match header","Extension incompatible avec l’en-tête")+" ("+ext+")";
        bool? valid=true;
        switch(actual) {
            case "PNG":valid=AnalysisPng(file,token);break;
            case "MP4/MOV":valid=AnalysisMp4(file,token);break;
            case "PDF":
                int tail=(int)Math.Min(4096,file.Length);
                file.Position=file.Length-tail;
                file.ReadExactly(buffer,0,tail);
                var footer=buffer.AsSpan(0,tail);
                int xref=footer.LastIndexOf("startxref"u8);
                valid=xref>=0 && footer.LastIndexOf("%%EOF"u8)>xref;
                break;
            case "GIF":
                file.Position=file.Length-1;
                valid=file.Length>=14 && file.ReadByte()==0x3B;break;
            case "JPEG":
                // A few cameras append metadata after the end-of-image marker.
                int imageTail=(int)Math.Min(file.Length,4096);
                file.Position=file.Length-imageTail;
                file.ReadExactly(buffer,0,imageTail);
                valid=file.Length>=12 && buffer.AsSpan(0,imageTail).LastIndexOf((ReadOnlySpan<byte>)[255,217])>=0;break;
            case "BMP":
                valid=h.Length>=26 && BinaryPrimitives.ReadUInt32LittleEndian(h[2..])==file.Length &&
                    BinaryPrimitives.ReadUInt32LittleEndian(h[10..])<file.Length;break;
            case "AVI":case "WebP":case "WAV":
                long size=8L+BinaryPrimitives.ReadUInt32LittleEndian(h[4..]);
                valid=size>12 && size<=file.Length;break;
            default:return new(label,meta,mismatch,actual=="PE",archive);
        }
        label+=" · "+(valid switch {
            true=>L("Strukturtest unauffällig","Basic structure looks valid","Structure de base cohérente"),
            false=>L("Struktur auffällig · eventuell beschädigt","Unexpected structure · possible damage","Structure inhabituelle · fichier potentiellement endommagé"),
            _=>L("Strukturtest begrenzt","Structure check limited","Contrôle structurel limité")
        });
        return new(label,meta,mismatch||valid!=true,false,archive);
    }

    static string AnalysisMetadata(FileStream file) {
        try {
            var v=FileVersionInfo.GetVersionInfo(file.Name);
            static string Value(string s)=>string.IsNullOrWhiteSpace(s)?"—":ShortText(s);
            return L("Produkt","Product","Produit")+"  "+Value(v.ProductName)+"   ·   "+"Version  "+Value(v.ProductVersion)+
                "\n"+L("Herstellerangabe","Company (self-reported)","Fabricant déclaré")+"  "+Value(v.CompanyName)+
                "\n"+L("Dateiversion","File version","Version du fichier")+"  "+Value(v.FileVersion)+
                "\n"+L("Lokal erstellt","Created locally","Création locale")+"  "+File.GetCreationTime(file.Name).ToString("G");
        } catch(Exception e) when(AnalysisReadError(e)||e is System.ComponentModel.Win32Exception or BadImageFormatException) {
            return L("Metadaten nicht verfügbar","Metadata unavailable","Métadonnées indisponibles");
        }
    }

    // Limit seeks even on a file consisting of millions of tiny chunks.
    static bool? AnalysisPng(Stream file,CancellationToken token) {
        Span<byte> header=stackalloc byte[8];
        bool data=false;
        file.Position=8;
        for(int i=0;i<4096;i++) {
            token.ThrowIfCancellationRequested();
            if(file.Length-file.Position<12)return false;
            file.ReadExactly(header);
            long length=BinaryPrimitives.ReadUInt32BigEndian(header);
            if(length+4>file.Length-file.Position)return false;
            var kind=header[4..];
            if(i==0 && (!kind.SequenceEqual("IHDR"u8)||length!=13))return false;
            if(kind.SequenceEqual("IDAT"u8)&&length>0)data=true;
            if(kind.SequenceEqual("IEND"u8))return data && length==0 && file.Position+4==file.Length;
            file.Position+=length+4;
        }
        return null;
    }

    static bool? AnalysisMp4(Stream file,CancellationToken token) {
        Span<byte> box=stackalloc byte[8];
        bool movie=false,data=false;
        file.Position=0;
        for(int i=0;i<4096;i++) {
            token.ThrowIfCancellationRequested();
            long start=file.Position,remaining=file.Length-start;
            if(remaining==0)return movie&&data;
            if(remaining<8)return false;
            file.ReadExactly(box);
            long length=BinaryPrimitives.ReadUInt32BigEndian(box);
            bool moov=box[4..].SequenceEqual("moov"u8),mdat=box[4..].SequenceEqual("mdat"u8);
            if(length==0)length=remaining;
            else if(length==1) {
                if(remaining<16)return false;
                file.ReadExactly(box);
                length=BinaryPrimitives.ReadInt64BigEndian(box);
            }
            if(length<file.Position-start || length>remaining)return false;
            if(length>file.Position-start){movie|=moov;data|=mdat;}
            file.Position=start+length;
        }
        return null;
    }
}
