using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Animation;

partial class Guard {
    bool? visibleStatus;
    AxisAngleRotation3D tilt;
    void RotateShield(){
        if(tilt==null)return;
        tilt.BeginAnimation(AxisAngleRotation3D.AngleProperty,null);
        if(motionEnabled&&SystemParameters.ClientAreaAnimation){
            var turn=new DoubleAnimation(-17,16,TimeSpan.FromSeconds(4.4)){
                RepeatBehavior=RepeatBehavior.Forever,AutoReverse=true,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
            tilt.BeginAnimation(AxisAngleRotation3D.AngleProperty,turn);
        }
    }
    void Sculpt(Canvas host,bool? state){
        bool warn=state==false;
        var view=Add(host,new Viewport3D{Width=164,Height=164,IsHitTestVisible=false,
            Camera=new OrthographicCamera(new Point3D(0,0,350),new Vector3D(0,0,-1),new Vector3D(0,1,0),156)});
        Canvas.SetLeft(view,68);Canvas.SetTop(view,38);
        var scene=new Model3DGroup();
        scene.Children.Add(new AmbientLight(Color.FromRgb(112,122,138)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(255,255,255),new Vector3D(.4,-.9,-1)));
        var model=new Model3DGroup();scene.Children.Add(model);
        void Face(string color,params Point3D[] vertices){
            var mesh=new MeshGeometry3D{Positions=new Point3DCollection(vertices)};
            for(int j=2;j<vertices.Length;j++){mesh.TriangleIndices.Add(0);mesh.TriangleIndices.Add(j-1);mesh.TriangleIndices.Add(j);}
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            var material=new MaterialGroup();material.Children.Add(new DiffuseMaterial(brush));material.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(95,210,254,255)),42));
            model.Children.Add(new GeometryModel3D(mesh,material){BackMaterial=material});
        }
        Point[] outline={new(0,63),new(-27,51),new(-51,44),new(-51,6),new(-48,-12),new(-38,-31),new(-23,-48),new(0,-64),
            new(23,-48),new(38,-31),new(48,-12),new(51,6),new(51,44),new(27,51)};
        string[] colors=warn?new[]{"#FFC687","#E69350","#CE713C","#A54D2C","#813420"}:
            preset==3?new[]{"#F4A8FF","#CF63DA","#9B4AAE","#7B3A96","#592073"}:
            preset==2?new[]{"#92E8FF","#52BBFF","#278BC7","#196594","#133D67"}:
            new[]{"#86FADB","#43D7C2","#20B3A9","#108A88","#075864"};
        var center=new Point3D(0,4,18);
        for(int i=0;i<outline.Length;i++){
            int next=(i+1)%outline.Length;
            Point3D V(int n,double scale,double z)=>new(outline[n].X*scale,outline[n].Y*scale,z);
            Face(colors[4],V(i,1,0),V(i,1,-10),V(next,1,-10),V(next,1,0));
            Face(i<7?colors[0]:colors[1],V(i,1,0),V(next,1,0),V(next,.94,5),V(i,.94,5));
            Face(colors[3],V(i,.94,5),V(next,.94,5),V(next,.88,6),V(i,.88,6));
            Face(colors[0],V(i,.88,6),V(next,.88,6),V(next,.86,6.3),V(i,.86,6.3));
            int shade=i switch{0 or 1=>0,2 or 3 or 12 or 13=>1,4 or 5 or 10 or 11=>2,6 or 7=>4,_=>3};
            Face(colors[shade],V(i,.86,6.3),V(next,.86,6.3),center);
        }
        void Mark3D(double x,double y,double x2,double y2,double r){
            double angle=Math.Atan2(y2-y,x2-x),a=Math.Sin(angle)*r,b=Math.Cos(angle)*r;
            Face("#F3FFFF",new Point3D(x+a,y-b,21),new Point3D(x2+a,y2-b,21),new Point3D(x2-a,y2+b,21),new Point3D(x-a,y+b,21));
            foreach(var p in new[]{new Point(x,y),new Point(x2,y2)}){
                var circle=new Point3D[18];
                for(int j=0;j<18;j++){double t=j*Math.PI/9;circle[j]=new Point3D(p.X+Math.Cos(t)*r,p.Y+Math.Sin(t)*r,21);}
                Face("#F3FFFF",circle);
            }
        }
        if(state==true){Mark3D(-22,2,-7,-13,4.4);Mark3D(-7,-13,23,17,4.4);}
        else if(warn){Mark3D(0,22,0,-3,4);Mark3D(0,-18,0,-18,4);}
        else foreach(int x in new[]{-14,0,14})Mark3D(x,0,x,0,3.8);
        tilt=new AxisAngleRotation3D(new Vector3D(.09,1,.05),-12);
        model.Transform=new RotateTransform3D(tilt);view.Children.Add(new ModelVisual3D{Content=scene});
        RotateShield();
    }
}
