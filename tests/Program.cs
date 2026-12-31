using Pulse;
using System.Text.Json;

#if WINDOWS
if (args is ["--pulse-test-child"])
{
    var pages = new byte[16*1024*1024];
    Array.Fill(pages,(byte)47);
    Console.WriteLine("ready");
    Console.ReadLine();
    GC.KeepAlive(pages);
    return;
}
#endif
StressChecks.Run();
PackageAndNetworkChecks.Run();
int checks = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    checks++;
}
NvidiaChecks.Run(Check);

static Reading T(string group, string name, double? value, string id = "") =>
    new(id, group, "Test device", name, "Temperature", value);
static Reading Dimm(int slot, int channel, string name, double? value) =>
    T("ram", name, value, $"/memory/dimm/{slot}/temperature/{channel}");

Check(Temperatures.HottestCpu([T("cpu","CPU CCD1 (Tdie)",78)])==78,"AMD CCD prefix");
Check(Temperatures.Ram([Dimm(0,0,"DIMM",0),Dimm(1,0,"DIMM",150)])==null,"Invalid DIMM readings");
var releaseJson=JsonSerializer.Serialize(new{draft=false,prerelease=false,tag_name="v1.18.0",
    assets=new[]{new{name="Pulse-Setup.exe",state="uploaded",size=5000,digest="sha256:"+new string('a',64),
    browser_download_url="https://github.com/tomoe-boop/Pulse/releases/download/v1.18.0/Pulse-Setup.exe"}}});
Check(ReleaseInfo.Parse(releaseJson,new Version(1,17,0))?.Size==5000,"Official newer setup");
Check(ReleaseInfo.Parse(releaseJson,new Version(1,18,0))==null,"No same version update");
var manual=releaseJson.Replace("\"tag_name\":\"v1.18.0\"","\"tag_name\":\"Pulse\",\"name\":\"1.18.0\"")
    .Replace("/v1.18.0/","/Pulse/").Replace("Pulse-Setup.exe","Pulse-Setup.2.exe");
Check(ReleaseInfo.Parse(manual,new Version(1,17,0,0))?.Url.AbsolutePath.EndsWith("/Pulse/Pulse-Setup.2.exe")==true,"Manual GitHub release");
Check(ReleaseInfo.Parse(manual,new Version(1,18,0,0))==null,"Manual release already installed");
Check(ReleaseInfo.Parse(releaseJson.Replace("v1.18.0","1.18.0"),new Version(1,17,0))!=null,"Bare release version");
Check(ReleaseInfo.Parse(releaseJson.Replace("uploaded","starter"),new Version(1,18,0))==null,"No asset needed for current version");
foreach(var bad in new[]{releaseJson.Replace("github.com","example.org"),releaseJson.Replace("sha256:","md5:"),
    releaseJson.Replace("uploaded","starter"),releaseJson.Replace("Pulse-Setup.exe","Other.exe"),
    releaseJson.Replace("v1.18.0","v1.18.0-beta"),releaseJson.Replace("false","true"),
    manual.Replace("1.18.0","../1.18.0"),manual.Replace("/Pulse/Pulse-Setup","/other/Pulse-Setup"),
    releaseJson.Replace("v1.18.0","Pulse"),releaseJson.Replace("5000","0")})
{
    try{ReleaseInfo.Parse(bad,new Version(1,17,0));throw new Exception("Invalid release accepted");}
    catch(InvalidDataException){}
}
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
Check(Temperatures.Cpu([T("cpu","Core (Tctl)",75), T("cpu","Core (Tdie)",55)])?.value == 55,"Prefer AMD Tdie to offset Tctl");
Check(Temperatures.Cpu([T("cpu","CPU Package",0),T("cpu","Core #1",43)])?.value == 43,"Skip zero sentinel");
Check(Temperatures.HottestCpu([T("cpu","CPU Package",60),T("cpu","E-Core #2",81),T("cpu","Core #1 Distance to TjMax",90)])==81,
    "Protection observes hottest actual junction");
Check(Temperatures.HottestCpu([T("cpu","CPU Package",61,"wmi/test")])==null,"No WMI for protection");
static Reading Clock(string name,double mhz) => new("", "cpu","test", name,"Clock",mhz);
var ryzen = CpuMetrics.Clocks([Clock("Core #1",4000),Clock("Core #2",4400),Clock("Core #2 (Effective)",3200),
    Clock("Core #1 (Effective)",0), Clock("Cores (Average)",4500),Clock("Cores (Average Effective)",2800),
    Clock("Bus Speed",100),Clock("SoC Core",9000)]);
Check(ryzen == new CpuClocks(4200,4400,1600),"Ryzen effective idle cores, peak, unweighted mean");
Check(CpuMetrics.Clocks([Clock("P-Core #1",4700), Clock("E-Core #1",3300),Clock("Ring",5000)]) == new CpuClocks(4000,4700,null),"Intel hybrid core classes");
Check(CpuMetrics.Clocks([Clock("Core #1",0),Clock("Core #2",double.NaN), Clock("Core #3",65535),Clock("Uncore",8900)])==default,
    "Ignore invalid clocks and uncore");
Check(CpuMetrics.Clocks([Clock("CPU Core #1",3400),Clock("CPU Core #2",3600)]).Average==3500,"Legacy Intel core names");
var times = new CpuTimeSample();
Check(times.Read(100,300,200,0)==null && times.Read(115,320,240,1000)==75,"CPU time deltas");
Check(times.Read(130,330,240,1001)==null && times.Read(215,420,240,2000)==0,"Coalesce immediate duplicate samples");
Check(times.Read(215,460,300,3000)==100,"Busy interval");
Check(times.Read(0,10,10,4000)==null && times.Read(300,100,100,5000)==null,"Counter reset and invalid idle");
Check(times.Read(305,200,200,20000)==null,"Do not count suspended time");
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
Check(MemoryCleaner.MatchesChild("C:/App.exe","c:/APP.exe",10,12,15),"Child with same executable");
Check(!MemoryCleaner.MatchesChild("App","Other",10,12,15) &&
      !MemoryCleaner.MatchesChild("App","App",10,7,15) &&
      !MemoryCleaner.MatchesChild("App","App",10,16,15),"Reject unrelated children and reused PIDs");
Check(MemoryCleaner.Summary(300,500,1,true,2).Contains("+200 МБ") && MemoryCleaner.Summary(300,500,1,true,2).Contains("процессов — 2"),
      "Measured change and subprocess count");
Check(!MemoryCleaner.MinimizedOnly([]).Any(), "No windows to trim");
Check(MemoryCleaner.Summary(500, 300, 0, true).Contains("500 → 300 МБ · Только Pulse"),
    "Never report a gain if available RAM fell");
Check(MemoryCleaner.Summary(300, 500, 1, true).EndsWith("— 2"), "Pulse counted once");
Check(MemoryCleaner.Summary(300, null, 2, false).Contains("недоступен"), "Do not invent an unavailable reading");
#if WINDOWS
foreach (var model in new[] { "gpu", "trio", "halo" })
{
    var look = new Preferences(GpuModel: model, PixelFont: true, Language: "en");
    Check(Preferences.Parse(look.ToJson()) == look, "Restore appearance " + model);
}
Check(Preferences.Parse("{}")?.GpuModel == "gpu", "Legacy GPU artwork");
Check(Preferences.Parse(new Preferences(GpuModel: "invalid").ToJson()) == null, "Reject unknown GPU artwork");
var prefs = new Preferences("ice", false, "F", 2000, true, true);
Check(Preferences.Parse(prefs.ToJson()) == prefs, "Restore validated preferences");
foreach (var name in new[] { "sunset", "aurora", "pixel" })
{
    var style = prefs with { Theme = name, Oled = false };
    Check(Preferences.Parse(style.ToJson())?.WindowTheme == name, "Restore theme " + name);
}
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
    if (Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")=="github-hosted" &&
        Environment.ProcessPath is string exe && Path.GetFileName(exe)=="Temperatures.Tests.exe")
    {
        using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe,"--pulse-test-child")
        {
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardInput=true, RedirectStandardOutput=true
        })!;
        try
        {
            Check(child.StandardOutput.ReadLine()=="ready","Child is resident");
            long start = DateTime.UtcNow.ToFileTimeUtc();
            Check(MemoryCleaner.ChildProcesses().GetValueOrDefault((uint)self.Id)?.Contains((uint)child.Id)==true,"Find test child");
            long before = child.WorkingSet64;
            var testOnly = new Dictionary<uint,List<uint>> { [(uint)self.Id]=[(uint)child.Id] };
            Check(MemoryCleaner.TryTrim((uint)self.Id,window.Handle,(uint)self.SessionId,owner.User!,testOnly,out var count,start) && count==1,
                "Expanded mode trims only the selected test child");
            child.Refresh();
            Console.WriteLine($"Test child working set in KiB: {before/1024} -> {child.WorkingSet64/1024}");
        }
        finally { child.StandardInput.Close(); child.WaitForExit(5000); }
    }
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
Check(tuning.Protect() is {success:false} && pwm==49 && !tuning.HasFans,"Restore automatic fan control");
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
Check(!first.Apply("""{"gpuPowerLimit":177}""").success,"Power limit guard");
Check(!tuning.Apply("""{"gpuCore":105}""").success,"Block clock jumps even inside driver range");
int voltage=1000, targetTemp=75;
var protection = new HardwareTuning([
    new("gpuVoltage","Voltage","В",800,1200,5,"test",()=>voltage,n=>voltage=n,()=>voltage=1000),
    new("gpuTempLimit","Temp","°C",60,90,1,"test",()=>targetTemp,n=>targetTemp=n,()=>targetTemp=75)
],new(),_=>safe);
Check(!protection.Apply("""{"gpuVoltage":1010}""").success && !protection.Apply("""{"gpuTempLimit":76}""").success,
    "Prevent raising voltage or cooling target");
Check(protection.Apply("""{"gpuVoltage":980,"gpuTempLimit":70}""").success && protection.NeedsProtection,"Monitor all GPU changes");
Check(!protection.Apply("""{"gpuVoltage":970}""").success,"Do not ratchet voltage down");
safe=false;
Check(protection.Protect() is {success:false} && !protection.Active && voltage==1000 && targetTemp==75,"Roll back on loss of temperature");
Check(!protection.Apply("""{"gpuTempLimit":70}""").success,"Require live GPU reading");
safe=true;
int externalClock=0;
bool offline=false;
var reconnect=new HardwareTuning([
    new("gpuCore","Clock","МГц",-200,200,1,"test",()=>offline ? throw new IOException() : externalClock,
        n=>externalClock=n,()=>externalClock=0)
],new(),_=>true);
Check(reconnect.Apply(request).success,"Apply before driver disconnect");
offline=true;
Check(reconnect.Protect(true) is {success:false} && reconnect.Active && reconnect.Protect(true)==null,
    "Back off after failed protective reset");
offline=false;
externalClock=10;
Check(!reconnect.Reset().success && !reconnect.Active && externalClock==10,"Preserve external changes on reconnect");
Check(CpuVoltage.Tool("AMD Ryzen 5 5600 6-Core Processor")=="AMD Ryzen Master","Ryzen desktop");
Check(CpuVoltage.Tool("AMD Ryzen 5 5600H")=="" && CpuVoltage.Tool("AMD Ryzen 7 7800X3D")=="","Mobile and locked Ryzen");
Check(CpuVoltage.Tool("Intel(R) Core(TM) i7-14700KF")=="Intel XTU" &&
      CpuVoltage.Tool("Intel(R) Core(TM) Ultra 9 285K")=="Intel XTU","Listed Intel models");
Check(CpuVoltage.Tool("Intel(R) Core(TM) i5-12400F")=="" && CpuVoltage.Tool("Unknown")=="","No unsupported controls");
VoltageChecks.Run();
EmbeddedChecks.Run();
XtuChecks.Run();
MonitoringChecks.Run();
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
        Check(sliders.Length == 13 && sliders.Count(s => s.Visible) == 3 && sliders.All(s => s.Visible == s.Enabled), "Basic mode tuning sliders");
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
            foreach (var theme in new[] { "oled","ice","pine","rose","amber","sunset","aurora","pixel","light", "ocean", "plum", "graphite" })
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
            foreach (var theme in new[] {"oled","ice","pine","rose","amber","sunset","aurora","pixel","graphite","ocean","light","plum"})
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
        tray.Update(tuning.Protect()!);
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
