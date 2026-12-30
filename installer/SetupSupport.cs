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
        if (args.Length == 1 && args[0] == "pawnio") { PawnIo.Offer(); CpuSetup.Offer(); return 0; }
        try
        {
            using var mutex = new Mutex(true, @"Local\PulseMonitor.Setup.13C47B56", out bool owner);
            Require(owner, "Установка или удаление Pulse уже выполняется.");
            var directory = Path.GetFullPath(args[1]).TrimEnd('\\');
            Require(directory.Length > 3 && !directory.StartsWith(@"\\") && directory.Length < 225,
                "Выберите локальную папку с более коротким путём.");
            if (args[0] == "install" && args.Length == 7)
                Install(directory, args[3], args[4], args[5] == "1", args[6] == "1", silent);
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

    // A registration can outlive either executable. It locates the previous install,
    // but every existing file must still be verified independently.
    static string PreviousDirectory(RegistryKey key)
    {
        string path = (key?.GetValue("InstallLocation") as string)?.Trim().Trim('"');
        if (string.IsNullOrEmpty(path) || path.Length < 4 || path[1] != ':' || path[2] != '\\') return null;
        try
        {
            path = Path.GetFullPath(path).TrimEnd('\\');
            return path.Length > 3 && path.Length < 225 ? path : null;
        }
        catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is IOException)
        {
            return null;
        }
    }

    static void Install(string directory, string source, string bundle, bool desktop, bool menu, bool silent)
    {
        Require(!Same(directory, Data) && !directory.StartsWith(Data + @"\", StringComparison.OrdinalIgnoreCase),
            "Нельзя устанавливать Pulse в папку его кэша.");
        using var existing = Registry.CurrentUser.OpenSubKey(RegistryPath);
        var prior = PreviousDirectory(existing);
        bool inPlace = Same(directory, prior);
        bool moving = prior != null && !inPlace;
        bool priorOwned = (existing?.GetValue("DirectoryOwned") as int?) == 1;
        string priorExe = prior == null ? null : Path.Combine(prior, App);
        var exe = Path.Combine(directory, App);
        var remover = Path.Combine(directory, Remover);
        var requested = new[] { desktop, menu };
        var rollback = new Stack<Action>();
        var backups = new List<string>();
        var payload = Path.Combine(Staging, App);
        var version = FileVersionInfo.GetVersionInfo(payload).ProductVersion.Split('+')[0];
        // Repeat the check under the setup mutex, including /D moves and silent runs.
        if (priorExe != null && File.Exists(priorExe))
        {
            var incoming = Version.Parse(version);
            if (Version.TryParse(existing.GetValue("DisplayVersion") as string, out var registered))
                Require(registered <= incoming, "Установлена более новая версия Pulse. Обновление отменено.");
            if (!Linked(priorExe) && Same(Digest(priorExe),existing.GetValue("AppHash") as string))
            {
                string product = FileVersionInfo.GetVersionInfo(priorExe).ProductVersion;
                if (Version.TryParse(product?.Split('+')[0], out var installed))
                    Require(installed <= incoming, "На диске уже есть более новая версия Pulse.");
            }
        }
        var installerHash = Digest(source);
        var appHash = Digest(payload);
        var removerHash = Digest(Path.Combine(Staging, Remover));

        string ExpectedHash(string name) =>
            existing?.GetValue(name == App ? "AppHash" : "UninstallerHash") as string;

        // Rename on the same volume so rollback also works for a move between drives.
        // Unknown files in a registered folder may only be set aside with consent.
        void Stage(string path, bool keep = false)
        {
            string backup = path + "." + Guid.NewGuid().ToString("N") + ".bak";
            if (keep)
            {
                Require(!silent && MessageBox.Show(
                    "Этот файл отличается от установленной копии Pulse:\n" + path +
                    "\n\nСохранить его рядом под именем\n" + Path.GetFileName(backup) +
                    "\nи восстановить Pulse? При отказе установка будет отменена.",
                    "Восстановление Pulse", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes,
                    "Файл не изменён. Выберите другую папку для установки.\n" + path);
            }
            try
            {
                // A running image can be renamed on Windows but cannot then be deleted.
                using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                throw new IOException("Завершите Pulse, включая значок в трее, и повторите установку.\n" + path);
            }
            File.Move(path, backup);
            rollback.Push(() => File.Move(backup, path));
            if (!keep) backups.Add(backup);
        }

        // Snapshot candidates before creating any files. Two spellings of a path
        // (e.g. a short DOS alias) must never result in staging a newly copied file.
        var oldFiles = new List<string>();
        if (moving && Directory.Exists(prior) && !Linked(prior))
        {
            foreach (var name in new[] { App, Remover })
            {
                string path = Path.Combine(prior, name);
                if (File.Exists(path) && !Linked(path)) oldFiles.Add(path);
            }
        }
        bool created = !Directory.Exists(directory);
        bool relocated = false;
        Directory.CreateDirectory(directory);
        Require(!Linked(directory), "Выберите обычную папку, а не ссылку.");
        try
        {
            foreach (var name in new[] { App, Remover })
            {
                var target = Path.Combine(directory, name);
                if (File.Exists(target))
                {
                    Require(!Linked(target), "Вместо файла обнаружена ссылка. Выберите другую папку.\n" + target);
                    var digest = Digest(target);
                    bool matches = Same(digest, ExpectedHash(name));
                    // Also support a user who manually moved the registered files.
                    Require(inPlace || (moving && matches && !File.Exists(Path.Combine(prior, name))),
                        "В выбранной папке уже есть другой файл. Выберите отдельную папку.\n" + target);
                    Stage(target, keep: !matches);
                }
                File.Copy(Path.Combine(Staging, name), target, false);
                rollback.Push(() => File.Delete(target));
            }

            // Retarget only our own shortcuts. Back up the original .lnk, including
            // any user-customised properties, until the registration has committed.
            for (int i = 0; i < Shortcuts.Length; i++)
            {
                bool owned = (existing?.GetValue(Shortcuts[i].Flag) as int?) == 1;
                if (!owned && !requested[i]) continue;
                var path = LinkPath(Shortcuts[i].Folder);
                if (File.Exists(path))
                {
                    var target = owned && !Linked(path) ? Shortcut.Target(path) : null;
                    if (string.IsNullOrEmpty(target) || (!Same(target, priorExe) && !Same(target, exe)))
                    {
                        Require(!requested[i], "Ярлык уже занят другой программой. Снимите соответствующую галочку или переименуйте ярлык.\n" + path);
                        continue;
                    }
                    if (requested[i] && Same(target, exe)) continue;
                    Stage(path);
                }
                if (!requested[i]) continue;
                Shortcut.Create(path, exe);
                rollback.Push(() => File.Delete(path));
                Require(File.Exists(path), "Не удалось создать ярлык " + path);
            }

            // Never run the previous uninstaller: it would erase settings, profiles
            // and caches. Leave unrecognised files and the user's reports in place.
            foreach (var path in oldFiles)
            {
                if (!File.Exists(path) || Linked(path) || !Same(Digest(path), ExpectedHash(Path.GetFileName(path)))) continue;
                Stage(path);
                relocated = true;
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
            key.SetValue("DirectoryOwned", created || (inPlace && priorOwned) ? 1 : 0);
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
        // A locked backup or an open old directory must not invalidate a committed installation.
        foreach (var backup in backups)
        {
            try { File.Delete(backup); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                if (!silent) MessageBox.Show("Pulse установлен. Не удалось удалить резервную копию:\n" + backup, "Pulse");
            }
        }
        if (relocated && priorOwned)
        {
            try { DeleteIfEmpty(prior); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Debug.WriteLine(ex.Message); }
        }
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
            {
                if ((key.GetValue(item.Flag) as int?) != 1) continue;
                var path = LinkPath(item.Folder);
                if (File.Exists(path) && !Linked(path) && Same(Shortcut.Target(path), exe)) File.Delete(path);
            }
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
                settings.DeleteValue("VerifiedProfile", false);
                if (settings.ValueCount == 0 && settings.SubKeyCount == 0)
                    Registry.CurrentUser.DeleteSubKey(preferences, false);
            }
        }
        if (directoryOwned) DeleteIfEmpty(directory);
    }
}
