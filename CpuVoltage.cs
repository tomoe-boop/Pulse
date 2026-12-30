using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Pulse;

// Availability of the manufacturer's utility is not evidence that Vcore is writable.
// Never derive a voltage range from VID or infer access from administrator rights.
internal static class CpuVoltage
{
    // Intel download 17881, "This download is valid for ...". Exact SKU tokens.
    static readonly HashSet<string> Xtu = new(
        ("10600K 10600KF 10700K 10700KF 10850K 10900K 10900KF 10900X 10920X 10940X 10980HK 10980XE" +
         " 11600K 11600KF 11700K 11700KF 11900K 11900KB 11900KF 11980HK 12600K 12600KF 12650HX 12700K" +
         " 12700KF 12800HX 12850HX 12900HK 12900HX 12900K 12900KF 12900KS 12950HX 13450HX 13500HX 13600HX" +
         " 13600K 13600KF 13650HX 13700HX 13700K 13700KF 13850HX 13900HK 13900HX 13900K 13900KF 13900KS" +
         " 13950HX 13980HX 14450HX 14500HX 14600K 14600KF 14650HX 14700HX 14700K 14700KF 14900HX 14900K" +
         " 14900KF 14900KS 235HX 2455X 245HX 245K 245KF 2465X 2475X 2495X 250K 250KF" +
         " 255HX 265HX 265K 265KF 270HX 270K 275HX 285HX 285K 290HX 3175X 3435X" +
         " 3465X 3475X 3495X 7640X 7740X 7800X 7820X 7900X 7920X 7940X 7960X 7980XE" +
         " 8086K 8350K 8600K 8700K 8950HK 9350K 9350KF 9600K 9600KF 9700K 9700KF 9800X" +
         " 9820X 9900K 9900KF 9900KS 9900X 9920X 9940X 9960X 9980HK 9980XE").Split(' '), StringComparer.OrdinalIgnoreCase);

    internal static string Tool(string cpu)
    {
        string name = cpu.ToUpperInvariant();
        if (name.Contains("INTEL"))
            return name.Split(new[]{' ', '-', '@'},StringSplitOptions.RemoveEmptyEntries).Any(Xtu.Contains)
                ? "Intel XTU" : "";
        if (!name.Contains("RYZEN")) return "";
        // Desktop Ryzen. Do not offer the desktop tool on mobile parts, locked
        // Zen 3/4 X3D models or when the model cannot be identified.
        var sku = Regex.Match(name,@"\b[1-9]\d{3}(?:X3D|XT|X|G|GT|GE|F|AF)?\b");
        if (!sku.Success || Regex.IsMatch(name,@"\b[57]\d{3}X3D\b")) return "";
        return "AMD Ryzen Master";
    }

    internal static string Reason(string cpu)
    {
        var tool = Tool(cpu);
        if (tool.Length != 0)
            return tool=="Intel XTU" ? "Проверьте доступ службы XTU к смещению напряжения ядра." :
                "Проверьте доступ Ryzen Master CLI к P0 или Curve Optimizer.";
        if (Regex.IsMatch(cpu,@"(?i)Ryzen.*\b[57]\d{3}X3D\b"))
            return "Процессор не поддерживает ручную настройку Vcore через Ryzen Master.";
        if (Regex.IsMatch(cpu,@"(?i)Intel.*\bi[3579][ -](?:1[0-4]\d{3}|[89]\d{3})[FT]?\b"))
            return "Процессор не поддерживает настройку напряжения через Intel XTU.";
        return "Управление недоступно. Поддержка изменения напряжения не подтверждена.";
    }
}
