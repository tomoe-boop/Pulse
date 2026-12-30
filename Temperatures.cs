using System.Text.RegularExpressions;

namespace Pulse;

record Reading(string id, string group, string device, string name, string kind, double? value);

static class Temperatures
{
    // LHM 0.9.6 also classifies DIMM limits, sensor resolution and CPU headroom as Temperature.
    static readonly Regex Metadata = Pattern(@"limit|resolution|threshold|distance|offset|margin|tj\s*max|critical|hysteresis");
    static readonly Regex CpuCore = Pattern(@"^(?:CPU )?(?:[PE][ -]?)?Core(?:s)?(?:\s*#?\d+)?(?:\s*\((?:Tdie|Tctl|average)\))?$|^(?:CPU )?CCD(?:s Max|\s*#?\d+)\s*\(Tdie\)$");
    static readonly Regex BoardCpu = Pattern(@"^CPU(?:\s*#?\d+)?(?: Package| Diode| Die| Core| \(PECI\)| PECI)?(?: Temp(?:erature)?)?$");
    static readonly Regex Dimm = Pattern(@"^(?:DDR[345]?\s+)?(?:DIMM|DRAM|RAM|DDR[345])(?:[ _-]*#?[A-H]?\d+)?(?: Temp(?:erature)?)?$");
    static Regex Pattern(string expression) => new(expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool IsMeasurement(Reading r) =>
        r.kind == "Temperature" && r.value is > -100 and < 200 && !Metadata.IsMatch(r.name);

    static int CpuPriority(Reading r)
    {
        if (r.group == "board") return BoardCpu.IsMatch(r.name) ? 5 : 0;
        if (r.group != "cpu") return 0;
        return r.name.Trim().ToLowerInvariant() switch
        {
            "cpu package" or "cpu package temperature" or "tctl/tdie" or "tdie" or "core (tctl/tdie)" or "core (tdie)" or "cpu (tctl/tdie)" or "cpu (tdie)" => 1,
            "cpu" or "cpu core" or "cpu die" or "cpu die (average)" or "cpu temperature" => 2,
            "core max" or "cpu core max" => 3,
            "core average" or "cpu cores (average)" or "core (tctl)" or "cpu (tctl)" or "tctl" => 4,
            _ => CpuCore.IsMatch(r.name) ? 3 : 0
        };
    }

    public static Reading? Cpu(IEnumerable<Reading> rows)
    {
        Reading? result = null;
        int best = int.MaxValue;
        foreach (var row in rows)
        {
            if (row.value is not (> 0 and <= 130) || !IsMeasurement(row)) continue;
            int rank = CpuPriority(row);
            if (rank == 0 || rank > best || (rank == best && row.value <= result?.value)) continue;
            best = rank;
            result = row;
        }
        return result;
    }

    // Display the package/die, but use the hottest recognized junction for protection.
    // External WMI providers can be stale and cannot guard manual fan settings.
    internal static double? HottestCpu(IEnumerable<Reading> rows) =>
        rows.Where(r=>r.group=="cpu" && !r.id.StartsWith("wmi/") && IsMeasurement(r) &&
            r.value > 0 && CpuPriority(r)>0).Max(r=>r.value);

    public static Reading? Ram(IEnumerable<Reading> rows)
    {
        var temperatures = rows.Where(r=>IsMeasurement(r) && r.value is >0 and <=125);
        // SPD channel 0 is the live module reading. Never use channels 1..5 as measurements.
        return temperatures.Where(r => r.group == "ram" &&
                (!r.id.Contains("/memory/dimm/", StringComparison.OrdinalIgnoreCase) || r.id.EndsWith("/temperature/0", StringComparison.OrdinalIgnoreCase)))
            .MaxBy(r => r.value)
            ?? temperatures.Where(r => r.group == "board" && Dimm.IsMatch(r.name)).MaxBy(r => r.value);
    }

    public static Reading? FromMonitor(string provider, string id, string name, double value)
    {
        var path = id.ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (path.Length < 4 || path[^2] != "temperature") return null;
        var group = path[0] switch
        {
            "amdcpu" or "intelcpu" or "cpu" => "cpu",
            "memory" when path[1] == "dimm" => "ram",
            "lpc" or "motherboard" or "superio" => "board",
            _ => null
        };
        if (group == null) return null;
        var row = new Reading($"wmi/{provider}/{id.TrimStart('/')}", group, provider, name, "Temperature", value);
        return IsMeasurement(row) ? row : null;
    }
}

record DriverStatus(string state, string description)
{
    public static DriverStatus Classify(int error, bool registered, string? version)
    {
        var suffix = string.IsNullOrWhiteSpace(version) ? "" : $" · {version}";
        if (Version.TryParse(version, out var v) && v.Major < 2)
            return new("outdated", "Нужно обновление" + suffix);
        return error switch
        {
            0 => new("ready", "Доступен" + suffix),
            5 => new("denied", "Нет доступа" + suffix),
            2 or 3 when registered => new("inactive", "Установлен, устройство недоступно" + suffix),
            2 or 3 => new("missing", "Не найден"),
            _ => new("unknown", $"Не удалось проверить доступ (код {error})" + suffix)
        };
    }
}

record SensorHelp(string title, string hint, bool download, bool elevate)
{
    public static SensorHelp Describe(DriverStatus driver, bool admin, bool cpu, bool ram, bool warming, bool changed)
    {
        if (cpu && ram) return new("Температуры доступны", "Источники показаний указаны в конфигурации.", false, false);
        var target = cpu ? "ОЗУ" : ram ? "ЦП" : "ЦП и ОЗУ";
        var title = $"Нет температуры {target}";
        return driver.state switch
        {
            "missing" or "outdated" => new(title,
                "Установите официальную подписанную версию PawnIO и перезапустите Pulse. Драйвер нужен для прямого доступа к датчикам.", true, !admin),
            "denied" when !admin => new(title, "Windows ограничивает доступ к PawnIO. Перезапустите Pulse от имени администратора.", false, true),
            "denied" => new(title, "Windows не даёт доступ к PawnIO даже с правами администратора. Проверьте установку подписанного драйвера.", true, false),
            "inactive" => new(title, "PawnIO зарегистрирован, но устройство недоступно. Завершите установку и перезагрузите Windows. Если это не помогло, обновите драйвер.", true, false),
            "unknown" => new(title, "Не удалось проверить состояние PawnIO. Проверьте установку драйвера и перезапустите Pulse.", false, false),
            _ when changed => new("PawnIO доступен", "Перезапустите Pulse, чтобы заново подключить датчики.", false, false),
            _ when warming && !ram => new("Поиск датчиков ОЗУ", "Подождите несколько секунд, пока Pulse проверяет модули памяти.", false, false),
            _ => new(title, "Драйвер доступен. " +
                (cpu ? "" : "Процессор или плата не передают температуру ЦП. ") +
                (ram ? "" : "У модулей памяти может не быть термодатчика или плата не даёт к нему доступ."), false, false)
        };
    }
}
