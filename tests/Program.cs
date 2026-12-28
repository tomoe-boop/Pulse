using Pulse;

int checks = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    checks++;
}

static Reading T(string group, string name, double? value, string id = "") =>
    new(id, group, "Test device", name, "Temperature", value);
static Reading Dimm(int slot, int channel, string name, double? value) =>
    T("ram", name, value, $"/memory/dimm/{slot}/temperature/{channel}");

Reading[] limits = [
    Dimm(0, 1, "Temperature Sensor Resolution", 0.5), Dimm(0, 2, "Thermal Sensor Low Limit", 0),
    Dimm(0, 3, "Thermal Sensor High Limit", 85), Dimm(0, 4, "Thermal Sensor Critical Low Limit", -2),
    Dimm(0, 5, "Thermal Sensor Critical High Limit", 100)
];
Check(!limits.Any(Temperatures.IsMeasurement), "SPD configuration must not appear as live temperatures");
Check(Temperatures.Ram(limits) == null, "Only limits");
Check(Temperatures.Ram([.. limits, Dimm(0, 0, "DIMM #0", 37), Dimm(1, 0, "DIMM #1", 42.5)])?.value == 42.5, "Hottest live DIMM");
Check(Temperatures.Ram([Dimm(1, 2, "DIMM #1", 93)]) == null, "Reserved SPD index");
Check(Temperatures.Ram([T("gpu", "GPU Memory", 75), T("board", "VRM", 62), T("board", "DRAM MOS", 60)]) == null, "Never confuse graphics or power sensors with RAM");
Check(Temperatures.Ram([T("board", "DIMM A1", 33), T("board", "DIMM B1", 39)])?.value == 39, "Named motherboard memory channels");
Check(Temperatures.Ram([T("board", "DIMM A1", 53), Dimm(0, 0, "DIMM #0", 36)])?.value == 36, "SPD takes precedence over board");
Check(Temperatures.Cpu([T("cpu", "CPU Package", 43), T("cpu", "P-Core #1", 55)])?.value == 43, "Intel package first");
Check(Temperatures.Cpu([T("cpu", "E-Core #2", 43), T("cpu", "P-Core #1", 55), T("cpu", "Core #1 Distance to TjMax", 88)])?.value == 55, "Ignore headroom");
Check(Temperatures.Cpu([T("cpu", "Core (Tctl/Tdie)", 49), T("cpu", "CCD1 (Tdie)", 61)])?.value == 49, "AMD die first");
Check(Temperatures.Cpu([T("cpu", "CCD1 (Tdie)", 61), T("cpu", "CCD2 (Tdie)", 63)])?.value == 63, "AMD CCD fallback");
Check(Temperatures.Cpu([T("cpu", "CPU Package", null), T("board", "CPU (PECI)", 33)])?.value == 33, "Named board sensor");
Check(Temperatures.Cpu([T("cpu", "CPU Package", double.NaN), T("board", "CPU VRM", 44), T("board", "System", 45), T("gpu", "GPU Core", 60)]) == null, "No unrelated temperatures");
Check(Temperatures.Cpu([T("cpu", "Core Max", float.MinValue), T("cpu", "Distance to TjMax", 81)]) == null, "Invalid values");
Check(Temperatures.FromMonitor("LHM", "/intelcpu/0/temperature/1", "CPU Package", 51)?.group == "cpu", "External CPU");
Check(Temperatures.FromMonitor("LHM", "/memory/dimm/0/temperature/0", "DIMM #0", 44)?.group == "ram", "External DIMM");
Check(Temperatures.FromMonitor("LHM", "/gpu/0/temperature/1", "GPU Memory", 75) == null, "Ignore VRAM via WMI");
Check(Temperatures.FromMonitor("LHM", "/memory/dimm/0/temperature/3", "Thermal Sensor High Limit", 90) == null, "Ignore WMI limits");
Check(DriverStatus.Classify(0, false, null).state == "ready", "Device available without uninstall metadata");
Check(DriverStatus.Classify(2, false, null).state == "missing", "No driver");
Check(DriverStatus.Classify(3, true, null).state == "inactive", "Registered but no device");
Check(DriverStatus.Classify(0, true, "1.5.0").state == "outdated", "Legacy version");
Check(DriverStatus.Classify(32, false, null).state == "unknown", "A busy device isn't missing");
var denied = DriverStatus.Classify(5, false, null);
Check(denied.state == "denied", "Don't report access denied as missing");
Check(SensorHelp.Describe(denied, false, false, false, false, false).elevate, "UAC action when necessary");
Check(!SensorHelp.Describe(denied, true, false, false, false, false).elevate, "Don't ask admins to elevate");
Check(!SensorHelp.Describe(denied, false, true, true, false, false).elevate, "No prompts for working sensors");
var ready = DriverStatus.Classify(0, true, "2.2.0");
Check(!SensorHelp.Describe(ready, true, true, false, false, false).download, "Missing thermal sensor does not imply missing driver");
Check(SensorHelp.Describe(ready, true, false, false, false, true).hint.Contains("Перезапустите"), "Installation during monitoring");
#if WINDOWS
// Exercise the real Windows APIs even when a hosted VM exposes no physical temperature channels.
using (var sensors = new Sensors())
{
    sensors.Open();
    var snapshot = System.Text.Json.JsonSerializer.SerializeToElement(sensors.Read());
    var state = snapshot.GetProperty("driver").GetProperty("state").GetString();
    Check(state is "ready" or "missing" or "denied" or "inactive" or "outdated", "Windows driver probe");
    Check(snapshot.GetProperty("ramLoad").GetDouble() is >= 0 and <= 100, "Windows RAM usage");
    Check(snapshot.GetProperty("help").GetProperty("hint").GetString()?.Length > 0, "Driver instructions in snapshot");
    Console.WriteLine($"Windows snapshot OK. PawnIO state = {state}");
}
#endif
Console.WriteLine($"{checks} temperature selection and driver checks passed");

var minimized = MemoryCleaner.MinimizedOnly([
    (0, 1, true), (11, 2, true), (11, 3, false), (12, 4, true), (12, 5, true), (13, 6, false)
]).ToArray();
Check(minimized.Length == 1 && minimized[0].Id == 12, "Only wholly minimized apps once each");
Check(!MemoryCleaner.MinimizedOnly([]).Any(), "No windows to trim");
Check(MemoryCleaner.Summary(500, 300, 0, true).Contains("500 → 300 МБ · Только Pulse"),
    "Never report a gain if available RAM fell");
Check(MemoryCleaner.Summary(300, 500, 1, true).EndsWith("— 2"), "Pulse counted once");
Check(MemoryCleaner.Summary(300, null, 2, false).Contains("недоступен"), "Do not invent an unavailable reading");
#if WINDOWS
var prefs = new Preferences("plum", false, "F", 2000);
Check(Preferences.Parse(prefs.ToJson()) == prefs, "Restore validated preferences");
Check(Preferences.Parse((prefs with { Rate = 1 }).ToJson()) == null, "Reject unknown rates");
Check(Preferences.Parse((prefs with { Theme = "<script>" }).ToJson()) == null, "Reject invalid themes");
Check(Preferences.Parse("broken") == null, "Invalid registry data");
Console.WriteLine("Settings serialization checks passed");
// Never touch another application on the test machine.
Check(MemoryCleaner.AvailableMiB().HasValue, "Windows available RAM before trimming");
Check(MemoryCleaner.TrimSelf(), "Trim the test process only");
Check(MemoryCleaner.AvailableMiB().HasValue, "Windows available RAM after trimming");
using (var owner = System.Security.Principal.WindowsIdentity.GetCurrent())
using (var self = System.Diagnostics.Process.GetCurrentProcess())
using (var window = new Form { Text = "Pulse RAM test", ShowInTaskbar = false, WindowState = FormWindowState.Minimized })
{
    window.Show();
    Application.DoEvents();
    bool TrimTestWindow(uint session) => MemoryCleaner.TryTrim((uint)self.Id, window.Handle, session, owner.User!);
    Check(!TrimTestWindow(uint.MaxValue), "Skip a different Windows session");
    Check(TrimTestWindow((uint)self.SessionId), "Trim the minimized test app with owner and session checks");
    window.WindowState = FormWindowState.Normal;
    Check(!TrimTestWindow((uint)self.SessionId), "Skip a restored window");
    Console.WriteLine("Windows minimized and restored window checks passed");
}
#else
Check(!MemoryCleaner.CleanAsync().GetAwaiter().GetResult().Success, "Non-Windows guard");
#endif
Console.WriteLine("Memory cleanup checks passed");
