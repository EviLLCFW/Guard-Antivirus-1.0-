using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Automation;
using Tray=System.Windows.Forms;

partial class Guard {
    sealed class Preferences {
        public bool DailyPdf {get;set;}
        public string Profile {get;set;}="";
        public string Avatar {get;set;}="";
        public string Chime {get;set;}="";
        public int Preset {get;set;}
        public string Sections {get;set;}="0123";
        public string Hidden {get;set;}="";
        public int[] Pins {get;set;}=new[]{21,23,24,25,26};
        public bool Light {get;set;}
        public string Language {get;set;}="de";
        public string Custom {get;set;}="";
        public string Background {get;set;}="";
        public string TileOrder {get;set;}="012";
        public string UpdateSource {get;set;}="";
        public int Accent {get;set;}
        public bool Motion {get;set;}=true;
        public bool TrayMode {get;set;}=true;
        public bool Popups {get;set;}=true;
        public bool WatchDownloads {get;set;}
        public string Folder {get;set;}="";
        public bool USB {get;set;}=true;
        public bool Planned {get;set;}
        public bool Full {get;set;}
        public string Time {get;set;}="18:00";
        public string Ran {get;set;}="";
    }
    readonly string dataFolder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Guard");
    Preferences prefs=new();
    static T ReadSetting<T>(string file) where T:new(){
        try{return JsonSerializer.Deserialize<T>(File.ReadAllText(file))??new T();}catch{return new T();}
    }
    void SaveSetting<T>(string name,T value) {
        if(testing)return;
        try{
            Directory.CreateDirectory(dataFolder);
            var file=Path.Combine(dataFolder,name+".json");
            var staging=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllBytes(staging,JsonSerializer.SerializeToUtf8Bytes(value));
            File.Move(staging,file,true);
        }catch{if(feedback!=null)Notify(L("Lokale Einstellungen oder Verlauf konnten nicht gespeichert werden.","Could not save your settings or history.","Enregistrement des paramètres ou de l’historique impossible."),true);}
    }
    void SavePrefs()=>SaveSetting("Guard12",prefs);

    static bool lightMode;
    static int accentId;
    static string customAccent="";
    static string Highlight=>customAccent==""?darkAccents[accentId]:AdjustAccent(customAccent,false);
    static readonly string[] darkAccents={mint,"#8CC6FF","#C2A3FF","#FFAD87","#F194C5"};
    static readonly string[] lightAccents={"#006B5E","#165BA5","#6741B6","#9D390B","#9C2461"};
    static readonly Dictionary<string,SolidColorBrush> tones=new(StringComparer.OrdinalIgnoreCase);
    static Color ThemeColor(string value) {
        var c=value.ToUpperInvariant();
        if(c==mint)c=customAccent!=""?AdjustAccent(customAccent,lightMode):(lightMode?lightAccents:darkAccents)[accentId];
        else if(lightMode)c=c switch {
            "#E7171F2E"=>"#ECFFFFFF",ink=>"#EFF3F9",panel=>"#FFFFFF",white or "WHITE"=>"#17253B",dim=>"#445A77",hair=>"#D7E0ED",
            "#111825"=>"#FAFCFF","#182232" or "#253249"=>"#E8EFF8","#33425A" or "#485D77"=>"#C1CEE1",
            "#193B40" or "#18393D" or "#1D4244"=>"#D6EEE9","#245056"=>"#A8DCD1",
            "#AD9AFF" or "#BBABFF"=>"#6548B1","#FFBC8F" or "#FFB47A"=>"#964100",
            "#322D51"=>"#EBE6FF","#1B354F"=>"#DFEEFF","#BCA9FF"=>"#6548B1","#85BEFF"=>"#215E9F",
            "#C2CCDA" or "#A6B6CE"=>"#415571","#FF8E9B"=>"#B22742",
            "#FFCB91" or "#FFCA9B" or "#FFC389" or "#FFD08B" or "#FFBD88"=>"#964100",
            "#182733" or "#202337" or "#19283C"=>"#FAFCFF", _=>value
        };
        else c=PresetColor(c);
        return (Color)ColorConverter.ConvertFromString(c);
    }
    static Brush Palette(string s){
        if(!tones.TryGetValue(s,out var b))tones[s]=b=new SolidColorBrush(ThemeColor(s));
        return b;
    }
    void SetColors(){
        preset=Math.Clamp(prefs.Preset,0,3);
        lightMode=prefs.Light;customAccent=ValidColor(prefs.Custom)?prefs.Custom:"";accentId=Math.Clamp(prefs.Accent,0,darkAccents.Length-1);
        PaintHero();
        foreach(var pair in tones)if(!pair.Value.IsFrozen)pair.Value.Color=ThemeColor(pair.Key);
        foreach(var tile in tileBodies)if(tile?.Parent is Button b)b.Background=C(panel);
        if(eyebrow!=null)eyebrow.Foreground=new SolidColorBrush((Color)ColorConverter.ConvertFromString(Highlight));
    }
    static void EnterPage(UIElement page){
        if(!motionEnabled||!SystemParameters.ClientAreaAnimation)return;
        var ease=new QuadraticEase{EasingMode=EasingMode.EaseOut};
        page.BeginAnimation(OpacityProperty,new DoubleAnimation(.55,1,TimeSpan.FromMilliseconds(165)){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
        var offset=new TranslateTransform();
        page.RenderTransform=offset;
        offset.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(7,0,TimeSpan.FromMilliseconds(190)){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
    }
    static bool motionEnabled;
    void UpdateMotion(){
        motionEnabled=prefs.Motion&&!testing;RotateShield();
        if(medallion==null)return;
        medallion.RenderTransformOrigin=new Point(.5,.5);
        var scale=new ScaleTransform();
        medallion.RenderTransform=scale;
        if(!motionEnabled||!SystemParameters.ClientAreaAnimation)return;
        var breathing=new DoubleAnimation(.985,1.022,TimeSpan.FromSeconds(2.5)){
            RepeatBehavior=RepeatBehavior.Forever,AutoReverse=true,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,breathing);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,breathing);
    }
    Button Switch(Panel target,string title,string hint,Func<bool> state,Action<bool> apply){
        var line=Add(target,new DockPanel{Margin=new Thickness(0,6,0,6)});
        var change=Btn(line,"",()=>{});
        change.MinWidth=84;change.VerticalAlignment=VerticalAlignment.Center;
        change.Margin=new Thickness(16,0,0,0);change.Padding=new Thickness(13,9,13,9);
        DockPanel.SetDock(change,Dock.Right);
        var caption=Stack(line);Text(caption,title,16,white);Text(caption,hint,13);
        void Paint(){
            bool on=state();change.Content=on?L("Ein","On","Oui"):L("Aus","Off","Non");
            change.Background=C(on?mint:ink);change.Foreground=C(on?ink:dim);
            AutomationProperties.SetName(change,title+" "+change.Content);
        }
        change.Click+=(_,_)=>{apply(!state());Paint();SavePrefs();};
        Paint();return change;
    }
    Button lightSwitch;
    void AppearancePage(StackPanel page){
        LanguageSettings(page);
        var look=Surface(page);
        Text(look,L("Darstellung","Appearance","Apparence"),20,white);
        lightSwitch=Switch(look,L("Helles Design","Light theme","Thème clair"),L("Ausgeschaltet verwendet Guard das dunkle Design.","Turn off to use the dark theme.","Désactivez cette option pour le thème sombre."),()=>prefs.Light,v=>{prefs.Light=v;SetColors();});
        Text(look,L("Akzentfarbe","Accent color","Couleur d’accentuation"),16,white);
        var choices=Add(look,new WrapPanel());
        string[] labels={L("Mint","Mint","Menthe"),L("Blau","Blue","Bleu"),L("Violett","Purple","Violet"),L("Orange","Orange","Orange"),L("Rosa","Pink","Rose")};
        var buttons=new Button[labels.Length];
        void SelectAccent(){
            for(int i=0;i<buttons.Length;i++){
                var b=buttons[i];bool active=customAccent==""&&i==accentId;
                b.Content=(active?"✓  ":"")+labels[i];
                b.Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(darkAccents[i]));
                b.Foreground=new SolidColorBrush(Color.FromRgb(13,24,39));
            }
        }
        for(int i=0;i<labels.Length;i++){
            int id=i;
            buttons[i]=Btn(choices,labels[i],()=>{prefs.Custom="";prefs.Accent=id;SetColors();SelectAccent();SavePrefs();});
        }
        ThemePresets(look,SelectAccent);
        ExtraAppearance(look,choices,SelectAccent);
        SelectAccent();
        Switch(look,L("Animationen","Animations","Animations"),L("Schutzschild und Seitenwechsel animieren.","Animate the shield and page transitions.","Animer le bouclier et les transitions."),()=>prefs.Motion,v=>{prefs.Motion=v;UpdateMotion();});
        PersonalOptions(page);
        var general=Surface(page);
        Text(general,L("Im Hintergrund","In the background","En arrière-plan"),20,white);
        Switch(general,L("In den Infobereich minimieren","Minimize to the system tray","Réduire dans la zone de notification"),L("Ein Klick auf das Schild öffnet Guard wieder. Beim Schließen endet die Überwachung.","Click the shield to reopen Guard. Closing Guard stops monitoring.","Cliquez sur le bouclier pour rouvrir Guard. La surveillance s’arrête à la fermeture."),()=>prefs.TrayMode,v=>prefs.TrayMode=v);
        Switch(general,L("Windows-Benachrichtigungen","Windows notifications","Notifications Windows"),L("Hinweise zu Prüfungen, USB und Netzwerk einblenden. Details bleiben in Guard.","Show alerts for scans, USB and network activity. Details stay in Guard.","Afficher les alertes d’analyse, USB et réseau. Les détails restent dans Guard."),()=>prefs.Popups,v=>prefs.Popups=v);
        UpdateSettings(page);
        Text(general,"Guard 1.0    ·    Developed by EviLLCFW",13,mint);
    }
    Tray.NotifyIcon trayIcon;
    void RestoreWindow(){
        Show();WindowState=WindowState.Normal;Activate();
    }
    void InstallTray(){
        try{
            trayIcon=new Tray.NotifyIcon{Text="Guard 1.0",Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath)??System.Drawing.SystemIcons.Application};
            var menu=new Tray.ContextMenuStrip();
            menu.Items.Add(L("Guard öffnen","Open Guard","Ouvrir Guard"),null,(_,_)=>Dispatcher.Invoke(RestoreWindow));
            menu.Items.Add(L("Meldungen","Notifications","Notifications"),null,(_,_)=>Dispatcher.Invoke(()=>{RestoreWindow();ShowPage(13);}));
            menu.Items.Add(L("Beenden","Exit","Quitter"),null,(_,_)=>Dispatcher.BeginInvoke(new Action(()=>{RestoreWindow();Close();})));
            trayIcon.ContextMenuStrip=menu;
            trayIcon.MouseClick+=(_,e)=>{if(e.Button==Tray.MouseButtons.Left)Dispatcher.Invoke(RestoreWindow);};
            trayIcon.BalloonTipClicked+=(_,_)=>Dispatcher.Invoke(()=>{RestoreWindow();ShowPage(13);});
            trayIcon.Visible=true;
            StateChanged+=(_,_)=>{if(WindowState==WindowState.Minimized&&prefs.TrayMode&&trayIcon.Visible)Hide();};
            Closed+=(_,_)=>{trayIcon.Visible=false;menu.Dispose();trayIcon.Dispose();};
        }catch{Notify(L("Infobereich nicht verfügbar. Guard bleibt in der Taskleiste.","System tray unavailable. Guard stays on the taskbar.","Zone de notification indisponible. Guard reste dans la barre des tâches."),true);}
    }
    void InstallDrop(){
        root.AllowDrop=true;
        root.DragOver+=(_,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Effects=DragDropEffects.Copy;e.Handled=true;}};
        root.Drop+=(_,e)=>{
            if(e.Data.GetData(DataFormats.FileDrop) is string[] paths&&paths.Length>0){
                e.Handled=true;ShowPage(6);AcceptAnalysisDrop(paths);
            }
        };
    }
}
