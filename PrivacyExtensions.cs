using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Guard {
    sealed record AddonAccess(string Browser,string Name,string Version,string[] Permissions);
    sealed class AddonResults {
        public readonly List<AddonAccess> Items=new();
        public int Skipped;
        public int Attempts;
        public bool Capped;
    }
    static string PermissionMeaning(string permission)=>permission switch{
        "<all_urls>" or "*://*/*" or "http://*/*" or "https://*/*"=>
            L("Viele Websites","Broad site access","Accès étendu aux sites"),
        "clipboardRead"=>L("Zwischenablage lesen","Read clipboard","Lire le presse-papiers"),
        "clipboardWrite"=>L("Zwischenablage ändern","Change clipboard","Modifier le presse-papiers"),
        "history"=>L("Browserverlauf","Browsing history","Historique de navigation"),
        "cookies"=>"Cookies",
        "tabs"=>L("Tab-Informationen","Tab details","Informations sur les onglets"),
        "downloads"=>L("Downloads verwalten","Manage downloads","Gérer les téléchargements"),
        "management"=>L("Erweiterungen verwalten","Manage extensions","Gérer les extensions"),
        "proxy"=>"Proxy",
        "nativeMessaging"=>L("Lokale Programme","Native applications","Applications locales"),
        "debugger"=>"Debugger",
        "webRequest" or "webRequestBlocking"=>L("Netzwerkanfragen","Network requests","Requêtes réseau"),
        "scripting"=>L("Skripte ausführen","Run scripts","Exécuter des scripts"),
        "bookmarks"=>L("Lesezeichen","Bookmarks","Marque-pages"),
        "desktopCapture" or "tabCapture"=>L("Bildschirmaufnahme","Screen capture","Capture d’écran"),
        _=>null
    };
    static AddonAccess ReadAddonManifest(string browser,string id,Stream stream){
        using var doc=JsonDocument.Parse(stream,new JsonDocumentOptions{
            AllowTrailingCommas=true,CommentHandling=JsonCommentHandling.Skip,MaxDepth=48
        });
        var root=doc.RootElement;
        string Read(string field)=>root.TryGetProperty(field,out var val)&&val.ValueKind==JsonValueKind.String?
            ShortText(val.GetString(),90):"";
        var name=Read("name");
        if(name.Length==0||name.StartsWith("__MSG_",StringComparison.Ordinal))name=ShortText(id,75);
        var permissions=new HashSet<string>();
        void ReadArray(JsonElement obj,string key){
            if(!obj.TryGetProperty(key,out var arr)||arr.ValueKind!=JsonValueKind.Array)return;
            foreach(var val in arr.EnumerateArray()){
                if(val.ValueKind!=JsonValueKind.String)continue;
                string item=val.GetString();
                if(PermissionMeaning(item)!=null)permissions.Add(item);
                else if(item.StartsWith("*://*/",StringComparison.Ordinal)||item.StartsWith("https://*/",StringComparison.Ordinal)||
                        item.StartsWith("http://*/",StringComparison.Ordinal))
                    permissions.Add("*://*/*");
            }
        }
        // Optional permissions are not necessarily requested. Never open browser preferences.
        ReadArray(root,"permissions");
        ReadArray(root,"host_permissions");
        if(root.TryGetProperty("content_scripts",out var scripts)&&scripts.ValueKind==JsonValueKind.Array)
            foreach(var script in scripts.EnumerateArray())
                if(script.ValueKind==JsonValueKind.Object)ReadArray(script,"matches");
        return new(browser,name,Read("version"),permissions.Order().ToArray());
    }
    static bool LocalMetadata(string path){
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)return false;
        string current=Path.GetPathRoot(path);
        foreach(var part in path[current.Length..].Split(Path.DirectorySeparatorChar)){
            if(part.Length==0)continue;
            current=Path.Combine(current,part);
            if((File.GetAttributes(current)&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)return false;
        }
        return true;
    }
    static IEnumerable<string> AddonDirectories(string folder,AddonResults results,string pattern="*",bool files=false){
        try{
            if(!LocalMetadata(folder)){results.Skipped++;return Array.Empty<string>();}
            var entries=(files?Directory.EnumerateFiles(folder,pattern):Directory.EnumerateDirectories(folder,pattern))
                .Take(257).ToArray();
            if(entries.Length>256)results.Capped=true;
            return entries.Take(256);
        }catch(FileNotFoundException){return Array.Empty<string>();}
        catch(DirectoryNotFoundException){return Array.Empty<string>();}
        catch{results.Skipped++;return Array.Empty<string>();}
    }
    static void CheckAddon(AddonResults results,string browser,string id,string path,bool packed){
        if(++results.Attempts>300){results.Capped=true;return;}
        const int maxManifest=1024*1024;
        try{
            if(!LocalMetadata(path)){results.Skipped++;return;}
            using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(file.Length>(packed?32*1024*1024:maxManifest)){results.Skipped++;return;}
            if(!packed){
                results.Items.Add(ReadAddonManifest(browser,id,file));
                return;
            }
            // Read only the manifest of a Firefox extension. Never extract or execute extension files.
            using var archive=new ZipArchive(file,ZipArchiveMode.Read);
            var entry=archive.GetEntry("manifest.json");
            if(entry==null||entry.Length>maxManifest){results.Skipped++;return;}
            using var source=entry.Open();
            byte[] data=new byte[(int)entry.Length];
            source.ReadExactly(data);
            if(source.ReadByte()!=-1){results.Skipped++;return;}
            results.Items.Add(ReadAddonManifest(browser,id,new MemoryStream(data)));
        }catch{results.Skipped++;}
    }

    static AddonResults ReviewAddons(string local,string roaming){
        var results=new AddonResults();
        if(Path.IsPathFullyQualified(local)){
            foreach(var (browser,subdir) in new[]{
                ("Chrome",@"Google\Chrome\User Data"),("Edge",@"Microsoft\Edge\User Data"),("Brave",@"BraveSoftware\Brave-Browser\User Data")}){
                var root=Path.Combine(local,subdir);
                foreach(var profile in AddonDirectories(root,results,"Profile *").Prepend(Path.Combine(root,"Default"))){
                    foreach(var folder in AddonDirectories(Path.Combine(profile,"Extensions"),results)){
                        var id=Path.GetFileName(folder);
                        if(id.Length!=32||id.Any(c=>c<'a'||c>'p'))continue;
                        foreach(var version in AddonDirectories(folder,results)){
                            if(results.Attempts>=300){results.Capped=true;return results;}
                            CheckAddon(results,browser,id,Path.Combine(version,"manifest.json"),false);
                        }
                    }
                }
            }
        }
        if(Path.IsPathFullyQualified(roaming)){
            foreach(var profile in AddonDirectories(Path.Combine(roaming,@"Mozilla\Firefox\Profiles"),results)){
                foreach(var file in AddonDirectories(Path.Combine(profile,"extensions"),results,"*.xpi",true)){
                    if(results.Attempts>=300){results.Capped=true;return results;}
                    CheckAddon(results,"Firefox",Path.GetFileNameWithoutExtension(file),file,true);
                }
            }
        }
        return results;
    }
    void BrowserPermissionPanel(StackPanel page){
        var box=ProtectionCard(page,L("Browser-Erweiterungen","Browser extensions","Extensions de navigateur"),"\uE774");
        Text(box,L("Lokale Prüfung der Erweiterungsmanifeste von Chrome, Edge, Brave und Firefox in Standardprofilen. Guard liest keine Browserdaten wie Verlauf oder Cookies. Auch ältere oder deaktivierte Versionen können erscheinen.",
            "Local review of extension manifests in standard Chrome, Edge, Brave and Firefox profiles. Guard does not read browsing history or cookies. Old or disabled versions may appear.",
            "Vérification locale des manifestes des extensions des profils standard de Chrome, Edge, Brave et Firefox. Guard ne lit ni historique ni cookies. Des versions anciennes ou désactivées peuvent apparaître."),13);
        var actions=Add(box,new WrapPanel());
        var output=Stack(box);
        Button run=null;
        run=Btn(actions,L("Berechtigungen prüfen","Review permissions","Vérifier les autorisations"),async ()=>{
            if(testing)return;
            run.IsEnabled=false;
            output.Children.Clear();
            Text(output,L("Manifeste werden geprüft …","Checking manifests…","Vérification des manifestes…"));
            try{
                var results=await Task.Run(()=>ReviewAddons(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)));
                output.Children.Clear();
                int broad=results.Items.Count(i=>i.Permissions.Length!=0);
                Text(output,LI($"{results.Items.Count} Manifeste   ·   {broad} mit weitreichenden Rechten   ·   {results.Skipped} übersprungen",
                    $"{results.Items.Count} manifests   ·   {broad} requesting broad permissions   ·   {results.Skipped} skipped",
                    $"{results.Items.Count} manifestes   ·   {broad} avec droits étendus demandés   ·   {results.Skipped} ignorés"),15,broad>0?amber:white);
                if(results.Capped)Text(output,L("Prüflimit erreicht. Ergebnis unvollständig.","Review limit reached. Results incomplete.","Limite atteinte. Résultats partiels."),13,amber);
                Text(output,L("Die Liste zeigt ausgewählte angeforderte Rechte. Sie belegt weder erteilten Zugriff noch Schadsoftware. Prüfe unnötige Rechte im Browser.",
                    "These are selected requested permissions. They do not prove access was granted or that malware is present. Review unnecessary permissions in the browser.",
                    "La liste indique certaines autorisations demandées. Elle ne prouve ni l’accès effectif ni la présence de logiciels malveillants. Vérifiez les droits inutiles dans le navigateur."),13);
                foreach(var item in results.Items.OrderByDescending(x=>x.Permissions.Length)){
                    Text(output,item.Name+"   ·   "+item.Browser+"   "+item.Version,15,white);
                    Text(output,item.Permissions.Length==0?L("Kein ausgewähltes Recht erkannt","No matching permissions","Aucune autorisation ciblée"):
                        string.Join("   ·   ",item.Permissions.Select(PermissionMeaning).Distinct()),13,item.Permissions.Length>0?amber:dim);
                }
            }catch{
                output.Children.Clear();
                Text(output,L("Manifeste konnten nicht gelesen werden.","Could not read manifests.","Impossible de lire les manifestes."),14,amber);
            }finally{run.IsEnabled=true;}
        },true);
    }
}
