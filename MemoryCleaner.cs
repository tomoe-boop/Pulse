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
    internal static Task<MemoryCleanResult> CleanAsync(bool expanded = false) => Task.Run(async () =>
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

            var windows = Windows();
            var roots = MinimizedOnly(windows).Where(w => w.Id != Environment.ProcessId).ToArray();
            long snapshotTime = DateTime.UtcNow.ToFileTimeUtc();
            var children = expanded && roots.Length > 0 ? ChildProcesses() : [];
            var before = AvailableMiB();
            if (before == null) return new MemoryCleanResult(false, "Не удалось измерить доступную память.");
            int trimmed = 0, helpers = 0;
            foreach (var (id, window) in roots)
            {
                try
                {
                    if (TryTrim(id,window,session,user,children,out int count,snapshotTime)) trimmed++;
                    helpers += count;
                }
                catch (Exception ex) { Debug.WriteLine(ex.Message); }
            }
            bool pulse = TrimSelf();
            if (!pulse && trimmed == 0 && helpers == 0)
                return new MemoryCleanResult(false, "Windows не удалось сократить использование ОЗУ.");
            await Task.Delay(700).ConfigureAwait(false);
            return new MemoryCleanResult(true, Summary(before.Value, AvailableMiB(), trimmed, pulse,helpers));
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

    static List<(uint Id,nint Window,bool Minimized)> Windows()
    {
        var windows = new List<(uint,nint,bool)>();
        bool scanned = EnumWindows((window, _) =>
        {
            if (IsWindowVisible(window) && GetWindowThreadProcessId(window, out uint id) != 0)
                windows.Add((id,window,IsIconic(window)));
            return true;
        },0);
        return scanned ? windows : [];
    }

    // Only direct, windowless children of the same executable (e.g. browser
    // renderers). A parent PID alone is not proof of process identity.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ProcessEntry
    {
        public uint Size, Usage, Id;
        public nuint Heap;
        public uint Module, Threads, Parent;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string Name;
    }

    internal static Dictionary<uint,List<uint>> ChildProcesses()
    {
        Dictionary<uint,List<uint>> result = [];
        using var snapshot = CreateToolhelp32Snapshot(2,0); // TH32CS_SNAPPROCESS
        ProcessEntry item = new() { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
        if (snapshot.IsInvalid || !Process32FirstW(snapshot,ref item)) return result;
        do
        {
            if (item.Parent == 0 || item.Id == item.Parent || item.Id == Environment.ProcessId) continue;
            if (!result.TryGetValue(item.Parent,out var list)) result[item.Parent] = list = [];
            list.Add(item.Id);
        } while (Process32NextW(snapshot,ref item));
        return result;
    }

    [SupportedOSPlatform("windows")]
    static string? VerifiedPath(SafeProcessHandle process,uint id,uint session,SecurityIdentifier user)
    {
        if (process.IsInvalid || !ProcessIdToSessionId(id,out uint target) || target != session ||
            !IsProcessCritical(process,out bool critical) || critical ||
            !OpenProcessToken(process,TokenQuery,out var token)) return null;
        using (token)
        using (var identity = new WindowsIdentity(token.DangerousGetHandle()))
            if (identity.User is not { } sid || !user.Equals(sid)) return null;

        var system = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var path = new StringBuilder(1024);
        int size = path.Capacity;
        if (system.Length == 0 || !QueryFullProcessImageNameW(process,0,path,ref size)) return null;
        var file = path.ToString();
        return file.StartsWith(system + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) ? null : file;
    }

    internal static bool MatchesChild(string root, string? file, long start, long childStart, long snapshotTime) =>
        start > 0 && childStart >= start && childStart <= snapshotTime &&
        string.Equals(root,file,StringComparison.OrdinalIgnoreCase);

    static bool StillMinimized(uint id, nint window, uint child = 0)
    {
        GetWindowThreadProcessId(GetForegroundWindow(),out uint foreground);
        if (foreground == id || (child != 0 && foreground == child)) return false;
        // Recheck all windows, including windows opened since the first scan.
        return EnumWindows((h,_) =>
        {
            if (!IsWindowVisible(h) || GetWindowThreadProcessId(h,out uint pid) == 0) return true;
            return (child == 0 || pid != child) && (pid != id || IsIconic(h));
        },0) && GetWindowThreadProcessId(window,out uint owner) != 0 &&
            owner == id && IsWindowVisible(window) && IsIconic(window);
    }

    [SupportedOSPlatform("windows")]
    internal static bool TryTrim(uint id,nint window,uint session,SecurityIdentifier user) =>
        TryTrim(id,window,session,user,[],out _);

    [SupportedOSPlatform("windows")]
    internal static bool TryTrim(uint id,nint window,uint session,SecurityIdentifier user,
        Dictionary<uint,List<uint>> children,out int helpers, long snapshotTime = 0)
    {
        helpers = 0;
        using var root = OpenProcess(QueryLimitedInformation | SetQuota,false,id);
        var path = VerifiedPath(root,id,session,user);
        if (path == null || !StillMinimized(id,window)) return false;
        bool trimmed = K32EmptyWorkingSet(root);
        if (!children.TryGetValue(id,out var candidates) || !GetProcessTimes(root,out long start,out _,out _,out _))
            return trimmed;
        foreach (var pid in candidates)
        {
            using var child = OpenProcess(QueryLimitedInformation | SetQuota,false,pid);
            var file = VerifiedPath(child,pid,session,user);
            if (file == null || !GetProcessTimes(child,out long created,out _,out _,out _) ||
                !MatchesChild(path,file,start,created,snapshotTime) || !StillMinimized(id,window,pid)) continue;
            if (K32EmptyWorkingSet(child)) helpers++;
        }
        return trimmed;
    }

    internal static bool TrimSelf()
    {
        using var self = Process.GetCurrentProcess();
        return K32EmptyWorkingSet(self.SafeHandle);
    }

    // Global available RAM also changes for unrelated reasons. Report observations, never a promised gain.
    internal static string Summary(ulong before, ulong? after, int others, bool pulse, int helpers = 0)
    {
        var scope = others == 0 ? "Только Pulse" : $"Обработано приложений — {others + (pulse ? 1 : 0)}";
        if (helpers > 0) scope = $"Приложений — {others + (pulse ? 1 : 0)}, дочерних процессов — {helpers}";
        if (after == null) return $"{scope}. Повторный замер недоступен.";
        var ru = CultureInfo.GetCultureInfo("ru-RU");
        long delta = (long)after.Value - (long)before;
        var change = delta == 0 ? "Без изменения" : $"Изменение {delta.ToString("+#,0;-#,0",ru)} МБ";
        return $"{change}. Доступно {before.ToString("N0", ru)} → {after.Value.ToString("N0", ru)} МБ · {scope}";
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

    [DllImport("kernel32.dll")] static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags,uint id);
    [DllImport("kernel32.dll",ExactSpelling=true)] static extern bool Process32FirstW(SafeFileHandle h,ref ProcessEntry item);
    [DllImport("kernel32.dll",ExactSpelling=true)] static extern bool Process32NextW(SafeFileHandle h,ref ProcessEntry item);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(SafeProcessHandle h,out long created,out long exit,out long kernel,out long user);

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
