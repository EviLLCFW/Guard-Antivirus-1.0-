using System;
using System.IO;
using System.Linq;
partial class Guard {
    static void VerifyRules(string root) {
        string files=Directory.CreateDirectory(Path.Combine(root,"paths")).FullName;
        string folder=Directory.CreateDirectory(Path.Combine(files,"app")).FullName;
        string nested=Directory.CreateDirectory(Path.Combine(folder,"nested")).FullName;
        string sibling=Directory.CreateDirectory(Path.Combine(files,"app2")).FullName;
        string file=Path.Combine(files,"Tool Ü.exe"), other=file+".txt", gone=Path.Combine(files,"zzz");
        string child=Path.Combine(nested,"notizen.txt"), similar=Path.Combine(sibling,"notizen.txt");
        string config=Path.Combine(root,"profile","rules.json");
        string output=Path.Combine(root,"report");
        void Require(bool value,string label){if(!value)throw new Exception("Testfehler: "+label);}
        string Scan(string name,Rule[] r)=>Walk([files],output,name,default,_=>{},r);
        Require(LoadList(config).Length==0,"Start ohne Einstellungen");
        foreach(var p in new[]{file,other,gone,child,similar})File.WriteAllText(p,"one");
        Scan("Vorher",[]);
        var targets=new[]{Rule.Create(folder+"\\",true),Rule.Create(file,false),Rule.Create(gone,false)};
        WriteList(config,targets);
        var read=LoadList(config);
        Require(read.SequenceEqual(targets),"Speichern");
        Require(read[0].Matches(child)&&!read[0].Matches(similar),"Ordnergrenze");
        Require(read[1].Matches(file.ToUpperInvariant())&&!read[1].Matches(other),"Dateigrenze");
        File.Delete(gone);
        foreach(var p in new[]{file,other,child,similar})File.WriteAllText(p,"two");
        var filtered=Scan("Vorher",read);
        Require(filtered.Contains("2 gelesen")&&filtered.Contains("2 ausgeschlossen")&&
            filtered.Contains("2 geändert · 0 neu · 0 nicht wiedergefunden"),filtered);
        Scan("Mit",read);
        WriteList(config,[]);
        var restored=Scan("Vorher",LoadList(config));
        Require(restored.Contains("4 geändert · 0 neu · 1 nicht wiedergefunden"),restored);
        Require(Scan("Mit",[]).Contains("0 geändert · 2 neu"),"Referenz mit Ausschlüssen");
        try{Rule.Create(@"C:\",true);throw new Exception("Laufwerkswurzel");}catch(InvalidDataException){}
        try{Rule.Create(@"C:\*.exe",false);throw new Exception("Platzhalter");}catch(InvalidDataException){}
        File.WriteAllText(config,"{");
        try{LoadList(config);throw new Exception("Konfigurationsfehler");}catch(System.Text.Json.JsonException){}
    }
}
