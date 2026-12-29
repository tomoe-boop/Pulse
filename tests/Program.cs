using Pulse;
using System.Text.Json;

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

var fields = TuningProfile.Fields;
Check(fields.Count(f => f.Group == "gpu") == 6 && fields.Count(f => f.Group == "cpu") == 4 &&
    fields.Count(f => f.Group == "ram") == 3, "Tuning controls per device");
Check(fields.Single(f => f.Unit == "°C").Id == "gpuTempLimit", "Only the GPU has a temperature limit");
Check(fields.Count(f => f.Unit == "В") == 3, "Voltage on every device");
// Programmable fakes only. Neither CI nor local tests should ever change physical settings.
int core = 0, memory = 10, pwm = 49, writes = 0;
bool deny = false, safe = true, failedRestore = false;
var tuning = new HardwareTuning([
    new("gpuCore","Ядро","МГц",-200,200,5,"test",()=>core,n=>{ writes++; core=n; },()=>core=0),
    new("gpuMemory","Память","МГц",-500,500,1,"test",()=>memory,n=>{
        memory=n; if (deny) throw new Exception("denied");
        memory--;
    },()=>{ if (failedRestore) throw new Exception("busy"); memory=10; }),
    new("gpuFan","Кулеры GPU","%",49,100,1,"test",()=>pwm,n=>pwm=n,()=>pwm=49,true)
],new(),_=>safe);
Check(writes==0 && !tuning.Active && tuning.State().controls.Length==3,"Detection is read only");
foreach (var json in new[]{"{}", "null","{", """{"gpuCore":20,"gpuCore":30}""","""{"gpuCore":20,"cpuVoltage":1200}""",
    """{"gpuCore":-201}""","""{"gpuCore":3}""","""{"gpuCore":"25"}""",new string('x',1025)})
    Check(!tuning.Apply(json).success && writes==0, "Reject invalid transaction");
const string request = """{"gpuCore":-25}""";
Check(tuning.State().Describe(request)!.Contains("-25 МГц"),"Show signed delta");
Check(tuning.Apply(request).success && core==-25 && writes==1 && tuning.Active,"Commit only selected value");
const string batch = """{"gpuCore":10,"gpuMemory":100}""";
Check(!tuning.Apply(batch).success && core==-25 && memory==10,"Rollback after clamped value");
deny = true;
Check(!tuning.Apply(batch).success && core==-25 && memory==10,"Rollback after partial write");
failedRestore = true;
Check(!tuning.Apply(batch).success && !tuning.Reset().success && tuning.Active,"Report failed rollback");
failedRestore = false;
Check(tuning.Reset().success && core==0 && memory==10 && !tuning.Active,"Retry reset");
core = -10;
Check(!tuning.Apply(request).success && core==-10,"Respect external change");
core = 0;
Check(tuning.Apply("""{"gpuFan":75}""").success && pwm==75,"Set fan");
safe = false;
Check(tuning.ProtectFans() is {success:false} && pwm==49 && !tuning.HasFans,"Restore automatic fan control");
Check(!tuning.Apply("""{"gpuFan":75}""").success && pwm==49,"No manual fan without thermal readings");
safe = true;
string? disk = null;
int powerLimit = 160;
HardwareTuning Session(string pc, int max=200) => new([
    new("gpuPowerLimit","Мощность","Вт",100,max,1,"mock",()=>powerLimit,n=>powerLimit=n,()=>powerLimit=160)
],new(),_=>true,new ProfileStore(pc,()=>disk,j=>disk=j),pc);
var first = Session("GPU A");
Check(first.Apply("""{"gpuPowerLimit":150}""").success && first.Verify().success && disk!=null,"Store verified settings");
Check(first.Reset().success && powerLimit==160,"Restore before exiting");
var next = Session("GPU A");
Check(next.State().saved?["gpuPowerLimit"]==150 && !next.Active && powerLimit==160,"Load without writing");
Check(!next.Verify().success && powerLimit==160,"Report difference without writing");
Check(Session("GPU B").State().saved?.Count==0 && Session("GPU A",180).State().saved?.Count==0,"Reject changed hardware and bounds");
Check(next.Apply(JsonSerializer.Serialize(next.State().saved)).success && powerLimit==150,"Reapply after confirmation");
powerLimit=165;
Check(!next.Verify().success && !next.Reset().success && powerLimit==165,"Preserve third-party changes");
disk = "{";
Check(Session("GPU A").State().saved?.Count==0,"Ignore damaged profile");
Console.WriteLine("Hardware tuning and profile checks passed");
#if WINDOWS
if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" &&
    Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted")
{
        using var form = new Form { ClientSize = new Size(800, 600), ShowInTaskbar = false };
        var dashboard = new BasicView(() => {}, _ => {}, null, () => Task.CompletedTask, "ocean", _ => {}, "C");
        dashboard.RequestTuning = command => dashboard.SetTuning(command=="reset" ? tuning.Reset() : tuning.Apply(command));
        dashboard.SetTuning(tuning.State());
        form.Controls.Add(dashboard);
        form.Show();
        Application.DoEvents();
        static IEnumerable<Control> Descendants(Control parent) =>
            parent.Controls.Cast<Control>().SelectMany(c => Descendants(c).Prepend(c));
        var controls = Descendants(dashboard).ToList();
        void Press(string title) => controls.OfType<Button>().Single(b => b.Text == title).PerformClick();
        Press("Разгон");
        var sliders = controls.OfType<TrackBar>().ToArray();
        Check(sliders.Length == 13 && sliders.All(s => s.Visible), "Basic mode tuning sliders");
        var fan = sliders.Single(s => s.AccessibleName == "Видеокарта · Скорость кулеров");
        fan.Value = fan.Maximum;
        Press("Обзор");
        Press("Разгон");
        Check(fan.Value == fan.Maximum, "Keep unsaved values when switching tabs");
        Press("Применить");
        Check(pwm == 100 && sliders.Count(s => s.Enabled) == 3, "Apply only available control");
        Press("Сбросить по умолчанию");
        Check(fan.Value == 0 && pwm==49, "Reset returns auto");
        Console.WriteLine("Basic tuning tab OK");
        if (OperatingSystem.IsWindowsVersionAtLeast(10,0,22000) && !SystemInformation.HighContrast)
        {
            // Caption and text colors are set-only DWM attributes. Check both HRESULTs.
            foreach (var theme in new[] { "light", "ocean", "plum", "graphite" })
                Check(WindowCaption.Apply(form.Handle,theme), "Native caption " + theme);
            Console.WriteLine("Native caption colors OK");
        }
        using (var custom = new CaptionForm(true) { ShowInTaskbar=false, Width=700, Height=500 })
        {
            var content = new Panel { Dock=DockStyle.Fill };
            custom.Controls.Add(content);
            content.BringToFront();
            custom.Show();
            Application.DoEvents();
            var strip = custom.Controls.Cast<Control>().Single(c=>c.Dock==DockStyle.Top);
            Check(content.Top==strip.Bottom && content.Top>0,"Custom title layout");
            foreach (var theme in new[] {"graphite","ocean","light","plum"})
            {
                custom.ApplyCaption(theme);
                if (!SystemInformation.HighContrast)
                    Check((strip.BackColor.ToArgb() & 0xffffff)==WindowCaption.Colors(theme).background,"Custom caption "+theme);
            }
            Button CaptionButton(string name)=>strip.Controls.OfType<Button>().Single(b=>b.AccessibleName==name);
            CaptionButton("Развернуть").PerformClick();
            Check(custom.WindowState==FormWindowState.Maximized,"Maximize");
            CaptionButton("Восстановить").PerformClick();
            Check(custom.WindowState==FormWindowState.Normal,"Restore");
            CaptionButton("Закрыть").PerformClick();
            Check(custom.IsDisposed,"Caption close");
            Console.WriteLine("Windows 10 caption OK");
        }
        using var tray = new TuningTray(form,()=>false);
        form.FormClosing += (_, e) => e.Cancel = tray.HideOnClose(e.CloseReason);
        tray.Update(tuning.Apply("""{"gpuFan":75}"""));
        Check(!tray.HideOnClose(CloseReason.WindowsShutDown),"Allow shutdown");
        form.Close();
        Application.DoEvents();
        Check(!form.Visible && tray.Visible && pwm==75 && tuning.HasFans,"Keep changes while hidden");
        tray.Restore();
        Check(form.Visible && pwm==75,"Restore same tuning session");
        form.Close();
        safe = false;
        tray.Update(tuning.ProtectFans()!);
        Check(form.Visible && !tray.Visible && pwm==49,"Surface fan safety reset");
        safe = true;
        tray.Update(tuning.Apply("""{"gpuFan":80}"""));
        form.Close();
        form.FormClosed += (_,_)=>tuning.Reset();
        tray.Exit();
        Check(form.IsDisposed && pwm==49,"Explicit exit restores controls");
        Console.WriteLine("Tray hide, restore, safety and exit OK");
}
#endif
