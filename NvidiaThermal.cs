using System.Runtime.InteropServices;

namespace Pulse;

// nvml.h: ACOUSTIC_CURR is a cooling target. GPU_MAX and field 196 are
// independent, read-only specifications. T.Limit is a signed margin, not °C absolute.
internal sealed class NvidiaThermal
{
    internal enum Threshold { GpuMax = 3, Min = 4, Current = 5, Max = 6 }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int GetTemp(nint device, Threshold type, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int SetTemp(nint device, Threshold type, ref int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int GetFields(nint device, int count, ref Field field);

    // nvmlFieldValue_t with the eight-byte nvmlValue_t union (Windows x64).
    [StructLayout(LayoutKind.Sequential)]
    internal struct Field
    {
        public uint Id, Scope;
        public long Timestamp, Latency;
        public int Type, Status;
        public long Bits;

        internal int? Margin()
        {
            if (Id != 196 || Status != 0) return null;
            double n = Type switch
            {
                0 => BitConverter.Int64BitsToDouble(Bits),
                1 or 2 => (uint)Bits, 3 => (ulong)Bits, 4 => Bits,
                5 => (int)Bits, 6 => (ushort)Bits, _ => double.NaN
            };
            return n is >= -127 and <= 127 && n == Math.Truncate(n) ? (int)n : null;
        }
    }

    internal sealed record Snapshot(int? target, int? gpuMax, int? gpuMaxMargin, string? driver);
    readonly nint device;
    readonly GetTemp? get;
    readonly SetTemp? set;
    readonly GetFields? fields;
    readonly Action<int,string> check;
    readonly Action<string> log;
    string? blocked;
    internal bool Changed { get; private set; }

    internal NvidiaThermal(nint device, GetTemp? get, SetTemp? set, GetFields? fields,
        Action<int,string> check, Action<string> log)
    {
        this.device=device;
        this.get=get;
        this.set=set;
        this.fields=fields;
        this.check=check;
        this.log=log;
    }

    int Read(Threshold type)
    {
        if (get == null) throw new InvalidOperationException("NVML · nvmlDeviceGetTemperatureThreshold unavailable");
        check(get(device,type,out uint value), $"nvmlDeviceGetTemperatureThreshold({type})");
        if (value is 0 or > 127)
            throw new InvalidOperationException($"NVML · {type} — некорректное значение ({value}).");
        return (int)value;
    }

    int? TryRead(Threshold type, out string? reason)
    {
        try { reason=null; return Read(type); }
        catch (InvalidOperationException ex) { reason=ex.Message; log(ex.Message); return null; }
    }

    internal Snapshot Sample(string? driver)
    {
        Changed=false;
        int? target=TryRead(Threshold.Current,out _);
        if (fields != null)
        {
            try
            {
                var field=new Field { Id=196, Status=21 };
                check(fields(device,1,ref field),"nvmlDeviceGetFieldValues(196)");
                check(field.Status,"NVML_FI_DEV_TEMPERATURE_GPU_MAX_TLIMIT");
                if (field.Margin() is int margin) return new(target,null,margin,driver);
                log($"Invalid GPU_MAX_TLIMIT type={field.Type} bits={field.Bits}");
            }
            catch (NvidiaTuning.NvError ex) when (ex.Code is 3 or 13 or 26) { log(ex.Message); }
            catch (InvalidOperationException ex) { log(ex.Message); return new(target,null,null,driver); }
        }
        return new(target,TryRead(Threshold.GpuMax,out _),null,driver);
    }

    internal HardwareKnob Discover()
    {
        // No trial writes. An exported setter is a candidate, not proof of permission.
        var start=Range();
        if (set == null) throw new InvalidOperationException("Только чтение. В драйвере нет nvmlDeviceSetTemperatureThreshold.");
        void Write(int requested)
        {
            var now=Range();
            if (requested < Math.Max(start.min,now.min) || requested > Math.Min(start.current,now.max))
                throw new InvalidOperationException("Значение вне диапазона, разрешённого драйвером NVIDIA.");
            if (requested == now.current) return;
            Changed=true;
            int value=requested;
            log($"request ACOUSTIC_CURR {now.current} -> {requested}");
            try
            {
                check(set(device,Threshold.Current,ref value),"nvmlDeviceSetTemperatureThreshold(Current)");
                int observed=Read(Threshold.Current);
                log($"readback ACOUSTIC_CURR requested={requested} actual={observed}");
                if (observed!=requested)
                    throw new InvalidOperationException($"NVML · запрошено {requested}, получено {observed} °C.");
            }
            catch (InvalidOperationException ex) { blocked=ex.Message; log(ex.Message); throw; }
        }
        return new("gpuTempLimit","Целевая температура","°C",start.min,start.max,1,
            "NVIDIA NVML · Acoustic",()=>Range().current,Write,()=>Write(start.current),
            Blocked:()=>blocked);
    }

    (int min,int current,int max) Range()
    {
        var current=TryRead(Threshold.Current,out var a);
        var min=TryRead(Threshold.Min,out var b);
        var max=TryRead(Threshold.Max,out var c);
        log($"ACOUSTIC min={min} current={current} max={max} setterExport={set!=null}");
        if ((a??b??c) is string failure) throw new InvalidOperationException(failure);
        if (min>=max || current<min || current>max)
            throw new InvalidOperationException("Драйвер NVIDIA не сообщил допустимый диапазон регулировки.");
        return (min!.Value,current!.Value,max!.Value);
    }
}
