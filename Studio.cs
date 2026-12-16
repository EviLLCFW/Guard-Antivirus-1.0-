using System;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

partial class Guard {
    static int preset;
    static string PresetColor(string c)=>preset switch{
        1=>c switch{ ink=>"#070E17",panel=>"#101E2F","#E7171F2E"=>"#E7101E2F","#111825"=>"#0B1423","#18393D"=>"#173B42",hair=>"#1E4058",_=>c },
        3=>c switch{ ink=>"#120E21",panel=>"#211833","#E7171F2E"=>"#E7211833","#111825"=>"#1A122C","#18393D"=>"#472447","#193B40"=>"#462844","#245056"=>"#653456",hair=>"#38284B","#253249"=>"#3C2B52",_=>c },
        _=>c
    };
    Border heroFill;
    void PaintHero(){
        if(heroFill==null)return;
        heroFill.Background=preset switch{1=>Gradient("#121F3C","#005463",15),2=>Gradient("#1A365D","#156582",15),
            3=>Gradient("#261B42","#63264C",15),_=>Gradient("#16273B","#0B4449",14)};
    }
    void ThemePresets(Panel options,Action update){
        var row=Add(options,new WrapPanel());
        string[] labels={"Midnight","Neon","Arctic","Cyberpunk"};
        for(int i=0;i<4;i++){
            int id=i;
            var button=Btn(row,labels[i],()=>{
                prefs.Preset=id;prefs.Accent=new[]{0,0,1,4}[id];prefs.Custom=id==1?"#53F2F1":"";
                if(prefs.Light!=(id==2))lightSwitch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                SetColors();ShowShield(visibleStatus);update();SavePrefs();
            });
            button.Padding=new Thickness(13,9,13,9);
        }
    }
    DockPanel profileRow;
    TextBlock username;
    Border portrait;
    void AddProfile(Panel parent){
        profileRow=Add(parent,new DockPanel{Margin=new Thickness(5,0,5,10)});
        portrait=Add(profileRow,new Border{CornerRadius=new CornerRadius(17),Width=34,Height=34,Margin=new Thickness(0,0,9,0)});
        username=Text(profileRow,"",14,white);username.TextWrapping=TextWrapping.NoWrap;username.TextTrimming=TextTrimming.CharacterEllipsis;
        username.VerticalAlignment=VerticalAlignment.Center;
        UpdateProfile();
    }
    void UpdateProfile(){
        username.Text=prefs.Profile??"";
        portrait.Child=null;
        if(!testing&&!string.IsNullOrEmpty(prefs.Avatar)&&LoadPicture(prefs.Avatar,out var image))
            portrait.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill};
        else{
            portrait.Background=C("#18393D");
            var user=Glyph("\uE77B",16);user.Foreground=C(mint);portrait.Child=user;
        }
        profileRow.Visibility=string.IsNullOrWhiteSpace(username.Text)&&string.IsNullOrEmpty(prefs.Avatar)?Visibility.Collapsed:Visibility.Visible;
    }
    SoundPlayer chime;
    void PlayNotice(bool preview){
        if(testing||string.IsNullOrEmpty(prefs.Chime))return;
        try{
            string path=prefs.Chime;
            if(!Path.IsPathFullyQualified(path)||!path.EndsWith(".wav",StringComparison.OrdinalIgnoreCase)||path.StartsWith("\\")||
               new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed||new FileInfo(path).Length>4*1024*1024)throw new IOException();
            chime?.Dispose();chime=new SoundPlayer(path);chime.Play();
        }catch{if(preview)Notify(L("Lokale WAV bis 4 MiB auswählen.","Select a local WAV up to 4 MiB.","Choisissez un WAV local de 4 Mio maximum."),true);}
    }
    UIElement[] dashboardItems;
    WrapPanel pins;
    StackPanel pinEditor;
    string OrderSections()=>prefs.Sections?.Length==4&&prefs.Sections.Order().SequenceEqual("0123")?prefs.Sections:"0123";
    void FinishDashboard(StackPanel home){
        pins=Add(home,new WrapPanel{Margin=new Thickness(0,5,0,0)});
        dashboardItems=home.Children.Cast<UIElement>().ToArray();
        prefs.Pins=(prefs.Pins??Array.Empty<int>()).Where(i=>i>0&&i<names.Length).Distinct().Take(8).ToArray();
        prefs.Hidden??="";if("0123".All(c=>prefs.Hidden.Contains(c)))prefs.Hidden="";
        RefreshDashboard();
    }
    void RefreshDashboard(){
        var home=pages[0];home.Children.Clear();pins.Children.Clear();
        foreach(int id in prefs.Pins){
            var b=Btn(pins,names[id],()=>ShowPage(id));b.FontSize=13;b.Padding=new Thickness(11,8,11,8);
            b.Background=Glass();b.BorderBrush=C(hair);Mark(b,icons[id],15);
        }
        foreach(var c in OrderSections()){
            var el=dashboardItems[c-'0'];
            el.Visibility=prefs.Hidden.Contains(c)?Visibility.Collapsed:Visibility.Visible;
            home.Children.Add(el);
        }
        DrawEditor();
    }
    void DrawEditor(){
        if(pinEditor==null)return;
        pinEditor.Children.Clear();
        string[] sections={L("Schutzstatus","Protection status","État de la protection"),L("Live-Aktivität","Live activity","Activité en direct"),
            L("Schutzaktivität","Protection activity","Activité de protection"),L("Schnellzugriff","Quick access","Accès rapide")};
        var order=OrderSections();
        foreach(var id in order){
            var line=Add(pinEditor,new DockPanel());
            int index=order.IndexOf(id);
            void Move(int target){
                char[] values=order.ToCharArray();(values[index],values[target])=(values[target],values[index]);
                prefs.Sections=new string(values);RefreshDashboard();SavePrefs();
            }
            bool hidden=prefs.Hidden.Contains(id);
            var toggle=Btn(line,hidden?L("Einblenden","Show","Afficher"):L("Ausblenden","Hide","Masquer"),()=>{
                prefs.Hidden=hidden?prefs.Hidden.Replace(id.ToString(),""):prefs.Hidden+id;RefreshDashboard();SavePrefs();
            });
            toggle.IsEnabled=hidden||order.Count(c=>!prefs.Hidden.Contains(c))>1&&id!='0';
            var down=Btn(line,"↓",()=>Move(index+1));down.IsEnabled=index<3;
            var up=Btn(line,"↑",()=>Move(index-1));up.IsEnabled=index>0;
            foreach(var b in new[]{toggle,down,up}){DockPanel.SetDock(b,Dock.Right);b.Padding=new Thickness(12,5,12,5);}
            Text(line,sections[id-'0'],14,white).VerticalAlignment=VerticalAlignment.Center;
        }
        Text(pinEditor,L("Bis zu acht Verknüpfungen","Up to eight shortcuts","Huit raccourcis maximum"),15,mint);
        var buttons=Add(pinEditor,new WrapPanel());
        for(int i=1;i<names.Length;i++){
            int id=i;bool chosen=prefs.Pins.Contains(i);
            var b=Btn(buttons,names[i],()=>{
                prefs.Pins=chosen?prefs.Pins.Where(v=>v!=id).ToArray():prefs.Pins.Append(id).ToArray();
                RefreshDashboard();SavePrefs();
            },chosen);
            b.IsEnabled=chosen||prefs.Pins.Length<8;b.Padding=new Thickness(9,5,9,5);b.FontSize=12;
        }
    }
    void PersonalOptions(Panel page){
        var box=Surface(page);
        Text(box,L("Profil und Ton","Profile and sound","Profil et son"),19,white);
        var line=Add(box,new DockPanel());
        var input=new TextBox{MaxLength=30,Text=prefs.Profile??"",Padding=new Thickness(8,7,8,7),Background=C(ink),Foreground=C(white),BorderBrush=C(hair),VerticalContentAlignment=VerticalAlignment.Center};
        var save=Btn(line,L("Name speichern","Save name","Enregistrer le nom"),()=>{prefs.Profile=input.Text.Trim();UpdateProfile();SavePrefs();});
        DockPanel.SetDock(save,Dock.Right);save.Margin=new Thickness(8,0,0,0);
        System.Windows.Automation.AutomationProperties.SetName(input,L("Anzeigename","Display name","Nom affiché"));line.Children.Add(input);
        var buttons=Add(box,new WrapPanel());
        Btn(buttons,L("Profilbild","Profile picture","Photo de profil"),()=>{
            var d=new OpenFileDialog{Filter="PNG, JPEG|*.png;*.jpg;*.jpeg"};
            if(d.ShowDialog(this)!=true)return;
            if(!LoadPicture(d.FileName,out _)){Notify(L("Bild nicht lesbar.","Cannot read image.","Image illisible."),true);return;}
            prefs.Avatar=d.FileName;UpdateProfile();SavePrefs();
        });
        Btn(buttons,L("Profil leeren","Clear profile","Effacer le profil"),()=>{prefs.Avatar=prefs.Profile=input.Text="";UpdateProfile();SavePrefs();});
        Btn(buttons,L("Meldungston wählen","Choose alert sound","Choisir un son"),()=>{
            var d=new OpenFileDialog{Filter="WAV|*.wav"};if(d.ShowDialog(this)!=true)return;
            prefs.Chime=d.FileName;PlayNotice(true);SavePrefs();
        });
        Btn(buttons,L("Eigenen Ton aus","Disable sound","Désactiver le son"),()=>{prefs.Chime="";chime?.Stop();SavePrefs();});
        var edit=Surface(page);Text(edit,L("Übersicht anpassen","Customize overview","Personnaliser l’accueil"),19,white);
        pinEditor=Stack(edit);DrawEditor();Closed+=(_,_)=>chime?.Dispose();
    }
}
