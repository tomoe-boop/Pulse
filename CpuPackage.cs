#nullable disable
using System;
using System.IO;
using System.Linq;

namespace Pulse;

internal static class CpuPackage
{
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
