using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Markup;
using Microsoft.Win32;

partial class Guard {
    const string mint="#68EAD0",dim="#A4B3CA",panel="#171F2E",ink="#0C111C", white="#F4F7FF";
    const string hair="#293447";
    static Brush C(string s)=>Palette(s);
    static T Add<T>(Panel p,T e) where T:UIElement { p.Children.Add(e);return e; }
    static StackPanel Stack(Panel p,bool row=false)=>Add(p,new StackPanel{Orientation=row?Orientation.Horizontal:Orientation.Vertical});
    static TextBlock Text(Panel p,string s,int size=14,string color=dim) =>
        Add(p,new TextBlock{Text=s,Foreground=C(color),FontSize=size,
            FontWeight=size>=16?FontWeights.SemiBold:FontWeights.Normal,
            Margin=new Thickness(0,4,0,5),TextWrapping=TextWrapping.Wrap});
    static TextBlock Glyph(string code,int size=18)=>new TextBlock{
        Text=code,FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        FontSize=size,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    [ThreadStatic] static ControlTemplate nativeTemplate;
    static ControlTemplate buttonTemplate=>nativeTemplate??=(ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Grid>
            <Border x:Name="back" Background="{TemplateBinding Background}"
                BorderThickness="1" BorderBrush="{TemplateBinding BorderBrush}" CornerRadius="11"/>
            <Border x:Name="over" Background="Transparent" CornerRadius="11"/>
            <ContentPresenter x:Name="body" Margin="{TemplateBinding Padding}"
              HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="over" Property="Background" Value="#10FFFFFF"/>
              <Setter TargetName="back" Property="BorderBrush" Value="#6CA9DBD3"/>
            </Trigger>
            <MultiTrigger>
              <MultiTrigger.Conditions><Condition Property="IsMouseOver" Value="True"/><Condition Property="Tag" Value="close"/></MultiTrigger.Conditions>
              <Setter TargetName="over" Property="Background" Value="#D5394C"/>
            </MultiTrigger>
            <Trigger Property="IsPressed" Value="True"><Setter TargetName="over" Property="Background" Value="#33000000"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="back" Property="BorderBrush" Value="#C4FFF4"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="body" Property="Opacity" Value="0.62"/><Setter TargetName="back" Property="Opacity" Value="0.6"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    static Button Btn(Panel p,string title,Action click,bool primary=false) {
        var b=Add(p,new Button{Content=title,Template=buttonTemplate,Padding=new Thickness(16,11,16,11),
            HorizontalContentAlignment=HorizontalAlignment.Center,Background=C(primary?mint:"#253249"),
            Foreground=C(primary?ink:white),FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,6,8,6),
            BorderBrush=C(primary?"Transparent":"#33425A"),Cursor=System.Windows.Input.Cursors.Hand});
        AutomationProperties.SetName(b,title);
        b.Click+=(_,_)=>click();
        return b;
    }
    Button ActionButton(Panel p,string title,Action click,bool primary=false) {
        var b=Btn(p,title,click,primary);
        actions.Add(b);return b;
    }
    static void Mark(Button b,string icon,int size=17){
        var line=new StackPanel{Orientation=Orientation.Horizontal};
        Add(line,Glyph(icon,size)).Margin=new Thickness(0,0,11,0);
        Add(line,new TextBlock{Text=b.Content.ToString(),VerticalAlignment=VerticalAlignment.Center});
        b.Content=line;
    }
    static StackPanel Surface(Panel p){
        var s=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        Add(p,new Border{Background=Glass(),BorderBrush=C(hair),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(17),Padding=new Thickness(23,18,23,18),Child=s,Margin=new Thickness(0,6,0,6)});
        return s;
    }
    static Border Chip(Panel p,string code,int index,int size=40){
        var icon=Glyph(code,20);
        icon.Foreground=C(new[]{mint,mint,"#BCA9FF","#85BEFF"}[index]);
        return Add(p,new Border{Width=size,Height=size,CornerRadius=new CornerRadius(12),
            Background=C(new[]{"#193B40","#193B40","#322D51","#1B354F"}[index]),Child=icon});
    }
    static string[] names=>new[]{L("Übersicht","Overview","Vue d’ensemble"),L("Virenscan","Virus scan","Analyse antivirus"),L("Dateiintegrität","File integrity","Intégrité des fichiers"),L("Schutzverlauf","Protection history","Historique"),L("Ausschlüsse","Exclusions","Exclusions"),"VirusTotal",L("Dateianalyse","File analysis","Analyse de fichiers"),L("Prozesse","Processes","Processus"),L("Netzwerk","Network","Réseau"),L("Autostart","Startup","Démarrage"),L("Speicher","Storage","Stockage"),L("Systemdiagnose","Diagnostics","Diagnostic"),L("Automatik & USB","Automation & USB","Automatisation et USB"),L("Meldungen","Notifications","Notifications"),L("Einstellungen","Settings","Paramètres"),L("Sicherheitscheck","Security check","Bilan de sécurité"),L("Schutz & Quarantäne","Quarantine & alerts","Suivi et quarantaine"),L("Webschutz","Web protection","Protection web"),L("Hardware","Hardware","Matériel"),L("Gaming-Modus","Gaming mode","Mode jeu"),L("Software & Treiber","Apps & drivers","Logiciels et pilotes"),"Guard Assistant",L("Leistung","Performance","Performances"),L("Tresor","Vault","Coffre-fort"),L("Datenschutz","Privacy","Confidentialité"),"Guard Recovery","Guard Timeline"};
    static readonly string[] icons={"\uE80F","\uE721","\uE9F9","\uE81C","\uE8D0","\uE774","\uE8A5","\uE9D9","\uE968","\uE7E8","\uEDA2","\uE90F","\uE823","\uEA8F","\uE713","\uE83D","\uEA18","\uE774","\uE950","\uE7FC","\uECAA","\uE8F2","\uE9D9","\uE72E","\uE773","\uE777","\uE823"};
    readonly Button[] tabs=new Button[names.Length];
    readonly StackPanel[] pages=new StackPanel[names.Length];
    TextBlock title;
    int currentPage=-1;
    ScrollViewer menuScroll;
    Button bell;
    Button sync;
    ScrollViewer viewer;
    Grid root;
    DockPanel layout,rail,main;
    StackPanel navigation;
    Viewbox shield;
    Border hero;
    StackPanel[] tileBodies=new StackPanel[3];
    void ShowPage(int i){
        if(i==4)ReloadRules();
        if(i==26)RenderDays();
        if(i==13){unread=0;RenderEvents();}
        if(i==3)RenderScanHistory();
        if(i==12)UpdateWatchStatus();
        if(i==AssistantIndex)RefreshAssistant();
        else if(currentPage==AssistantIndex)ResetAssistant();
        currentPage=i;
        sync.Visibility=stamp.Visibility=(i!=0&&i!=1&&i!=15)?Visibility.Collapsed:Visibility.Visible;
        vtControl.Visibility=i==5?Visibility.Visible:Visibility.Collapsed;
        if(i!=5)vtPassword.Clear();
        title.Text=names[i];viewer.ScrollToTop();
        for(int k=0;k<names.Length;k++){
            bool active=k==i;
            pages[k].Visibility=active?Visibility.Visible:Visibility.Collapsed;
            tabs[k].Background=C(active?"#18393D":"Transparent");
            tabs[k].BorderBrush=C(active?"#245056":"Transparent");
            tabs[k].Foreground=C(active?mint:dim);
        }
        if(!testing){tabs[i].BringIntoView();EnterPage(pages[i]);}
    }
    void BuildWindow(){
        Title="Guard 1.0";
        Width=Math.Min(1180,SystemParameters.WorkArea.Width-24);
        Height=Math.Min(820,SystemParameters.WorkArea.Height-20);
        MinWidth=890;MinHeight=540;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=C(ink);
        FontFamily=new FontFamily("Segoe UI");FontSize=14;UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this,TextRenderingMode.ClearType);
        WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=38,CornerRadius=new CornerRadius(0),
            GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(6),UseAeroCaptionButtons=false});
        root=new Grid{Background=C(ink)};
        Content=root;
        BuildBackground();
        layout=Add(root,new DockPanel());
        rail=Add(layout,new DockPanel{Width=218,Background=C("#111825")});
        DockPanel.SetDock(rail,Dock.Left);
        var bottom=Add(rail,new StackPanel{Margin=new Thickness(14,9,14,14)});
        DockPanel.SetDock(bottom,Dock.Bottom);
        var settings=tabs[14]=Btn(bottom,names[14],()=>ShowPage(14));
        Mark(settings,icons[14],16);settings.Margin=new Thickness(0,0,0,8);settings.HorizontalContentAlignment=HorizontalAlignment.Left;
        AddProfile(bottom);
        var win=Btn(bottom,L("Windows-Sicherheit","Windows Security","Sécurité Windows"),()=>Launch("windowsdefender:"));
        win.FontSize=13;win.Foreground=C(dim);win.Padding=new Thickness(7,9,7,9);
        win.Margin=new Thickness(0);win.Background=C("#182232");Mark(win,"\uE8A7",14);
        var credit=Text(bottom,"Developed by EviLLCFW",12,"#A6B6CE");
        credit.HorizontalAlignment=HorizontalAlignment.Center;credit.Margin=new Thickness(0,10,0,0);
        credit.FontWeight=FontWeights.Medium;
        credit.Inlines.Clear();
        credit.Inlines.Add("Developed by ");
        credit.Inlines.Add(new System.Windows.Documents.Run("EviLLCFW"){Foreground=C(mint),FontWeight=FontWeights.SemiBold});
        var brand=Stack(rail,true);
        DockPanel.SetDock(brand,Dock.Top);
        brand.Margin=new Thickness(21,19,0,14);
        menuScroll=Add(rail,new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        navigation=new StackPanel();
        menuScroll.Content=navigation;
        var logo=Add(brand,new Viewbox{Width=34,Height=38,Margin=new Thickness(0,0,11,0)});
        var design=new Canvas{Width=36,Height=40};
        logo.Child=design;
        Line(design,"M18 1 L34 7 V17 Q34 31 18 39 Q2 31 2 17 V7 Z",Gradient("#8CFFDA","#1AA398",78));
        Line(design,"M18 1 L34 7 V17 Q34 31 18 39 Z",C("#24244151"));
        Line(design,"M10 18 L16 24 L26 13",null,ink,3.2);
        Text(brand,"Guard",27,white);
        var v=Text(brand,"1.0",13,mint);v.VerticalAlignment=VerticalAlignment.Center;
        v.Margin=new Thickness(10,5,0,0);v.FontWeight=FontWeights.Bold;v.ToolTip="Guard 1.0 · Developed by EviLLCFW";
        foreach(int k in new int[]{0,21,15,1,16,17,5,6,2,3,4,12,23,24,25,26,18,19,22,7,8,20,9,10,11,13}){
            int i=k;
            if(k==18||k==2||k==23)Add(navigation,new Border{Background=C(hair),Height=1,Margin=new Thickness(12,6,12,6)});
            var b=tabs[k]=Btn(navigation,names[k],()=>ShowPage(i));
            var link=new DockPanel();
            var icon=Add(link,Glyph(icons[k],16));icon.Margin=new Thickness(0,0,10,0);
            Add(link,new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,
                Child=new TextBlock{Text=names[k],FontSize=13.5},Margin=new Thickness(0,0,4,0)});
            b.Content=link;b.FontSize=13.5;
            b.Padding=new Thickness(12,9,0,9);b.Margin=new Thickness(0,1,0,1);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        }

        main=Add(layout,new DockPanel{MaxWidth=1270,Margin=new Thickness(32,40,32,20)});
        var header=Add(main,new DockPanel{Margin=new Thickness(0,0,0,19)});
        DockPanel.SetDock(header,Dock.Top);
        bell=Btn(header,L("Meldungen","Notifications","Notifications"),()=>ShowPage(13));
        DockPanel.SetDock(bell,Dock.Right);
        bell.VerticalAlignment=VerticalAlignment.Center;
        bell.Padding=new Thickness(12,11,12,11);bell.Margin=new Thickness(9,0,0,0);
        SetBell();
        sync=ActionButton(header,L("Aktualisieren","Refresh","Actualiser"),async()=>await Work(L("Statusabfrage","Status check","État de la protection")));
        sync.Background=C(panel);sync.Margin=new Thickness(0);sync.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(sync,Dock.Right);Mark(sync,"\uE72C",15);sync.FontSize=13;
        stamp=Text(header,L("Verbindung wird hergestellt","Connecting","Connexion"),13);
        DockPanel.SetDock(stamp,Dock.Right);stamp.VerticalAlignment=VerticalAlignment.Center;stamp.Margin=new Thickness(0,0,15,0);
        vtControl=Btn(header,L("API-Schlüssel","API key","Clé API"),()=>ToggleKey());
        DockPanel.SetDock(vtControl,Dock.Right);
        vtControl.Margin=new Thickness(0);vtControl.FontSize=13;
        vtControl.VerticalAlignment=VerticalAlignment.Center;

        title=Text(header,"",29,white);
        var footer=Stack(main);
        DockPanel.SetDock(footer,Dock.Bottom);
        progress=Add(footer,new ProgressBar{Height=3,Background=C(panel),Foreground=C(mint),
            BorderThickness=new Thickness(0),Visibility=Visibility.Collapsed});
        notice=Add(footer,new Border{Visibility=Visibility.Collapsed,Margin=new Thickness(0,5,0,0)});
        var statusLine=new DockPanel();
        notice.Child=statusLine;
        var dismiss=Btn(statusLine,L("Ausblenden","Dismiss","Masquer"),()=>Notify(""));
        dismiss.FontSize=12;dismiss.Padding=new Thickness(8,5,8,5);dismiss.Margin=new Thickness(0);
        DockPanel.SetDock(dismiss,Dock.Right);
        explainNotice=ExplainButton(statusLine,()=>OpenAdvice(Interpret(feedback.Text)));
        explainNotice.Visibility=Visibility.Collapsed;
        explainNotice.Margin=new Thickness(8,0,8,0);
        DockPanel.SetDock(explainNotice,Dock.Right);
        feedback=Text(statusLine,"",13);
        feedback.TextTrimming=TextTrimming.CharacterEllipsis;feedback.MaxHeight=54;
        viewer=Add(main,new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        viewer.Resources[typeof(ScrollBar)]=(Style)XamlReader.Parse("""
           <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
            <Setter Property="Width" Value="9"/>
            <Setter Property="Template"><Setter.Value>
              <ControlTemplate TargetType="ScrollBar">
                <Track x:Name="PART_Track" IsDirectionReversed="True" Orientation="Vertical">
                  <Track.Thumb><Thumb Width="5" HorizontalAlignment="Center"><Thumb.Template>
                    <ControlTemplate TargetType="Thumb"><Border Margin="0" Background="#43546C" CornerRadius="3"/></ControlTemplate>
                  </Thumb.Template></Thumb></Track.Thumb>
                </Track>
              </ControlTemplate>
            </Setter.Value></Setter>
           </Style>
           """);
        menuScroll.Resources[typeof(ScrollBar)]=viewer.Resources[typeof(ScrollBar)];
        var holder=new StackPanel();viewer.Content=holder;
        for(int i=0;i<names.Length;i++)pages[i]=Stack(holder);
        Dashboard();
        ScanPage();
        Diagnostics(pages[2]);
        HistoryPage();
        ExclusionsPage();
        VirusTotalPage();
        AnalysisPage(pages[6]);
        ProcessesPage(pages[7]);
        NetworkPage(pages[8]);
        StartupPage(pages[9]);
        CleanupPage(pages[10]);
        RepairPage(pages[11]);
        WatchPage(pages[12]);
        EventsPage(pages[13]);
        AppearancePage(pages[14]);
        SecurityPage(pages[15]);
        ProtectionPage(pages[16]);
        WebPage(pages[17]);
        HardwarePage(pages[18]);
        GamingPage(pages[19]);
        SystemPage(pages[20]);
        AssistantPage(pages[AssistantIndex]);
        PerformancePage(pages[22]);VaultPage(pages[23]);PrivacyPage(pages[24]);
        RecoveryPage(pages[25]);TimelinePage(pages[26]);
        InstallDrop();
        ShowPage(0);
        var controls=Stack(root,true);controls.VerticalAlignment=VerticalAlignment.Top;
        controls.HorizontalAlignment=HorizontalAlignment.Right;
        controls.Margin=new Thickness(0,4,5,0);
        WindowChrome.SetIsHitTestVisibleInChrome(controls,true);
        Button FrameButton(string text,string glyph,Action press){
            var b=Btn(controls,text,press);
            b.Width=43;b.Height=31;b.Margin=new Thickness(0);b.Padding=new Thickness(0);
            b.Background=Brushes.Transparent;b.BorderBrush=Brushes.Transparent;
            b.Content=Glyph(glyph,11);b.ToolTip=text;b.Foreground=C("#C2CCDA");return b;
        }
        FrameButton(L("Minimieren","Minimize","Réduire"),"\uE921",()=>WindowState=WindowState.Minimized);
        var max=FrameButton(L("Maximieren","Maximize","Agrandir"),"\uE922",()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);
        FrameButton(L("Schließen","Close","Fermer"),"\uE8BB",Close).Tag="close";
        StateChanged+=(_,_)=>{
            bool zoom=WindowState==WindowState.Maximized;
            root.Margin=zoom?new Thickness(SystemParameters.ResizeFrameVerticalBorderWidth+SystemParameters.FixedFrameVerticalBorderWidth+2):new Thickness(0);
            max.Content=Glyph(zoom?"\uE923":"\uE922",11);
            max.ToolTip=zoom?L("Wiederherstellen","Restore","Restaurer"):L("Maximieren","Maximize","Agrandir");
            AutomationProperties.SetName(max,max.ToolTip.ToString());
        };
        root.SizeChanged+=(_,e)=>Fit(e.NewSize);
        Fit(new Size(Width,Height));
    }
    void Fit(Size size) {
        bool narrow=size.Width<1010, compact=size.Height<735;
        rail.Width=narrow?219:228;
        int gap=size.Height<855?4:size.Height<930?5:7;
        foreach(var tab in tabs)tab.Padding=new Thickness(12,gap,0,gap);
        navigation.Margin=new Thickness(narrow?8:12,0,narrow?8:12,0);
        double h=narrow?21:32;
        main.Margin=new Thickness(h,39,h,compact?9:20);
        hero.Padding=new Thickness(narrow?20:32,compact?10:16,8,compact?10:16);
        shield.Width=narrow?169:compact?218:Math.Min(310,size.Width*.26);
        shield.Height=compact?161:Math.Min(238,size.Height*.27);
        ((DockPanel)title.Parent).Margin=new Thickness(0,0,0,compact?9:19);
        statsBox.Padding=new Thickness(22,compact?11:18,22,compact?11:18);
        section.Margin=new Thickness(0,compact?6:12,0,compact?7:12);
        heading.FontSize=narrow?26:Math.Min(36,size.Width*.029);
        foreach(var b in tileBodies)b.Margin=new Thickness(0,compact?0:6,0,compact?0:6);
    }
}
