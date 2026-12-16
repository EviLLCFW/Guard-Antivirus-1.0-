using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

partial class Guard {
    // All coordinates are device-independent. The same paths are used at every DPI.
    Canvas medallion;
    TextBlock eyebrow;
    static LinearGradientBrush Gradient(string a,string b,double angle=0) =>
        new((Color)ColorConverter.ConvertFromString(a),(Color)ColorConverter.ConvertFromString(b),angle);

    static Path Line(Panel host,string data,Brush fill,string stroke="Transparent",double width=0) =>
        Add(host,new Path{Data=Geometry.Parse(data),Fill=fill,Stroke=C(stroke),StrokeThickness=width,
            StrokeLineJoin=PenLineJoin.Round,StrokeEndLineCap=PenLineCap.Round,StrokeStartLineCap=PenLineCap.Round});
    static void Circle(Canvas g,double x,double y,double radius,string outline,Brush fill=null,double thickness=1) {
        var e=Add(g,new Ellipse{Width=2*radius,Height=2*radius,Stroke=C(outline),StrokeThickness=thickness,Fill=fill});
        Canvas.SetLeft(e,x-radius);Canvas.SetTop(e,y-radius);
    }
    void ShowShield(bool? ok) {
        var host=medallion;
        host.Children.Clear();
        bool warn=ok==false;
        string light=warn?"#FFD6A0":"#93FFE6";
        string dark=warn?"#AD5623":"#05867F";
        string accent=warn?"#FFB465":mint;
        eyebrow.Foreground=new SolidColorBrush((Color)ColorConverter.ConvertFromString(warn?accent:Highlight));
        Circle(host,150,120,125,"Transparent",new RadialGradientBrush(
            (Color)ColorConverter.ConvertFromString(warn?"#63D39244":"#6345D9C6"),Colors.Transparent));
        Circle(host,150,120,106,warn?"#40FFCD9B":"#4278DED1");
        Circle(host,150,120,83,warn?"#47FFCD9B":"#5A67E2D7");
        Circle(host,150,120,71,"#22FFFFFF",C("#0FFFFFFF"));
        for(int i=0;i<80;i++){
            double a=2*Math.PI*i/80;
            double x=Math.Cos(a),y=Math.Sin(a);
            double end=i%5==0?100:96;
            Add(host,new Line{X1=150+93*x,Y1=120+93*y,X2=150+end*x,Y2=120+end*y,
                Stroke=C(i%5==0?"#88FFFFFF":"#46FFFFFF"),StrokeThickness=1.3});
        }
        foreach(double a in new[]{.42,2.7,4.22,5.6}){
            double x=150+106*Math.Cos(a),y=120+106*Math.Sin(a);
            Circle(host,x,y,6,"Transparent",C("#15FFFFFF"));
            Circle(host,x,y,2.4,"Transparent",C(light));
        }
        visibleStatus=ok;Sculpt(host,ok);
    }
    static Viewbox Waves() {
        var art=new Canvas{Width=800,Height=240};
        for(int i=0;i<17;i++){
            int y=165+i*4;
            Line(art,$"M278,{y+60} C430,{y+24} 473,{y-126+i*3} 580,{y-49} S735,{y-25} 805,{38+i*5}",
                null,"#106DE9DE",1);
        }
        return new Viewbox{Child=art,Stretch=Stretch.Fill,IsHitTestVisible=false};
    }
}
