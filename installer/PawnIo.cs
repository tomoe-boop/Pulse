using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Pulse;

internal static class PawnIo
{
    const string Digest = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032";
    const int Length = 3410960;

    static bool Installed()
    {
        bool registered=false;
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var service = hive.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
            using var entry = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
            registered |= service != null;
            if(Version.TryParse(entry?.GetValue("DisplayVersion") as string,out var version))
                return version>=new Version(2,2,0);
        }
        return registered;
    }

    internal static void Offer()
    {
        try
        {
            if (Installed()) return;
            if (MessageBox.Show("Pulse установлен. Для доступа к датчикам нужен драйвер PawnIO.\n\n" +
                "Установить или обновить встроенный в Pulse Setup официальный PawnIO 2.2.0 для датчиков и поддерживаемых регуляторов AMD и Intel? " +
                "Windows запросит права администратора. Установку можно выполнить позже.",
                "Pulse — PawnIO", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            InstallBundled();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Pulse установлен. Не удалось завершить установку PawnIO.\n" + ex.Message +
                "\n\nДля повторной попытки запустите установщик Pulse ещё раз.",
                "Pulse — PawnIO", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    static void InstallBundled()
    {
        var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PawnIO_setup.exe");
        using var locked=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read);
        using var hash=SHA256.Create();
        if(locked.Length!=Length || !string.Equals(BitConverter.ToString(hash.ComputeHash(locked)).Replace("-",""),
            Digest,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Проверка SHA-256 встроенного драйвера не пройдена.");
        using var wizard=Process.Start(new ProcessStartInfo(file){UseShellExecute=true,Verb="runas"});
        wizard.WaitForExit();
        if(wizard.ExitCode==3010 || wizard.ExitCode==1641)
            MessageBox.Show("Для подключения PawnIO перезагрузите компьютер.","Pulse");
        else if(wizard.ExitCode!=0 && wizard.ExitCode!=1602 && !Installed())
            throw new InvalidOperationException("Мастер PawnIO завершился с кодом "+wizard.ExitCode);
    }
}
