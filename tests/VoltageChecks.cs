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
