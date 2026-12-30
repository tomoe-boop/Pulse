using System.Runtime.InteropServices;
using System.Reflection;
using System.Runtime.Intrinsics.X86;
using LibreHardwareMonitor.PawnIo;
using static Pulse.EmbeddedVoltage;

namespace Pulse;

internal sealed class PawnVoltage : IDisposable
{
    readonly List<PawnIo> modules=[];
    const string Failed="PawnIO не подтвердил операцию. Проверьте драйвер, права и поддержку BIOS.";
    static readonly MethodInfo? Loader=typeof(PawnIo).GetMethod("LoadModuleFromResource",BindingFlags.Static|BindingFlags.NonPublic);

    PawnIo Open(string name)
    {
        var module=Loader?.Invoke(null,[typeof(PawnVoltage).Assembly,"Pulse.modules."+name+".bin"]) as PawnIo;
        if(module?.IsLoaded!=true) throw new InvalidOperationException(Failed);
        modules.Add(module);
        return module;
    }

    // Execute() returns zero-filled results on failure. Only ExecuteHr can
    // distinguish an actual zero offset from a rejected hardware request.
    static long Call(PawnIo module,string operation,long[] args,int count)
    {
        var result=new long[count];
        if(!module.IsLoaded) throw new InvalidOperationException(Failed);
        int status=module.ExecuteHr(operation,args,(uint)args.Length,result,(uint)count,out uint n);
        if(status!=0 || n!=count)
            throw new InvalidOperationException($"PawnIO · {operation} · HRESULT 0x{status:X8} · {n}/{count}");
        return count==0?0:result[0];
    }

    static T Locked<T>(string name,Func<T> operation)
    {
        using var gate=new Mutex(false,name);
        bool held=false;
        try
        {
            try { held=gate.WaitOne(400); }
            catch(AbandonedMutexException) { held=true;throw new InvalidOperationException(Failed); }
            if(!held) throw new InvalidOperationException(Failed);
            return operation();
        }
        finally { if(held) gate.ReleaseMutex(); }
    }

    internal HardwareKnob Connect(string cpu,Func<bool> safe)
    {
        Dispose();
        if(!X86Base.IsSupported) return VendorVoltage.Connect(cpu,safe);
        var (signature,_,_,_)=X86Base.CpuId(1,0);
        int family=(signature>>8)&15,model=(signature>>4)&15;
        if(family is 6 or 15) model|=(signature>>12)&0xf0;
        if(family==15) family+=(signature>>20)&255;
        int cores=Vermeer(cpu,family,model);
        bool intel=IntelDesktop(cpu,family,model);
        if(cores==0 && !intel) return VendorVoltage.Connect(cpu,safe);
        // Keep XTU's own access policy on machines where its service is installed.
        if(intel && IntelVoltage.HasService()) return IntelVoltage.Connect(safe);
        try { return cores!=0?Amd(cores,safe):Intel(safe); }
        catch { Dispose();throw; }
    }

    HardwareKnob Amd(int cores,Func<bool> safe)
    {
        const string gate=@"Global\Access_PCI";
        var smu=Open("RyzenSMU");
        var chip=Open("AMDFamily17");
        uint Smn(uint address)=>(uint)Call(chip,"ioctl_read_smn",[address],1);
        // Vermeer RSMU only. Do not mix in MP1 opcodes or switch OC mode.
        uint Query(byte id,uint arg=0)=>(uint)Call(smu,"ioctl_send_smu_command",[id,arg,0,0,0,0,0],6);
        void Check()
        {
            if(Call(smu,"ioctl_get_code_name",[],1)!=11)
                throw new InvalidOperationException("PawnIO не подтвердил Vermeer.");
            uint table=Query(8);
            if(table is not (0x380804 or 0x380805))
                throw new InvalidOperationException($"Vermeer · Неизвестная версия таблицы SMU 0x{table:X}");
            uint caps=Query(0x6f);
            if((caps&5)!=5)
                throw new InvalidOperationException($"AMD · BIOS не подтвердил доступ к PBO / Curve Optimizer (0x{caps:X})");
        }
        var slots=Locked(gate,()=>{
            Check();
            return Slots(cores,Smn(0x5d218),Smn(0x5d21c),Smn(0x30081d98));
        });
        int Read()=>Uniform(slots,mask=>Query(0x7c,mask));
        void Change(int previous,int target)=>Locked(gate,()=>{
            Check();
            if(Read()!=previous) throw new InvalidOperationException(Changed);
            if(target is < -30 or >0 || (target<previous&&!safe())) throw new InvalidOperationException(Incompatible);
            return Query(0x0b,unchecked((ushort)target));
        });
        return Bind(true,()=>Locked(gate,Read),Change,safe);
    }

    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessorNumber();
    [DllImport("kernel32.dll")] static extern nuint SetThreadAffinityMask(IntPtr thread,nuint mask);

    // Keep the entire mailbox transaction on one logical CPU. Restore the
    // worker's previous affinity even on a timeout or a firmware refusal.
    static T OnProcessor<T>(uint processor,Func<T> operation)
    {
        if(processor>=64) throw new InvalidOperationException(Failed);
        var thread=GetCurrentThread();
        var previous=SetThreadAffinityMask(thread,(nuint)1<<(int)processor);
        if(previous==0) throw new InvalidOperationException(Failed);
        try { return operation(); }
        finally { SetThreadAffinityMask(thread,previous); }
    }

    HardwareKnob Intel(Func<bool> safe)
    {
        const string gate=@"Global\Pulse_IntelCoreOC";
        var module=Open("IntelMSR");
        uint processor=GetCurrentProcessorNumber();
        T Session<T>(Func<T> operation)=>Locked(gate,()=>OnProcessor(processor,operation));
        // IA core domain only. Never change mode, ratio, absolute VID, BIOS
        // policy, undervolt protection or lock bits. Reject non-default fields.
        ulong Wait()
        {
            for(int i=0;i<50;i++)
            {
                ulong value=(ulong)Call(module,"ioctl_read_msr",[0x150],1);
                if((value>>63)==0) return value;
                Thread.SpinWait(80);
            }
            throw new InvalidOperationException(Failed);
        }
        uint Exchange(ulong request)
        {
            Wait();
            Call(module,"ioctl_write_msr",[0x150,unchecked((long)request)],0);
            ulong reply=Wait();
            if((reply>>32)!=0) throw new InvalidOperationException(Failed);
            return (uint)reply;
        }
        int Read()
        {
            uint raw=Exchange(0x8000001000000000UL);
            if((raw&0x1fffff)!=0) throw new InvalidOperationException("Intel требует штатного режима напряжения и множителя.");
            return unchecked((int)raw)>>21;
        }
        void Change(int previous,int target)=>Session(()=>{
            if(Read()!=previous) throw new InvalidOperationException(Changed);
            if(target is < -20 or >0 || (target!=0&&!safe())) throw new InvalidOperationException(Incompatible);
            return Exchange(0x8000001100000000UL | (unchecked((uint)target)<<21));
        });
        return Bind(false,()=>Session(Read),Change,safe);
    }

    public void Dispose()
    {
        foreach(var m in modules) m.Close();
        modules.Clear();
    }
}
