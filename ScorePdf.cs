using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;

partial class Guard {
    // All report strings are fixed labels in the three UI languages or numeric values.
    // PDF standard fonts use WinAnsi. Hex strings keep text separate from PDF operators.
    byte[] ScorePdf(){
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var enc=Encoding.GetEncoding(1252,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);
        var body=new StringBuilder();
        const string navy="0.055 0.102 0.165",muted="0.294 0.365 0.46",teal="0.007 0.404 0.372",gray="0.918 0.944 0.96",orange="0.59 0.274 0.01";
        void Rectangle(int x,int y,int w,int h,string color)=>body.Append($"{color} rg {x} {842-y-h} {w} {h} re f\n");
        void Label(int x,int y,string text,int size=11,string color=navy,bool bold=false){
            string value;
            try{value=Convert.ToHexString(enc.GetBytes(text));}
            catch(EncoderFallbackException){
                var font=new System.Windows.Media.Typeface(new System.Windows.Media.FontFamily("Segoe UI"),System.Windows.FontStyles.Normal,
                    bold?System.Windows.FontWeights.Bold:System.Windows.FontWeights.Normal,System.Windows.FontStretches.Normal);
                var run=new System.Windows.Media.FormattedText(text,CultureInfo.InvariantCulture,System.Windows.FlowDirection.LeftToRight,
                    font,size,System.Windows.Media.Brushes.Black,1);
                var path=run.BuildGeometry(new System.Windows.Point(x,y-run.Baseline)).GetFlattenedPathGeometry(.12,System.Windows.Media.ToleranceType.Absolute);
                void PointAt(System.Windows.Point point,string op)=>body.Append(FormattableString.Invariant($"{point.X:F2} {842-point.Y:F2} {op}\n"));
                body.Append(color+" rg\n");
                foreach(var f in path.Figures){
                    PointAt(f.StartPoint,"m");
                    foreach(var part in f.Segments){
                        if(part is System.Windows.Media.PolyLineSegment lines)foreach(var p in lines.Points)PointAt(p,"l");
                        else if(part is System.Windows.Media.LineSegment line)PointAt(line.Point,"l");
                    }
                    body.Append("h\n");
                }
                body.Append("f*\n");return;
            }
            body.Append($"BT /F{(bold?2:1)} {size} Tf {color} rg 1 0 0 1 {x} {842-y} Tm <{value}> Tj ET\n");
        }
        Rectangle(0,0,595,142,navy);
        Rectangle(0,142,595,4,"0.30 0.83 0.74");
        Label(36,38,"GUARD    /    1.0",12,"0.47 0.94 0.82",true);
        Label(36,85,names[15],25,"1 1 1",true);
        Label(36,115,scoreHint.Text,11,"0.74 0.82 0.92");
        Label(405,85,scoreValue.Text,24,"0.47 0.94 0.82",true);
        Label(36,181,"MICROSOFT DEFENDER    /    WINDOWS",10,teal,true);
        Label(373,181,L("Ergebnis","Result","Résultat"),10,muted,true);
        Label(490,181,L("Punkte","Points","Points"),10,muted,true);
        int y=198;
        foreach(var item in criteria){
            Rectangle(36,y,523,1,gray);
            Label(36,y+25,item.Label,13,navy,true);
            Label(373,y+25,ResultFor(item),11,item.Ok==true?teal:item.Ok==false?orange:muted,true);
            Label(490,y+25,$"{(item.Ok==true?item.Points:0)} / {item.Points}",11,navy,true);
            Label(36,y+48,AdviceFor(item),10,muted);
            y+=70;
        }
        Rectangle(36,621,523,1,gray);
        Label(36,650,L("Signaturen","Signatures","Signatures")+"    "+version.Text+"     /     "+updated.Text,11,navy,true);
        Label(36,673,L("Schnellscan","Quick scan","Analyse rapide")+"    "+lastQuick.Text,10,muted);
        Label(283,673,L("Vollscan","Full scan","Analyse complète")+"    "+lastFull.Text,10,muted);
        Rectangle(36,697,523,70,gray);
        string line="";int pos=721;
        foreach(var word in ScoreDetail.Split(' ')){
            if(line.Length+word.Length>84){Label(49,pos,line,10,muted);pos+=15;line="";}
            line+=(line.Length==0?"":" ")+word;
        }
        Label(49,pos,line,10,muted);
        Label(36,800,"Guard 1.0    /    Developed by EviLLCFW",10,teal,true);
        Label(424,800,DateTime.Now.ToString("yyyy-MM-dd   HH:mm",CultureInfo.InvariantCulture),10,muted);

        using var buffer=new MemoryStream();
        void Put(string s)=>buffer.Write(Encoding.ASCII.GetBytes(s));
        var offsets=new List<long>();
        void Obj(string value){
            offsets.Add(buffer.Position);
            Put($"{offsets.Count} 0 obj\n{value}\nendobj\n");
        }
        Put("%PDF-1.4\n");
        Obj("<< /Type /Catalog /Pages 2 0 R >>");
        Obj("<< /Type /Pages /Count 1 /Kids [3 0 R] >>");
        Obj("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R /F2 5 0 R >> >> /Contents 6 0 R >>");
        Obj("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        Obj("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        Obj($"<< /Length {body.Length} >>\nstream\n{body}endstream");
        long table=buffer.Position;
        Put("xref\n0 7\n0000000000 65535 f \n");
        foreach(long posn in offsets)Put(posn.ToString("0000000000",CultureInfo.InvariantCulture)+" 00000 n \n");
        Put($"trailer\n<< /Size 7 /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return buffer.ToArray();
    }
}
