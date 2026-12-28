using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using static Pulse.Installation;

namespace Pulse;

// The bootstrapper extracts this helper beside its payload in a private temporary directory.
// The helper runs outside the installation directory, including during removal.
internal static class SetupSupport
{
    internal static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static readonly string Data = Path.Combine(Local, "PulseMonitor");
    static readonly string Staging = AppDomain.CurrentDomain.BaseDirectory;
    static readonly (Environment.SpecialFolder Folder, string Flag)[] Shortcuts =
    {
        (Environment.SpecialFolder.DesktopDirectory, "Desktop"),
        (Environment.SpecialFolder.Programs, "StartMenu")
    };

    [STAThread]
    static int Main(string[] args)
    {
        bool silent = args.Length >= 3 && args[2] == "silent";
        try
        {
            using var mutex = new Mutex(true, @"Local\PulseMonitor.Setup.13C47B56", out bool owner);
            Require(owner, "Установка или удаление Pulse уже выполняется.");
            var directory = Path.GetFullPath(args[1]).TrimEnd('\\');
            Require(directory.Length > 3 && !directory.StartsWith(@"\\") && directory.Length < 225,
                "Выберите локальную папку с более коротким путём.");
            if (args[0] == "install" && args.Length == 7)
                Install(directory, args[3], args[4], args[5] == "1", args[6] == "1");
            else if (args[0] == "remove" && args.Length == 3)
                Remove(directory, silent);
            else throw new ArgumentException("Запустите мастер установки Pulse.");
            return 0;
        }
        catch (Exception ex)
        {
            if (silent && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "Pulse-Setup-test.log"), ex.ToString());
            if (!silent) MessageBox.Show(ex.Message, "Pulse", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    internal static bool Linked(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    static string LinkPath(Environment.SpecialFolder folder)
    {
        var path = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.Create);
        Require(Path.IsPathRooted(path), "Не удалось найти папку для ярлыка.");
        return Path.Combine(path, "Pulse.lnk");
    }

    static void SetShortcut(Environment.SpecialFolder folder, string exe, bool create, bool owned)
    {
        if (!owned && !create) return;
        string path = LinkPath(folder);
        if (File.Exists(path))
        {
            if (!owned || Linked(path) || !Same(Shortcut.Target(path), exe))
            {
                if (create) throw new IOException("Ярлык уже занят другой программой. Снимите соответствующую галочку или переименуйте ярлык.\n" + path);
                return;
            }
            if (!create) File.Delete(path);
            return;
        }
        if (!create) return;
        Shortcut.Create(path, exe);
        Require(File.Exists(path), "Не удалось создать ярлык " + path);
    }

    static void Install(string directory, string source, string bundle, bool desktop, bool menu)
    {
        Require(!Same(directory, Data) && !directory.StartsWith(Data + @"\", StringComparison.OrdinalIgnoreCase),
            "Нельзя устанавливать Pulse в папку его кэша.");
        using var existing = Registry.CurrentUser.OpenSubKey(RegistryPath);
        bool update = existing != null;
        Require(!update || IsInstalled(directory),
            "Pulse уже установлен. Для переноса удалите предыдущую установку через параметры Windows.");
        var exe = Path.Combine(directory, App);
        var remover = Path.Combine(directory, Remover);
        var created = !Directory.Exists(directory);
        Directory.CreateDirectory(directory);
        Require(!Linked(directory), "Выберите обычную папку, а не ссылку.");
        var requested = new[] { desktop, menu };
        var owned = Shortcuts.Select(s => (existing?.GetValue(s.Flag) as int?) == 1).ToArray();
        var rollback = new Stack<Action>();
        var backups = new List<string>();
        var payload = Path.Combine(Staging, App);
        var version = FileVersionInfo.GetVersionInfo(payload).ProductVersion.Split('+')[0];
        var installerHash = Digest(source);
        var appHash = Digest(payload);
        var removerHash = Digest(Path.Combine(Staging, Remover));
        try
        {
            foreach (var target in new[] { exe, remover })
            {
                if (File.Exists(target))
                {
                    Require(update && !Linked(target) && Digest(target) == existing.GetValue(target == exe ? "AppHash" : "UninstallerHash") as string,
                        "В выбранной папке уже есть другой файл. Выберите отдельную папку.\n" + target);
                    // Windows can sometimes rename a running executable, then cannot remove the backup.
                    try
                    {
                        using var exclusive = File.Open(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    }
                    catch (IOException)
                    {
                        throw new IOException("Закройте все окна Pulse и повторите установку.");
                    }
                    var backup = target + "." + Guid.NewGuid().ToString("N") + ".bak";
                    File.Move(target, backup);
                    backups.Add(backup);
                    rollback.Push(() => File.Move(backup, target));
                }
                File.Copy(Path.Combine(Staging, Path.GetFileName(target)), target, false);
                rollback.Push(() => File.Delete(target));
            }
            for (int i = 0; i < Shortcuts.Length; i++)
            {
                int index = i;
                SetShortcut(Shortcuts[i].Folder, exe, requested[i], owned[i]);
                if (owned[i] != requested[i])
                    rollback.Push(() => SetShortcut(Shortcuts[index].Folder, exe, owned[index], requested[index]));
            }
            var previous = existing?.GetValueNames().ToDictionary(name => name, name => existing.GetValue(name));
            rollback.Push(() =>
            {
                if (previous == null) Registry.CurrentUser.DeleteSubKey(RegistryPath, false);
                else
                {
                    using var restore = Registry.CurrentUser.CreateSubKey(RegistryPath);
                    foreach (var item in previous) restore.SetValue(item.Key, item.Value);
                }
            });
            using var key = Registry.CurrentUser.CreateSubKey(RegistryPath);
            key.SetValue("DisplayName", "Pulse");
            key.SetValue("Publisher", "Pulse");
            key.SetValue("DisplayVersion", version);
            key.SetValue("InstallLocation", directory);
            key.SetValue("DirectoryOwned", created || (existing?.GetValue("DirectoryOwned") as int?) == 1 ? 1 : 0);
            key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            key.SetValue("DisplayIcon", $"\"{exe}\",0");
            key.SetValue("UninstallString", $"\"{remover}\"");
            key.SetValue("QuietUninstallString", $"\"{remover}\" /S");
            key.SetValue("EstimatedSize", (int)((new FileInfo(exe).Length + new FileInfo(remover).Length) / 1024));
            key.SetValue("NoModify", 1);
            key.SetValue("NoRepair", 1);
            key.SetValue("AppHash", appHash);
            key.SetValue("UninstallerHash", removerHash);
            // Keep earlier installers eligible for confirmed cleanup after an update.
            var sources = existing?.GetValue("SetupPaths") as string[] ?? Array.Empty<string>();
            var downloads = existing?.GetValue("DownloadHashes") as string[] ?? Array.Empty<string>();
            key.SetValue("SetupPaths", sources.Append(source).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            key.SetValue("DownloadHashes", downloads.Append(appHash).Append(installerHash).Distinct().ToArray());
            var oldBundles = existing?.GetValue("Bundles") as string[] ?? Array.Empty<string>();
            key.SetValue("Bundles", oldBundles.Append(bundle).Distinct().ToArray());
            for (int i = 0; i < Shortcuts.Length; i++) key.SetValue(Shortcuts[i].Flag, requested[i] ? 1 : 0);
        }
        catch
        {
            while (rollback.Count > 0) try { rollback.Pop()(); } catch (Exception) { }
            if (created) DeleteIfEmpty(directory);
            throw;
        }
        foreach (var backup in backups) File.Delete(backup);
    }

    internal static void DeleteIfEmpty(string directory)
    {
        if (Directory.Exists(directory) && !Linked(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
            Directory.Delete(directory);
    }

    static void Remove(string directory, bool silent)
    {
        Require(IsInstalled(directory) && !Linked(directory), "Путь к установленной копии Pulse не подтверждён. Файлы не удалены.");
        var exe = Path.Combine(directory, App);
        bool directoryOwned;
        using (var key = Registry.CurrentUser.OpenSubKey(RegistryPath))
        {
            Require(!File.Exists(exe) || (!Linked(exe) && Digest(exe) == key.GetValue("AppHash") as string),
                "Файл Pulse.exe был заменён. Удаление остановлено, чтобы сохранить ваши данные.");
            directoryOwned = (key.GetValue("DirectoryOwned") as int?) == 1;
            // Give the dashboard time to close and flush WebView2. Do not terminate user processes.
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (File.Exists(exe))
                    {
                        using var exclusive = File.Open(exe, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    }
                    Cleanup.ProfilesAndCache(key);
                    File.Delete(exe);
                    break;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    if (attempt >= 39) throw new IOException("Закройте все окна Pulse и повторите удаление.\n" + ex.Message);
                    Thread.Sleep(250);
                }
            }
            foreach (var item in Shortcuts)
                if ((key.GetValue(item.Flag) as int?) == 1) SetShortcut(item.Folder, exe, false, true);
            if (!silent) Cleanup.OfferDownloads(key, directory);
            File.Delete(Path.Combine(directory, Remover));
        }
        Registry.CurrentUser.DeleteSubKey(RegistryPath, false);
        const string preferences = @"Software\PulseMonitor";
        using (var settings = Registry.CurrentUser.OpenSubKey(preferences, true))
        {
            if (settings != null)
            {
                settings.DeleteValue("Preferences", false);
                settings.DeleteValue("TuningProfile", false);
                if (settings.ValueCount == 0 && settings.SubKeyCount == 0)
                    Registry.CurrentUser.DeleteSubKey(preferences, false);
            }
        }
        if (directoryOwned) DeleteIfEmpty(directory);
    }
}
