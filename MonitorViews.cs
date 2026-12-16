using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;

partial class Guard
{
    // Attach polling to the page lifetime. A hidden window cannot keep sampling by
    // accident. An optional, explicitly enabled network alert can continue while hidden.
    Action MonitorPolling(StackPanel page, int seconds, Func<Task> read, Action reset, Func<bool> optedIn=null)
    {
        if(testing)return ()=>{};
        bool disposed=false, reading=false;
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(seconds)};
        bool ShouldRun()=>!disposed&&((page.IsVisible&&IsVisible&&WindowState!=WindowState.Minimized)||(optedIn?.Invoke()??false));
        async void Tick(object sender,EventArgs e)
        {
            if(reading||!ShouldRun())return;
            reading=true;
            try{await read();}
            catch{if(ShouldRun())Notify(L("Windows konnte die Messwerte nicht bereitstellen.","Windows could not provide readings.","Windows n’a fourni aucune mesure."),true);}
            finally{reading=false;}
        }
        void Update()
        {
            if(!ShouldRun()){timer.Stop();reset();return;}
            if(!timer.IsEnabled){timer.Start();Tick(null,EventArgs.Empty);}
        }
        timer.Tick+=Tick;
        page.IsVisibleChanged+=(_,_)=>Update();
        StateChanged+=(_,_)=>Update();
        Closed+=(_,_)=>{disposed=true;timer.Stop();};
        Loaded+=(_,_)=>Update();
        return Update;
    }

    static Button MonitorSmall(Panel host,string text,Action action)
    {
        var b=Btn(host,text,action);
        b.FontSize=13;b.Padding=new Thickness(10,7,10,7);b.Margin=new Thickness(4,1,1,1);
        b.VerticalAlignment=VerticalAlignment.Center;
        return b;
    }

    // Only the visible slice is materialised. The filter and sort order are
    // independent of refreshes, even if a process disappears mid-sample.
    sealed class MonitorTable<T>
    {
        readonly TextBox filter;
        readonly TextBlock count;
        readonly Button prev,next;
        readonly StackPanel rows;
        readonly string[] labels;
        readonly Button[] buttons;
        readonly double[] widths;
        readonly Func<T,string> search;
        readonly Func<T,int,IComparable> key;
        readonly Func<T,int,string> format;
        readonly Action<T> inspect;
        readonly int capacity;
        IReadOnlyList<T> data=Array.Empty<T>();
        int page,sort;
        bool desc;
        public MonitorTable(Panel host,string hint, string[] headers,double[] columns,
            Func<T,string> match,Func<T,int,IComparable> sortBy,Func<T,int,string> render,
            int pageSize=10,int initial=0,bool descending=false,Action<T> details=null)
        {
            labels=headers; widths=columns; search=match; key=sortBy;format=render;
            inspect=details;sort=initial;desc=descending;capacity=pageSize;
            var tools=Add(host,new DockPanel{Margin=new Thickness(0,8,0,9)});
            next=MonitorSmall(tools,"›",()=>{page++;Draw();});
            prev=MonitorSmall(tools,"‹",()=>{page--;Draw();});
            DockPanel.SetDock(next,Dock.Right);DockPanel.SetDock(prev,Dock.Right);
            AutomationProperties.SetName(prev,L("Vorherige Seite","Previous page","Page précédente"));
            AutomationProperties.SetName(next,L("Nächste Seite","Next page","Page suivante"));
            count=Text(tools,"",12);count.VerticalAlignment=VerticalAlignment.Center;
            count.Margin=new Thickness(14,0,4,0);DockPanel.SetDock(count,Dock.Right);
            var field=Stack(tools,true);
            var mag=Add(field,Glyph("\uE721",14));mag.Foreground=C(dim);
            Text(field,hint,13).Margin=new Thickness(8,5,8,4);
            filter=Add(field,new TextBox{Width=154,Foreground=C(white),Background=C(ink),
                CaretBrush=C(white),Padding=new Thickness(7,5,7,5),
                MaxLength=240,BorderBrush=C(hair),VerticalContentAlignment=VerticalAlignment.Center});
            AutomationProperties.SetName(filter,hint);
            filter.TextChanged+=(_,_)=>{page=0;Draw();};
            var head=LineGrid(host);
            buttons=new Button[labels.Length];
            for(int i=0;i<labels.Length;i++)
            {
                int col=i;
                var b=buttons[i]=MonitorSmall(head,labels[i],()=>{
                    desc=sort==col?!desc:false;sort=col;page=0;Draw();
                });
                Grid.SetColumn(b,i);b.Background=Brushes.Transparent;b.BorderBrush=Brushes.Transparent;
                b.HorizontalContentAlignment=HorizontalAlignment.Left;
                b.Padding=new Thickness(3,8,2,8);b.Margin=new Thickness(0);b.FontSize=12;
                b.ToolTip=L("Nach "+labels[i]+" sortieren","Sort by "+labels[i],"Trier par "+labels[i]);
            }
            rows=Stack(host);
            Draw();
        }
        Grid LineGrid(Panel parent)
        {
            var grid=Add(parent,new Grid());
            foreach(double size in widths)
                grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(size,GridUnitType.Star)});
            return grid;
        }
        public void Replace(IReadOnlyList<T> input)
        {
            data=input;
            Draw();
        }
        void Draw()
        {
            rows.Children.Clear();
            string term=filter.Text.Trim();
            var found=data.Where(r=>term.Length==0||search(r).Contains(term,StringComparison.OrdinalIgnoreCase)).ToArray();
            int pages=Math.Max(1,(found.Length+capacity-1)/capacity);
            page=Math.Clamp(page,0,pages-1);
            count.Text=LI($"{found.Length} Treffer   ·   {page+1}/{pages}",$"{found.Length} results   ·   {page+1}/{pages}",$"{found.Length} résultats   ·   {page+1}/{pages}");
            next.IsEnabled=page<pages-1;prev.IsEnabled=page>0;
            for(int i=0;i<buttons.Length;i++){
                buttons[i].Foreground=C(i==sort?mint:dim);
                buttons[i].Content=labels[i]+(i==sort?(desc?" ↓":" ↑"):"");
            }
            var ordered=desc?found.OrderByDescending(x=>key(x,sort)):found.OrderBy(x=>key(x,sort));
            foreach(var item in ordered.Skip(page*capacity).Take(capacity))
            {
                Add(rows,new Border{Background=C(hair),Height=1});
                var line=LineGrid(rows);
                for(int i=0;i<labels.Length;i++){
                    string label=format(item,i);
                    var cell=Text(line,label,13,i==0?white:dim);
                    cell.Margin=new Thickness(3,9,7,9);cell.TextWrapping=TextWrapping.NoWrap;
                    cell.TextTrimming=TextTrimming.CharacterEllipsis;
                    cell.ToolTip=label;Grid.SetColumn(cell,i);
                }
                if(inspect!=null){
                    var open=MonitorSmall(line,L("Signatur","Signature","Signature"),()=>inspect(item));
                    open.Padding=new Thickness(5,5,5,5);
                    Grid.SetColumn(open,widths.Length-1);
                    AutomationProperties.SetName(open,L("Signatur prüfen · ","Verify signature · ","Vérifier la signature · ")+format(item,0));
                }
            }
            if(found.Length==0&&term.Length>0)Text(rows,L("Keine passenden Einträge.","No matching entries.","Aucune entrée correspondante."),13);
        }
    }
}
