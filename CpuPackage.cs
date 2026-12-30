#nullable disable
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Pulse;

// Shared by the Windows installer and the tuning page. URLs and hashes are
// pinned together. No package path or URL comes from the WebView.
internal sealed class CpuPackage
{
    internal readonly string Name, Url, Digest;
    internal readonly int Size;
    internal bool Intel => Name.StartsWith("Intel",StringComparison.Ordinal);
    CpuPackage(string name,string url,int size,string digest)
    { Name=name; Url=url; Size=size; Digest=digest; }

    internal static CpuPackage For(string cpu)
    {
        switch(CpuVoltage.Tool(cpu))
        {
            case "Intel XTU":
                const string mirror="https://downloadmirror.intel.com/873886/XTUSetup_";
                return cpu.IndexOf("Ultra",StringComparison.OrdinalIgnoreCase)>=0
                    ? new CpuPackage("Intel XTU 10.0.1.248",mirror+"10.0.1.248.exe",44931424,
                        "ae6174f97132aac116eb69766a68ecdc97b54a69a5bcbb21b7eb0011de89de68")
                    : new CpuPackage("Intel XTU 7.14.2.135",mirror+"7.14.2.135.exe",45218368,
                        "48f8260446a41d735f72751a3d8a8cd74cd23866fff9f8acd3ecf5f70ea2833d");
            case "AMD Ryzen Master":
                var generation=Regex.Match(cpu,@"\b([1-9])\d{3}").Groups[1].Value;
                if(generation.Length!=1) break;
                if(generation[0]>='5')
                    return new CpuPackage("AMD Ryzen Master 3.1.2.5621",
                        "https://drivers.amd.com/drivers/amd_ryzen_master_3.1.2.5621.exe",133119224,
                        "d77e40677c81e4492a60d05b945b4c87bbca4d268fc7d89a8c040c2b139fed4a");
                if(generation[0]>='3')
                    return new CpuPackage("AMD Ryzen Master 2.14.3.5040",
                        "https://drivers.amd.com/drivers/amd_ryzen_master_2.14.3.5040.exe",142346288,
                        "cf4147c9ce2dae56b8dfa30cf91de9b50053943972f3a0563cf5629fb58baf3b");
                return new CpuPackage("AMD Ryzen Master 2.13.1.3097",
                    "https://download.amd.com/Desktop/amd-ryzen-master-2-13-1-3097.exe",273609392,
                    "0006c60c686279217440234acc5ca35e141c0756a13a70f734a563bfb02bb0ac");
        }
        return null;
    }

    internal static string InstalledApp(bool intel)
    {
        string[] candidates=intel
            ? new[]{@"Intel\Intel(R) Extreme Tuning Utility\Client\XtuUiLauncher.exe",
                    @"Intel\Intel(R) Extreme Tuning Utility\Client\XtuUi.exe"}
            : new[]{@"AMD\RyzenMaster\bin\AMD Ryzen Master.exe",@"AMD\RyzenMaster\bin\RyzenMaster.exe",
                    @"AMD\RyzenMaster\AMD Ryzen Master.exe",@"AMD\Ryzen Master\bin\AMD Ryzen Master.exe"};
        return new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}
            .Select(Environment.GetFolderPath).Where(s=>!string.IsNullOrEmpty(s))
            .SelectMany(root=>candidates.Select(file=>Path.Combine(root,file))).FirstOrDefault(File.Exists);
    }
}
