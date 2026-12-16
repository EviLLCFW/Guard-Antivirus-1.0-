using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

partial class Guard
{
    // Windows IP Helper: read only local ESTABLISHED rows. No remote probes or DNS.
    static class MonTables
    {
        const int Ip4=2,Ip6=23,TcpOwnerPidConnections=4,EstatsData=1,MoreRoom=122;
        [DllImport("iphlpapi.dll",ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int GetExtendedTcpTable([Out] byte[] rows,ref int length,bool ordered,int family,int type,int reserved);
        [DllImport("iphlpapi.dll",ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int GetPerTcpConnectionEStats([In] byte[] row,int type,out byte enabled,int rwVersion,int rwSize,
            IntPtr ros,int rosVersion,int rosSize,[Out] byte[] rod,int rodVersion,int rodSize);
        [DllImport("iphlpapi.dll",ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int GetPerTcp6ConnectionEStats([In] byte[] row,int type,out byte enabled,int rwVersion,int rwSize,
            IntPtr ros,int rosVersion,int rosSize,[Out] byte[] rod,int rodVersion,int rodSize);

        public static (int Pid,IPEndPoint Local,IPEndPoint Remote) Decode(byte[] row,bool v6)
        {
            IPEndPoint Endpoint(int offset){
                IPAddress address=v6
                    ?new IPAddress(row.AsSpan(offset,16),BinaryPrimitives.ReadUInt32BigEndian(row.AsSpan(offset+16)))
                    :new IPAddress(row.AsSpan(offset,4));
                int port=BinaryPrimitives.ReadUInt16BigEndian(row.AsSpan(offset+(v6?20:4)));
                return new IPEndPoint(address,port);
            }
            return(BitConverter.ToInt32(row,v6?52:20),Endpoint(v6?0:4),Endpoint(v6?24:12));
        }
        // TCP_ESTATS_DATA_ROD_v0 has an 8-byte layout on Win64. A successful
        // read is insufficient without EnableCollection; never enable it here.
        static MonData? Traffic(byte[] row,bool v6)
        {
            byte[] data=new byte[96];byte enabled;
            byte[] key=new byte[v6?52:20];
            if(v6){
                // IPv6 owner-PID rows have State after both endpoints; MIB_TCP6ROW has it first.
                Buffer.BlockCopy(row,48,key,0,4);Buffer.BlockCopy(row,0,key,4,48);
            } else Buffer.BlockCopy(row,0,key,0,20);
            int code=v6?GetPerTcp6ConnectionEStats(key,EstatsData,out enabled,0,1,IntPtr.Zero,0,0,data,0,data.Length)
                       :GetPerTcpConnectionEStats(key,EstatsData,out enabled,0,1,IntPtr.Zero,0,0,data,0,data.Length);
            if(code!=0||enabled==0)return null;
            return new MonData(BitConverter.ToUInt64(data,16),BitConverter.ToUInt64(data,0));
        }

        public static void Read(List<MonSocket> target,bool v6,bool traffic)
        {
            int length=16384;
            for(int attempt=0;attempt<5;attempt++){
                if(length<=0||length>128*1024*1024)throw new IOException();
                var table=new byte[length];
                int code=GetExtendedTcpTable(table,ref length,false,v6?Ip6:Ip4,TcpOwnerPidConnections,0);
                if(code==MoreRoom){length+=4096;continue;}
                if(code!=0||table.Length<4)throw new IOException();
                int count=BitConverter.ToInt32(table,0),stride=v6?56:24;
                if(count<0||count>(table.Length-4)/stride)throw new IOException();
                var raw=new byte[stride];
                for(int i=0;i<count;i++){
                    int start=4+i*stride;
                    if(BitConverter.ToInt32(table,start+(v6?48:0))!=5)continue;
                    Buffer.BlockCopy(table,start,raw,0,stride);
                    var item=Decode(raw,v6);
                    MonData? totals=null;
                    if(traffic)try{totals=Traffic(raw,v6);}catch(EntryPointNotFoundException){traffic=false;}
                    target.Add(new MonSocket(item.Pid,item.Local.ToString(),item.Remote.ToString(),totals));
                }
                return;
            }
            throw new IOException();
        }
    }

    readonly record struct MonData(double Down,double Up);
    sealed record MonSocket(int Pid,string Local,string Remote,MonData? Counter);
    sealed record MonSocketView(string App,MonSocket Row);
    sealed record MonApp(string Name,int Count,int Available,MonData Total);
    sealed record MonNetwork(List<MonSocketView> Connections,Dictionary<string,MonData> Adapters,long Time,int Errors);

    static MonNetwork MonitorReadNetwork(bool detailed)
    {
        var sockets=new List<MonSocket>();int errors=0;
        foreach(bool v6 in new[]{false,true}){
            try{MonTables.Read(sockets,v6,detailed);}catch{errors++;}
        }
        var apps=new Dictionary<int,string>();
        foreach(int id in sockets.Select(x=>x.Pid).Distinct()){
            try{using var process=Process.GetProcessById(id);apps[id]=process.ProcessName;}
            catch{apps[id]="PID "+id;}
        }
        var items=sockets.Select(s=>new MonSocketView(apps[s.Pid],s)).ToList();
        var adapters=new Dictionary<string,MonData>();
        if(detailed)try{
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                if(nic.OperationalStatus!=OperationalStatus.Up||nic.NetworkInterfaceType==NetworkInterfaceType.Loopback)continue;
                try{
                    var st=nic.GetIPStatistics();
                    adapters[nic.Id]=new MonData(st.BytesReceived,st.BytesSent);
                }catch(NetworkInformationException){}
            }
        }catch(NetworkInformationException){}
        return new MonNetwork(items,adapters,Stopwatch.GetTimestamp(),errors);
    }

    static MonData? MonitorRate(Dictionary<string,MonData> old,Dictionary<string,MonData> current,double seconds)
    {
        if(seconds<=0||old==null)return null;
        double down=0,up=0;bool found=false;
        foreach(var (id,now) in current){
            if(!old.TryGetValue(id,out var before)||now.Down<before.Down||now.Up<before.Up)continue;
            down+=now.Down-before.Down;up+=now.Up-before.Up;found=true;
        }
        return found?new MonData(down/seconds,up/seconds):null;
    }

    static MonApp[] MonitorGroup(List<MonSocketView> sockets)
        =>sockets.GroupBy(x=>x.App,StringComparer.OrdinalIgnoreCase).Select(group=>{
            var counters=group.Where(x=>x.Row.Counter.HasValue).Select(x=>x.Row.Counter.Value).ToList();
            return new MonApp(group.Key,group.Count(),counters.Count,new MonData(counters.Sum(d=>d.Down),counters.Sum(d=>d.Up)));
        }).ToArray();

    static string MonitorBytes(double value)
    {
        var unit=value switch{>=1099511627776d=>("TiB",1099511627776d),>=1073741824d=>("GiB",1073741824d),
            >=1048576d=>("MiB",1048576d),>=1024d=>("KiB",1024d),_=>("B",1d)};
        return (value/unit.Item2).ToString(unit.Item2==1?"N0":"N1")+" "+unit.Item1;
    }

    internal static void VerifyMonitor(string tempDirectory)
    {
        static void Check(bool ok,string part){if(!ok)throw new InvalidOperationException("Monitortest: "+part);}
        Check(MonitorCpu(2,3,2,4)==12.5&&MonitorCpu(4,1,2,4)==null&&MonitorCpu(null,3,2,4)==null,"CPU");
        var rate=MonitorRate(new(){{"eth",new(1000,1200)},{"reset",new(100,100)}},
            new(){{"eth",new(1100,1800)},{"reset",new(10,10)},{"new",new(200,100)}},2);
        Check(rate==new MonData(50,300),"Adapter");
        Check(MonitorExecutable("\"C:\\Test App\\abc.exe\" -a")=="C:\\Test App\\abc.exe","Startpfad");
        var ipv4=new byte[24];
        ipv4[0]=5;ipv4[4]=127;ipv4[7]=1;ipv4[12]=192;ipv4[14]=2;ipv4[15]=3;
        ipv4[16]=1;ipv4[17]=187;ipv4[20]=37;
        var endpoint=MonTables.Decode(ipv4,false);
        Check(endpoint.Pid==37&&endpoint.Remote.ToString()=="192.0.2.3:443"&&endpoint.Local.Address.Equals(IPAddress.Loopback),"IPv4");
        var ipv6=new byte[56];
        ipv6[15]=1;ipv6[20]=4;ipv6[39]=1;ipv6[45]=80;ipv6[48]=5;ipv6[52]=52;
        var endpoint6=MonTables.Decode(ipv6,true);
        Check(endpoint6.Pid==52&&endpoint6.Remote.Port==80&&endpoint6.Local.Port==1024&&
            endpoint6.Remote.Address.Equals(IPAddress.IPv6Loopback),"IPv6");
        var stats=MonitorGroup([new("A",new(1,"a","b",new MonData(10,2))),
            new("A",new(2,"c","d",null)),new("A",new(3,"c","a",new MonData(1,5)))]);
        Check(stats.Length==1&&stats[0].Total==new MonData(11,7)&&stats[0].Count==3&&stats[0].Available==2,"Nutzung");
    }
}
