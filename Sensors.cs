using System.Diagnostics;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using LibreHardwareMonitor.Hardware;

namespace Pulse;

record Volume(string name, double used, double total);

class Sensors : IDisposable
{
    readonly Computer computer = new();
    readonly Dictionary<string, string> info = new();
    readonly Dictionary<string, (long down, long up)> prevNet = new();
    long lastTime;
    ulong lastIdle, lastTotal;
    string cpuName = "Центральный процессор", gpuName = "Видеокарта не найдена", ramName = "Физическая память";
    readonly List<string> errors = [];
    string? gpuId;
    string boardName = "";
    static string Model(string? name)
    {
        var value = name?.Trim() ?? "";
        return value.ToLowerInvariant() is "default string" or "system product name" or "unknown"
            or "to be filled by o.e.m." or "base board product name" or "none" ? "" : value;
    }
    static string BiosValue(string property)
    {
        try
        {
            using var bios = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            return Model(bios?.GetValue(property) as string);
        }
        catch { return ""; }
    }
    bool opened, admin;
    readonly MonitorFallback fallback = new();
    DriverStatus driver = new("unknown", "Проверка…");
    bool initiallyReady;
    long startedAt, nextCheck;

    [StructLayout(LayoutKind.Sequential)]
    struct Memory
    {
        public uint Size, Load;
        public ulong Total, Available, Swap, FreeSwap, Virtual, FreeVirtual, Extended;
    }
    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref Memory data);
    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    static double GiB(ulong bytes) => bytes / 1073741824d;
    double? CpuLoad()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
        ulong total = kernel + user;
        double? pct = total > lastTotal && lastTotal != 0 && idle >= lastIdle
            ? Math.Clamp(100d * (1 - (double)(idle - lastIdle) / (total - lastTotal)), 0, 100) : null;
        lastTotal = total;
        lastIdle = idle;
        return pct;
    }
    static List<Dictionary<string, string>> Query(string table, params string[] fields)
    {
        var rows = new List<Dictionary<string, string>>();
        try
        {
            using var q = new ManagementObjectSearcher($"SELECT {string.Join(',', fields)} FROM Win32_{table}");
            using var items = q.Get();
            foreach (ManagementObject item in items)
                using (item) rows.Add(fields.ToDictionary(f => f, f => item[f]?.ToString()?.Trim() ?? ""));
        }
        catch (Exception ex) { Debug.WriteLine(ex.Message); }
        return rows;
    }
    public void Open()
    {
        CpuLoad();
        info["Компьютер"] = Environment.MachineName;
        info["Операционная система"] = Query("OperatingSystem", "Caption").FirstOrDefault()?["Caption"] ?? RuntimeInformation.OSDescription;
        info["Версия Windows"] = Environment.OSVersion.Version.ToString();
        if (Query("Processor", "Name", "NumberOfCores", "NumberOfLogicalProcessors").FirstOrDefault() is { } cpu)
        {
            cpuName = cpu["Name"];
            info["Ядра / потоки"] = $"{cpu["NumberOfCores"]} / {cpu["NumberOfLogicalProcessors"]}";
        }
        var videos = Query("VideoController", "Name", "DriverVersion");
        for (int i = 0; i < videos.Count; i++)
        {
            var v = videos[i];
            if (i == 0) gpuName = v["Name"];
            info[$"Видеоадаптер {i + 1}"] = $"{v["Name"]} · {v["DriverVersion"]}";
        }
        var memory = Query("PhysicalMemory", "ConfiguredVoltage", "SMBIOSMemoryType", "ConfiguredClockSpeed", "Capacity");
        if (memory.Count > 0)
        {
            var r = memory[0];
            var type = r["SMBIOSMemoryType"] switch
            {
                "24" => "DDR3",
                "26" => "DDR4",
                "30" => "LPDDR4",
                "34" => "DDR5",
                "35" => "LPDDR5",
                _ => "ОЗУ"
            };
            var rate = r["ConfiguredClockSpeed"];
            var capacity = memory.Sum(m => ulong.TryParse(m["Capacity"], out ulong n) ? GiB(n) : 0);
            ramName = (capacity > 0 ? $"{capacity:0.#} ГБ " : "") + type + (rate is "" or "0" ? "" : "-" + rate);
            info["Модули памяти"] = memory.Count.ToString();
            var voltages = memory.Select(m=>m["ConfiguredVoltage"]).Where(v=>int.TryParse(v,out int n) && n is > 0 and < 5000).Distinct();
            if (voltages.Any()) info["ОЗУ · напряжение по SMBIOS"] = string.Join(" / ",voltages) + " мВ";
        }
        var board = Query("BaseBoard","Manufacturer","Product").FirstOrDefault();
        var vendor = Model(board?["Manufacturer"]);
        var product = Model(board?["Product"]);
        if (vendor == "") vendor = BiosValue("BaseBoardManufacturer");
        if (product == "") product = BiosValue("BaseBoardProduct");
        if (vendor.StartsWith("Micro-Star",StringComparison.OrdinalIgnoreCase)) vendor = "MSI";
        if (product != "") boardName = (vendor + " " + product).Trim();
        if (Model(cpuName) is "" or "Центральный процессор")
        {
            try
            {
                using var cpuKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                cpuName = Model(cpuKey?.GetValue("ProcessorNameString") as string);
            }
            catch { }
            if (cpuName == "") cpuName = "Центральный процессор";
        }
        if (Query("BIOS", "SMBIOSBIOSVersion").FirstOrDefault() is { } bios) info["BIOS"] = bios["SMBIOSBIOSVersion"];
        using var id = WindowsIdentity.GetCurrent();
        admin = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        info["Права доступа"] = admin ? "Администратор" : "Обычный пользователь";
        driver = PawnIoAccess.Inspect();
        initiallyReady = driver.state == "ready";
        startedAt = Environment.TickCount64;
        nextCheck = startedAt + 4000;
        // Register each group separately, so a failed provider does not prevent the others from working.
        try { computer.Open(); opened = true; }
        catch (Exception ex) { errors.Add("Датчики оборудования"); Debug.WriteLine(ex); }
        if (opened)
        {
            Enable("ЦП", () => computer.IsCpuEnabled = true);
            Enable("ГП", () => computer.IsGpuEnabled = true);
            Enable("ОЗУ", () => computer.IsMemoryEnabled = true);
            Enable("Диски", () => computer.IsStorageEnabled = true);
            if (admin) Enable("Плата", () => computer.IsMotherboardEnabled = true);
        }
    }
    void Enable(string label, Action action)
    {
        try { action(); } catch (Exception ex) { Debug.WriteLine(ex); errors.Add(label); }
    }
    static string Group(IHardware h) => h.HardwareType switch
    {
        HardwareType.Cpu => "cpu",
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => "gpu",
        HardwareType.Memory => "ram",
        HardwareType.Storage => "disk",
        _ => "board"
    };
    static void Collect(IHardware hw, List<Reading> rows, List<string> failures)
    {
        try
        {
            hw.Update();
            foreach (var s in hw.Sensors)
            {
                if (s.Value is not float v || !float.IsFinite(v)) continue;
                var row = new Reading(s.Identifier.ToString(), Group(hw), hw.Name, s.Name, s.SensorType.ToString(), Math.Round(v, 3));
                if (row.kind != "Temperature" || Temperatures.IsMeasurement(row)) rows.Add(row);
            }
            foreach (var sub in hw.SubHardware) Collect(sub, rows, failures);
        }
        catch (Exception ex) { failures.Add(hw.Name); Debug.WriteLine(ex); }
    }
    (double? down, double? up) Network()
    {
        var now = Stopwatch.GetTimestamp();
        var seconds = (now - lastTime) / (double)Stopwatch.Frequency;
        lastTime = now;
        long down = 0, up = 0;
        bool found = false;
        var active = new HashSet<string>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            try
            {
                var s = n.GetIPStatistics();
                active.Add(n.Id);
                if (prevNet.TryGetValue(n.Id, out var old))
                {
                    down += Math.Max(0, s.BytesReceived - old.down);
                    up += Math.Max(0, s.BytesSent - old.up);
                    found = true;
                }
                prevNet[n.Id] = (s.BytesReceived, s.BytesSent);
            }
            catch (NetworkInformationException) { prevNet.Remove(n.Id); }
        }
        foreach (var key in prevNet.Keys.Except(active).ToArray()) prevNet.Remove(key);
        if (!found || seconds <= 0) return (null, null);
        return (down * 8e-6 / seconds, up * 8e-6 / seconds);
    }
    readonly AmdTuning amd = new();
    internal HardwareTuning? Tuning { get; private set; }
    readonly Dictionary<string,double?> temperatures = [];
    bool FanSafe(string id) => temperatures.GetValueOrDefault(id) is double t && t > 0 && t < (id == "ramFan" ? 55 : 80);
    HardwareTuning Discover(IHardware[] hardware, IHardware? gpu)
    {
        List<HardwareKnob> knobs = [];
        var reasons = TuningProfile.Fields.ToDictionary(f => f.Id, f => f.Id switch
        {
            "ramClock" or "ramVoltage" => "Настраивается в BIOS / UEFI платы.",
            "cpuVoltage" => "Управление напряжением ЦП доступно в BIOS / UEFI.",
            "cpuFan" or "ramFan" when !admin => "Для проверки разъёмов нужны права администратора.",
            "cpuFan" or "ramFan" or "gpuFan" => "Не найден однозначно определённый канал PWM с обратной связью.",
            _ => "Драйвер не предоставляет поддерживаемый регулятор."
        });
        CpuTuning.Discover(knobs,reasons);
        FanTuning.Discover(hardware,gpu,knobs,reasons,FanSafe);
        if (gpu?.HardwareType == HardwareType.GpuAmd)
            amd.Discover(gpu.Identifier.ToString(),knobs,reasons);
        else if (gpuName.StartsWith("NVIDIA ",StringComparison.OrdinalIgnoreCase))
            NvidiaTuning.Discover(gpuName,FanSafe("gpuFan"),knobs,reasons);

        var identity = System.Text.Json.JsonSerializer.Serialize(new[]{cpuName,boardName,gpuName,ramName,info.GetValueOrDefault("BIOS")});
        return new(knobs,reasons,FanSafe,ProfileStore.Windows(identity),cpuName + " · " + info["Материнская плата"]);
    }
    public object Read()
    {
        var rows = new List<Reading>();
        var failures = new List<string>(errors);
        var hardware = opened ? computer.Hardware.ToArray() : [];
        foreach (var hw in hardware) Collect(hw, rows, failures);
        var gpu = hardware.Where(h => Group(h) == "gpu").OrderByDescending(h => h.HardwareType == HardwareType.GpuNvidia ? 2 : h.HardwareType == HardwareType.GpuAmd ? 1 : 0).FirstOrDefault();
        if (gpu != null) { gpuName = gpu.Name; gpuId = gpu.Identifier.ToString() + "/"; }
        cpuName = hardware.FirstOrDefault(h => Group(h) == "cpu")?.Name ?? cpuName;
        if (boardName == "") boardName = Model(hardware.FirstOrDefault(h=>h.HardwareType == HardwareType.Motherboard)?.Name);
        info["Материнская плата"] = boardName == "" ? "Модель не определена" : boardName;
        info["Процессор"] = cpuName;
        var c = rows.Where(r => r.group == "cpu").ToList();
        var g = rows.Where(r => r.group == "gpu" && gpuId != null && r.id.StartsWith(gpuId, StringComparison.Ordinal)).ToList();
        static double? Find(List<Reading> source, string kind, params string[] names)
        {
            foreach (var name in names) if (source.FirstOrDefault(r => r.kind == kind && r.name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } row) return row.value;
            return null;
        }
        fallback.AppendMissing(rows);
        var cpuSensor = Temperatures.Cpu(rows);
        var ramSensor = Temperatures.Ram(rows);
        var cpuTemp = cpuSensor?.value;
        var ramTemp = ramSensor?.value;
        long now = Environment.TickCount64;
        if (now >= nextCheck)
        {
            driver = PawnIoAccess.Inspect();
            nextCheck = now + (driver.state == "ready" ? 15000 : 4000);
        }
        var help = SensorHelp.Describe(driver, admin, cpuTemp.HasValue, ramTemp.HasValue,
            now - startedAt < 12000, !initiallyReady && driver.state == "ready");
        static string Source(Reading? r) => r == null ? "Нет показаний" : $"{r.device} · {r.name}";
        info["Драйвер PawnIO"] = driver.description;
        info["Датчик ЦП"] = Source(cpuSensor);
        info["Датчик ОЗУ"] = Source(ramSensor);
        var gpuTemp = Find(g, "Temperature", "GPU Core", "GPU Temperature", "GPU Edge", "GPU Package")
            ?? Find(g, "Temperature", "GPU");
        temperatures["gpuFan"] = gpuTemp;
        temperatures["cpuFan"] = cpuTemp;
        temperatures["ramFan"] = ramTemp;
        Tuning ??= Discover(hardware,gpu);
        var cpuLoad = CpuLoad() ?? Find(c, "Load", "CPU Total");
        var gpuLoad = Find(g, "Load", "GPU Core", "D3D 3D", "GPU 3D", "GPU Utilization")
            ?? g.Where(r => r.kind == "Load" && r.name.Contains("3D")).Max(r => r.value);
        var cpuClock = c.Where(r => r.kind == "Clock" && r.name.Contains("Core") && !r.name.Contains("Effective")).Max(r => r.value);
        var gpuClock = Find(g, "Clock", "GPU Core", "GPU Clock");
        var cpuPower = Find(c, "Power", "CPU Package", "Package", "CPU PPT");
        var gpuPower = Find(g, "Power", "GPU Package", "GPU Power", "GPU Board Power", "GPU Total", "GPU Core Power", "GPU Core", "GPU PPT");
        double? total = null, used = null, ramLoad = null;
        Memory mem = new() { Size = (uint)Marshal.SizeOf<Memory>() };
        if (GlobalMemoryStatusEx(ref mem) && mem.Total > 0)
        {
            total = GiB(mem.Total); used = GiB(mem.Total - mem.Available);
            ramLoad = 100 * used / total;
        }
        var volumes = new List<Volume>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady || d.TotalSize <= 0) continue;
                volumes.Add(new(d.Name.TrimEnd('\\'), GiB((ulong)(d.TotalSize - d.TotalFreeSpace)), GiB((ulong)d.TotalSize)));
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }
        double? down = null, up = null;
        try { (down, up) = Network(); } catch (Exception ex) { Debug.WriteLine(ex); failures.Add("Сеть"); }
        if (used.HasValue)
        {
            rows.Add(new("windows/used", "ram", "Windows", "Занято памяти", "Data", used));
            rows.Add(new("windows/free", "ram", "Windows", "Свободно памяти", "Data", total - used));
        }
        foreach (var v in volumes) rows.Add(new("windows/disk/" + v.name, "disk", "Диск " + v.name, "Занято места", "Data", v.used));
        rows.Insert(0, new("windows/ram", "ram", "Windows", "Нагрузка ОЗУ", "Load", ramLoad));
        rows.Insert(0, new("windows/cpu", "cpu", "Windows", "Нагрузка ЦП", "Load", cpuLoad));
        rows.Add(new("windows/down", "net", "Windows", "Приём", "Mbps", down));
        rows.Add(new("windows/up", "net", "Windows", "Отправка", "Mbps", up));
        return new { driver, help, cpuName, gpuName, ramName, cpuTemp, gpuTemp, ramTemp, cpuLoad, gpuLoad, ramLoad, cpuClock, gpuClock, cpuPower, gpuPower, total, used, volumes, down, up, rows, info, failures, uptime = Environment.TickCount64 / 1000 };
    }
    public void Dispose()
    {
        NvidiaTuning.Close();
        amd.Dispose();
        if (opened) computer.Close();
    }
}
