using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Pulse;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        if (Environment.GetCommandLineArgs().Contains("--licenses"))
        {
            var assembly = Assembly.GetExecutingAssembly();
            var text = new StringBuilder();
            foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("Pulse.licenses.")).Order())
            {
                using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
                text.AppendLine(name["Pulse.licenses.".Length..]).AppendLine(reader.ReadToEnd()).AppendLine();
            }
            using var form = new Form { Text = "Pulse — Лицензии", ClientSize = new Size(800, 600) };
            form.Controls.Add(new RichTextBox { ReadOnly = true, Dock = DockStyle.Fill, Text = text.ToString() });
            Application.Run(form);
            return;
        }
        Application.Run(new Dashboard());
    }
}

sealed partial class Dashboard : CaptionForm
{
    WebView2? browser;
    BasicView? basic;
    readonly CancellationTokenSource stop = new();
    readonly MonitoringService monitor;
    bool background, stressPage;
    int snapshotQueued;
    Task? reader;
    bool exiting, closingComplete;
    TuningState? tuningState;
    readonly TuningTray tray;
    readonly Mutex tuningMutex = new(false, @"Local\Pulse.Tuning");
    bool ownsTuning, pending;
    bool restarting;
    bool cleaning;
    Preferences preferences = Preferences.Load();
    static readonly string AppDirectory = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
    static bool Installed => string.Equals(Environment.ProcessPath, Path.Combine(AppDirectory, Installation.App),
        StringComparison.OrdinalIgnoreCase) && Installation.IsInstalled(AppDirectory);
    readonly bool isAdmin = IsAdministrator();

    static bool IsAdministrator()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }


    public Dashboard()
    {
        Text = "Запуск Pulse…";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        monitor = new MonitoringService(Send,state =>
        {
            if (!stop.IsCancellationRequested) BeginInvoke(() => ShowTuning(state));
        },()=>new Sensors { HeatChanged = sample => heat=sample });
        monitor.SetRate(preferences.Rate);
        VisibleChanged += (_,_) => BackgroundChanged();
        Resize += (_,_) => BackgroundChanged();
        BackColor = ColorTranslator.FromHtml(preferences.WindowTheme switch
        {
            "oled" => "#000000",
            "light" => "#f2f4f8", "ocean" => "#091624", "plum" => "#191320",
            "ice" => "#111b31", "pine" => "#0c1916", "rose" => "#23141d", "amber" => "#1c1711",
            "sunset" => "#20131c", "aurora" => "#08181f", "pixel" => "#020704", _ => "#0f1014"
        });
        StartPosition = FormStartPosition.CenterScreen;
        var area = Screen.PrimaryScreen!.WorkingArea;
        ClientSize = new Size(Math.Min(area.Width - 40, (int)(1280 * DeviceDpi / 96.0)), Math.Min(area.Height - 80, (int)(850 * DeviceDpi / 96.0)));
        MinimumSize = new Size(500, 460);

        tray = new TuningTray(this, () => pending);
        FormClosed += (_, _) => tray.Dispose();
        HandleCreated += (_, _) => ApplyCaption(preferences.WindowTheme);
        SystemColorsChanged += (_, _) =>
        {
            if (IsHandleCreated) ApplyCaption(preferences.WindowTheme);
        };
        Shown += Initialize;
        FormClosing += ClosingDashboard;
    }
    void BackgroundChanged()
    {
        if (exiting) return;
        bool next = !Visible || WindowState == FormWindowState.Minimized;
        if (next == background) return;
        if(next) load?.Stop("hidden");
        background = next;
        monitor.Hide(next);
        try
        {
            browser?.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "background", hidden = next }));
        }
        catch (InvalidOperationException ex) { Debug.WriteLine(ex); }
        UpdateBrowserMemory();
    }

    void UpdateBrowserMemory()
    {
        try
        {
            if (browser?.CoreWebView2 is { } web)
                web.MemoryUsageTargetLevel = background || cleaning ? CoreWebView2MemoryUsageTargetLevel.Low :
                    CoreWebView2MemoryUsageTargetLevel.Normal;
        }
        catch (Exception ex) { Debug.WriteLine(ex); } // Older WebView2 runtimes.
    }

    static byte[] Resource(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Pulse.ui." + name) ?? throw new FileNotFoundException(name);
        using var bytes = new MemoryStream();
        s.CopyTo(bytes);
        return bytes.ToArray();
    }
    // WebView2 has a fixed limit on NavigateToString. Keep the extra images
    // out of the initial script and deliver them from the executable on demand.
    static string Webp(string name) => "data:image/webp;base64," + Convert.ToBase64String(Resource(name + ".webp"));
    static string Page(string settings, bool installed)
    {
        static string Read(string name) => Encoding.UTF8.GetString(Resource(name));
        var page = Read("index.html").Replace("/*STYLE*/", Read("style.css")).Replace("/*SCRIPT*/", Read("app.js"))
            .Replace("/*TUNING_SCRIPT*/", Read("tuning.js"))
            .Replace("/*GPU_ENGINE*/", Read("gpu-engine.js")).Replace("/*STRESS_SCRIPT*/", Read("stress.js"))
            .Replace("/*NATIVE_STRESS*/",Read("native-stress.js")).Replace("/*I18N*/",Read("i18n.js"));
        foreach (var name in new[] { "cpu", "gpu", "ram", "trio", "halo" })
            page = page.Replace("@@" + name + ".webp@@", Webp(name));
        foreach (var name in new[] { "rotors", "trioFans", "haloFans", "fur", "compute", "scene" })
            page = page.Replace("@@" + name + ".webp@@", "");
        foreach (var font in new[] { "manrope.ttf", "pixel.ttf" })
            page = page.Replace("@@" + font + "@@", "data:font/ttf;base64," + Convert.ToBase64String(Resource(font)));
        page = page.Replace("/*PREFS*/", "window.pulseSettings=" + settings + ";");
        page = page.Replace("/*TUNING_FIELDS*/", JsonSerializer.Serialize(TuningProfile.Fields, JsonSerializerOptions.Web))
            .Replace("/*TUNING_VALUES*/", "null");
        return installed ? page.Replace("<body>", "<body data-installed>") : page;
    }
    async Task SendArtworkAsync(bool posters, string model = "gpu")
    {
        try
        {
            string json = await Task.Run(() => posters
                ? JsonSerializer.Serialize(new { type = "posters", fur = Webp("fur"), compute = Webp("compute"), scene = Webp("scene") })
                : JsonSerializer.Serialize(new { type = "fans", model, rotors = Webp(model switch
                {
                    "trio" => "trioFans", "halo" => "haloFans", _ => "rotors"
                }) }), stop.Token);
            if (!exiting) browser?.CoreWebView2?.PostWebMessageAsJson(json);
        }
        catch (Exception ex) { Debug.WriteLine(ex); } // The static artwork remains available.
    }

    async void Initialize(object? sender, EventArgs args)
    {
        try
        {
            if (Environment.GetCommandLineArgs().Contains("--basic"))
            {
                StartBasic();
                return;
            }
            // The single-file host extracts the native loader, but CoreCLR itself is statically linked.
            var folders = (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string)?.Split(Path.PathSeparator);
            var loader = folders?.FirstOrDefault(dir => Path.IsPathFullyQualified(dir) && File.Exists(Path.Combine(dir, "WebView2Loader.dll")));
            if (loader != null) CoreWebView2Environment.SetLoaderDllFolderPath(loader);
            var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PulseMonitor", isAdmin ? "WebView2-Admin" : "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, profile).WaitAsync(TimeSpan.FromSeconds(15), stop.Token);
            if (exiting) return;
            browser = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor, AllowExternalDrop = false };
            Controls.Add(browser);
            browser.BringToFront();
            await browser.EnsureCoreWebView2Async(env).WaitAsync(TimeSpan.FromSeconds(15), stop.Token);
            if (exiting) return;
            var web = browser.CoreWebView2;
            UpdateBrowserMemory();
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.Settings.AreBrowserAcceleratorKeysEnabled = false;
            web.Settings.IsStatusBarEnabled = false;
            web.Settings.AreHostObjectsAllowed = false;
            web.NewWindowRequested += (_, e) => e.Handled = true;
            bool firstNavigation = true;
            web.NavigationStarting += (_, e) =>
            {
                if (!firstNavigation || (e.Uri != "about:blank" && !e.Uri.StartsWith("data:text/html", StringComparison.OrdinalIgnoreCase)))
                    e.Cancel = true;
                firstNavigation = false;
            };
            web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            web.ProcessFailed += (_,_) => load?.Stop("disconnected");
            web.WebMessageReceived += (_, e) =>
            {
                var message = e.TryGetWebMessageAsString();
                switch (message)
                {
                    case "ready":
                        if (reader != null) break;
                        Text = preferences.Language=="en" ? "Pulse — PC monitor" : "Pulse — Мониторинг компьютера";
                        reader = Task.Run(() => monitor.Run(stop.Token));
                        _ = SendArtworkAsync(false,preferences.GpuModel);
                        break;
                    case "stress-posters": _ = SendArtworkAsync(true); break;
                    case "uninstall": BeginInvoke(Uninstall); break;
                    case "load-stop": load?.Stop("stopped"); break;
                    case "load-log": SaveLoadLog(); break;
                    case "load-alive": Interlocked.Exchange(ref lastContact,Environment.TickCount64); break;
                    case string request when request.StartsWith("load-start:",StringComparison.Ordinal) && request.Length<=512:
                        BeginLoad(request[11..]); break;
                    case "stress-open": LoadLimits(); stressPage = true; monitor.SetRate(1000); break;
                    case "stress-close": load?.Stop("stopped"); stressPage = false; monitor.SetRate(preferences.Rate); break;
                    case "pause": monitorPaused=true;load?.Stop("stopped");monitor.Pause(true); break;
                    case "voltage-probe": BeginInvoke(() => RequestTuning("voltage-probe")); break;
                    case "voltage-tool": BeginInvoke(OpenVoltageTool); break;
                    case "pawnio": BeginInvoke(OpenPawnIo); break;
                    case "restart": BeginInvoke(() => Restart(false)); break;
                    case "elevate": BeginInvoke(() => Restart(true)); break;
                    case "resume": monitorPaused=false;monitor.Pause(false); break;
                    case "clean-memory-expanded": BeginInvoke(async () => await CleanMemoryAsync(false,true)); break;
                    case "clean-memory": BeginInvoke(async () => await CleanMemoryAsync(false)); break;
                    case "tuning-verify": BeginInvoke(() => RequestTuning("verify")); break;
                    case "tuning-reset": BeginInvoke(() => RequestTuning("reset")); break;
                    case string command when command.StartsWith("tuning:", StringComparison.Ordinal):
                        BeginInvoke(() => RequestTuning(command.Length <= TuningProfile.MaxLength + 7 ? command[7..] : ""));
                        break;
                    default:
                        if (message.StartsWith("prefs:", StringComparison.Ordinal) && message.Length <= 262 &&
                            Preferences.Parse(message[6..]) is { } prefs)
                            ChangePreferences(prefs);
                        if (message.StartsWith("csv:") && message.Length < 4_000_000)
                            BeginInvoke(() => SaveReport(message[4..]));
                        break;
                }
            };
            web.NavigationCompleted += (_, e) =>
            {
                if (!e.IsSuccess && !exiting) BeginInvoke(StartBasic);
            };
            var settings = preferences.ToJson();
            var installed = Installed;
            var page = await Task.Run(() => Page(settings, installed), stop.Token);
            if (exiting) return;
            web.NavigateToString(page);
            // If the web page cannot complete the ready handshake, keep the monitor usable.
            await Task.Delay(TimeSpan.FromSeconds(10), stop.Token);
            if (reader == null) StartBasic();
        }
        catch (Exception ex)
        {
            if (exiting) return;
            System.Diagnostics.Debug.WriteLine(ex);
            StartBasic();
        }
    }
    void StartBasic()
    {
        if (exiting || basic != null) return;
        browser?.Dispose();
        browser = null;
        monitor.Pause(false);
        Text = "Pulse — Базовый режим";
        basic = new BasicView(OpenPawnIo, Restart, Installed ? Uninstall : null,
            () => CleanMemoryAsync(true,true), preferences.WindowTheme, theme => ChangePreferences(theme == "oled" ? preferences with { Oled = true } : preferences with { Theme = theme, Oled = false }), preferences.Unit);
        basic.RequestTuning = RequestTuning;
        if (tuningState != null) basic.SetTuning(tuningState);
        Controls.Add(basic);
        basic.BringToFront();
        reader ??= Task.Run(() => monitor.Run(stop.Token));
    }
    void ChangePreferences(Preferences next)
    {
        if (next.WindowTheme != preferences.WindowTheme && IsHandleCreated)
            ApplyCaption(next.WindowTheme);
        if (!stressPage && next.Rate != preferences.Rate) monitor.SetRate(next.Rate);
        if (next.GpuModel != preferences.GpuModel) _ = SendArtworkAsync(false,next.GpuModel);
        if (next.Language!=preferences.Language && basic==null)
            Text=next.Language=="en" ? "Pulse — PC monitor" : "Pulse — Мониторинг компьютера";
        preferences = next;
        if (next.Save()) return;
        const string message = "Не удалось сохранить настройки. Они будут действовать до закрытия Pulse.";
        if (basic != null) MessageBox.Show(this, message, "Pulse");
        else browser?.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "preferences-error", message }));
    }

    async Task CleanMemoryAsync(bool fromBasic, bool expanded = false)
    {
        if (load!=null || cleaning || exiting || restarting) return;
        // The WebView has its own confirmation dialog. In basic mode use the native equivalent.
        if (fromBasic && MessageBox.Show(this,
                "Запросить у Windows очистку памяти Pulse, ваших свёрнутых приложений и их фоновых процессов? Программы останутся открытыми. " +
                "Эффект временный. При возврате в приложения возможна небольшая задержка.",
                "Очистить ОЗУ?", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        cleaning = true;
        UpdateBrowserMemory();
        MemoryCleanResult result;
        try { result = await MemoryCleaner.CleanAsync(expanded); }
        catch (Exception) { result = new(false, "Не удалось очистить ОЗУ. Повторите попытку позже."); }
        finally { cleaning = false; if (!exiting) { UpdateBrowserMemory(); monitor.Refresh(); } }
        if (exiting || IsDisposed) return;
        if (basic != null)
            MessageBox.Show(this, result.Message, "Очистка ОЗУ", MessageBoxButtons.OK,
                result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        else browser?.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(
            new { type = "memory-clean", success = result.Success, message = result.Message }));
    }

    void Uninstall()
    {
        if (exiting || restarting) return;
        if (!Installed)
        {
            MessageBox.Show(this, "Не найдена зарегистрированная установка Pulse. Файлы не изменены.", "Pulse");
            return;
        }
        const string text = "Pulse закроется. Будут удалены приложение, его ярлыки, локальные данные и кэш. " +
            "Удаление скачанных копий нужно подтвердить отдельно.\n\n" +
            "Ваши отчёты, драйвер PawnIO и WebView2 Runtime сохранятся.\n\nПродолжить?";
        bool english = preferences.Language=="en";
        if (MessageBox.Show(this, english ? "Pulse will close. Remove the app, shortcuts, settings and cache? Downloaded copies require separate confirmation. Reports, PawnIO and WebView2 will be kept." : text, english ? "Uninstall Pulse?" : "Удалить Pulse с ПК?", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        try
        {
            // Fixed, verified sibling only. Neither WebView2 nor a command string supplies the path.
            var start = new ProcessStartInfo(Path.Combine(AppDirectory, Installation.Remover))
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetTempPath()
            };
            start.ArgumentList.Add("/FROMPULSE");
            using var remover = Process.Start(start);
            if (remover != null) tray.Exit();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Не удалось запустить удаление Pulse"); }
    }

    void OpenVoltageTool()
    {
        if (load!=null || exiting || pending || tuningState == null) return;
        string tool = tuningState.voltageTool;
        if (tool.Length == 0) return;
        if (tuningState.Active)
        {
            MessageBox.Show(this,"Сначала сбросьте активные настройки Pulse, чтобы исключить конфликт управления.","Pulse");
            return;
        }
        try
        {
            // Only consider the vendor's fixed Program Files location, never a path from WebView.
            bool intel = tool == "Intel XTU";
            string url = intel
                ? "https://www.intel.com/content/www/us/en/download/17881/intel-extreme-tuning-utility-intel-xtu.html"
                : "https://www.amd.com/en/products/software/ryzen-master.html";
            string[] candidates = intel
                ? [@"Intel\Intel(R) Extreme Tuning Utility\Client\XtuUiLauncher.exe",
                   @"Intel\Intel(R) Extreme Tuning Utility\Client\XtuUi.exe"]
                : [@"AMD\RyzenMaster\bin\AMD Ryzen Master.exe", @"AMD\RyzenMaster\bin\RyzenMaster.exe"];
            string? path = new[]{Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86}
                .Select(Environment.GetFolderPath).Where(Path.IsPathFullyQualified)
                .SelectMany(root=>candidates.Select(file=>Path.Combine(root,file))).FirstOrDefault(File.Exists);
            if (path == null)
            {
                if (MessageBox.Show(this,$"{tool} не найден в стандартной папке. Открыть сайт производителя?",
                    "Pulse",MessageBoxButtons.YesNo,MessageBoxIcon.Question) == DialogResult.Yes)
                    Process.Start(new ProcessStartInfo(url)
                        { UseShellExecute=true })?.Dispose();
                return;
            }
            if (MessageBox.Show(this,$"Открыть {tool}?\n\nНапряжение меняется в {tool}, если это поддерживается. Pulse не сможет отменить эти изменения. Неверные значения могут повредить процессор. Сохраните работу.",
                "Pulse",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Process.Start(new ProcessStartInfo(path){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(path)!})?.Dispose();
        }
        catch (Exception ex) { MessageBox.Show(this,ex.Message,"Не удалось открыть " + tool); }
    }

    void OpenPawnIo()
    {
        if (exiting) return;
        // Only open the publisher's page. The user chooses and runs the signed installer.
        try
        {
            using var process = Process.Start(new ProcessStartInfo("https://pawnio.eu/") { UseShellExecute = true });
        }
        catch (Exception)
        {
            MessageBox.Show(this, "Откройте https://pawnio.eu/ в браузере и нажмите Download Now.", "Драйвер PawnIO");
        }
    }

    void Restart(bool elevate)
    {
        if (exiting || restarting) return;
        if (pending || tuningState?.Active == true)
        {
            MessageBox.Show(this,"Перед перезапуском сбросьте изменения на вкладке «Разгон».","Pulse");
            return;
        }
        restarting = true;
        try
        {
            var path = Environment.ProcessPath ?? throw new InvalidOperationException("Не найден путь к Pulse.exe.");
            var launch = new ProcessStartInfo(path)
            {
                UseShellExecute = true,
                Verb = elevate && !isAdmin ? "runas" : "open",
                WorkingDirectory = AppContext.BaseDirectory
            };
            if (Environment.GetCommandLineArgs().Contains("--basic")) launch.ArgumentList.Add("--basic");
            using var child = Process.Start(launch);
            if (child != null) tray.Exit();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // UAC was cancelled. Keep the existing session open.
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Не удалось перезапустить Pulse"); }
        finally { restarting = false; }
    }

    void SaveReport(string csv)
    {
        using var dialog = new SaveFileDialog { Filter = "Таблица CSV|*.csv", FileName = $"Pulse-{DateTime.Now:yyyyMMdd-HHmmss}.csv", DefaultExt = "csv" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { File.WriteAllText(dialog.FileName, csv, new UTF8Encoding(true)); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Ошибка сохранения"); }
    }
    void Send(object message)
    {
        if (stop.IsCancellationRequested || Interlocked.Exchange(ref snapshotQueued,1)!=0) return;
        string json;
        try { json = JsonSerializer.Serialize(message); }
        catch
        {
            Interlocked.Exchange(ref snapshotQueued,0);
            throw;
        }
        BeginInvoke(() =>
        {
            Interlocked.Exchange(ref snapshotQueued,0);
            if (exiting || !monitor.Visible) return;
            if (basic != null) basic.ShowSnapshot(json);
            else browser?.CoreWebView2.PostWebMessageAsJson(json);
        });
    }
    void ShowTuning(TuningState state)
    {
        if (exiting) return;
        state = state with { canElevate = !isAdmin };
        if(!state.success) load?.Stop("stopped");
        tuningState = state;
        pending = false;
        tray.Update(state);
        if (!state.Active && ownsTuning)
        {
            tuningMutex.ReleaseMutex();
            ownsTuning = false;
        }
        if (basic != null) basic.SetTuning(state);
        else browser?.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(state));
    }

    void RequestTuning(string command)
    {
        if (load!=null || exiting || pending || tuningState == null) return;
        var state = tuningState;
        if (command is "verify" or "voltage-probe")
        {
            pending = true;
            monitor.Submit(command);
            return;
        }
        var prompt = state.Describe(command,preferences.Language=="en");
        if (prompt == null)
        {
            ShowTuning(state with { message = "Проверьте значения.", success = false });
            return;
        }
        pending = true;
        var reply = MessageBox.Show(this,prompt,preferences.Language=="en" ? "Pulse — Tuning" : "Pulse — Разгон",MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2);
        if (exiting || tuningState != state) return;
        if (reply != DialogResult.Yes)
        {
            ShowTuning(state with { message = "Отменено. Изменения не отправлены.", success = false });
            return;
        }
        if (!ownsTuning)
        {
            try { ownsTuning = tuningMutex.WaitOne(0); }
            catch (AbandonedMutexException) { ownsTuning = true; }
        }
        if (!ownsTuning)
        {
            ShowTuning(state with { message = "Настройками управляет другое окно Pulse.", success = false });
            return;
        }
        monitor.Submit(command);
    }

    async void ClosingDashboard(object? sender, FormClosingEventArgs e)
    {
        if (closingComplete) return;
        load?.Stop("stopped");
        // Never veto Windows sign-out just to keep the tray session alive.
        if (e.CloseReason == CloseReason.WindowsShutDown)
        {
            exiting = true;
            stop.Cancel();
            loadTask?.Wait(TimeSpan.FromSeconds(2));
            reader?.Wait(TimeSpan.FromSeconds(3));
            return;
        }
        e.Cancel = true;
        if (exiting) return;
        if (tray.HideOnClose(e.CloseReason)) return;
        exiting = true;
        stop.Cancel();
        Hide();
        await Task.Yield();
        if(loadTask!=null) await loadTask;
        if (reader != null)
        {
            if (pending || ownsTuning) await reader;
            else await Task.WhenAny(reader,Task.Delay(4000));
        }
        if (monitor.ExitWarning != null) MessageBox.Show(monitor.ExitWarning,"Pulse — проверьте настройки вручную",
            MessageBoxButtons.OK,MessageBoxIcon.Warning);
        if (ownsTuning) tuningMutex.ReleaseMutex();
        tuningMutex.Dispose();
        closingComplete = true;
        Close();
    }
}
