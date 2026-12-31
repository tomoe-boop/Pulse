using System.Diagnostics;
using System.Text.Json;
using System.Runtime.InteropServices;
using Pulse;

internal static class StressChecks
{
    static void Check(bool ok,string detail)
    {
        if(!ok) throw new Exception("Stress: "+detail);
    }

    internal static void Run()
    {
        int threads=Math.Min(Environment.ProcessorCount,2);
        var ram=new LoadOptions("ram",threads,30,1,80,true);
        Check(ram.Bytes(10000)==8000L*1024*1024 && ram.Bytes(100)==0,"memory headroom");
        Check(!(ram with { Amount=101 }).Valid && !(ram with { Threads=0 }).Valid,"limits");
        Check(new HeatSample(85,null,Environment.TickCount64).Unsafe(false,false)=="cpuHot","CPU guard");
        Check(new HeatSample(50,65,Environment.TickCount64).Unsafe(true,false)=="ramHot","RAM guard");
        Check(new HeatSample(50,null,Environment.TickCount64).Unsafe(true,true)=="ramLost","lost DIMM");
        Check(new HeatSample(50,30,Environment.TickCount64-5000).Unsafe(true,true)=="cpuStale","stale sample");
        Check(new HeatSample(null,30,Environment.TickCount64).Unsafe(true,true)=="cpuMissing","missing CPU sensor");

        var guard=new HeatGuard(true);
        HeatSample Reading(double? temp)=>new(45,temp,Environment.TickCount64);
        Check(guard.Check(Reading(null))==null && guard.Check(Reading(null))==null,"optional RAM sensor");
        Check(guard.Check(Reading(34))==null && guard.Check(Reading(null))=="ramLost","late DIMM lost");
        Check(new HeatGuard(true).Check(Reading(65))=="ramHot","hot DIMM at startup");
        var fixedRam=ram with{Amount=3276,Percent=false};
        Check(fixedRam.Bytes(10240)==3276L*1048576 && fixedRam.Bytes(3500)==0,"confirmed memory size");

        foreach(string mode in new[]{"fft","mixed","ram"})
        {
            var samples=new List<JsonElement>();
            var opt=ram with{Mode=mode,Seconds=mode=="ram"?30:1,Amount=2,Percent=false};
            var job=new NativeStress(opt,opt.Bytes(4096),()=>null,s=>samples.Add(JsonSerializer.SerializeToElement(s)));
            job.Execute();
            var end=samples.Last();
            Check(end.GetProperty("status").GetString()=="done" && job.Errors==0,mode+" results");
            Check(end.GetProperty("speed").GetDouble()>0,mode+" work");
            if(mode!="ram") Check(samples.Count>=3,"500 ms reporting");
            Console.WriteLine(mode+" "+end);
        }
        var cancel=new NativeStress(ram with{Cycles=10},16*1024*1024,()=>null,_=>{});
        var thread=new Thread(cancel.Execute);
        thread.Start();
        Thread.Sleep(35);
        cancel.Stop("stopped");
        Check(thread.Join(3000),"cancel and free");
        Corrupt(ram);
    }
    static unsafe void Corrupt(LoadOptions ram)
    {
        var job=new NativeStress(ram,4096,()=>null,_=>{});
        nint buffer=(nint)NativeMemory.Alloc(4096);
        try
        {
            RamStress.Run(job,0,buffer,4096,1,1,step=>
            {
                if(step is 0 or 64 or 128 or 130 or 131) ((ulong*)buffer)[511]^=1;
            });
            Check(job.Report().Contains("Bit 0 (LSB=0) = 5"),"bit counter in RAM report");
            Check(job.Errors==5 && job.Log.All(s=>s.Contains("offset=0xFF8")),"detect corrupt RAM across patterns");
        }
        finally { NativeMemory.Free((void*)buffer); }
    }
}
