using System;
using System.IO;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace Pulse;

// Keep this contract identical in the app and the installer (both x64).
internal static class Installation
{
    internal const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PulseMonitor";
    internal const string App = "Pulse.exe";
    internal const string Remover = "UninstallPulse.exe";

    internal static string Digest(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    internal static bool IsInstalled(string directory)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryPath);
            var uninstaller = Path.Combine(directory, Remover);
            return key != null &&
                string.Equals(key.GetValue("InstallLocation") as string, directory, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(uninstaller) && Digest(uninstaller) == key.GetValue("UninstallerHash") as string;
        }
        catch (Exception) { return false; }
    }
}
