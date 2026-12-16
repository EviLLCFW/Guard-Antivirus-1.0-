using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

internal sealed record VtEngine(string Name, string Category, string Result, string Version, string Update);
internal sealed record VtReport(string Hash, string Name, string FileType, long? Size,
    DateTimeOffset? Analysed, string Threat, VtEngine[] Engines, Dictionary<string,int> Stats);

internal static class VirusTotalClient
{
    // This client knows only the digest. Neither file bytes nor the local path enter the request.
    const string Files = "https://www.virustotal.com/api/v3/files/";
    static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectTimeout = TimeSpan.FromSeconds(10)
    }) { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 16 * 1024 * 1024 };

    internal static Task<VtReport> FetchAsync(string hash, string key, CancellationToken token) =>
        FetchCoreAsync(Client, hash, key, token);

    static string NormalizedHash(string hash)
    {
        if (hash?.Length != 64 || !hash.All(char.IsAsciiHexDigit))
            throw new InvalidOperationException(Guard.L("Bitte einen gültigen SHA-256-Wert mit 64 Hexadezimalzeichen angeben.","Enter a valid SHA-256 value with 64 hexadecimal digits.","Saisissez une empreinte SHA-256 valide de 64 caractères hexadécimaux."));
        return hash.ToLowerInvariant();
    }

    static async Task<VtReport> FetchCoreAsync(HttpClient client, string hash, string key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        hash = NormalizedHash(hash);
        key = key?.Trim();
        if (string.IsNullOrEmpty(key) || key.Length > 512 || key.Any(c => c < '!' || c > '~'))
            throw new InvalidOperationException(Guard.L("Bitte den VirusTotal-API-Schlüssel prüfen.","Check your VirusTotal API key.","Vérifiez votre clé API VirusTotal."));

        using var request = new HttpRequestMessage(HttpMethod.Get, Files + hash);
        request.Headers.Add("x-apikey", key);
        request.Headers.Accept.ParseAdd("application/json");
        try
        {
            using var response = await client.SendAsync(request, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            if (response.StatusCode != HttpStatusCode.OK)
                throw new InvalidOperationException((int)response.StatusCode switch
                {
                    400 => Guard.L("VirusTotal konnte die Anfrage noch nicht verarbeiten. Bitte den SHA-256-Wert prüfen oder später erneut versuchen.","VirusTotal could not process the request. Check the SHA-256 value or try again later.","VirusTotal n’a pas pu traiter la demande. Vérifiez l’empreinte SHA-256 ou réessayez plus tard."),
                    401 => Guard.L("VirusTotal konnte den API-Schlüssel nicht bestätigen. Bitte Schlüssel und Konto prüfen.","VirusTotal could not verify the API key. Check your key and account.","VirusTotal n’a pas pu valider la clé API. Vérifiez la clé et votre compte."),
                    403 => Guard.L("Dieses VirusTotal-Konto hat keine Berechtigung für den Bericht.","This VirusTotal account cannot access the report.","Ce compte VirusTotal ne permet pas de consulter le rapport."),
                    429 => Guard.L("Das VirusTotal-Anfragelimit ist erreicht. Bitte später erneut versuchen.","VirusTotal request limit reached. Try again later.","Limite de requêtes VirusTotal atteinte. Réessayez plus tard."),
                    408 or 504 => Guard.L("VirusTotal hat nicht rechtzeitig geantwortet. Bitte später erneut versuchen.","VirusTotal did not respond in time. Try again later.","VirusTotal n’a pas répondu à temps. Réessayez plus tard."),
                    >= 500 => Guard.L("VirusTotal ist vorübergehend nicht verfügbar.","VirusTotal is temporarily unavailable.","VirusTotal est temporairement indisponible."),
                    _ => Guard.LI($"VirusTotal-Abfrage fehlgeschlagen (HTTP {(int)response.StatusCode}).",$"VirusTotal lookup failed (HTTP {(int)response.StatusCode}).",$"Échec de la recherche VirusTotal (HTTP {(int)response.StatusCode}).")
                });
            var bytes = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
            var report = Parse(hash, Encoding.UTF8.GetString(bytes));
            token.ThrowIfCancellationRequested();
            return report;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new InvalidOperationException(Guard.L("Zeitüberschreitung bei VirusTotal. Bitte erneut versuchen.","VirusTotal timed out. Try again.","Délai de réponse de VirusTotal dépassé. Réessayez."));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            token.ThrowIfCancellationRequested();
            throw new InvalidOperationException(Guard.L("Der VirusTotal-Bericht konnte nicht geladen werden. Bitte die Verbindung prüfen.","Could not load the VirusTotal report. Check your connection.","Impossible de charger le rapport VirusTotal. Vérifiez votre connexion."));
        }
    }

    static JsonElement Field(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) ? value : default;
    static string Str(JsonElement obj, string name)
    {
        var value = Field(obj,name);
        return value.ValueKind == JsonValueKind.String ? value.GetString().Trim() : "";
    }
    static long? Number(JsonElement obj, string name)
    {
        var value = Field(obj,name);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long n) && n >= 0 ? n : null;
    }

    internal static VtReport Parse(string hash, string json)
    {
        hash = NormalizedHash(hash);
        try
        {
            using var doc = JsonDocument.Parse(json ?? "");
            var data = Field(doc.RootElement, "data");
            var a = Field(data, "attributes");
            if (a.ValueKind != JsonValueKind.Object || Str(data,"type") is not ("" or "file"))
                throw new JsonException();
            foreach (var id in new[] { Str(data,"id"), Str(a,"sha256") })
                if (id.Length > 0 && !hash.Equals(id,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(Guard.L("Der VirusTotal-Bericht gehört zu einem anderen SHA-256-Wert.","The VirusTotal report belongs to a different SHA-256 value.","Le rapport VirusTotal correspond à une autre empreinte SHA-256."));

            var engines = new List<VtEngine>();
            var results = Field(a,"last_analysis_results");
            if (results.ValueKind == JsonValueKind.Object)
            {
                foreach (var pair in results.EnumerateObject())
                {
                    var item = pair.Value;
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string name = Str(item,"engine_name"), category = Str(item,"category").ToLowerInvariant();
                    engines.Add(new VtEngine(name == "" ? pair.Name : name, category == "" ? "unknown" : category,
                        Str(item,"result"), Str(item,"engine_version"), Str(item,"engine_update")));
                }
            }

            // Some reports have just a summary, some provide only per-engine details.
            var stats = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            var summary = Field(a,"last_analysis_stats");
            if (summary.ValueKind == JsonValueKind.Object)
                foreach (var pair in summary.EnumerateObject())
                    if (pair.Value.ValueKind == JsonValueKind.Number && pair.Value.TryGetInt32(out int n) && n >= 0)
                        stats[pair.Name.ToLowerInvariant()] = n;
            foreach (var group in engines.GroupBy(e => e.Category))
                stats[group.Key] = Math.Max(stats.GetValueOrDefault(group.Key), group.Count());

            string filename = Str(a,"meaningful_name");
            var names = Field(a,"names");
            if (filename == "" && names.ValueKind == JsonValueKind.Array)
                filename = names.EnumerateArray().FirstOrDefault(n => n.ValueKind == JsonValueKind.String).ToString();
            var label = Str(Field(a,"popular_threat_classification"),"suggested_threat_label");
            var date = Number(a,"last_analysis_date");
            var sorted = engines.OrderBy(e => e.Category switch { "malicious"=>0, "suspicious"=>1, _=>2 })
                .ThenBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).ToArray();
            return new VtReport(hash,filename,Str(a,"type_description"),Number(a,"size"),
                date is > 0 and <= 253402300799 ? DateTimeOffset.FromUnixTimeSeconds(date.Value) : null,
                label,sorted,stats);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException(Guard.L("VirusTotal hat keinen lesbaren Dateibericht zurückgegeben.","VirusTotal did not return a readable file report.","VirusTotal n’a pas renvoyé de rapport de fichier lisible."));
        }
    }

    // An in-memory handler prevents these tests from making any external requests.
    sealed class OfflineHandler : HttpMessageHandler
    {
        internal HttpStatusCode Status = HttpStatusCode.OK;
        internal string Payload;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            if (req.Method != HttpMethod.Get || req.RequestUri.AbsoluteUri != Files + new string('a',64) ||
                req.Content != null || req.Headers.GetValues("x-apikey").Single() != "offline-only")
                throw new Exception("Unerwartete VirusTotal-Testanfrage.");
            return Task.FromResult(new HttpResponseMessage(Status){Content = new StringContent(Payload)});
        }
    }

    internal static void SelfTest()
    {
        var hash = new string('A',64);
        var handler = new OfflineHandler { Payload = """
            {"data":{"type":"file","attributes":{
              "names":["test.exe"],"size":345,"last_analysis_date":1700000000,
              "popular_threat_classification":{"suggested_threat_label":"Test.Sample"},
              "last_analysis_stats":{"type-unsupported":2},
              "last_analysis_results":{
                "ScannerB":{"category":"undetected","result":null},
                "ScannerC":{"category":"suspicious","result":"Test.Generic"},
                "A":{"engine_name":"ScannerA","category":"malicious","result":"Test.Sample.A","engine_version":"1.0","engine_update":"20250101"}
              }
            }}}
            """ };
        using var fake = new HttpClient(handler);
        VtReport Read()=>FetchCoreAsync(fake,hash,"offline-only",default).GetAwaiter().GetResult();
        var r = Read();
        if (r.Name!="test.exe" || r.Size!=345 || r.Analysed?.ToUnixTimeSeconds()!=1700000000 ||
            r.Threat!="Test.Sample" || r.Stats["type-unsupported"]!=2 || r.Stats["malicious"]!=1 ||
            r.Engines[0]!=new VtEngine("ScannerA","malicious","Test.Sample.A","1.0","20250101") ||
            r.Engines[1].Category!="suspicious" || r.Engines[2].Result!="")
            throw new Exception("VirusTotal-Testbericht fehlerhaft.");
        if (Parse(hash,"{\"data\":{\"attributes\":{}}}").Stats.Count!=0)
            throw new Exception("Fehlende Ergebnisse wurden als Bewertung interpretiert.");
        handler.Status = HttpStatusCode.NotFound;
        if (Read()!=null) throw new Exception("Unbekannter Hash wurde falsch behandelt.");
        handler.Payload="offline-only";
        foreach (int status in new[]{200,301,400,401,403,429,503,504})
        {
            handler.Status=(HttpStatusCode)status;
            try { Read(); throw new Exception("VirusTotal-Fehler wurde nicht erkannt."); }
            catch (InvalidOperationException ex) when (!ex.Message.Contains("offline-only")) {}
        }
    }
}
