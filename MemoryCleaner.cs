using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Pulse;

internal sealed record MemoryCleanResult(bool Success, string Message);

internal static class MemoryCleaner
{
    static int busy;
    const uint QueryLimitedInformation = 0x1000, SetQuota = 0x0100, TokenQuery = 0x0008;

    // Called only after explicit user confirmation. Windows decides which pages can be reclaimed.
    internal static Task<MemoryCleanResult> CleanAsync() => Task.Run(async () =>
    {
        if (!OperatingSystem.IsWindows())
            return new MemoryCleanResult(false, "Очистка ОЗУ доступна только в Windows.");
        if (Interlocked.Exchange(ref busy, 1) != 0)
            return new MemoryCleanResult(false, "Очистка ОЗУ уже выполняется.");
        try
        {
            using var self = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
            if (self.IsSystem || self.User is not { } user ||
                !ProcessIdToSessionId((uint)Environment.ProcessId, out uint session))
                return new MemoryCleanResult(false, "Не удалось проверить учётную запись Windows.");

            var windows = new List<(uint Id, nint Window, bool Minimized)>();
            bool scanned = EnumWindows((window, _) =>
            {
                if (IsWindowVisible(window) && GetWindowThreadProcessId(window, out uint id) != 0)
                    windows.Add((id, window, IsIconic(window)));
                return true;
            }, 0);

            var before = AvailableMiB();
            if (before == null) return new MemoryCleanResult(false, "Не удалось измерить доступную память.");
            int trimmed = 0;
            if (scanned)
            {
                foreach (var (id, window) in MinimizedOnly(windows))
                {
                    if (id == Environment.ProcessId) continue;
                    try
                    {
                        if (TryTrim(id, window, session, user)) trimmed++;
                    }
                    catch (Exception ex) { Debug.WriteLine(ex.Message); } // Window closed or access denied.
                }
            }
            bool pulse = TrimSelf();
            if (!pulse && trimmed == 0)
                return new MemoryCleanResult(false, "Windows не удалось сократить использование ОЗУ.");
            await Task.Delay(350).ConfigureAwait(false);
            return new MemoryCleanResult(true, Summary(before.Value, AvailableMiB(), trimmed, pulse));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            return new MemoryCleanResult(false, "Не удалось завершить очистку ОЗУ.");
        }
        finally { Volatile.Write(ref busy, 0); }
    });

    // A program with a second, non-minimized window may still be in use.
    internal static IEnumerable<(uint Id, nint Window)> MinimizedOnly(
        IEnumerable<(uint Id, nint Window, bool Minimized)> windows) =>
        windows.GroupBy(w => w.Id).Where(g => g.Key > 0 && g.All(w => w.Minimized))
            .Select(g => (g.Key, g.First().Window));

    [SupportedOSPlatform("windows")]
    internal static bool TryTrim(uint id, nint window, uint session, SecurityIdentifier user)
    {
        // Keep one handle from identity verification through the working-set request.
        using var process = OpenProcess(QueryLimitedInformation | SetQuota, false, id);
        if (process.IsInvalid || !ProcessIdToSessionId(id, out uint target) || target != session ||
            !IsProcessCritical(process, out bool critical) || critical) return false;

        if (!OpenProcessToken(process, TokenQuery, out var token)) return false;
        using (token)
        using (var identity = new WindowsIdentity(token.DangerousGetHandle()))
            if (identity.User is not { } ownerSid || !user.Equals(ownerSid)) return false;

        var system = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var path = new StringBuilder(1024);
        int size = path.Capacity;
        if (system.Length == 0 || !QueryFullProcessImageNameW(process, 0, path, ref size) ||
            path.ToString().StartsWith(system + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return false;

        // A minimized window can be restored while we check the process.
        GetWindowThreadProcessId(GetForegroundWindow(), out uint foreground);
        return foreground != id && GetWindowThreadProcessId(window, out uint owner) != 0 &&
            owner == id && IsIconic(window) && K32EmptyWorkingSet(process);
    }

    internal static bool TrimSelf()
    {
        using var self = Process.GetCurrentProcess();
        return K32EmptyWorkingSet(self.SafeHandle);
    }

    // Global available RAM also changes for unrelated reasons. Report observations, never a promised gain.
    internal static string Summary(ulong before, ulong? after, int others, bool pulse)
    {
        var scope = others == 0 ? "Только Pulse" : $"Обработано приложений — {others + (pulse ? 1 : 0)}";
        if (after == null) return $"{scope}. Повторный замер недоступен.";
        var ru = CultureInfo.GetCultureInfo("ru-RU");
        return $"Доступно {before.ToString("N0", ru)} → {after.Value.ToString("N0", ru)} МБ · {scope}";
    }

    internal static ulong? AvailableMiB()
    {
        var memory = new Memory { Size = (uint)Marshal.SizeOf<Memory>() };
        return GlobalMemoryStatusEx(ref memory) ? memory.Available / (1024 * 1024) : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Memory
    {
        public uint Size, Load;
        public ulong Total, Available, Swap, FreeSwap, Virtual, FreeVirtual, Extended;
    }

    delegate bool WindowCallback(nint window, nint data);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback, nint data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint id);
    [DllImport("kernel32.dll")] static extern bool ProcessIdToSessionId(uint id, out uint session);
    [DllImport("kernel32.dll")] static extern SafeProcessHandle OpenProcess(uint rights, bool inherit, uint id);
    [DllImport("kernel32.dll")] static extern bool IsProcessCritical(SafeProcessHandle process, out bool critical);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, StringBuilder path, ref int size);
    [DllImport("advapi32.dll")]
    static extern bool OpenProcessToken(SafeProcessHandle process, uint rights, out SafeAccessTokenHandle token);
    [DllImport("kernel32.dll")] static extern bool K32EmptyWorkingSet(SafeProcessHandle process);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory data);
}
