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

sealed class Dashboard : Form
{
    WebView2? browser;
    BasicView? basic;
    readonly CancellationTokenSource stop = new();
    volatile bool paused;
    volatile int interval = 1000;
    Task? reader;
    bool exiting;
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
        Text = "Pulse — Мониторинг компьютера";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        interval = preferences.Rate;
        BackColor = ColorTranslator.FromHtml(preferences.Theme switch
        {
            "light" => "#f2f4f8", "ocean" => "#091624", "plum" => "#191320", _ => "#0f1014"
        });
        StartPosition = FormStartPosition.CenterScreen;
        var area = Screen.PrimaryScreen!.WorkingArea;
        ClientSize = new Size(Math.Min(area.Width - 40, (int)(1280 * DeviceDpi / 96.0)), Math.Min(area.Height - 80, (int)(850 * DeviceDpi / 96.0)));
        MinimumSize = new Size(500, 460);

        Shown += Initialize;
        FormClosing += ClosingDashboard;
    }
    static byte[] Resource(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Pulse.ui." + name) ?? throw new FileNotFoundException(name);
        using var bytes = new MemoryStream();
        s.CopyTo(bytes);
        return bytes.ToArray();
    }
    string Page()
    {
        static string Read(string name) => Encoding.UTF8.GetString(Resource(name));
        var page = Read("index.html").Replace("/*STYLE*/", Read("style.css")).Replace("/*SCRIPT*/", Read("app.js"))
            .Replace("/*TUNING_SCRIPT*/", Read("tuning.js"));
        foreach (var file in new[] { "cpu.webp", "gpu.webp", "ram.webp", "manrope.ttf" })
            page = page.Replace("@@" + file + "@@", "data:" + (file.EndsWith(".ttf") ? "font/ttf" : "image/webp") + ";base64," + Convert.ToBase64String(Resource(file)));
        page = page.Replace("/*PREFS*/", "window.pulseSettings=" + preferences.ToJson() + ";");
        page = page.Replace("/*TUNING_FIELDS*/", JsonSerializer.Serialize(TuningProfile.Fields, JsonSerializerOptions.Web))
            .Replace("/*TUNING_VALUES*/", JsonSerializer.Serialize(TuningProfile.Load()));
        return Installed ? page.Replace("<body>", "<body data-installed>") : page;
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
            await browser.EnsureCoreWebView2Async(env).WaitAsync(TimeSpan.FromSeconds(15), stop.Token);
            if (exiting) return;
            var web = browser.CoreWebView2;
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
            web.WebMessageReceived += (_, e) =>
            {
                var message = e.TryGetWebMessageAsString();
                switch (message)
                {
                    case "ready": reader ??= Task.Run(Poll); break;
                    case "uninstall": BeginInvoke(Uninstall); break;
                    case "pause": paused = true; break;
                    case "pawnio": BeginInvoke(OpenPawnIo); break;
                    case "restart": BeginInvoke(() => Restart(false)); break;
                    case "elevate": BeginInvoke(() => Restart(true)); break;
                    case "resume": paused = false; break;
                    case "clean-memory": BeginInvoke(async () => await CleanMemoryAsync(false)); break;
                    case string command when command.StartsWith("tuning:", StringComparison.Ordinal):
                        bool success = command.Length <= 7 + TuningProfile.MaxLength &&
                            TuningProfile.Parse(command[7..]) is { } values && TuningProfile.Save(values);
                        web.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "tuning-result", success }));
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
            web.NavigateToString(Page());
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
        paused = false;
        Text = "Pulse — Базовый режим";
        basic = new BasicView(OpenPawnIo, Restart, Installed ? Uninstall : null,
            () => CleanMemoryAsync(true), preferences.Theme, theme => ChangePreferences(preferences with { Theme = theme }), preferences.Unit);
        Controls.Add(basic);
        reader ??= Task.Run(Poll);
    }
    void ChangePreferences(Preferences next)
    {
        preferences = next;
        interval = next.Rate;
        if (next.Save()) return;
        const string message = "Не удалось сохранить настройки. Они будут действовать до закрытия Pulse.";
        if (basic != null) MessageBox.Show(this, message, "Pulse");
        else browser?.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "preferences-error", message }));
    }

    async Task CleanMemoryAsync(bool fromBasic)
    {
        if (cleaning || exiting || restarting) return;
        // The WebView has its own confirmation dialog. In basic mode use the native equivalent.
        if (fromBasic && MessageBox.Show(this,
                "Запросить у Windows очистку памяти Pulse и свёрнутых приложений? Программы останутся открытыми. " +
                "Эффект временный. При возврате в приложения возможна небольшая задержка.",
                "Очистить ОЗУ?", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        cleaning = true;
        MemoryCleanResult result;
        try { result = await MemoryCleaner.CleanAsync(); }
        catch (Exception) { result = new(false, "Не удалось очистить ОЗУ. Повторите попытку позже."); }
        finally { cleaning = false; }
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
        if (MessageBox.Show(this, text, "Удалить Pulse с ПК?", MessageBoxButtons.YesNo,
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
            if (remover != null) Close();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Не удалось запустить удаление Pulse"); }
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
            if (child != null) Close();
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
        if (stop.IsCancellationRequested) return;
        string json = JsonSerializer.Serialize(message);
        BeginInvoke(() =>
        {
            if (exiting) return;
            if (basic != null) basic.ShowSnapshot(json);
            else browser?.CoreWebView2.PostWebMessageAsJson(json);
        });
    }
    async Task Poll()
    {
        try
        {
            using var sensors = new Sensors();
            sensors.Open();
            while (!stop.IsCancellationRequested)
            {
                var start = Environment.TickCount64;
                if (!paused)
                {
                    try { var snapshot = sensors.Read(); if (!paused) Send(snapshot); }
                    catch (Exception) { Send(new { error = "Ошибка чтения датчиков. Повторяем опрос…" }); }
                }
                await Task.Delay(paused ? 200 : (int)Math.Max(50, interval - (Environment.TickCount64 - start)), stop.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!stop.IsCancellationRequested) Send(new { error = "Не удалось запустить мониторинг. Перезапустите Pulse." }); }
    }
    async void ClosingDashboard(object? sender, FormClosingEventArgs e)
    {
        if (exiting) return;
        exiting = true;
        stop.Cancel();
        if (reader == null || reader.IsCompleted) return;
        e.Cancel = true;
        Hide();
        await Task.Yield();
        await Task.WhenAny(reader, Task.Delay(4000));
        Close();
    }
}
