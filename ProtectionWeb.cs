using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

partial class Guard {
    sealed record WebIndicator(string Value,string Host,bool IsUrl,bool Insecure,bool IsIp){
        public string ApiPath=>IsUrl ?
            "urls/"+Convert.ToBase64String(Encoding.UTF8.GetBytes(Value)).TrimEnd('=').Replace('+','-').Replace('/','_')
            : "domains/"+Host;
    }
    static WebIndicator ParseIndicator(string input){
        string value=input?.Trim();
        if(string.IsNullOrEmpty(value)||value.Length>2048||value.Contains('\\')||value.Contains('#')||
            value.Any(c=>char.IsWhiteSpace(c)||char.IsControl(c)||char.GetUnicodeCategory(c)==UnicodeCategory.Format))return null;
        bool url=value.Contains("://");
        if(!url&&value.IndexOfAny(new[]{'/','@','%',':','?'})>=0)return null;
        if(!Uri.TryCreate(url?value:"https://"+value,UriKind.Absolute,out var uri)||
            uri.Scheme is not ("http" or "https") || !uri.IsWellFormedOriginalString() || uri.UserInfo.Length!=0)return null;
        try{
            string host=uri.IdnHost.ToLowerInvariant();
            bool ip=uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6;
            if(ip&&!url)return null;
            if(!ip && (host.Length>253 || !host.Contains('.') ||
               host.Split('.').Any(label=>label.Length is 0 or >63 || label[0]=='-' || label[^1]=='-' ||
                   label.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='-'))))return null;
            return new(url?value:host,host,url,uri.Scheme=="http",ip);
        }catch(UriFormatException){return null;}
    }
    static IEnumerable<string> LocalSignals(WebIndicator item){
        if(item.Insecure)yield return L("HTTP ohne Transportverschlüsselung","HTTP without transport encryption","HTTP sans chiffrement du transport");
        if(item.IsIp)yield return L("IP-Adresse statt Domain","IP address instead of a domain","Adresse IP à la place du domaine");
        if(item.Host.Split('.').Any(s=>s.StartsWith("xn--",StringComparison.Ordinal)))
            yield return L("Internationalisierte Domain. Prüfe ähnlich aussehende Buchstaben.","International domain. Check for look-alike letters.","Domaine internationalisé. Vérifiez les lettres ressemblantes.");
        if(!item.IsIp&&item.Host.Count(c=>c=='.')>=4)
            yield return L("Viele Subdomains. Prüfe den tatsächlichen Anbieter.","Many subdomains. Check the actual provider.","Nombreux sous-domaines. Vérifiez le fournisseur réel.");
        if(item.IsUrl&&item.Value.Contains('?'))
            yield return L("URL-Parameter können persönliche Daten enthalten.","URL parameters may contain personal data.","Les paramètres de l’URL peuvent contenir des données personnelles.");
    }

    sealed record WebVerdict(string Name,string Category,string Verdict);
    sealed record WebReport(DateTimeOffset? Date,WebVerdict[] Engines);
    static WebReport ParseWebReport(string json,bool url){
        using var doc=JsonDocument.Parse(json);
        var data=doc.RootElement.GetProperty("data");
        if(data.GetProperty("type").GetString()!=(url?"url":"domain"))throw new JsonException();
        var attributes=data.GetProperty("attributes");
        DateTimeOffset? date=null;
        if(attributes.TryGetProperty("last_analysis_date",out var time)&&time.ValueKind==JsonValueKind.Number&&
           time.TryGetInt64(out long stamp)&&stamp>0)date=DateTimeOffset.FromUnixTimeSeconds(stamp);
        var engines=new List<WebVerdict>();
        if(attributes.TryGetProperty("last_analysis_results",out var results)&&results.ValueKind==JsonValueKind.Object){
            foreach(var pair in results.EnumerateObject()){
                var result=pair.Value;
                string Field(string name)=>result.TryGetProperty(name,out var prop)&&prop.ValueKind==JsonValueKind.String?
                    ShortText(prop.GetString(),100):"";
                string engine=Field("engine_name");
                engines.Add(new(engine.Length==0?ShortText(pair.Name,100):engine,Field("category"),Field("result")));
            }
        }
        return new(date,engines.OrderBy(e=>e.Category switch{"malicious"=>0,"suspicious"=>1,_=>2}).ThenBy(e=>e.Name).ToArray());
    }
    static readonly HttpClient WebReports=new(new SocketsHttpHandler{
        AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.All,
        PooledConnectionLifetime=TimeSpan.FromMinutes(5),ConnectTimeout=TimeSpan.FromSeconds(10)
    }){Timeout=TimeSpan.FromSeconds(30),MaxResponseContentBufferSize=8*1024*1024};

    static void DrawWebReport(StackPanel output,WebReport report){
        if(report.Engines.Length==0){
            Text(output,L("Keine Scannerurteile verfügbar.","No engine verdicts available.","Aucun verdict disponible."),14,amber);
            return;
        }
        int malicious=report.Engines.Count(v=>v.Category=="malicious");
        int suspicious=report.Engines.Count(v=>v.Category=="suspicious");
        int phishing=report.Engines.Count(v=>v.Verdict.Contains("phishing",StringComparison.OrdinalIgnoreCase));
        Text(output,$"{malicious} / {report.Engines.Length} "+L("schädlich","malicious","malveillants")+
            "   ·   "+suspicious+" "+L("verdächtig","suspicious","suspects")+"   ·   "+phishing+" Phishing",18,
            malicious+phishing>0?alert:suspicious>0?amber:white);
        if(report.Date.HasValue)Text(output,L("Letzte Analyse","Last analysis","Dernière analyse")+"   "+report.Date.Value.ToLocalTime().ToString("g"),13);
        Text(output,L("Auch ohne Treffer kann eine Seite gefährlich sein.","Even with no detections, a site can be dangerous.","Un site peut être dangereux même sans détection."),13);
        foreach(var engine in report.Engines){
            var row=Add(output,new DockPanel());
            Text(row,engine.Name,14,white).Width=190;
            var category=BadgeTitle(engine.Category);
            Text(row,category+(engine.Verdict==""?"":"   ·   "+engine.Verdict),14,
                BadgeTint(engine.Category));
        }
    }

    static async Task LoadWebReport(StackPanel output,WebIndicator item,CancellationToken cancel){
        string key;
        try{key=VirusTotalKey.Load();}catch{key="";}
        if(string.IsNullOrEmpty(key)){
            Text(output,L("Speichere zuerst deinen API-Schlüssel unter VirusTotal.","Save your API key on the VirusTotal page first.","Enregistrez d’abord votre clé API dans VirusTotal."),14,amber);
            return;
        }
        try{
            Text(output,L("Bericht wird geladen …","Loading report…","Chargement du rapport…"));
            using var request=new HttpRequestMessage(HttpMethod.Get,"https://www.virustotal.com/api/v3/"+item.ApiPath);
            request.Headers.Add("x-apikey",key);
            using var response=await WebReports.SendAsync(request,cancel);
            output.Children.Clear();
            if(response.StatusCode!=HttpStatusCode.OK){
                Text(output,(int)response.StatusCode switch{
                    404=>L("Kein Bericht vorhanden. Sicherheit unbekannt.","No report found. Safety unknown.","Aucun rapport. Sécurité inconnue."),
                    401 or 403=>L("API-Schlüssel und Berechtigung prüfen.","Check API key and permissions.","Vérifiez la clé API et les autorisations."),
                    429=>L("Limit erreicht. Später erneut versuchen.","Rate limit reached. Try again later.","Limite atteinte. Réessayez plus tard."),
                    _=>L("Abfrage fehlgeschlagen","Request failed","Échec de la requête")+" (HTTP "+(int)response.StatusCode+")"
                },14,amber);
                return;
            }
            var json=await response.Content.ReadAsStringAsync(cancel);
            cancel.ThrowIfCancellationRequested();
            DrawWebReport(output,ParseWebReport(json,item.IsUrl));
        }catch{
            output.Children.Clear();
            if(!cancel.IsCancellationRequested)
                Text(output,L("Bericht nicht verfügbar. Verbindung und API prüfen.","Report unavailable. Check your connection and API.","Rapport indisponible. Vérifiez la connexion et l’API."),14,amber);
        }
    }

    void WebPage(StackPanel page){
        var box=ProtectionCard(page,L("Link auf Phishing prüfen","Check a link for phishing","Vérifier un lien suspect"),"\uE774");
        Text(box,L("Gib eine Domain oder vollständige HTTP(S)-URL ein. Guard öffnet die Seite nicht. Die manuelle Prüfung blockiert keine Webseiten.",
            "Enter a domain or a complete HTTP(S) URL. Guard does not visit the site. This manual check does not block websites.",
            "Entrez un domaine ou une URL HTTP(S) complète. Guard ne visite pas le site. Cette vérification manuelle ne bloque aucun site."));
        var input=Add(box,new TextBox{FontSize=15,Background=C(ink),Foreground=C(white),CaretBrush=C(mint),BorderBrush=C(hair),
            Padding=new Thickness(10,9,10,9),Margin=new Thickness(0,8,0,6),IsUndoEnabled=false});
        AutomationProperties.SetName(input,L("Domain oder URL","Domain or URL","Domaine ou URL"));
        Text(box,"example.org   ·   https://example.org/login",13);
        var actions=Add(box,new WrapPanel());
        var details=Stack(page);
        CancellationTokenSource stop=null;
        input.TextChanged+=(_,_)=>{stop?.Cancel();details.Children.Clear();};
        page.Unloaded+=(_,_)=>{stop?.Cancel();input.Clear();};
        Mark(Btn(actions,L("Lokal prüfen","Check locally","Vérifier localement"),()=>{
            stop?.Cancel();
            details.Children.Clear();
            var item=ParseIndicator(input.Text);
            var view=ProtectionCard(details,L("Lokale Prüfung","Local check","Vérification locale"),"\uE721");
            if(item==null){
                Text(view,L("Gib eine Domain oder HTTP(S)-URL ohne Zugangsdaten, Leerzeichen oder # ein. Maximal 2048 Zeichen.",
                    "Enter a domain or HTTP(S) URL without credentials, spaces or #. Maximum 2048 characters.",
                    "Entrez un domaine ou une URL HTTP(S) sans identifiants, espaces ni #. 2048 caractères maximum."),14,amber);
                return;
            }
            Text(view,item.Host,18,white);
            foreach(string warning in LocalSignals(item))Text(view,"•  "+warning,14,amber);
            Text(view,L("Diese Merkmale allein zeigen nicht, ob die Seite sicher ist.","These hints alone cannot establish that the site is safe.","Ces indices seuls ne garantissent pas la sécurité du site."),13);
            var consent=ProtectionCard(details,L("Optionaler VirusTotal-Bericht","Optional VirusTotal report","Rapport VirusTotal facultatif"),"\uE72E");
            Text(consent,L("Mit deiner Bestätigung sendet Guard die folgende Adresse und deinen API-Schlüssel an VirusTotal. Die Adresse kann dort öffentlich werden. Sende keine privaten Links oder Tokens.",
                "Confirming sends the address below and your API key to VirusTotal. The address may become public. Never send private links or tokens.",
                "En confirmant, vous envoyez cette adresse et votre clé API à VirusTotal. L’adresse peut devenir publique. N’envoyez aucun lien privé ni jeton."),14,amber);
            Text(consent,item.Value,14,white);
            var buttons=Add(consent,new WrapPanel());
            var output=Stack(consent);
            Button send=null;
            send=Btn(buttons,item.IsUrl?L("URL an VirusTotal senden","Send URL to VirusTotal","Envoyer l’URL à VirusTotal"):
                L("Domain an VirusTotal senden","Send domain to VirusTotal","Envoyer le domaine à VirusTotal"),async ()=>{
                if(testing)return;
                send.IsEnabled=false;
                output.Children.Clear();
                using var token=new CancellationTokenSource();
                stop=token;
                try{await LoadWebReport(output,item,token.Token);}
                finally{if(stop==token)stop=null;send.IsEnabled=true;}
            },true);
            Mark(send,"\uE8A7");
        },true),"\uE721");
        Btn(actions,L("Leeren","Clear","Effacer"),()=>input.Clear());
    }
}
