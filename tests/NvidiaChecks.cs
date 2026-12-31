using System.Runtime.InteropServices;
using Pulse;
using static Pulse.NvidiaThermal;

internal static class NvidiaChecks
{
    internal static void Run(Action<bool,string> expect)
    {
        expect(NvidiaTuning.Match("NVIDIA GeForce RTX 5060 Ti","GeForce RTX 5060 Ti",false) &&
            !NvidiaTuning.Match("GeForce RTX 5060","NVIDIA GeForce RTX 5060 Ti",false),"Exact GPU selection");
        bool ambiguous=false;
        try { NvidiaTuning.Match("GPU","NVIDIA GPU",true); } catch (InvalidOperationException) { ambiguous=true; }
        expect(ambiguous,"Reject multiple matches");
        expect(Marshal.SizeOf<Field>()==40 && Marshal.OffsetOf<Field>("Bits").ToInt32()==32,"NVML Windows field ABI");
        Reading Sensor(string name,double value) => new("id","gpu","GPU",name,"Voltage",value);
        expect(NvidiaTuning.CoreVoltage([Sensor("12VHPWR Pin 1",12),Sensor("GPU Core Voltage",0.891)])==0.891,"LHM core voltage");
        expect(NvidiaTuning.CoreVoltage([Sensor("GPU Core",0),Sensor("GPU Voltage",double.NaN),Sensor("12VHPWR Pin 1",1)])==null,"Unavailable voltage");
        foreach (var n in Enumerable.Range(1,30).Append(999))
            expect(NvidiaTuning.Reason(n)!=NvidiaTuning.Reason(12345),"Known NVML status "+n);
        expect(new NvidiaTuning.NvError(12345,"probe").Message.Contains("12345"),"Preserve unknown NVML status");

        // Only managed delegates. Never load a driver or call an actual setter.
        Dictionary<Threshold,int> failures=[];
        uint max=90;
        int writes=0, status=0, fieldError=0;
        var seen=new List<Threshold>();
        int Get(nint _,Threshold type,out uint value)
        {
            seen.Add(type);
            value=type switch {Threshold.Min=>60,Threshold.Current=>80,Threshold.Max=>max,_=>95};
            return failures.GetValueOrDefault(type);
        }
        int Set(nint _,Threshold type,ref int requested)
        {
            expect(type==Threshold.Current,"Only an acoustic target can be requested");
            writes++;
            return status; // Never update the reading, even on a simulated success.
        }
        int Fields(nint _,int count,ref Field f)
        {
            expect(count==1 && f.Id==196,"Query only GPU_MAX_TLIMIT");
            f.Status=fieldError; f.Type=5; f.Bits=0xfffffffd;
            return 0;
        }
        static void Check(int code,string op)
        {
            if (code!=0) throw new NvidiaTuning.NvError(code,op);
        }
        NvidiaThermal Probe(SetTemp? setter) => new(1,Get,setter,Fields,Check,_=>{});
        static string Rejection(NvidiaThermal nv)
        {
            try { nv.Discover(); }
            catch (InvalidOperationException ex) { return ex.Message; }
            throw new Exception("Unexpected temperature control");
        }
        failures[Threshold.Min]=3;
        var probe=Probe(Set);
        expect(Rejection(probe).Contains("Min") && seen.Contains(Threshold.Max),"Probe each threshold independently");
        expect(probe.Sample("580") is {target:80,gpuMax:null,gpuMaxMargin:-3,driver:"580"},"Signed relative margin and read-only target");
        failures[Threshold.Current]=4;
        fieldError=3;
        expect(Rejection(probe).Contains("(4)") && probe.Sample(null) is {target:null,gpuMax:95,gpuMaxMargin:null},"No access and per-field NVIDIA error");
        fieldError=4;
        expect(probe.Sample(null) is {gpuMax:null,gpuMaxMargin:null},"No fallback on permission error");
        failures.Clear();
        expect(Rejection(Probe(null)).Contains("nvmlDeviceSetTemperatureThreshold"),"Getter only");
        var absent=new NvidiaThermal(1,null,null,null,Check,_=>{});
        expect(absent.Sample(null) is {target:null,gpuMax:null,gpuMaxMargin:null},"No invented readings");
        max=70;
        expect(Rejection(probe).Contains("диапазон"),"Reject inconsistent range");
        max=90;
        var knob=probe.Discover();
        expect(knob.Min==60 && knob.Max==90 && knob.Read()==80 && writes==0,"Discovery is read-only");
        foreach (int result in new[]{3,4,0})
        {
            status=result;
            var hw=new HardwareTuning([Probe(Set).Discover()],new(),_=>true);
            int before=writes;
            var state=hw.Apply("""{"gpuTempLimit":75}""");
            expect(!state.success && state.controls.Length==0 && state.reasons.ContainsKey("gpuTempLimit"),
                "Denied or ignored request removed");
            expect(!hw.Apply("""{"gpuTempLimit":75}""").success && writes==before+1,"No repeat after rejection");
        }
    }
}
