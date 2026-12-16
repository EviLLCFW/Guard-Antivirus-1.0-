using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using Microsoft.Win32;

partial class Guard {
    void QuickScan()=>_ = Work(L("Schnellscan","Quick scan","Analyse rapide"),"Start-MpScan -ScanType QuickScan");
    Border statsBox;
    TextBlock section;
    void Dashboard() {
        var home=pages[0];
        var backdrop=Add(home,new Grid{Margin=new Thickness(0,0,0,8)});
        heroFill=Add(backdrop,new Border{CornerRadius=new CornerRadius(21),
            Background=Gradient("#16273B","#0B4449",14),BorderThickness=new Thickness(1),
            BorderBrush=Gradient("#264055","#276060")});
        var layer=Add(backdrop,new Canvas{IsHitTestVisible=false,ClipToBounds=true});
        var waves=Add(layer,Waves());
        layer.SizeChanged+=(_,e)=>{waves.Width=Math.Max(0,e.NewSize.Width-10);waves.Height=Math.Max(0,e.NewSize.Height-13);};
        var fadeWaves=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
        fadeWaves.GradientStops.Add(new GradientStop(Colors.Transparent,.36));
        fadeWaves.GradientStops.Add(new GradientStop(Colors.White,.65));
        fadeWaves.GradientStops.Add(new GradientStop(Colors.White,.94));
        fadeWaves.GradientStops.Add(new GradientStop(Colors.Transparent,1));
        waves.OpacityMask=fadeWaves;
        waves.Margin=new Thickness(2,6,8,7);
        waves.SizeChanged+=(_,e)=>waves.Clip=new RectangleGeometry(new Rect(0,0,e.NewSize.Width,e.NewSize.Height),18,18);
        hero=Add(backdrop,new Border());
        var area=new DockPanel();hero.Child=area;
        medallion=new Canvas{Width=300,Height=240};
        shield=Add(area,new Viewbox{Child=medallion,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center});
        DockPanel.SetDock(shield,Dock.Right);
        var intro=Stack(area);
        intro.VerticalAlignment=VerticalAlignment.Center;
        eyebrow=Text(intro,"MICROSOFT DEFENDER",12,mint);eyebrow.FontWeight=FontWeights.SemiBold;
        heading=Text(intro,L("Status wird geladen","Loading status","Chargement en cours"),32,white);
        heading.Foreground=Brushes.White;
        heading.Margin=new Thickness(0,1,0,1);
        details=Text(intro,L("Verbindung mit Microsoft Defender wird hergestellt …","Connecting to Microsoft Defender …","Connexion à Microsoft Defender…"),15,"#CBDAE6");
        var links=Add(intro,new WrapPanel());
        var start=ActionButton(links,L("Schnellscan starten","Start quick scan","Analyse rapide"),QuickScan,true);
        start.Margin=new Thickness(0,15,10,5);start.Padding=new Thickness(14,12,14,12);Mark(start,"\uE768",16);
        rating=Btn(links,"Guard   – / 100",()=>ShowPage(15));
        rating.Foreground=new SolidColorBrush(Color.FromRgb(178,251,237));rating.Background=C("#60204351");rating.BorderBrush=C("#803A7B7D");
        rating.Padding=new Thickness(14,12,14,12);rating.Margin=new Thickness(0,15,0,5);rating.ToolTip=names[15];
        ShowShield(null);
        PaintHero();
        var liveBox=Stack(home);
        var live=Add(liveBox,new DockPanel());
        var compact=Btn(live,L("Desktop-Widget","Desktop widget","Widget de bureau"),ToggleWidget);
        DockPanel.SetDock(compact,Dock.Right);compact.FontSize=12;compact.VerticalAlignment=VerticalAlignment.Center;
        compact.Margin=new Thickness(0);compact.Padding=new Thickness(11,5,11,5);compact.Background=Glass();compact.Foreground=C(dim);
        Mark(compact,"\uE8B5",13);
        section=Text(live,L("Live-Aktivität","Live activity","Activité en direct"),19,white);
        var tiles=Add(liveBox,new UniformGrid{Columns=3,Margin=new Thickness(-6,0,-6,12)});
        BuildCharts(tiles);ArrangeTiles(tiles);
        var stats=Surface(home);statsBox=(Border)stats.Parent;
        var bar=Add(stats,new DockPanel());
        var update=ActionButton(bar,L("Signaturen aktualisieren","Update signatures","Actualiser les signatures"),async()=>await Work(L("Signaturupdate","Signature update","Mise à jour des signatures"),"Update-MpSignature"));
        update.FontSize=13;update.Padding=new Thickness(13,9,13,9);
        update.Margin=new Thickness(0);
        Mark(update,"\uE896",15);DockPanel.SetDock(update,Dock.Right);
        Text(bar,L("Schutzaktivität","Protection activity","Activité de protection"),18,white);
        var columns=Add(stats,new UniformGrid{Columns=3,Margin=new Thickness(0,17,0,0)});
        TextBlock Stat(string caption,int i){
            var cell=new StackPanel();
            Add(columns,new Border{Child=cell,BorderBrush=C(hair),BorderThickness=new Thickness(i==0?0:1,0,0,0),
                Padding=new Thickness(i==0?0:16,0,4,0)});
            var label=Text(cell,caption,13);label.Margin=new Thickness(0,0,0,5);
            var value=Text(cell,"–",14,white);value.FontWeight=FontWeights.SemiBold;
            value.Margin=new Thickness(0);
            return value;
        }
        version=Stat(L("Virensignaturen","Virus signatures","Signatures antivirus"),0);
        updated=Text((Panel)version.Parent,"–",12);updated.Margin=new Thickness(0,3,0,0);
        lastQuick=Stat(L("Letzter Schnellscan","Last quick scan","Dernière analyse rapide"),1);
        FinishDashboard(home);
        lastFull=Stat(L("Letzter Vollscan","Last full scan","Dernière analyse complète"),2);
    }

    void ScanPage() {
        var scan=pages[1];
        Text(scan,L("Microsoft Defender behandelt Funde gemäß deinen Windows-Einstellungen.","Microsoft Defender handles detections according to your Windows settings.","Microsoft Defender traite les menaces selon vos paramètres Windows.")).Margin=new Thickness(0,0,0,13);
        void Option(string label,string caption,string symbol,Action action,bool select=false){
            var band=Surface(scan);
            var dock=Add(band,new DockPanel());
            var button=ActionButton(dock,select?L("Auswählen","Select","Choisir"):L("Starten","Start","Démarrer"),action,label==L("Schnellscan","Quick scan","Analyse rapide"));
            AutomationProperties.SetName(button,label+" "+(select?L("auswählen","select","choisir"):L("starten","start","démarrer")));
            button.MinWidth=116;button.Margin=new Thickness(12,0,0,0);
            DockPanel.SetDock(button,Dock.Right);button.VerticalAlignment=VerticalAlignment.Center;
            var icon=Chip(dock,symbol,1,46);icon.Margin=new Thickness(0,0,17,0);
            var desc=Stack(dock);Text(desc,label,18,white);Text(desc,caption,14);
        }
        Option(L("Schnellscan","Quick scan","Analyse rapide"),L("Prüft häufig angegriffene Bereiche.","Checks areas frequently targeted by threats.","Vérifie les zones souvent ciblées."),"\uE945",QuickScan);
        Option(L("Vollscan","Full scan","Analyse complète"),L("Prüft das System und kann mehrere Stunden dauern.","Checks the system and may take several hours.","Vérifie le système. L’analyse peut durer plusieurs heures."),"\uE7F8",async()=>{
            if(MessageBox.Show(this,L("Vollscan starten?","Start a full scan?","Lancer une analyse complète ?"),"Guard",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                await Work(L("Vollscan","Full scan","Analyse complète"),"Start-MpScan -ScanType FullScan");
        });
        Option(L("Einzelne Datei","Single file","Fichier"),L("Prüft eine Datei auf deinem Gerät.","Checks one file on this device.","Vérifie un fichier sur cet appareil."),"\uE8A5",async()=>{
            var d=new OpenFileDialog();
            if(d.ShowDialog(this)==true)await Work(L("Dateiprüfung","File scan","Analyse de fichier"),custom,d.FileName);
        },true);
        Option(L("Ordner","Folder","Dossier"),L("Prüft den ausgewählten Ordner.","Checks a selected folder.","Vérifie le dossier sélectionné."),"\uE8B7",async()=>{
            var d=new OpenFolderDialog();
            if(d.ShowDialog(this)==true)await Work(L("Ordnerprüfung","Folder scan","Analyse de dossier"),custom,d.FolderName);
        },true);
    }
    void HistoryPage() {
        var box=Surface(pages[3]);
        Chip(box,icons[3],3,46).HorizontalAlignment=HorizontalAlignment.Left;
        Text(box,L("Letzte Erkennungen","Recent detections","Dernières détections"),21,white).Margin=new Thickness(0,15,0,5);
        log=Text(box,L("Lade bis zu 12 Einträge aus Microsoft Defender. Frühere Funde können bereits behoben sein.","Load up to 12 entries from Microsoft Defender. Earlier detections may already be resolved.","Chargez jusqu’à 12 entrées de Microsoft Defender. D’anciennes menaces peuvent déjà avoir été traitées."));
        log.LineHeight=25;
        var links=Add(box,new WrapPanel());links.Margin=new Thickness(0,12,0,0);
        ActionButton(links,L("Funde laden","Load detections","Afficher les détections"),async()=>await Work(L("Verlauf","History","Historique"),history),true);
        Btn(links,L("Quarantäne und Verlauf ↗","Quarantine and history ↗","Quarantaine et historique ↗"),()=>Launch("windowsdefender://history/"));
        scanRows=Stack(pages[3]);RenderScanHistory();
    }

    void VerifyLayout(){
        var report=new System.Text.StringBuilder();
        void Sample(int i,int x,int y,string file) {
            ShowPage(i);
            var size=new Size(x,y);
            Fit(size);
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            report.AppendLine($"{names[i]} {x}x{y} scroll={viewer.ScrollableHeight}, width={viewer.ScrollableWidth}");
            var bmp=new RenderTargetBitmap(x,y,96,96,PixelFormats.Pbgra32);
            bmp.Render(root);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using var fs=File.Create("work/"+file+".png");
            png.Save(fs);
        }
        CaptureDashboardTest();
        Sample(0,1180,820,"view0");
        for(int i=1;i<names.Length;i++)Sample(i,900,650,"view"+i);
        Sample(15,1180,820,"center");Sample(14,1180,820,"settings");Sample(16,1180,820,"protect");
        OpenAdvice(Interpret("0x80070005"));Sample(21,1180,820,"assistant");
        Sample(23,1180,820,"vault");Sample(24,1180,820,"privacy");Sample(22,1180,820,"performance");
        Sample(4,1120,782,"exclusions");
        Sample(5,1120,782,"vt-setup");
        VerifyVtView();
        Sample(5,1120,782,"vt-results");
        Sample(5,900,650,"vt-small");
        vtFile.Text="Beispiel.exe";vtFileInfo.Text="Testansicht  ·  74 MiB";
        ShowUnknown(new string('e',64),74L*1024*1024);
        Sample(5,1120,782,"vt-unknown");
        vtFileInfo.Text="Testansicht  ·  700 MiB";
        ShowUnknown(new string('e',64),700L*1024*1024);
        Sample(5,900,650,"vt-large");
        Sample(12,1180,820,"automation");
        Sample(0,900,650,"small");
        Sample(0,1536,824,"large");
        lightSwitch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Sample(0,1180,820,"light");
        Sample(14,1010,735,"light-settings");
        Sample(6,1010,735,"light-analysis");
        File.WriteAllText("work/measure.txt",report.ToString());
    }
}
