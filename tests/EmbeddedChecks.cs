using Pulse;
using static Pulse.EmbeddedVoltage;

internal static class EmbeddedChecks
{
    internal static void Run()
    {
        static void Check(bool success,string error)
        {
            if(!success) throw new Exception(error);
        }
        static void Reject(Action action)
        {
            try { action(); } catch(InvalidOperationException) { return; }
            throw new Exception("Unsafe hardware configuration was accepted");
        }
        Check(Vermeer("AMD Ryzen 5 5600 6-Core Processor",25,33)==6,"5600 Vermeer");
        Check(Vermeer("AMD Ryzen 5 5600G",25,33)==0 && Vermeer("AMD Ryzen 7 5800X3D",25,33)==0 &&
            Vermeer("AMD Ryzen 5 5600",25,80)==0,"AMD family gate");
        Check(IntelDesktop("Intel(R) Core(TM) i7-10700K",6,165) &&
            !IntelDesktop("Intel Core i7-10700F",6,165) && !IntelDesktop("Intel Core i7-10700K",6,158),"Intel family gate");
        Check(Bind(true,()=>-28,(_,_)=>{},()=>true).Min==-30,"Clamp against PSM floor");
        Reject(()=>Bind(true,()=>-30,(_,_)=>{},()=>true));
        var slots=Slots(6,0x80400000,63,0x24);
        Check(slots.SequenceEqual(new uint[]{0,1,3,4,6,7}.Select(i=>i<<20)),"Physical core slots");
        Reject(()=>Slots(6,0x80400000,63,0));
        Reject(()=>Slots(8,0,63,0));
        Reject(()=>Uniform(slots,i=>i));
        Reject(()=>Uniform(slots,i=>i==0?0u:0xffffu));
        Check(Uniform(slots,i=>0xfffd)==-3 && Uniform(slots,i=>0xfffffffd)==-3,"Signed margin");
        foreach(bool amd in new[]{true,false})
        {
            int value=0,writes=0;
            bool safe=true,ignore=true;
            var t=new HardwareTuning([],new(),_=>safe)
            {
                VoltageProbe=()=>Bind(amd,()=>value,(before,next)=>{
                    if(value!=before) throw new InvalidOperationException();
                    writes++;
                    if(!ignore) value=next;
                },()=>safe)
            };
            const string request="""{"cpuVoltage":-2}""";
            Check(t.ConnectVoltage().success && writes==0,"Probe did not adjust the CPU");
            Check(!t.Apply("""{"cpuVoltage":1}""").success && !t.Apply("""{"cpuVoltage":-21}""").success && writes==0,"Range");
            Check(!t.Apply(request).success && value==0,"Silent refusal");
            ignore=false;
            Check(t.Apply(request).success && t.Verify().success && value==-2,"Change");
            safe=false;
            Check(t.Protect()!=null && value==0 && !t.Active,"Automatic reset");
            safe=true;
            Check(t.Apply(request).success,"Reapply");
            value=-3;
            Check(!t.Reset().success && value==-3,"Do not reset external changes");
        }
#if WINDOWS
        var a=typeof(PawnVoltage).Assembly;
        foreach(var name in new[]{"AMDFamily17","RyzenSMU","IntelMSR"})
            Check(a.GetManifestResourceInfo("Pulse.modules."+name+".bin")!=null,"Missing module "+name);
        var binding=typeof(LibreHardwareMonitor.PawnIo.PawnIo).GetMethod("LoadModuleFromResource",
            System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
        Check(binding!=null,"Missing PawnIO interface");
#endif
        Console.WriteLine("Embedded profiles, module binding, simulated readback and rollback OK");
    }
}
