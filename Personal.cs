using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using Microsoft.Win32;

partial class Guard {
    static string locale="de";
    static string LanguageId(string id)=>id is "en" or "fr" or "es" or "it" or "tr" or "pl"?id:"de";
    internal static string L(string de,string en,string fr)=>locale switch{"de"=>de,"fr"=>fr,"en"=>en,_=>Localize(en)};
    bool reopen;
    void LanguageSettings(Panel page){
        var box=Surface(page);
        Text(box,L("Sprache","Language","Langue"),20,white);
        var row=Add(box,new WrapPanel());
        var tags=new[]{"de","en","fr","es","it","tr","pl"};
        var labels=new[]{"Deutsch","English","Français","Español","Italiano","Türkçe","Polski"};
        var items=new Button[tags.Length];
        var hint=Text(box,L("Die Sprache wird beim nächsten Start übernommen.","The language changes the next time you open Guard.","La langue sera appliquée au prochain démarrage."),13);
        Text(box,L("Ergänzende Sprachen verwenden für einzelne Details Englisch.","Additional languages use English for some details.","Les langues supplémentaires utilisent l’anglais pour certains détails."),12);
        var restart=Btn(box,L("Guard neu starten","Restart Guard","Relancer Guard"),()=>{
            if(busy||stop!=null||vtStop!=null||analysisCancel!=null||recoveryTask!=null){Notify(L("Bitte warte, bis die Prüfung beendet ist.","Wait for the current check to finish.","Veuillez attendre la fin de la vérification."),true);return;}
            if(MessageBox.Show(this,L("Guard jetzt neu starten? Ungespeicherte Eingaben gehen verloren.","Restart Guard now? Unsaved input will be lost.","Relancer Guard ? Les données non enregistrées seront perdues."),"Guard",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            reopen=true;Close();if(IsVisible)reopen=false;
        });
        restart.HorizontalAlignment=HorizontalAlignment.Left;
        void Reflect(){
            for(int i=0;i<items.Length;i++){
                bool selected=tags[i]==LanguageId(prefs.Language);
                items[i].Background=C(selected?mint:"#253249");
                items[i].Foreground=C(selected?ink:white);
                items[i].Content=(selected?"✓   ":"")+labels[i];
            }
            restart.Visibility=hint.Visibility=LanguageId(prefs.Language)==locale?Visibility.Collapsed:Visibility.Visible;
        }
        for(int i=0;i<items.Length;i++){
            int index=i;
            items[i]=Btn(row,labels[i],()=>{prefs.Language=tags[index];SavePrefs();Reflect();});
        }
        Reflect();
    }
    static bool ValidColor(string hex)=>hex?.Length==7&&hex.StartsWith('#')&&hex.Skip(1).All(Uri.IsHexDigit);
    static string AdjustAccent(string hex,bool bright){
        var c=(Color)ColorConverter.ConvertFromString(hex);
        double value=(.213*c.R+.715*c.G+.072*c.B);
        double factor=bright?Math.Min(1,93/Math.Max(1,value)):Math.Min(1,89/Math.Max(1,255-value));
        byte Mix(byte b)=>(byte)Math.Round(bright?b*factor:255-(255-b)*factor);
        return $"#{Mix(c.R):X2}{Mix(c.G):X2}{Mix(c.B):X2}";
    }
    static Brush Glass()=>C("#E7171F2E");
    Image wallpaper;
    void BuildBackground(){
        wallpaper=Add(root,new Image{Opacity=.17,Stretch=Stretch.UniformToFill,IsHitTestVisible=false,ClipToBounds=true});
        var glow=Add(root,new Border{IsHitTestVisible=false,Opacity=.48,Background=new RadialGradientBrush(Color.FromArgb(49,31,135,138),Colors.Transparent){
            Center=new Point(.83,.03),GradientOrigin=new Point(.83,.03),RadiusY=.7,RadiusX=.65}});
        if(!testing&&!string.IsNullOrEmpty(prefs.Background))SetWallpaper(prefs.Background);
    }
    bool SetWallpaper(string path){
        if(string.IsNullOrEmpty(path)){wallpaper.Source=null;return true;}
        if(!LoadPicture(path,out var img))return false;
        wallpaper.Source=img;return true;
    }
    static bool LoadPicture(string path,out BitmapImage result){
        result=null;
        try{
            if(!Path.IsPathFullyQualified(path)||path.StartsWith("\\")||new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)return false;
            using var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(source.Length>32L*1024*1024)return false;
            var frame=BitmapFrame.Create(source,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
            if(frame.PixelWidth>16384||frame.PixelHeight>16384||frame.PixelWidth<1||frame.PixelHeight<1)return false;
            source.Position=0;
            var img=new BitmapImage();
            img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;
            if(frame.PixelWidth>frame.PixelHeight)img.DecodePixelWidth=Math.Min(1920,frame.PixelWidth);
            else img.DecodePixelHeight=Math.Min(1920,frame.PixelHeight);
            img.StreamSource=source;img.EndInit();img.Freeze();result=img;
            return true;
        }catch{return false;}
    }
    void ExtraAppearance(Panel host,Panel colors,Action paint){
        Btn(colors,L("Eigene Farbe","Custom color","Autre couleur"),()=>{
            using var dialog=new System.Windows.Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(Highlight)};
            if(dialog.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
            var c=dialog.Color;
            prefs.Custom=$"#{c.R:X2}{c.G:X2}{c.B:X2}";SetColors();paint();SavePrefs();
        });
        Text(host,L("Hintergrund & Desktop","Background & desktop","Fond et bureau"),16,white);
        var row=Add(host,new WrapPanel());
        Btn(row,L("Bild auswählen","Choose picture","Choisir une image"),()=>{
            var d=new OpenFileDialog{Filter="PNG, JPEG|*.png;*.jpg;*.jpeg"};
            if(d.ShowDialog(this)!=true)return;
            if(!SetWallpaper(d.FileName)){Notify(L("Lokales Bild konnte nicht geladen werden. Maximal 32 MiB.","Could not load a local image. Maximum 32 MiB.","Impossible de charger l’image locale. Maximum 32 Mio."),true);return;}
            prefs.Background=d.FileName;SavePrefs();
        });
        Btn(row,L("Standard","Default","Par défaut"),()=>{SetWallpaper("");prefs.Background="";SavePrefs();});
        Btn(row,L("Desktop-Widget","Desktop widget","Widget de bureau"),ToggleWidget);
        Text(host,L("Auf der Übersicht kannst du die drei Live-Kacheln mit der Maus verschieben.","Drag the three live tiles on Overview to reorder them.","Réorganisez les trois vignettes en les faisant glisser sur la vue d’ensemble."),13);
    }
    void Welcome(){
        if(!motionEnabled||!SystemParameters.ClientAreaAnimation)return;
        var cover=Add(root,new Grid{Background=C(ink),IsHitTestVisible=true});
        var row=Stack(cover,true);row.VerticalAlignment=VerticalAlignment.Center;row.HorizontalAlignment=HorizontalAlignment.Center;
        var canvas=Add(row,new Canvas{Width=36,Height=40,Margin=new Thickness(0,0,15,0),VerticalAlignment=VerticalAlignment.Center});
        Line(canvas,"M18 1 L34 7 V17 Q34 31 18 39 Q2 31 2 17 V7 Z",Gradient("#8CFFDA","#1AA398",78));
        Line(canvas,"M18 1 L34 7 V17 Q34 31 18 39 Z",C("#24244151"));
        Line(canvas,"M10 18 L16 24 L26 13",null,ink,3.2);
        Text(row,"Guard",39,white);Text(row,"  1.0",15,mint).VerticalAlignment=VerticalAlignment.Center;
        var offset=new TranslateTransform();
        row.RenderTransform=offset;
        offset.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(14,0,TimeSpan.FromMilliseconds(420)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
        row.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(300)));
        var fadeOut=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(310)){BeginTime=TimeSpan.FromMilliseconds(520)};
        fadeOut.Completed+=(_,_)=>root.Children.Remove(cover);
        cover.BeginAnimation(OpacityProperty,fadeOut);
    }
    static string TileOrder(string s)=>s?.Length==3&&s.Order().SequenceEqual("012")?s:"012";
    void ArrangeTiles(Panel tiles){
        var buttons=tiles.Children.Cast<Button>().ToArray();
        void Arrange(){
            tiles.Children.Clear();
            foreach(char c in TileOrder(prefs.TileOrder))tiles.Children.Add(buttons[c-'0']);
        }
        Button drag=null;Point origin=default;
        foreach(var b in buttons){
            b.AllowDrop=true;
            b.PreviewMouseLeftButtonDown+=(_,e)=>{origin=e.GetPosition(tiles);drag=b;};
            b.PreviewMouseLeftButtonUp+=(_,_)=>drag=null;
            b.PreviewMouseMove+=(_,e)=>{
                if(drag!=b||e.LeftButton!=MouseButtonState.Pressed||Math.Abs(e.GetPosition(tiles).X-origin.X)<9)return;
                b.ReleaseMouseCapture();
                try{DragDrop.DoDragDrop(b,new DataObject("Guard.Tile",Array.IndexOf(buttons,b).ToString()),DragDropEffects.Move);}
                finally{drag=null;}
            };
            b.DragOver+=(_,e)=>{if(drag!=null&&e.Data.GetDataPresent("Guard.Tile")){e.Effects=DragDropEffects.Move;e.Handled=true;}};
            b.Drop+=(_,e)=>{
                if(drag==null||!e.Data.GetDataPresent("Guard.Tile"))return;
                e.Handled=true;if(drag==b)return;
                var order=tiles.Children.Cast<Button>().ToList();
                int dest=order.IndexOf(b);
                order.Remove(drag);order.Insert(dest,drag);
                prefs.TileOrder=string.Concat(order.Select(x=>Array.IndexOf(buttons,x)));
                Arrange();SavePrefs();
            };
        }
        Arrange();
    }
    Window widget;
    TextBlock widgetTitle,widgetText;
    void RefreshWidget(){
        if(widget==null)return;
        widgetTitle.Text=heading.Text;
        widgetText.Text="CPU  "+metrics[0].Text+"    ·    RAM  "+metrics[1].Text+"    ·    "+metrics[2].Text;
    }
    void ToggleWidget(){
        if(widget!=null){widget.Close();return;}
        var box=new StackPanel{Margin=new Thickness(14,7,10,12)};
        var row=Add(box,new DockPanel());
        var close=Btn(row,"×",()=>widget.Close());close.Padding=new Thickness(10,4,10,4);DockPanel.SetDock(close,Dock.Right);
        var open=Btn(row,"Guard   ↗",RestoreWindow);open.Padding=new Thickness(10,4,10,4);DockPanel.SetDock(open,Dock.Right);
        widgetTitle=Text(row,"Guard",15,mint);widgetTitle.VerticalAlignment=VerticalAlignment.Center;
        widgetText=Text(box,"",13,white);
        var desktop=SystemParameters.WorkArea;
        widget=new Window{Title="Guard 1.0",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Topmost=true,
            SizeToContent=SizeToContent.Height,Width=397,Background=C(panel),Content=box,FontFamily=FontFamily,
            Left=Math.Max(desktop.Left,desktop.Right-417),Top=desktop.Top+24};
        widget.MouseLeftButtonDown+=(_,e)=>{if(e.LeftButton==MouseButtonState.Pressed)widget.DragMove();};
        widget.Closed+=(_,_)=>widget=null;
        RefreshWidget();widget.Show();
    }
}
