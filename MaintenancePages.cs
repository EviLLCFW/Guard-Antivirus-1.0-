using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

partial class Guard
{
    static void MaintenanceBar(Panel p,string label,string summary,double ratio)
    {
        var top=Add(p,new DockPanel{Margin=new Thickness(0,5,0,0)});
        var metric=Text(top,summary,13);
        DockPanel.SetDock(metric,Dock.Right);
        Text(top,label,14,white);
        var rail=Add(p,new Grid{Height=7,Margin=new Thickness(0,3,0,8)});
        Add(rail,new Border{CornerRadius=new CornerRadius(4),Background=C(hair)});
        var bar=Add(rail,new Border{CornerRadius=new CornerRadius(4),HorizontalAlignment=HorizontalAlignment.Left,
            Background=ratio>=.9?C("#FFB47A"):Gradient("#4DA3D9",mint)});
        rail.SizeChanged+=(_,e)=>bar.Width=Math.Clamp(ratio,0,1)*e.NewSize.Width;
    }

    void CleanupPage(StackPanel page)
    {
        var panel=Surface(page);
        var top=Add(panel,new DockPanel());
        var usage=Stack(panel);
        void Disks(){
            usage.Children.Clear();
            try{
                foreach(var d in DriveInfo.GetDrives()){
                    try{
                        if(d.DriveType!=DriveType.Fixed || !d.IsReady || d.TotalSize<=0)continue;
                        var free=d.TotalFreeSpace;
                        MaintenanceBar(usage,d.Name+"   ·   "+d.DriveFormat,
                            LI($"{MaintenanceSize(free)} von {MaintenanceSize(d.TotalSize)} frei",$"{MaintenanceSize(free)} free of {MaintenanceSize(d.TotalSize)}",$"{MaintenanceSize(free)} libres sur {MaintenanceSize(d.TotalSize)}"),1d-(double)free/d.TotalSize);
                    } catch(Exception e) when(MaintenanceIO(e)){Text(usage,d.Name+L(" nicht verfügbar."," unavailable."," indisponible."));}
                }
            } catch(Exception e) when(MaintenanceIO(e)){Text(usage,L("Laufwerke konnten nicht abgefragt werden.","Could not read drive information.","Impossible de lire les informations des disques."));}
            if(usage.Children.Count==0)Text(usage,L("Keine lokalen Festplatten gefunden.","No local drives found.","Aucun disque local trouvé."));
        }
        var refresh=Btn(top,L("Aktualisieren","Refresh","Actualiser"),Disks);
        refresh.Margin=new Thickness(0);refresh.FontSize=13;
        DockPanel.SetDock(refresh,Dock.Right);
        Text(top,L("Speicherbelegung","Storage usage","Espace utilisé"),19,white);
        if(!testing)page.IsVisibleChanged+=(_,_)=>{if(page.IsVisible)Disks();};

        var inspect=Surface(page);
        Text(inspect,L("Dateien analysieren","Analyze files","Analyser les fichiers"),19,white);
        Text(inspect,L("Guard zeigt .tmp-Dateien im lokalen Temp-Ordner und Cache-Einträge ab sieben Tagen an. Bei großen Dateien bleibt die Suche auf den gewählten Ordner beschränkt.","Guard lists local Temp folder .tmp files and cache entries at least seven days old. Large file searches stay within the selected folder.","Guard affiche les fichiers .tmp du dossier Temp local et les entrées de cache datant d’au moins sept jours. La recherche de gros fichiers se limite au dossier sélectionné."),13);
        var toolbar=Add(inspect,new WrapPanel());
        var line=Text(inspect,L("Wähle eine Analyse. Erst nach deiner Bestätigung werden ausgewählte Einträge in den Papierkorb verschoben.","Choose an analysis. Guard moves selected items to the Recycle Bin only after you confirm.","Choisissez une analyse. Guard déplace les éléments sélectionnés vers la Corbeille après confirmation."),13);
        var control=Add(inspect,new WrapPanel());
        var output=Stack(inspect);
        var pager=Add(inspect,new WrapPanel());
        var chosen=new HashSet<MaintenanceFile>();
        MaintenanceResults matches=null;
        CancellationTokenSource pending=null;
        int index=0;
        const int pageSize=8;
        var cancel=Btn(control,L("Suche abbrechen","Cancel search","Annuler la recherche"),()=>pending?.Cancel());
        cancel.Visibility=Visibility.Collapsed;
        Button move=null;
        move=Btn(control,L("In den Papierkorb","Move to Recycle Bin","Mettre à la Corbeille"),async()=>{
            if(testing || chosen.Count==0 || busy || pending!=null)return;
            var selection=chosen.ToArray();
            string preview=string.Join("\n",selection.Take(5).Select(x=>x.Root.Label+"   ·   "+Path.GetFileName(x.Path)));
            if(selection.Length>5)preview+=LI($"\n… und {selection.Length-5} weitere markierte Dateien",$"\n… and {selection.Length-5} other selected files",$"\n… et {selection.Length-5} autres fichiers sélectionnés");
            if(MessageBox.Show(this,LI($"Nur die {selection.Length} markierten Dateien ({MaintenanceSize(selection.Sum(x=>x.Bytes))}) in den Windows-Papierkorb verschieben?\n\n{preview}\n\nSchließe betroffene Browser und Apps vorher. Änderungen seit der Analyse werden übersprungen. Speicher wird erst beim Leeren des Papierkorbs frei.",$"Move only the {selection.Length} selected files ({MaintenanceSize(selection.Sum(x=>x.Bytes))}) to the Windows Recycle Bin?\n\n{preview}\n\nClose affected browsers and apps first. Files changed since analysis are skipped. Space is freed when you empty the Recycle Bin.",$"Déplacer uniquement les {selection.Length} fichiers sélectionnés ({MaintenanceSize(selection.Sum(x=>x.Bytes))}) vers la Corbeille Windows ?\n\n{preview}\n\nFermez d’abord les navigateurs et applications concernés. Les fichiers modifiés depuis l’analyse seront ignorés. L’espace sera libéré une fois la Corbeille vidée."),
                L("Guard · Auswahl prüfen","Guard · Review selection","Guard · Vérifier la sélection"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes || busy)return;
            Busy(true);inspect.IsEnabled=false;
            int done=0;
            try {
                var areas=MaintenanceLocations(selection[0].Root.Kind);
                foreach(var entry in selection){
                    if(!IsLoaded)break;
                    line.Text=LI($"Papierkorb   ·   {done} von {selection.Length} verschoben",$"Recycle Bin   ·   {done} of {selection.Length} moved",$"Corbeille   ·   {done} sur {selection.Length} déplacés");
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                    if(IsLoaded && areas.Contains(entry.Root) && MaintenanceRecycle(entry)){
                        done++;matches.Items.Remove(entry);
                    }
                }
                line.Text=LI($"{done} im Papierkorb  ·  {selection.Length-done} nicht bestätigt. Für aktuelle Werte erneut analysieren.",$"{done} in Recycle Bin  ·  {selection.Length-done} unconfirmed. Analyze again for current values.",$"{done} dans la Corbeille  ·  {selection.Length-done} sans confirmation. Relancez l’analyse pour actualiser les valeurs.");
            } catch {line.Text=L("Vorgang unterbrochen. Bitte erneut analysieren.","Interrupted. Please analyze again.","Opération interrompue. Relancez l’analyse.");}
            finally{
                chosen.Clear();inspect.IsEnabled=true;Busy(false);index=0;Draw();Disks();
            }
        },true);
        move.Visibility=Visibility.Collapsed;
        void Summary(){
            move.Visibility=chosen.Count>0?Visibility.Visible:Visibility.Collapsed;
            move.Content=LI($"In den Papierkorb   ·   {chosen.Count} ausgewählt   ·   {MaintenanceSize(chosen.Sum(x=>x.Bytes))}",$"Recycle   ·   {chosen.Count} selected   ·   {MaintenanceSize(chosen.Sum(x=>x.Bytes))}",$"Corbeille   ·   {chosen.Count} sélectionnés   ·   {MaintenanceSize(chosen.Sum(x=>x.Bytes))}");
        }
        void Draw(){
            output.Children.Clear();pager.Children.Clear();Summary();
            if(matches==null)return;
            foreach(var entry in matches.Items.Skip(index).Take(pageSize)){
                var cell=Add(output,new DockPanel{Margin=new Thickness(0,4,0,3),LastChildFill=true});
                var size=Text(cell,MaintenanceSize(entry.Bytes),13,mint);
                size.VerticalAlignment=VerticalAlignment.Center;size.Margin=new Thickness(12,0,0,0);DockPanel.SetDock(size,Dock.Right);
                if(entry.Root.Kind!=MaintenanceKind.Large){
                    var box=Add(cell,new CheckBox{IsChecked=chosen.Contains(entry),Margin=new Thickness(0,0,12,0),VerticalAlignment=VerticalAlignment.Center});
                    System.Windows.Automation.AutomationProperties.SetName(box,entry.Path);
                    box.Checked+=(_,_)=>{chosen.Add(entry);Summary();};
                    box.Unchecked+=(_,_)=>{chosen.Remove(entry);Summary();};
                }
                var content=Stack(cell);
                var name=Text(content,Path.GetFileName(entry.Path),14,white);
                name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;
                name.ToolTip=entry.Path;
                var path=Text(content,$"{entry.Root.Label}   ·   {entry.Written.ToLocalTime():dd.MM.yyyy}   ·   {Path.GetDirectoryName(entry.Path)}",12);
                path.Margin=new Thickness(0,0,0,5);path.ToolTip=entry.Path;
                path.TextTrimming=TextTrimming.CharacterEllipsis;path.TextWrapping=TextWrapping.NoWrap;
            }
            if(matches.Items.Count<=pageSize)return;
            Btn(pager,L("Zurück","Previous","Précédent"),()=>{index-=pageSize;Draw();}).IsEnabled=index>0;
            Text(pager,$"  {index/pageSize+1} / {(matches.Items.Count+pageSize-1)/pageSize}     ",13).VerticalAlignment=VerticalAlignment.Center;
            Btn(pager,L("Weiter","Next","Suivant"),()=>{index+=pageSize;Draw();}).IsEnabled=index+pageSize<matches.Items.Count;
        }
        async Task Search(MaintenanceKind kind){
            if(busy||pending!=null||testing)return;
            string path=null;
            if(kind==MaintenanceKind.Large){
                var d=new OpenFolderDialog{Title=L("Lokalen Ordner für Dateien ab 100 MiB wählen","Choose a local folder for files of at least 100 MiB","Choisir un dossier local pour les fichiers d’au moins 100 Mio")};
                if(d.ShowDialog(this)!=true || busy)return;
                path=d.FolderName;
            }
            Busy(true);chosen.Clear();matches=null;index=0;Draw();
            using var cts=new CancellationTokenSource();pending=cts;
            cancel.Visibility=Visibility.Visible;line.Text=L("Suche läuft …","Searching…","Recherche en cours…");
            try{
                matches=await Task.Run(()=>{
                    List<MaintenanceRoot> locations;
                    if(kind==MaintenanceKind.Large){
                        if(!MaintenancePlainDirectory(path))throw new IOException();
                        locations=[new(path,kind,L("Nur Anzeige","View only","Lecture seule"))];
                    } else locations=MaintenanceLocations(kind);
                    return MaintenanceSearch(locations,cts.Token);
                });
                var extras=kind switch{
                    MaintenanceKind.Large=>L("Ab 100 MiB. Nur Anzeige.","At least 100 MiB. View only.","Au moins 100 Mio. Lecture seule."),
                    MaintenanceKind.Browser=>L("Edge, Chrome, Brave und Firefox. Schließe betroffene Browser vor dem Aufräumen. Cookies und Passwörter bleiben unberührt.","Edge, Chrome, Brave and Firefox. Close affected browsers before cleanup. Cookies and passwords are preserved.","Edge, Chrome, Brave et Firefox. Fermez les navigateurs concernés avant le nettoyage. Les cookies et mots de passe sont conservés."),
                    _=>L("Nur .tmp-Dateien direkt im Temp-Ordner.","Only .tmp files directly in the Temp folder.","Uniquement les fichiers .tmp directement dans le dossier Temp.")
                };
                var limitation=matches.Items.Count<matches.Matches?LI($" Die {matches.Items.Count} größten werden angezeigt.",$" Showing the {matches.Items.Count} largest files.",$" Affichage des {matches.Items.Count} plus gros fichiers."):"";
                line.Text=LI($"{matches.Matches:N0} Treffer  ·  {MaintenanceSize(matches.Bytes)}  ·  {matches.Skipped:N0} übersprungen. {extras}",$"{matches.Matches:N0} results  ·  {MaintenanceSize(matches.Bytes)}  ·  {matches.Skipped:N0} skipped. {extras}",$"{matches.Matches:N0} résultats  ·  {MaintenanceSize(matches.Bytes)}  ·  {matches.Skipped:N0} ignorés. {extras}")+limitation;
                Draw();
            } catch(OperationCanceledException){line.Text=L("Suche abgebrochen.","Search canceled.","Recherche annulée.");}
            catch(Exception){line.Text=L("Ordner nicht verfügbar. Wähle einen lokalen Ordner ohne Verknüpfungen.","Folder unavailable. Choose a local folder without links.","Dossier indisponible. Choisissez un dossier local sans liens.");}
            finally{pending=null;cancel.Visibility=Visibility.Collapsed;Busy(false);}
        }
        ActionButton(toolbar,L("Temp-Dateien","Temporary files","Fichiers temporaires"),async()=>await Search(MaintenanceKind.Temp),true);
        ActionButton(toolbar,L("Browser-Cache","Browser cache","Cache du navigateur"),async()=>await Search(MaintenanceKind.Browser));
        ActionButton(toolbar,L("Große Dateien","Large files","Gros fichiers"),async()=>await Search(MaintenanceKind.Large));
        Closed+=(_,_)=>pending?.Cancel();
    }
}
