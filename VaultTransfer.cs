using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

partial class Guard {
    async Task VaultTransfer(VaultDocument document) {
        if(vault==null||vaultJob!=null||testing)return;
        var store=vault;
        bool import=document==null;
        string path;
        try {
            if(import) {
                var pick=new OpenFileDialog{CheckFileExists=true,DereferenceLinks=false,AddToRecent=false,
                    Title=L("Verschlüsselte Kopie anlegen","Create encrypted copy","Créer une copie chiffrée")};
                if(pick.ShowDialog(this)!=true)return;
                path=pick.FileName;
            } else {
                var pick=new SaveFileDialog{FileName=document.Name,AddToRecent=false,OverwritePrompt=false,
                    Title=L("Neue unverschlüsselte Kopie speichern","Save new unencrypted copy","Enregistrer une nouvelle copie non chiffrée")};
                if(pick.ShowDialog(this)!=true)return;
                path=pick.FileName;
                if(File.Exists(path)) {
                    Notify(L("Wähle einen neuen Dateinamen. Vorhandene Dateien bleiben unverändert.",
                        "Choose a new name. Existing files are left untouched.",
                        "Choisissez un autre nom. Les fichiers existants restent intacts."),true);
                    return;
                }
            }
            if(vault!=store)return;
            store.CheckExternal(path);
        } catch {Notify(L("Bitte wähle einen Ort außerhalb des Tresors.","Choose a location outside the vault.","Choisissez un emplacement hors du coffre."),true);return;}

        using var cts=new CancellationTokenSource();
        vaultJob=cts;
        vaultActivity=Environment.TickCount64;
        var card=VaultHeader(import?L("Verschlüsseln und prüfen","Encrypt and verify","Chiffrer et vérifier"):
            L("Prüfen und exportieren","Verify and export","Vérifier et exporter"));
        var status=Text(card,L("Datei wird geprüft …","Checking file …","Vérification du fichier …"),14,mint);
        var cancel=Btn(card,L("Abbrechen","Cancel","Annuler"),()=>cts.Cancel());
        cancel.HorizontalAlignment=HorizontalAlignment.Left;
        long last=0;
        var progress=new Progress<long>(done=>{if(vaultJob==cts&&vault==store)status.Text=VtSize(done);});
        void Report(long bytes) {
            if(Environment.TickCount64-last<150)return;
            last=Environment.TickCount64;
            ((IProgress<long>)progress).Report(bytes);
        }
        try {
            await Task.Run(()=>{
                if(import)store.Import(path,cts.Token,Report);
                else store.Export(document,path,cts.Token,Report);
            });
            if(vault==store)Notify(import?
                L("Verschlüsselte Kopie geprüft. Das Original bleibt erhalten.","Encrypted copy verified. Original preserved.","Copie chiffrée vérifiée. Original conservé."):
                L("Geprüfte Kopie unverschlüsselt exportiert.","Verified copy exported without encryption.","Copie vérifiée et exportée sans chiffrement."));
        } catch(OperationCanceledException) {
            if(vault==store)Notify(L("Übertragung abgebrochen.","Transfer cancelled.","Transfert annulé."));
        } catch {
            if(vault==store)Notify(L("Übertragung fehlgeschlagen. Prüfe Integrität, Zugriffsrechte und Speicherplatz.",
                "Transfer failed. Check integrity, permissions and available space.",
                "Échec du transfert. Vérifiez l’intégrité, les droits et l’espace disponible."),true);
        } finally {
            vaultJob=null;
            if(vault!=store){store.Dispose();VaultLocked();}
            else VaultHome(true);
        }
    }
}
