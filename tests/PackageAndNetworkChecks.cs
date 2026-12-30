using Pulse;
using System.Runtime.InteropServices;
using static Pulse.NetworkMeter;

internal static class PackageAndNetworkChecks
{
    internal static void Run()
    {
        static void Check(bool valid,string name)
        {
            if(!valid) throw new Exception(name);
        }
        foreach(var (cpu,version) in new[]{("AMD Ryzen 5 5600","3.1."),("AMD Ryzen 5 3600","2.14."),
            ("AMD Ryzen 7 2700X","2.13."),("Intel Core i7-14700K","7.14."),("Intel Core Ultra 9 285K","10.0.")})
        {
            var p=CpuPackage.For(cpu);
            Check(p.Name.Contains(version)&&p.Digest.Length==64 && Convert.FromHexString(p.Digest).Length==32 &&
                p.Size>40000000 && new Uri(p.Url).Scheme=="https",cpu);
        }
        Check(CpuPackage.For("AMD Ryzen 5 5600H")==null && CpuPackage.For("Intel Core i5-12400")==null,"Do not offer unsupported utilities");

        var row=typeof(NetworkMeter).GetNestedType("Row",System.Reflection.BindingFlags.NonPublic)!;
        Check(Marshal.SizeOf(row)==1352 && Marshal.OffsetOf(row,"Flags")==1152 &&
            Marshal.OffsetOf(row,"Received")==1208 && Marshal.OffsetOf(row,"Sent")==1280,"Windows SDK row layout");
        var meter=new NetworkMeter();
        var a=new Sample("1","Wi-Fi",true,true,0,0,0);
        var vpn=new Sample("2","VPN",false,true,0,0,0);
        Check(meter.Measure([a,vpn],1000).Down==null,"No synthetic start");
        var r=meter.Measure([a with{Received=1500000,Sent=375000,Stamp=1500},vpn with{Received=1500000,Stamp=1500}],1000);
        Check(r.Down==8 && r.Up==2 && r.Adapter=="Wi-Fi","Real elapsed time, no double counting");
        Check(meter.Measure([a with{Stamp=2500}],1000).Down==null,"Counter reset");
        Check(meter.Measure([a with{Stamp=20000}],1000).Down==null,"Suspend");
        Check(meter.Measure([vpn],1000).Down==null,"Switch adapter");
        Check(meter.Measure([vpn with{Stamp=1000,Received=125000}],1000).Down==1,"Virtual fallback");
        meter.Reset();
        Check(meter.Measure([vpn],1000).Down==null,"Resume");
#if WINDOWS
        var live=meter.Read();
        Thread.Sleep(150);
        var second=meter.Read();
        Check(live.Adapter.Length==0 || live.Adapter!=second.Adapter || second.Down>=0 && second.Up>=0,"Windows counters");
        Console.WriteLine("Windows network adapter: "+second.Adapter);
#endif
        Console.WriteLine("CPU package selection and network counter checks passed");
    }
}
