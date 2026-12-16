using System;
using System.IO;
using System.Threading;

partial class Guard
{
    internal static void VerifyPerformance(string root){
        static void Assert(bool ok,string part){if(!ok)throw new InvalidOperationException("Performance / "+part);}
        var points=new PerfSeries();
        points.Add(1,1);points.Add(10,4);points.Add(30,double.NaN);
        Assert(points.Values(10).Length==2&&points.Values(GraphWindow+2).Length==1,"history");
        for(int i=1;i<=360;i++)points.Add(GraphWindow+100+i,i);
        Assert(points.Values(GraphWindow+500).Length==240,"sample limit");
        points.Reset();Assert(points.Values(GraphWindow+501).Length==0,"reset");
        Assert(ProcessorBusy(new(100,300,200),new(125,360,240))==75&&
               ProcessorBusy(new(6,7,8),new(6,7,8))==null&&
               ProcessorBusy(new(6,7,8),new(5,9,10))==null,"processor");
        var profile=new GameProfile(@"C:\Games\Demo.exe",true,false,true);
        Assert(MatchGame([profile],@"c:\games\demo.EXE")==profile&&
               MatchGame([profile],@"C:\Other\Demo.exe")==null&&
               !ProfileFile(@"C:\Games\Demo.txt")&&!ProfileFile(@"\\test\share\game.exe"),"profile selection");
        Assert(!GameRecognized(profile,false,false,true,true)&&
            GameRecognized(profile with{Windowed=true},false,false,false,false)&&
            !GameRecognized(profile with{Enabled=false},true,true,true,true)&&
            GameRecognized(null,false,true,true,false),"profile options");
        Assert(StopCode("00000116")==0x116&&StopCode("A")==0xA&&StopCode("ZZ")==0&&
               StopCode("FFFFFFFF0")==0&&StopExplanation(0x9F)!=StopExplanation(0),"bug check");
        var day=new DateTime(2026,1,1);
        var old=new HardwareDriver("Test","Example","1",true,"20230101");
        Assert(ReviewDriver(old,day)&&!ReviewDriver(old with{Date="20230102"},day)&&
               !ReviewDriver(old with{Date=null},day),"driver age");
        Assert(PerfRate(2*PerfMiB,TimeSpan.FromSeconds(1))==2&&PerfRate(42,TimeSpan.Zero)==0,"transfer rate");
        using var sandbox=new MemoryStream();
        byte[] chunk=[1,2,3,4,5,6];
        TestTransfer(sandbox,chunk,3,CancellationToken.None).GetAwaiter().GetResult();
        Assert(sandbox.Length==18&&sandbox.Position==18&&sandbox.ToArray()[11]==6,"memory transfer");
        try{
            TestTransfer(sandbox,chunk,1,new CancellationToken(true)).GetAwaiter().GetResult();
            throw new InvalidOperationException("Performance / cancellation");
        }catch(OperationCanceledException){}
        try{
            TestTransfer(sandbox,chunk,int.MaxValue,CancellationToken.None).GetAwaiter().GetResult();
            throw new InvalidOperationException("Performance / maximum transfer");
        }catch(ArgumentOutOfRangeException){}
    }
}
