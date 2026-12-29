using System.Text.RegularExpressions;

namespace Pulse;

// Keep the three clock domains separate. In particular a sleeping core can
// legitimately have a zero effective rate and an ordinary nonzero clock.
internal readonly record struct CpuClocks(double? Average, double? Peak, double? Effective);

internal static partial class CpuMetrics
{
    [GeneratedRegex(@"^(?:(?:CPU|P|E)[ -]?)?Core(?:\s*#?\d+)?(?: \(Effective\))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CoreName();

    internal static CpuClocks Clocks(IEnumerable<Reading> rows)
    {
        double sum = 0, effective = 0;
        double? peak = null, aggregate = null, aggregateEffective = null;
        int cores = 0, effectiveCores = 0;
        foreach (var row in rows)
        {
            if (row.group != "cpu" || row.kind != "Clock" || row.value is not (>= 0 and <= 10000)) continue;
            var value = row.value.Value;
            var name = row.name.Trim();
            if (name.Equals("Cores (Average)", StringComparison.OrdinalIgnoreCase))
            {
                if (value > 0) aggregate = value;
            }
            else if (name.Equals("Cores (Average Effective)", StringComparison.OrdinalIgnoreCase))
                aggregateEffective = value;
            else if (CoreName().IsMatch(name))
            {
                if (name.EndsWith("(Effective)", StringComparison.OrdinalIgnoreCase))
                {
                    effective += value;
                    effectiveCores++;
                }
                else if (value > 0)
                {
                    sum += value;
                    cores++;
                    peak = Math.Max(value,peak ?? 0);
                }
            }
        }
        return new(cores == 0 ? aggregate : sum / cores, peak,
            effectiveCores == 0 ? aggregateEffective : effective / effectiveCores);
    }
}

internal sealed class CpuTimeSample
{
    ulong lastIdle, lastKernel, lastUser;
    long? lastTick;
    public void Reset() => lastTick = null;

    // GetSystemTimes includes idle time in kernel time. Reject counter resets,
    // intervals spanning sleep/pause and duplicate reads from immediate commands.
    internal double? Read(ulong idle, ulong kernel, ulong user, long now)
    {
        var elapsed = now - lastTick;
        if (elapsed is >= 0 and < 150) return null;
        double? result = null;
        if (elapsed is > 0 and <= 10000 && kernel >= lastKernel && user >= lastUser && idle >= lastIdle)
        {
            double total = (double)(kernel-lastKernel)+(user-lastUser);
            ulong idleDelta = idle-lastIdle;
            if (total > 0 && idleDelta <= total) result = 100d * (1 - idleDelta/total);
        }
        (lastIdle,lastKernel,lastUser,lastTick) = (idle,kernel,user,now);
        return result;
    }
}
