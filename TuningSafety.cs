namespace Pulse;

// Additional application limits, never a substitute for manufacturer limits
// or a guarantee of stability. Always anchor to session start to prevent ratcheting.
internal static class TuningSafety
{
    internal static bool Protected(string id) =>
        id.StartsWith("gpu",StringComparison.Ordinal) || id is "cpuFan" or "ramFan" or "cpuVoltage";

    internal static (int min,int max) Bounds(HardwareKnob k,int start)
    {
        long down = (long)start - k.Min, up = (long)k.Max - start;
        switch (k.Id)
        {
            case "cpuVoltage":
                up = 0;
                down = Math.Min(down,k.Unit=="мкВ" ? 25000 : k.Unit=="PSM" ? 5 : 25);
                break;
            case "gpuVoltage":
                up = 0;
                down = Math.Min(down,25); // mV
                break;
            case "gpuTempLimit":
                up = 0;
                break;
            case "gpuPowerLimit":
                up = Math.Min(up,Math.Max(0,start/10));
                break;
            case "gpuCore":
            case "gpuMemory":
                int limit = k.Id == "gpuCore" ? 100 : 250;
                if (k.Source == "AMD Overdrive 8") limit = Math.Min(limit,Math.Max(0,start/20));
                up = Math.Min(up,limit);
                down = Math.Min(down,limit);
                break;
        }
        return ((int)(start - down/k.Step*k.Step),(int)(start + up/k.Step*k.Step));
    }
}
