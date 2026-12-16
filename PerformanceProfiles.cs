using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

partial class Guard
{
    sealed record GameProfile(string File,bool Enabled,bool Windowed,bool Record);
    static bool ProfileFile(string file)=>
        !string.IsNullOrWhiteSpace(file)&&file.Length<=32767&&Path.IsPathFullyQualified(file)&&
        !file.StartsWith(@"\\",StringComparison.Ordinal)&&file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
    List<GameProfile> GameProfiles=>DevicePrefs.Profiles??=[];
    GameProfile[] ProfileSnapshot()=>GameProfiles.Where(p=>p!=null&&ProfileFile(p.File)).Take(32).ToArray();
    static GameProfile MatchGame(GameProfile[] profiles,string path)=>profiles.FirstOrDefault(x=>
        x.File.Equals(path,StringComparison.OrdinalIgnoreCase));
    static bool GameRecognized(GameProfile profile,bool direct3d,bool full,bool known,bool hasFrames)=>
        profile!=null?profile.Enabled&&(profile.Windowed||direct3d||full):direct3d||full&&(known||hasFrames);

    void PerformanceProfiles(StackPanel page)
    {
        var card=Surface(page);
        var head=Add(card,new DockPanel());
        var setup=MonitorSmall(head,L("Spielmodus","Gaming mode","Mode jeu"),()=>ShowPage(19));
        DockPanel.SetDock(setup,Dock.Right);
        Text(head,L("Spielprofile","Game profiles","Profils de jeu"),19,white);
        Text(card,L("Guard vergleicht den EXE-Pfad des Vordergrundfensters. Die Automatik im Spielmodus muss aktiv sein. Die Profile bleiben lokal und verändern das Spiel nicht.",
            "Guard matches the foreground window’s EXE path. Automatic gaming mode must be on. Profiles stay local and leave the game unchanged.",
            "Guard compare le chemin EXE de la fenêtre au premier plan. Activez le mode jeu automatique. Les profils restent locaux et ne modifient pas le jeu."),13);
        var bar=Add(card,new WrapPanel());
        var message=Text(card,"",13,mint);
        var list=Stack(page);
        void Draw(){
            list.Children.Clear();
            if(ProfileSnapshot().Length==0)
                Text(list,L("Noch keine Spiele hinzugefügt.","No games added yet.","Aucun jeu ajouté."),14);
            foreach(var initial in ProfileSnapshot()){
                var profile=initial;
                var box=Surface(list);
                var title=Add(box,new DockPanel());
                var remove=MonitorSmall(title,L("Entfernen","Remove","Retirer"),()=>{
                    GameProfiles.Remove(profile);SaveDevices();Draw();
                });
                DockPanel.SetDock(remove,Dock.Right);
                Text(title,Path.GetFileName(profile.File),17,white);
                Text(box,profile.File,12);
                void Apply(GameProfile value){
                    int index=GameProfiles.IndexOf(profile);
                    if(index<0)return;
                    GameProfiles[index]=profile=value;SaveDevices();
                }
                Switch(box,L("Automatisch aktivieren","Activate automatically","Activer automatiquement"),
                    L("Aus nimmt dieses Spiel von der automatischen Erkennung aus.","Off excludes this game from automatic detection.","Désactivez pour exclure ce jeu de la détection automatique."),
                    ()=>profile.Enabled,on=>Apply(profile with{Enabled=on}));
                Switch(box,L("Auch im Fenster","Include windowed play","Inclure le mode fenêtré"),
                    L("Der Spielmodus gilt auch ohne Vollbild.","Use gaming mode even outside full screen.","Utiliser le mode jeu même hors plein écran."),
                    ()=>profile.Windowed,on=>Apply(profile with{Windowed=on}));
                Switch(box,L("Leistungsdaten erfassen","Record performance","Enregistrer les performances"),
                    L("Während des Spiels Messwerte und verfügbare FPS im Arbeitsspeicher sammeln.","Keep readings and available FPS in memory while playing.","Conserver en mémoire les mesures et les FPS disponibles pendant le jeu."),
                    ()=>profile.Record,on=>Apply(profile with{Record=on}));
            }
        }
        Btn(bar,L("Spiel-EXE wählen","Choose game EXE","Choisir un fichier EXE"),()=>{
            if(testing)return;
            var picker=new OpenFileDialog{Filter="EXE (*.exe)|*.exe",Multiselect=false,CheckFileExists=true};
            try{
                if(picker.ShowDialog(this)!=true)return;
                string path=Path.GetFullPath(picker.FileName);
                if(!ProfileFile(path)||path.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)){
                    message.Text=L("Wähle die lokale EXE des Spiels.","Choose the local game executable.","Sélectionnez le fichier EXE local du jeu.");return;
                }
                var existing=ProfileSnapshot();
                if(MatchGame(existing,path)!=null){
                    message.Text=L("Dieses Spiel hat bereits ein Profil.","This game already has a profile.","Ce jeu a déjà un profil.");return;
                }
                if(existing.Length>=32){message.Text=L("Maximal 32 Profile.","Up to 32 profiles.","32 profils maximum.");return;}
                GameProfiles.Insert(0,new(path,true,true,true));SaveDevices();
                message.Text=Path.GetFileName(path);Draw();
            }catch{message.Text=L("Datei nicht verfügbar.","File unavailable.","Fichier indisponible.");}
        },true);
        Draw();
    }
}
