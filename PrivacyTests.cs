using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

partial class Guard {
    internal static void VerifyPrivacy(string root){
        static void Check(bool success,string label){
            if(!success)throw new InvalidOperationException("Privacy · "+label);
        }
        var values=new Dictionary<string,string>();
        Check(!NewPrivacyValue(values,"rt","True")&&!NewPrivacyValue(values,"rt",null),"first and missing");
        Check(NewPrivacyValue(values,"rt","False")&&!NewPrivacyValue(values,"rt","False"),"change exactly once");
        Check(StartupNameDigest(new[]{"Tool","A"})==StartupNameDigest(new[]{"A","tool"}),"startup order");
        Check(StartupNameDigest(new[]{"Tool","A"})!=StartupNameDigest(new[]{"ToolA"}),"startup boundaries");
        using var state=JsonDocument.Parse("""{"rt":false,"fw":true,"cfa":null}""");
        Check(PrivacyFlag(state.RootElement,"rt")==false&&PrivacyFlag(state.RootElement,"fw")==true&&
              PrivacyFlag(state.RootElement,"cfa")==null&&PrivacyFlag(state.RootElement,"av")==null,"unknown flags");
        Check(PrivacyLabel("Deny")!=PrivacyLabel("Allow")&&PrivacyLabel(null)!=PrivacyLabel("Allow"),"consent");

        static AddonAccess Manifest(string json){
            using var stream=new MemoryStream(Encoding.UTF8.GetBytes(json));
            return ReadAddonManifest("Test","Example",stream);
        }
        var addon=Manifest("""
        {"name":"__MSG_name__","version":"1.0","permissions":["history","storage","history"],
         "host_permissions":["https://*/*","https://example.org/*"],"optional_permissions":["cookies"],
         "content_scripts":[{"matches":["<all_urls>"]}]}
        """);
        Check(addon.Name=="Example"&&addon.Permissions.Length==3&&addon.Permissions.Contains("history")&&
            addon.Permissions.Contains("<all_urls>")&&!addon.Permissions.Contains("cookies"),"extension permissions");
        Check(Manifest("""{"name":"Sample","permissions":["storage","activeTab"]}""").Permissions.Length==0,"narrow access");
        Check(Manifest("""{"name":"Sample","permissions":["clipboardRead","proxy"]}""").Permissions.Length==2,"sensitive permissions");

        var rapid=new RapidChanges();
        for(int i=0;i<100;i++)Check(!rapid.Observe("same",i),"repeat write");
        for(int i=0;i<29;i++)Check(!rapid.Observe("path"+i,20000+i),"window");
        Check(rapid.Observe("last",20030),"burst");
        for(int i=0;i<50;i++)Check(!rapid.Observe("other"+i,21000+i),"cooldown");
        Check(DownloadNameRisk("invoice.pdf.EXE")&&DownloadNameRisk("abc\u202Etxt.exe")&&
            !DownloadNameRisk("notes.pdf")&&!DownloadNameRisk("release.1.exe"),"download names");
    }
}
