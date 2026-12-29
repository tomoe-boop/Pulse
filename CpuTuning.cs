using System.Runtime.InteropServices;
using System.ComponentModel;

namespace Pulse;

// PROCFREQMAX is a power-plan limit in MHz, not an unlocked multiplier.
internal static class CpuTuning
{
    static readonly Guid Processor = new("54533251-82be-4824-96c1-47b60b740d00");
    static readonly Guid MaximumState = new("bc5038f7-23e0-4960-96da-33abaf5935ec");
    static readonly Guid Frequency = new("75b0ae3f-bce0-45a7-8c89-c9611c25e100");
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(nint root, out nint scheme);
    [DllImport("kernel32.dll")] static extern nint LocalFree(nint memory);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(nint root, in Guid scheme);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(nint root, in Guid scheme, in Guid group, in Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(nint root, in Guid scheme, in Guid group, in Guid setting, uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(nint root, in Guid scheme, in Guid group, in Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(nint root, in Guid scheme, in Guid group, in Guid setting, uint value);

    static void Check(uint code)
    {
        if (code != 0) throw new Win32Exception((int)code);
    }
    static Guid Active()
    {
        Check(PowerGetActiveScheme(0,out var ptr));
        try { return Marshal.PtrToStructure<Guid>(ptr); }
        finally { LocalFree(ptr); }
    }

    internal static void Discover(List<HardwareKnob> knobs, Dictionary<string,string> reasons)
    {
        Probe("cpuCore", Frequency);
        Probe("cpuMax", MaximumState);
        void Probe(string id, Guid setting)
        {
            try
            {
                bool percent = setting == MaximumState;
                var scheme = Active();
                var power = SystemInformation.PowerStatus.PowerLineStatus;
                if (power == PowerLineStatus.Unknown) throw new InvalidOperationException("Неизвестен источник питания.");
                bool ac = power == PowerLineStatus.Online;
                int Read()
                {
                    uint value;
                    Check(ac ? PowerReadACValueIndex(0,scheme,Processor,setting,out value)
                             : PowerReadDCValueIndex(0,scheme,Processor,setting,out value));
                    return checked((int)value);
                }
                int start = Read();
                void Set(int n)
                {
                    if (n != start && (Active()!=scheme || SystemInformation.PowerStatus.PowerLineStatus != power))
                        throw new InvalidOperationException("Сменился план или источник питания. Перезапустите Pulse.");
                    if (percent && (n < 0 || n > 100)) throw new InvalidOperationException("Недопустимый процент.");
                    if (!percent && n != start && (n is < 0 or > 6500 || n is > 0 and < 100))
                        throw new InvalidOperationException("Укажите 0 (авто) или от 100 до 6500 МГц.");
                    Check(ac ? PowerWriteACValueIndex(0,scheme,Processor,setting,(uint)n)
                             : PowerWriteDCValueIndex(0,scheme,Processor,setting,(uint)n));
                    if (Active() == scheme) Check(PowerSetActiveScheme(0,scheme));
                }
                knobs.Add(new(id,percent ? "Макс. состояние ЦП" : "Лимит частоты ЦП",percent ? "%" : "МГц",
                    0,percent ? 100 : Math.Max(6500,start), !percent && start%100 == 0 ? 100 : 1,
                    ac ? "План Windows · от сети" : "План Windows · от батареи", Read,Set,()=>Set(start),
                    Context:scheme.ToString("D"), Available:()=>Active()==scheme && SystemInformation.PowerStatus.PowerLineStatus==power));
            }
            catch (Exception ex) { reasons[id] = "План Windows — " + ex.Message; }
        }
    }
}
