using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Pulse;

// Only the interactive installer invokes this. No network access on startup,
// unattended installs, or uninstall. Update URL and release digest together.
internal static class PawnIo
{
    const string Url = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe";
    const string Digest = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032";
    const int Length = 3410960;

    static bool Installed()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var service = hive.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
            using var entry = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
            if (service != null || entry != null) return true;
        }
        return false;
    }

    internal static void Offer()
    {
        try
        {
            if (Installed()) return;
            if (MessageBox.Show("Pulse установлен. Для доступа к датчикам нужен драйвер PawnIO.\n\n" +
                "Скачать официальный PawnIO 2.2.0 с GitHub (3,3 МБ) и открыть его мастер установки? " +
                "Windows запросит права администратора. Установку можно выполнить позже.",
                "Pulse — PawnIO", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            DownloadAndRun();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Pulse установлен. Не удалось завершить установку PawnIO.\n" + ex.Message +
                "\n\nДля повторной попытки откройте «Система» в Pulse или https://pawnio.eu/.",
                "Pulse — PawnIO", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    static void DownloadAndRun()
    {
        var request = (HttpWebRequest)WebRequest.Create(Url);
        request.UserAgent = "Pulse-Setup";
        request.Timeout = request.ReadWriteTimeout = 20000;
        using var response = (HttpWebResponse)request.GetResponse();
        if (response.ResponseUri.Scheme != Uri.UriSchemeHttps || response.StatusCode != HttpStatusCode.OK)
            throw new InvalidDataException("Сервер не подтвердил загрузку.");
        using var stream = response.GetResponseStream();
        var bytes = new byte[Length];
        for (int n = 0; n < Length;)
        {
            int read = stream.Read(bytes, n, Length - n);
            if (read == 0) throw new EndOfStreamException();
            n += read;
        }
        using var hash = SHA256.Create();
        if (stream.ReadByte() != -1 || !string.Equals(BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", ""),
            Digest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Контрольная сумма PawnIO не совпала. Запуск отменён.");

        var file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PawnIO-" + Guid.NewGuid().ToString("N") + ".exe");
        using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            output.Write(bytes, 0, bytes.Length);
        try
        {
            using var locked = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!string.Equals(BitConverter.ToString(hash.ComputeHash(locked)).Replace("-", ""), Digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Файл изменился после загрузки.");
            using var wizard = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, Verb = "runas" });
            wizard.WaitForExit();
            if (wizard.ExitCode != 0 && wizard.ExitCode != 3010 && !Installed())
                throw new InvalidOperationException("Мастер PawnIO завершился с кодом " + wizard.ExitCode);
        }
        finally { File.Delete(file); }
    }
}
