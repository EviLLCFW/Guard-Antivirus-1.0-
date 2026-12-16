using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Guard {
    TextBlock updateStatus;
    bool checkingVersion;
    string lastUpdateAlert="";
    static bool UpdateUri(string value,out Uri uri){
        return Uri.TryCreate(value,UriKind.Absolute,out uri)&&uri.Scheme==Uri.UriSchemeHttps&&
            !uri.IsLoopback&&uri.UserInfo.Length==0&&uri.Query.Length==0&&uri.Fragment.Length==0&&value.Length<=1024;
    }
    static Version ReadVersion(string json){
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=4});
        if(!Version.TryParse(doc.RootElement.GetProperty("version").GetString(),out var result))throw new InvalidDataException();
        return result;
    }
    static bool MoreRecent(Version v)=>new Version(v.Major,v.Minor,Math.Max(0,v.Build),Math.Max(0,v.Revision))>new Version(1,0,0,0);
    static void VerifyUpdates(){
        if(!UpdateUri("https://example.org/guard.json",out _)||UpdateUri("http://example.org",out _)||UpdateUri("https://user@example.org",out _)||
            MoreRecent(ReadVersion("""{"version":"1.0.0.0"}"""))||!MoreRecent(ReadVersion("""{"version":"1.0.1"}""")))throw new Exception("Update settings");
        try{ReadVersion("""{"version":"x"}""");throw new Exception("Bad version");}catch(InvalidDataException){}
    }
    void UpdateSettings(Panel page){
        var box=Surface(page);
        Text(box,L("Guard-Updates","Guard updates","Mises à jour de Guard"),20,white);
        Text(box,L("Optional beim Start und alle 24 Stunden nach Versionen suchen. Gib die HTTPS-Adresse einer vertrauenswürdigen JSON-Datei an. Guard meldet neue Versionen und installiert nichts.",
            "Optionally check at startup and every 24 hours. Enter a trusted JSON file’s HTTPS address. Guard only notifies you of new versions.",
            "Vérification facultative au démarrage puis toutes les 24 heures. Indiquez l’adresse HTTPS d’un fichier JSON fiable. Guard signale les versions sans rien installer."),13);
        var field=Add(box,new TextBox{Text=prefs.UpdateSource??"",MaxLength=1024,Foreground=C(white),Background=C(ink),
            BorderBrush=C(hair),Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,7,0,3)});
        System.Windows.Automation.AutomationProperties.SetName(field,"HTTPS URL");
        var row=Add(box,new WrapPanel());
        Btn(row,L("Speichern und prüfen","Save and check","Enregistrer et vérifier"),async()=>{
            if(!UpdateUri(field.Text.Trim(),out var url)){
                Notify(L("HTTPS-Adresse ohne Anmeldedaten oder Abfrageparameter angeben.","Enter an HTTPS address without credentials or query parameters.","Indiquez une adresse HTTPS sans identifiants ni paramètres."),true);
                return;
            }
            if(checkingVersion)return;
            prefs.UpdateSource=url.AbsoluteUri;
            SavePrefs();await CheckVersion();
        },true);
        Btn(row,L("Deaktivieren","Disable","Désactiver"),()=>{
            prefs.UpdateSource=field.Text="";SavePrefs();updateStatus.Text=NoFeed;lastUpdateAlert="";
        });
        updateStatus=Text(box,UpdateUri(prefs.UpdateSource,out _)?L("Bereit","Ready","Prêt"):NoFeed,13,mint);
        Text(box,"JSON    { \"version\": \"1.0\" }",12);
    }
    static string NoFeed=>L("Aus · Keine Update-Quelle eingerichtet","Off · No update source configured","Désactivé · Aucune source configurée");
    void StartUpdates(){
        var timer=new DispatcherTimer{Interval=TimeSpan.FromDays(1)};
        timer.Tick+=async(_,_)=>await CheckVersion();
        Closed+=(_,_)=>timer.Stop();
        timer.Start();_ = CheckVersion();
    }
    async Task CheckVersion(){
        string source=prefs.UpdateSource;
        if(testing||checkingVersion||!UpdateUri(source,out var url))return;
        checkingVersion=true;
        updateStatus.Text=L("Version wird geprüft …","Checking version …","Vérification…");
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(12));
            using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false}){MaxResponseContentBufferSize=32768};
            string json=await client.GetStringAsync(url,timeout.Token);
            var next=ReadVersion(json);
            if(source!=prefs.UpdateSource)return;
            if(MoreRecent(next)){
                updateStatus.Text=L("Quelle meldet Guard ","Source reports Guard ","La source indique Guard ")+next;
                if(lastUpdateAlert!=next.ToString())ShowAlert(updateStatus.Text,url.Host);
                lastUpdateAlert=next.ToString();
            }else updateStatus.Text=L("Keine neuere Version gemeldet.","No newer version reported.","Aucune version plus récente signalée.");
        }catch{
            if(source==prefs.UpdateSource)updateStatus.Text=L("Quelle nicht erreichbar oder ungültiges Versionsformat.","Source unavailable or version data invalid.","Source inaccessible ou version invalide.");
        }finally{checkingVersion=false;}
    }
}
