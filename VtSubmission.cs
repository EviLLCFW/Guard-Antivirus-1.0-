using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

// Public submissions are separate from digest lookups. The caller collects consent
// and keeps the selected stream locked from the hash check until upload finishes.
internal static class VtSubmission
{
    internal const long MaxBytes = 650L * 1024 * 1024;
    const long DirectBytes = 32L * 1024 * 1024;
    const string Api = "https://www.virustotal.com/api/v3/";
    static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(12),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        AutomaticDecompression = DecompressionMethods.All
    }) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 8 * 1024 * 1024 };

    internal static Task<string> UploadAsync(FileStream file, string key, IProgress<long> progress, CancellationToken token)
        => UploadCore(Client, file, key, progress, token);

    internal static Task<(string Status, VtReport Report)> CheckAsync(string id, string hash, string key, CancellationToken token)
        => CheckCore(Client, id, hash, key, token);

    static Uri UploadTarget(string raw)
    {
        // The API documentation also shows an old http:// URL. Only accept that
        // exact service prefix and upgrade before creating any request.
        if (raw.StartsWith("http://www.virustotal.com/_ah/upload/", StringComparison.Ordinal))
            raw = "https://" + raw.Substring(7);
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps ||
            url.Port != 443 || url.UserInfo.Length != 0 || url.Fragment.Length != 0 ||
            url.IdnHost != "www.virustotal.com" || url.AbsolutePath == "/")
            throw new InvalidOperationException(Guard.L("Die Upload-Adresse von VirusTotal wurde aus Sicherheitsgründen abgelehnt.","The VirusTotal upload address was rejected for security reasons.","Adresse d’envoi VirusTotal refusée pour des raisons de sécurité."));
        return url;
    }

    static string ValidateId(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 512)
            throw new InvalidOperationException(Guard.L("Die VirusTotal-Analyse-ID fehlt oder ist ungültig.","Missing or invalid VirusTotal analysis ID.","Identifiant d’analyse VirusTotal absent ou invalide."));
        var core = id.TrimEnd('=');
        if (core.Length == 0 || id.Length - core.Length > 2 ||
            core.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('+' or '-' or '_')))
            throw new InvalidOperationException(Guard.L("Die VirusTotal-Analyse-ID ist ungültig.","Invalid VirusTotal analysis ID.","Identifiant d’analyse VirusTotal invalide."));
        return id;
    }

    static JsonElement Get(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var field) ? field : default;
    static string Text(JsonElement obj, string name)
    {
        var field = Get(obj,name);
        return field.ValueKind == JsonValueKind.String ? field.GetString() : "";
    }

    static async Task<JsonDocument> Send(HttpClient client, HttpRequestMessage request, string key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        key = key?.Trim();
        if (string.IsNullOrEmpty(key) || key.Length > 512 || key.Any(c => c < '!' || c > '~'))
            throw new InvalidOperationException(Guard.L("Bitte den VirusTotal-API-Schlüssel prüfen.","Check your VirusTotal API key.","Vérifiez votre clé API VirusTotal."));
        request.Headers.Add("x-apikey", key);
        request.Headers.Accept.ParseAdd("application/json");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(request.Method == HttpMethod.Post ? TimeSpan.FromMinutes(20) : TimeSpan.FromSeconds(30));
        try
        {
            using var response = await client.SendAsync(request,limit.Token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (response.StatusCode != HttpStatusCode.OK)
                throw new InvalidOperationException((int)response.StatusCode switch
                {
                    400 => Guard.L("VirusTotal hat die Anfrage abgelehnt. Bitte Datei und Analyse prüfen.","VirusTotal rejected the request. Check the file and analysis.","VirusTotal a refusé la demande. Vérifiez le fichier et l’analyse."),
                    401 => Guard.L("VirusTotal konnte den API-Schlüssel nicht bestätigen.","VirusTotal could not verify the API key.","VirusTotal n’a pas pu valider la clé API."),
                    403 => Guard.L("Dieses VirusTotal-Konto ist für die Anfrage nicht berechtigt.","This VirusTotal account is not authorized for the request.","Ce compte VirusTotal ne permet pas cette demande."),
                    404 => Guard.L("VirusTotal konnte die Analyse nicht finden.","VirusTotal could not find the analysis.","VirusTotal n’a pas trouvé l’analyse."),
                    413 => Guard.L("Die Datei ist für VirusTotal zu groß.","File too large for VirusTotal.","Fichier trop volumineux pour VirusTotal."),
                    429 => Guard.L("Das VirusTotal-Anfragelimit ist erreicht. Bitte später erneut prüfen.","VirusTotal request limit reached. Try again later.","Limite de requêtes VirusTotal atteinte. Réessayez plus tard."),
                    408 or 504 => Guard.L("VirusTotal hat nicht rechtzeitig geantwortet.","VirusTotal did not respond in time.","VirusTotal n’a pas répondu à temps."),
                    >= 500 => Guard.L("VirusTotal ist vorübergehend nicht verfügbar.","VirusTotal is temporarily unavailable.","VirusTotal est temporairement indisponible."),
                    _ => Guard.LI($"VirusTotal-Anfrage fehlgeschlagen (HTTP {(int)response.StatusCode}).",$"VirusTotal request failed (HTTP {(int)response.StatusCode}).",$"Échec de la requête VirusTotal (HTTP {(int)response.StatusCode}).")
                });
            var bytes = await response.Content.ReadAsByteArrayAsync(limit.Token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return JsonDocument.Parse(bytes);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new InvalidOperationException(Guard.L("Zeitüberschreitung bei VirusTotal. Bitte den Analysestatus prüfen.","VirusTotal timed out. Check analysis status.","Délai de réponse de VirusTotal dépassé. Vérifiez l’état de l’analyse."));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            token.ThrowIfCancellationRequested();
            throw new InvalidOperationException(Guard.L("Die Übertragung zu VirusTotal wurde unterbrochen. Bitte die Verbindung prüfen.","Transfer to VirusTotal interrupted. Check your connection.","Transfert vers VirusTotal interrompu. Vérifiez votre connexion."));
        }
        catch (JsonException)
        {
            throw new InvalidOperationException(Guard.L("VirusTotal hat keine lesbare Antwort zurückgegeben.","VirusTotal did not return a readable response.","VirusTotal n’a pas fourni de réponse lisible."));
        }
    }

    // MultipartFormDataContent owns the wrapper, but never the file itself.
    sealed class Sample(Stream file, long length, IProgress<long> progress) : HttpContent
    {
        protected override bool TryComputeLength(out long size) { size=length; return true; }
        protected override Task SerializeToStreamAsync(Stream target, TransportContext context) =>
            SerializeToStreamAsync(target,context,CancellationToken.None);
        protected override async Task SerializeToStreamAsync(Stream target, TransportContext context, CancellationToken token)
        {
            if (file.Position != 0 || file.Length != length) throw new IOException();
            byte[] buffer = new byte[128 * 1024];
            long sent = 0;
            try
            {
                while (sent < length)
                {
                    int count = await file.ReadAsync(buffer.AsMemory(0,(int)Math.Min(buffer.Length,length-sent)),token)
                        .ConfigureAwait(false);
                    if (count == 0) throw new EndOfStreamException();
                    await target.WriteAsync(buffer.AsMemory(0,count),token).ConfigureAwait(false);
                    sent += count;
                    progress?.Report(sent);
                }
            }
            finally { Array.Clear(buffer); }
        }
    }

    static bool LargeFile(long size)
    {
        if (size <= 0 || size > MaxBytes)
            throw new InvalidOperationException(Guard.L("Für den Upload bitte eine nicht leere Datei bis 650 MiB auswählen.","Select a non-empty file up to 650 MiB for upload.","Choisissez un fichier non vide de 650 Mio maximum."));
        return size > DirectBytes;
    }

    static async Task<string> UploadCore(HttpClient client, Stream file, string key, IProgress<long> progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!file.CanRead || !file.CanSeek || file.Position != 0)
            throw new InvalidOperationException(Guard.L("Der Dateianfang ist nicht lesbar. Bitte die Datei erneut auswählen.","Cannot read the start of the file. Select it again.","Début du fichier illisible. Sélectionnez-le de nouveau."));
        long length = file.Length;
        var target = new Uri(Api+"files");
        if (LargeFile(length))
        {
            using var get = new HttpRequestMessage(HttpMethod.Get,Api+"files/upload_url");
            using var address = await Send(client,get,key,token).ConfigureAwait(false);
            target = UploadTarget(Text(address.RootElement,"data"));
        }
        using var post = new HttpRequestMessage(HttpMethod.Post,target);
        var form = new MultipartFormDataContent();
        post.Content = form;
        var sample = new Sample(file,length,progress);
        sample.Headers.ContentType = new("application/octet-stream");
        form.Add(sample,"file","sample.bin");
        using var result = await Send(client,post,key,token).ConfigureAwait(false);
        var data = Get(result.RootElement,"data");
        if (Text(data,"type") is not ("" or "analysis"))
            throw new InvalidOperationException(Guard.L("VirusTotal hat keine Analyse bestätigt.","VirusTotal did not confirm an analysis.","VirusTotal n’a confirmé aucune analyse."));
        return ValidateId(Text(data,"id"));
    }

    static async Task<(string Status, VtReport Report)> CheckCore(HttpClient client, string id, string hash,
        string key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (hash?.Length != 64 || !hash.All(char.IsAsciiHexDigit))
            throw new InvalidOperationException(Guard.L("Der SHA-256-Wert der Datei ist ungültig.","The file’s SHA-256 value is invalid.","L’empreinte SHA-256 du fichier est invalide."));
        using var request = new HttpRequestMessage(HttpMethod.Get,Api+"analyses/"+Uri.EscapeDataString(ValidateId(id)));
        using var response = await Send(client,request,key,token).ConfigureAwait(false);
        var data = Get(response.RootElement,"data");
        var fields = Get(data,"attributes");
        var meta = Get(response.RootElement,"meta");
        var info = Get(meta,"file_info");
        if (Text(data,"type") is not ("" or "analysis") || (Get(data,"id").ValueKind != JsonValueKind.Undefined && Text(data,"id") != id))
            throw new InvalidOperationException(Guard.L("Die Antwort gehört zu einer anderen VirusTotal-Analyse.","The response belongs to a different VirusTotal analysis.","La réponse concerne une autre analyse VirusTotal."));
        foreach (var obj in new[]{info,meta,fields,Get(fields,"file_info"),data})
            if (Get(obj,"sha256").ValueKind != JsonValueKind.Undefined &&
                !hash.Equals(Text(obj,"sha256"),StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(Guard.L("Die Analyse gehört zu einer anderen Datei.","The analysis belongs to a different file.","L’analyse concerne un autre fichier."));

        string status = Text(fields,"status");
        if (status is "queued" or "in-progress") return (status,null);
        if (status != "completed")
            throw new InvalidOperationException(Guard.L("VirusTotal hat keinen gültigen Analysestatus gemeldet.","VirusTotal returned an invalid analysis status.","VirusTotal a renvoyé un état d’analyse invalide."));
        JsonElement? Optional(JsonElement obj,string name) =>
            Get(obj,name).ValueKind == JsonValueKind.Undefined ? null : Get(obj,name);
        var attributes = new {
            size=Optional(info,"size"), type_description=Optional(info,"type_description"),
            meaningful_name=Optional(info,"meaningful_name"),
            popular_threat_classification=Optional(fields,"popular_threat_classification"),
            last_analysis_results=Optional(fields,"results"), last_analysis_stats=Optional(fields,"stats"),
            last_analysis_date=Optional(fields,"date")
        };
        var fileJson = JsonSerializer.Serialize(new { data=new {id=hash,type="file",attributes} });
        return (status,VirusTotalClient.Parse(hash,fileJson));
    }

    sealed class LocalMock : HttpMessageHandler, IProgress<long>
    {
        internal string Reply;
        internal long Sent;
        internal int Calls;
        public void Report(long bytes) => Sent=bytes;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            Calls++;
            if (req.Headers.GetValues("x-apikey").Single()!="mock-token")
                throw new Exception("Testfehler bei der Anmeldung.");
            if (req.Method==HttpMethod.Post)
            {
                string body=Encoding.ASCII.GetString(await req.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
                if (req.RequestUri.AbsoluteUri != Api+"files" || !body.Contains("sample.bin") || !body.Contains("123456"))
                    throw new Exception("Ungültige Testdatei.");
            }
            else if (req.RequestUri.AbsoluteUri!=Api+"analyses/mock-ID") throw new Exception("Falsche Testadresse.");
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Reply)};
        }
    }

    internal static void SelfTest()
    {
        static void Reject(Action test) {
            try { test(); } catch(InvalidOperationException) { return; }
            throw new Exception("Unsichere Eingabe im VirusTotal-Test akzeptiert.");
        }
        Reject(()=>UploadTarget("https://www.virustotal.com.example.org/upload"));
        if (UploadTarget("http://www.virustotal.com/_ah/upload/test").Scheme!="https")
            throw new Exception("Upload-Adresse nicht verschlüsselt.");
        Reject(()=>UploadTarget("http://www.virustotal.com/upload"));
        Reject(()=>UploadTarget("https://key@www.virustotal.com/upload"));
        Reject(()=>LargeFile(MaxBytes+1));
        Reject(()=>ValidateId("../test"));
        UploadTarget("https://www.virustotal.com/_ah/upload/mock/");
        ValidateId("QUJDRA==");
        if (LargeFile(DirectBytes) || !LargeFile(DirectBytes+1) || !LargeFile(MaxBytes))
            throw new Exception("Upload-Grenzen stimmen nicht.");
        var mock = new LocalMock {Reply="""{"data":{"type":"analysis","id":"mock-ID"}}"""};
        using var client = new HttpClient(mock);
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("123456"));
        string id=UploadCore(client,stream,"mock-token",mock,default).GetAwaiter().GetResult();
        if (id!="mock-ID" || mock.Sent!=6 || !stream.CanRead) throw new Exception("Upload-Test fehlgeschlagen.");
        var hash = new string('a',64);
        (string Status,VtReport Report) Read() => CheckCore(client,id,hash,"mock-token",default).GetAwaiter().GetResult();
        foreach (string state in new[]{"queued","in-progress"}) {
            mock.Reply=JsonSerializer.Serialize(new{data=new{attributes=new{status=state}}});
            var waiting=Read();
            if (waiting.Status!=state || waiting.Report!=null) throw new Exception("Wartestatus fehlerhaft.");
        }
        mock.Reply=JsonSerializer.Serialize(new{meta=new{file_info=new{sha256=hash,size=6}},
            data=new{id,attributes=new{status="completed",date=1700000000,stats=new{malicious=1},
                results=new{Test=new{category="malicious",result="Test.Sample"}}}}});
        var completed=Read();
        if (completed.Status!="completed" || completed.Report.Size!=6 || completed.Report.Stats["malicious"]!=1 ||
            completed.Report.Engines.Single().Result!="Test.Sample" || completed.Report.Analysed?.ToUnixTimeSeconds()!=1700000000)
            throw new Exception("Ungültiges Analyseergebnis.");
        mock.Reply=mock.Reply.Replace(hash,new string('b',64));
        Reject(()=>Read());
        if (mock.Calls!=5)throw new Exception("Abweichende Zahl von Testanfragen.");
    }
}
