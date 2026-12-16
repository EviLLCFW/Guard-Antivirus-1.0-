using System;
using System.IO;
using System.Linq;
using System.Text.Json;

partial class Guard {
    internal static void VerifyProtection(string tempDirectory){
        static void Check(bool ok,string name){
            if(!ok)throw new InvalidOperationException("Protection · "+name);
        }
        var dir=Path.GetFullPath(tempDirectory);
        var file=Path.Combine(dir,"test.txt");
        var folder=new ProtectedItem(dir,true);
        Check(CoversItem(folder,file)&&!CoversItem(folder,dir+"2"),"folder boundary");
        Check(!CoversItem(new(file,false),file+".bak"),"exact file");
        var optIn=new ProtectionSettings();
        Check(!optIn.ClipboardAlerts&&optIn.Items.Count==0,"default off");
        optIn.Items.Add(folder);
        var copy=JsonSerializer.Deserialize<ProtectionSettings>(JsonSerializer.Serialize(optIn));
        Check(copy.Items.Single()==folder,"watch settings");
        Check(ParseIndicator("Example.ORG")?.ApiPath=="domains/example.org","domain endpoint");
        Check(ParseIndicator("https://example.org")?.ApiPath=="urls/aHR0cHM6Ly9leGFtcGxlLm9yZw","URL identifier");
        foreach(var bad in new[]{"ftp://example.org","file:///test.txt","https://user:test@example.org","example.org/path",
            "https://example.org/#token","example.org?token","..","https://ex\u202Eample.org"})
            Check(ParseIndicator(bad)==null,"invalid indicator");
        var indicator=ParseIndicator("http://127.0.0.1/?a=b");
        Check(indicator!=null&&LocalSignals(indicator).Count()==3,"local hints");
        const string sample="""
        {"data":{"type":"url","attributes":{"last_analysis_date":1690000000,"last_analysis_results":{
           "test1":{"category":"harmless","result":"clean"},
           "test2":{"category":"malicious","result":"phishing"}
        }}}}
        """;
        var report=ParseWebReport(sample,true);
        Check(report.Engines.Length==2&&report.Engines[0].Verdict=="phishing"&&report.Date.HasValue,"Web results");
        Check(ParseWebReport("""{"data":{"type":"domain","attributes":{}}}""",false).Engines.Length==0,"unknown domain");
    }
}
