using Pulse;
using System.Globalization;

internal static class VoltageChecks
{
    internal static void Run()
    {
        static void Assert(bool ok,string name)
        {
            if (!ok) throw new Exception(name);
        }
        bool safe = false;
        int reads=0, writes=0, uv=1200000;
        string mode="Manual Mode.";
        bool ignore=false;
        string Amd(string[] args)
        {
            reads++;
            if (args is ["GetCurrentOCMode"]) return mode;
            if (args is ["GetCurrentVoltage","0"]) return " "+(uv/1000000m).ToString("F6",CultureInfo.InvariantCulture)+" V";
            if (args is ["SetCurrentVoltage","0",var v])
            {
                writes++;
                if (!ignore) uv=(int)(decimal.Parse(v,CultureInfo.InvariantCulture)*1000000);
                return "Success";
            }
            throw new Exception("Unexpected AMD command");
        }
        HardwareTuning Session(Func<HardwareKnob> probe)=>new([],new(),id=>id=="cpuVoltage" && safe){VoltageProbe=probe};
        var amd=Session(()=>VoltageControls.Amd(Amd,()=>safe));
        Assert(!amd.ConnectVoltage().success && reads==0,"No probe without direct CPU temperature");
        safe=true;
        mode="PBO Mode.";
        Assert(!amd.ConnectVoltage().success && writes==0,"Never switch modes");
        mode="Manual Mode.";
        var ready=amd.ConnectVoltage();
        Assert(ready.success && ready.controls.Single().step==6250 && writes==0,"Read AMD setpoint");
        const string lower = """{"cpuVoltage":1193750}""";
        Assert(!amd.Apply("""{"cpuVoltage":1206250}""").success && !amd.Apply("""{"cpuVoltage":1168750}""").success &&
            !amd.Apply("""{"cpuVoltage":1199000}""").success && writes==0,"No overvolt, ratcheting or rounding");
        ignore=true;
        Assert(!amd.Apply(lower).success && !amd.Active,"Ignore no-op success reply");
        ignore=false;
        Assert(amd.Apply(lower).success && uv==1193750 && amd.Verify().success &&
            amd.NeedsGroup("cpu") && amd.NeedsProtection,"Check AMD P0 after write");
        safe=false;
        Assert(amd.Protect()!=null && uv==1200000 && !amd.Active,"Recover P0 on thermal fault");
        safe=true;
        Assert(amd.Apply(lower).success,"Reapply");
        uv=1187500;
        Assert(!amd.Reset().success && uv==1187500,"Leave external settings alone");

        int curve=-3,curveWrites=0;
        bool perCore=true;
        string Curve(string[] args)
        {
            if(args is ["GetCurrentOCMode"]) return " PBO Mode.";
            if(args is ["GetCurveOptimizerStatus"])
                return perCore?"Per Core Mode, Values for each core :":$" All Core Mode, PSM Offset Value : {curve}";
            if(args is ["SetCurveOptimizerForAllCores",var value])
            {
                curve=int.Parse(value,CultureInfo.InvariantCulture);
                curveWrites++;
                return "Success";
            }
            throw new Exception("Unexpected PBO command");
        }
        var pbo=Session(()=>VoltageControls.Amd(Curve,()=>safe));
        Assert(!pbo.ConnectVoltage().success && curveWrites==0,"Reject per-core state");
        perCore=false;
        var pboReady=pbo.ConnectVoltage();
        Assert(pboReady.success && pboReady.controls.Single() is {unit:"PSM",min:-8,max:-3},"PBO bounds");
        Assert(!pbo.Apply("""{"cpuVoltage":-9}""").success && !pbo.Apply("""{"cpuVoltage":-2}""").success && curveWrites==0,"Curve guard");
        Assert(pbo.Apply("""{"cpuVoltage":-4}""").success && curve==-4 && pbo.Verify().success,"Curve change");
        Assert(pbo.Reset().success && curve==-3 && curveWrites==2,"Restore PBO");
        foreach(int increment in new[]{1,2,10})
        {
            decimal current=0;
            decimal[] offsets=[0,-increment,-2*increment];
            var xtu=Session(()=>VoltageControls.Intel(()=>(current,offsets,"Core Voltage Offset"),v=>current=v,()=>safe));
            Assert(xtu.ConnectVoltage().controls.Single().step==increment,"Discrete Intel range");
            Assert(xtu.Apply("{\"cpuVoltage\":-"+increment+"}").success && current==-increment && xtu.Reset().success && current==0,"Discrete Intel set and reset");
        }
        Console.WriteLine("Simulated all-core PBO and Intel offset steps passed");
        foreach (var factor in new[]{1m,1000m})
        {
            decimal offset=0;
            var options=Enumerable.Range(-100,201).Select(x=>x/factor).ToArray();
            var intel=Session(()=>VoltageControls.Intel(()=> (offset,options,"Core Voltage Offset"),v=>offset=v,()=>safe));
            Assert(intel.ConnectVoltage().controls.Single().min==-25,"Offset range");
            Assert(!intel.Apply("""{"cpuVoltage":5}""").success && offset==0,"No positive Intel offset");
            Assert(intel.Apply("""{"cpuVoltage":-5}""").success && offset==-5m/factor && intel.Verify().success,"Intel offset units");
            Assert(intel.Reset().success && offset==0,"Restore Intel offset");
        }
        foreach(var name in new[]{"Cache Voltage Offset","Core Voltage","GPU Voltage Offset",""})
        {
            var bad=Session(()=>VoltageControls.Intel(()=>(0m,new[]{-25m,-5m,0m},name),
                _=>throw new Exception("Unexpected write"),()=>safe));
            Assert(!bad.ConnectVoltage().success && bad.State().controls.Length==0,"Reject wrong voltage rail");
        }
        Console.WriteLine("AMD P0 and Intel XTU simulated setpoint checks passed");
    }
}
