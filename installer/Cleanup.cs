using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;
using static Pulse.Installation;
using static Pulse.SetupSupport;

namespace Pulse;

internal static class Cleanup
{
    // Fingerprints of the previous portable builds and distribution archives. Never match by name alone.
    static readonly string[] Portable = {
        "a7a7e59a8978ea417c6fb653d7ebbc9e06e75803a2be08fde337ba3e606e03cb",
        "27dad4466c2271d21ffaa6f4c335e7ac8c32ea648c67e3c65bab6f6250a2e0d5",
        "e5b610023b8ca28571e58384379dc634d4385535f5d08d6b33ffb611e503fec6"
    };
    static readonly string[] Packages = {
        "2a0b6349547baf4234c2551760c43df4958626b11ec0f2747114216c27bfcb28",
        "707e0b207316152fb5d5b42d12fec9de4d15c4feb6e67e5ee07cc5e93503e9c6",
        "fdd6246a42ff74a305b45994f6a5a7567348b0a0295f946e556940eb4a673e8a",
        "4a79206871457cf71e271c948b1e9ab2a989b442e22c8c92ecd681aa1214daaf",
        "fcbba352fc11de13f28b090dc25992f2728e6dfa16fc315b91ec4c78a66b37c2"
    };

    [DllImport("shell32.dll", PreserveSig = false)]
    static extern void SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags,
        IntPtr token, [MarshalAs(UnmanagedType.LPWStr)] out string path);

    static bool IsPackage(string path, HashSet<string> expected)
    {
        using var file = File.OpenRead(path);
        using var archive = new ZipArchive(file, ZipArchiveMode.Read);
        if (archive.Entries.Count != 1) return false;
        var entry = archive.Entries[0];
        if (!entry.FullName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || entry.Length > 100 * 1024 * 1024) return false;
        using var data = entry.Open();
        using var sha = SHA256.Create();
        return expected.Contains(BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant());
    }

    internal static void OfferDownloads(RegistryKey key, string directory)
    {
        var known = new HashSet<string>(Portable);
        known.UnionWith(key.GetValue("DownloadHashes") as string[] ?? Array.Empty<string>());
        var matches = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Inspect(string path)
        {
            if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) || path.StartsWith(@"\\") ||
                Same(path, Path.Combine(directory, App)) || Same(path, Path.Combine(directory, Remover))) return;
            try
            {
                if (matches.ContainsKey(path) || !File.Exists(path) || Linked(path) || new FileInfo(path).Length > 110 * 1024 * 1024) return;
                var ext = Path.GetExtension(path);
                if (!Same(ext, ".exe") && !Same(ext, ".zip")) return;
                var hash = Digest(path);
                if (known.Contains(hash) || Packages.Contains(hash) || (Same(ext, ".zip") && IsPackage(path, known)))
                    matches[path] = hash;
            }
            catch (Exception) { /* An unknown, locked or invalid download is left untouched. */ }
        }
        foreach (var source in key.GetValue("SetupPaths") as string[] ?? Array.Empty<string>()) Inspect(source);
        try
        {
            SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out string downloads);
            if (!downloads.StartsWith(@"\\") && !Linked(downloads))
            {
                foreach (var file in Directory.EnumerateFiles(downloads, "Pulse*")) Inspect(file);
                foreach (var folder in Directory.EnumerateDirectories(downloads, "Pulse*"))
                    if (!Linked(folder))
                        foreach (var file in Directory.EnumerateFiles(folder, "Pulse*.exe")) Inspect(file);
            }
        }
        catch (Exception) { /* Downloads may have been redirected or may be inaccessible. */ }

        if (matches.Count == 0) return;
        foreach (var group in matches.Select((entry, index) => (entry, index)).GroupBy(x => x.index / 6))
        {
            var list = string.Join("\n", group.Select(x => x.entry.Key));
            if (MessageBox.Show("Также удалить эти проверенные копии Pulse и установочные файлы?\n\n" +
                    list + "\n\n«Нет» сохранит эти файлы и продолжит удаление приложения.",
                    "Загрузки Pulse", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) continue;
            foreach (var item in group)
            {
                try
                {
                    if (!Linked(item.entry.Key) && Digest(item.entry.Key) == item.entry.Value)
                        File.Delete(item.entry.Key);
                }
                catch (Exception)
                {
                    MessageBox.Show("Не удалось удалить файл. Возможно, он открыт.\n" + item.entry.Key, "Pulse");
                }
            }
        }
    }

    static void ClearCache(string path)
    {
        if (!Directory.Exists(path) || Linked(path)) return;
        // Never follow directory junctions, symbolic links or cloud placeholders.
        foreach (var entry in Directory.EnumerateFileSystemEntries(path))
        {
            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
            if ((attributes & FileAttributes.Directory) != 0) ClearCache(entry);
            else File.Delete(entry);
        }
        DeleteIfEmpty(path);
    }

    internal static void ProfilesAndCache(RegistryKey key)
    {
        if (Directory.Exists(Data) && !Linked(Data))
        {
            ClearCache(Path.Combine(Data, "WebView2"));
            ClearCache(Path.Combine(Data, "WebView2-Admin"));
            DeleteIfEmpty(Data);
        }

        // Restrict .NET cleanup to the exact bundle IDs of Pulse builds. Other apps also use .net.
        var root = Path.Combine(Path.GetTempPath(), ".net");
        var cache = Path.Combine(root, "Pulse");
        if (!Directory.Exists(cache) || Linked(root) || Linked(cache)) return;
        var installed = key.GetValue("Bundles") as string[] ?? Array.Empty<string>();
        foreach (var bundle in installed.Concat(new[] { "L6YmAIgeJPJT", "0qkibPDiahyD", "JwWLt0HjHiw1" }))
            if (Regex.IsMatch(bundle, @"\A[A-Za-z0-9_+-]{12}\z")) ClearCache(Path.Combine(cache, bundle));
        DeleteIfEmpty(cache);
    }
}
