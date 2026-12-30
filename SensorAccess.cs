using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Pulse;

static class PawnIoAccess
{
    // Probe the same endpoint and access rights as LibreHardwareMonitor. No IOCTLs or driver changes.
    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        IntPtr security, FileMode mode, FileAttributes flags, IntPtr template);

    public static DriverStatus Inspect()
    {
        using var handle = CreateFileW(@"\\?\GLOBALROOT\Device\PawnIO", (uint)FileAccess.ReadWrite,
            FileShare.ReadWrite, IntPtr.Zero, FileMode.Open, FileAttributes.Normal, IntPtr.Zero);
        int error = handle.IsInvalid ? Marshal.GetLastWin32Error() : 0;
        bool registered = false, lookupFailed = false;
        string? version = null;
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
                using var service = hive.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
                registered |= key != null || service != null;
                version ??= key?.GetValue("DisplayVersion") as string;
            }
            catch (Exception ex) { lookupFailed = true; Debug.WriteLine(ex.Message); }
        }
        if (lookupFailed && !registered && error is 2 or 3) return new("unknown", "Нет доступа к сведениям об установке");
        return DriverStatus.Classify(error, registered, version);
    }
}

// Read only measurements already published locally. Never substitute ACPI thermal zones or GPU memory.
sealed class MonitorFallback
{
    readonly Dictionary<string, long> retryAt = new();

    Task<List<Reading>>? pending;
    List<Reading> cached = [];
    long started;
    // A cached result keeps the timestamp of its original request.
    internal long SampleStamp { get; private set; }

    public void AppendMissing(List<Reading> rows)
    {
        bool needCpu = Temperatures.Cpu(rows) == null, needRam = Temperatures.Ram(rows) == null;
        if (!needCpu && !needRam) return;
        // Never block a cooling check behind a third-party WMI server, and never
        // queue a second query while a provider is hung.
        long now = Environment.TickCount64;
        if (pending is { IsCompleted:true })
        {
            SampleStamp = started;
            cached = pending.IsCompletedSuccessfully ? pending.Result : [];
            if (pending.Exception != null) Debug.WriteLine(pending.Exception);
            pending = null;
        }
        if (now - SampleStamp <= 3500)
            foreach (var r in cached)
                if ((needCpu && Temperatures.Cpu([r]) != null) || (needRam && Temperatures.Ram([r]) != null))
                    rows.Add(r);
        if (pending != null || (started != 0 && now-started < 2000)) return;
        started = now;
        pending = Task.Run(()=>Query(needCpu,needRam));
    }

    List<Reading> Query(bool needCpu,bool needRam)
    {
        var rows = new List<Reading>();
        foreach (string provider in new[] { "LibreHardwareMonitor", "OpenHardwareMonitor" })
        {
            if (!needCpu && !needRam) break;
            if (retryAt.GetValueOrDefault(provider) > Environment.TickCount64) continue;
            try
            {
                using var query = new ManagementObjectSearcher(@"root\" + provider,
                    "SELECT Identifier, Name, Value FROM Sensor WHERE SensorType='Temperature'",
                    new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(2), Rewindable = false });
                using var items = query.Get();
                var found = new List<Reading>();
                foreach (ManagementObject item in items)
                {
                    using (item)
                    {
                        if (item["Identifier"] is not string id || item["Name"] is not string name || item["Value"] is not object raw) continue;
                        var r = Temperatures.FromMonitor(provider, id, name, Convert.ToDouble(raw, System.Globalization.CultureInfo.InvariantCulture));
                        if (r == null) continue;
                        if ((needCpu && Temperatures.Cpu([r]) != null) || (needRam && Temperatures.Ram([r]) != null))
                            found.Add(r);
                    }
                }
                if (found.Count == 0) retryAt[provider] = Environment.TickCount64 + 15000;
                rows.AddRange(found);
                needCpu &= Temperatures.Cpu(found) == null;
                needRam &= Temperatures.Ram(found) == null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex.Message);
                retryAt[provider] = Environment.TickCount64 + 30000;
            }
        }
        return rows;
    }
}
