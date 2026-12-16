using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;

partial class Guard {
    const int AssistantIndex=21;
    sealed record Advice(string Title,string Meaning,string Next,int Page,int Level=0,string Context=null);
    Button explainNotice,explainVtNote;
    string[] assistantThreats=Array.Empty<string>();
    TextBox question;
    StackPanel reply,sources;
    Button ExplainButton(Panel panel,Action click){
        var b=Btn(panel,L("Erklären","Explain","Expliquer"),click);
        b.VerticalAlignment=VerticalAlignment.Center;b.Padding=new Thickness(10,6,10,6);b.FontSize=13;
        b.Foreground=C(mint);b.Background=C("#18393D");b.BorderBrush=C("#245056");
        b.ToolTip="Guard Assistant";
        return b;
    }
    void AssistantPage(Panel page){
        var box=Surface(page);
        var header=Add(box,new DockPanel());
        var badge=Chip(header,icons[21],1,48);badge.Margin=new Thickness(0,0,16,0);
        var intro=Stack(header);
        Text(intro,L("Was möchtest du klären?","What would you like to understand?","Que souhaitez-vous comprendre ?"),23,white);
        Text(intro,L("Lokale Erklärungen nach festen Regeln. Deine Eingabe wird weder gesendet noch gespeichert.",
            "Local, rule-based help. Your input is never sent or saved.",
            "Aide locale par règles. Votre saisie n’est ni envoyée ni enregistrée."),13);
        var row=Add(box,new DockPanel{Margin=new Thickness(0,14,0,8)});
        void Ask(){
            if(!string.IsNullOrWhiteSpace(question.Text))OpenAdvice(Interpret(question.Text));
            else question.Focus();
        }
        var ask=Btn(row,L("Erklären","Explain","Expliquer"),Ask,true);
        ask.Margin=new Thickness(10,0,0,0);DockPanel.SetDock(ask,Dock.Right);Mark(ask,"\uE72A",14);
        var field=Add(row,new Grid());
        question=Add(field,new TextBox{MaxLength=2048,IsUndoEnabled=false,Foreground=C(white),CaretBrush=C(mint),
            Padding=new Thickness(12,9,10,9),VerticalContentAlignment=VerticalAlignment.Center,BorderBrush=C(hair),Background=C(ink),
            HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden});
        var hint=Text(field,L("Fehlermeldung, Code oder Fundname eingeben","Enter a message, code or detection name","Saisissez un message, un code ou un nom de menace"),14);
        hint.Margin=new Thickness(14,0,5,0);hint.VerticalAlignment=VerticalAlignment.Center;hint.IsHitTestVisible=false;
        AutomationProperties.SetName(question,hint.Text);
        question.TextChanged+=(_,_)=>hint.Visibility=question.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        question.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Ask();}else if(e.Key==Key.Escape)ResetAssistant();};
        var topics=Add(box,new WrapPanel());
        void Topic(string title,Func<Advice> get){
            var b=Btn(topics,title,()=>OpenAdvice(get()));b.Padding=new Thickness(12,7,12,7);b.FontSize=13;
        }
        Topic(L("Meine Schutzwertung","My score","Mon bilan"),ExplainScore);
        Topic("0x80070005",()=>Interpret("0x80070005"));
        Topic(L("Kein VirusTotal-Bericht","No VirusTotal report","Aucun rapport VirusTotal"),()=>Interpret("VirusTotal 404"));
        Topic(L("Datei geändert","File changed","Fichier modifié"),()=>Interpret("file changed"));
        reply=Stack(page);
        sources=Stack(page);
    }
    void ResetAssistant(){question.Clear();reply.Children.Clear();}
    void OpenAdvice(Advice answer){
        ShowPage(AssistantIndex);ResetAssistant();
        var box=Surface(reply);
        var row=Add(box,new DockPanel());
        var clear=Btn(row,L("Schließen","Close","Fermer"),()=>{ResetAssistant();question.Focus();});
        clear.Padding=new Thickness(10,6,10,6);clear.Margin=new Thickness(12,0,0,0);DockPanel.SetDock(clear,Dock.Right);
        Text(row,answer.Title,20,answer.Level>=2?"#FF8E9B":answer.Level==1?"#FFC389":mint);
        if(!string.IsNullOrWhiteSpace(answer.Context))Text(box,answer.Context,13);
        Text(box,answer.Meaning,15,white).Margin=new Thickness(0,10,0,12);
        Add(box,new Border{Background=C(hair),Height=1});
        Text(box,L("Nächster Schritt","Next step","Étape suivante"),16,white).Margin=new Thickness(0,12,0,0);
        Text(box,answer.Next,14);
        if(answer.Page>=0&&answer.Page<pages.Length&&answer.Page!=AssistantIndex)
            Mark(Btn(Add(box,new WrapPanel()),names[answer.Page],()=>ShowPage(answer.Page)),"\uE72A",14);
        viewer.ScrollToTop();
    }
    void RefreshAssistant(){
        if(sources==null)return;
        sources.Children.Clear();
        var box=Surface(sources);
        Text(box,L("Aus Guard","From Guard","Dans Guard"),18,white);
        void Row(string caption,string stamp,Func<Advice> answer){
            var row=Add(box,new DockPanel{Margin=new Thickness(0,4,0,4)});
            var go=ExplainButton(row,()=>OpenAdvice(answer()));DockPanel.SetDock(go,Dock.Right);
            var col=Stack(row);Text(col,caption,15,white);Text(col,stamp,12);
        }
        foreach(string name in assistantThreats.Distinct().Take(5))
            Row(name,"Microsoft Defender",()=>ExplainDefender(name));
        foreach(var e in activity.Take(3))Row(e.Label,e.When.ToLocalTime().ToString("dd.MM.yyyy   HH:mm"),()=>ExplainEntry(e));
        if(assistantThreats.Length==0&&activity.Count==0)
            Text(box,L("Sobald Meldungen vorliegen, kannst du sie hier auswählen. Du findest „Erklären“ auch im Schutzverlauf und in VirusTotal-Berichten.",
            "Select recent notifications here when available. You can also use Explain in protection history and VirusTotal reports.",
            "Les notifications récentes s’afficheront ici. L’option Expliquer est aussi disponible dans l’historique et les rapports VirusTotal."));
    }
    Advice ExplainScore(){
        var missing=criteria.Where(c=>c.Ok==null).ToArray();
        var failed=criteria.Where(c=>c.Ok==false).OrderByDescending(c=>c.Points).ToArray();
        var next=failed.FirstOrDefault();
        string text=next==null?ScoreDetail:next.Label+"    ·    "+next.Points+" "+L("Punkte offen. ","points missing. ","points manquants. ")+ScoreDetail;
        if(missing.Length>0)text+=" "+L("Unbekannt","Unknown","Inconnu")+" · "+string.Join(", ",missing.Select(m=>m.Label))+".";
        return new(names[15]+"    "+scoreValue.Text,text,
            next?.Advice??(missing.Length>0?L("Aktualisiere den Sicherheitscheck und prüfe fehlende Werte in Windows-Sicherheit.","Refresh the check and review missing values in Windows Security.","Actualisez le bilan et consultez les valeurs manquantes dans Sécurité Windows."):
            L("Halte Windows und die Signaturen aktuell.","Keep Windows and signatures up to date.","Gardez Windows et les signatures à jour.")),15,missing.Length+failed.Length>0?1:0,scoreHint.Text);
    }
    Advice ExplainEntry(LogEvent e){
        string label=e.Label.ToLowerInvariant();
        if(label.StartsWith("defender ")&&!label.Contains("update")||label.StartsWith("download · ")||label.StartsWith("téléchargement · ")){
            var id=e.Description.Split(',')[0].Trim();
            if(DefenderIdentifier(id)!=null&&id.Contains(':'))return ExplainDefender(id);
        }
        // Never use a user-controlled file name or path as an instruction or detection name.
        if(label.StartsWith("download · ")||label.StartsWith("téléchargement · "))label="download";
        if(e.Scan&&Regex.IsMatch(e.Description,@"^(Prüfung fehlgeschlagen|Scan failed|Échec de l’analyse|Abgebrochen|Cancelled|Annulé)"))label="scan failed";
        return Interpret(label,e.Scan) with {Context=e.When.ToLocalTime().ToString("dd.MM.yyyy   HH:mm")};
    }
    void VerifyAssistantLanguage(){
        var name=Interpret("0x80070005");
        if(name.Level!=1||name.Title!=L("Zugriff verweigert","Access denied","Accès refusé"))throw new Exception("Advice locale");
        if(Interpret("VirusTotal 429").Page!=5||Interpret("Trojan:Win32/Example.A").Page<0||Interpret("file changed").Page!=2)throw new Exception("Advice mapping");
        OpenAdvice(name);if(reply.Children.Count==0||currentPage!=21)throw new Exception("Advice UI");
        ShowPage(0);if(reply.Children.Count!=0||question.Text!="")throw new Exception("Advice clear");
    }
    void VerifyAssistant(){
        VerifyVtAdvice();VerifyDefenderAdvice();VerifyAssistantLanguage();
        if(Interpret("something not recognized").Page!=-1||Interpret("X0x80070005AB").Page!=-1)throw new Exception("Advice unknown");
        if(ExplainEntry(new LogEvent(DateTimeOffset.Now,"Download · Trojan.exe","Kein neuer Defender-Fund gemeldet",true)).Level>1)throw new Exception("Advice filename");
    }
}
