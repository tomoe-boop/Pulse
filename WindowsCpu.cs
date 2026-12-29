using System.Runtime.InteropServices;

namespace Pulse;

// Windows clock fallback and all-group utilization on servers with >64 logical CPUs.
// Open one English PDH query on demand, independent of the display language.
internal sealed class WindowsCpu : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct CounterValue { public uint Status; public double Number; }
    [DllImport("pdh.dll")] static extern uint PdhOpenQueryW(nint source,nuint data,out nint query);
    [DllImport("pdh.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern uint PdhAddEnglishCounterW(nint query,string path,nuint data,out nint counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterValue(nint counter,uint format,nint type,out CounterValue value);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(nint query);
    [DllImport("kernel32.dll")] static extern ushort GetActiveProcessorGroupCount();
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);

    readonly CpuTimeSample sample = new();
    readonly bool multiGroup = GetActiveProcessorGroupCount() > 1;
    nint query, load, frequency;
    long retryAfter;
    bool warm;
    internal void Reset() { sample.Reset(); warm = false; }

    bool Collect()
    {
        if (Environment.TickCount64 < retryAfter) return false;
        try
        {
            if (query == 0)
            {
                if (PdhOpenQueryW(0,0,out query) != 0) return Failed();
                const string prefix = @"\Processor Information(_Total)\";
                if (PdhAddEnglishCounterW(query,prefix+"Processor Frequency",0,out frequency)!=0) frequency=0;
                if (multiGroup && PdhAddEnglishCounterW(query,prefix+"% Processor Time",0,out load)!=0) load=0;
            }
            return ((load != 0 || frequency != 0) && PdhCollectQueryData(query)==0) || Failed();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return Failed(); }
    }

    bool Failed()
    {
        Dispose();
        retryAfter = Environment.TickCount64 + 60000;
        return false;
    }

    static double? Value(nint counter) => counter!=0 &&
        PdhGetFormattedCounterValue(counter,0x200,0,out var v)==0 && v.Status<=1 &&
        double.IsFinite(v.Number) ? v.Number : null;

    internal (double? load,double? mhz) Read(bool needClock)
    {
        double? percent = null, mhz = null;
        if (!multiGroup && GetSystemTimes(out var idle,out var kernel,out var user))
            percent = sample.Read(idle,kernel,user,Environment.TickCount64);
        if ((needClock || multiGroup) && Collect())
        {
            if (multiGroup && warm && Value(load) is >= 0 and <= 100 and double n) percent = n;
            if (needClock && Value(frequency) is > 0 and <= 10000 and double rate) mhz = rate;
            warm = true;
        }
        return (percent,mhz);
    }

    public void Dispose()
    {
        if (query!=0) PdhCloseQuery(query);
        query=frequency=load=0;
        warm=false;
    }
}
