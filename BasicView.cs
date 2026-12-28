using System.Text.Json;

namespace Pulse;

// The basic dashboard consumes the same sensor snapshot as the WebView2 page.
sealed class BasicView : Panel
{
    sealed record Palette(string Key, string Name, int Background, int Surface, int Text, int Muted,
        int Accent, int Gpu, int Ram, int Danger);

    static readonly Palette[] Themes =
    [
        new("graphite", "Графит",  0x0f1014, 0x1d1e25, 0xf6f6fa, 0xb9bbc7, 0xff804c, 0xb18afa, 0x4fd4c2, 0xffaba5),
        new("light",    "Светлая", 0xf2f4f8, 0xffffff, 0x18202d, 0x515e71, 0xb13c11, 0x7444b5, 0x007469, 0xab2735),
        new("ocean",    "Океан",   0x091624, 0x11283e, 0xf0f8ff, 0xa5bed5, 0x5dcaff, 0xc499ff, 0x56e2c6, 0xffaba5),
        new("plum",     "Слива",   0x191320, 0x2a2034, 0xfbf4ff, 0xcdbdd7, 0xce9bff, 0xff99bd, 0x72ddcc, 0xffaba5)
    ];

    readonly Dictionary<string, Label> values = new();
    readonly Label status;
    readonly Label instructions;
    readonly Button getDriver;
    readonly Button restart;
    readonly string temperatureUnit;
    bool elevate;
    readonly Font heading = new("Segoe UI", 17, FontStyle.Bold);
    readonly Font normal = new("Segoe UI", 10);

    public BasicView(Action openPawnIo, Action<bool> restartPulse, Action? uninstall,
        Func<Task> cleanMemory, string theme, Action<string> changeTheme, string unit)
    {
        temperatureUnit = unit;
        Dock = DockStyle.Fill;
        Font = normal;
        AutoScroll = true;
        DoubleBuffered = true;
        // A single scrolling surface keeps the action buttons reachable on short displays.
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(LogicalToDeviceUnits(16)), ColumnCount = 3, RowCount = 9
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        for (int i = 0; i < layout.RowCount; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        Label Cell(int column, int row, string text, string? key = null, int span = 1)
        {
            var label = new Label
            {
                Text = text, Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false,
                TextAlign = column == 0 ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleCenter,
                Padding = new Padding(column == 0 ? LogicalToDeviceUnits(8) : 0, 0, 0, 0),
                Font = row == 0 ? heading : normal, Margin = new Padding(0, 2, 0, 2),
                Size = new Size(0, LogicalToDeviceUnits(row == 0 ? 56 : row is >= 2 and <= 5 ? 54 : 40))
            };
            layout.Controls.Add(label, column, row);
            if (span > 1) layout.SetColumnSpan(label, span);
            if (key != null) values.Add(key, label);
            return label;
        }

        var title = Cell(0, 0, "Pulse");
        var picker = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
            AccessibleName = "Тема", Anchor = AnchorStyles.Right, Width = LogicalToDeviceUnits(150)
        };
        foreach (var item in Themes) picker.Items.Add("Тема · " + item.Name);
        picker.SelectedIndex = Math.Max(0, Array.FindIndex(Themes, item => item.Key == theme));
        layout.Controls.Add(picker, 1, 0);
        layout.SetColumnSpan(picker, 2);
        Cell(0, 1, "Устройство");
        var temperature = Cell(1, 1, "Температура");
        Cell(2, 1, "Нагрузка");
        void Device(int row, string key, string name)
        {
            Cell(0, row, name, key + "Name");
            Cell(1, row, "—", key + "Temp");
            Cell(2, row, "—", key + "Load");
        }
        Device(2, "cpu", "Процессор");
        Device(3, "gpu", "Видеокарта");
        Device(4, "ram", "Оперативная память");
        Cell(0, 5, "Занято памяти");
        Cell(1, 5, "—", "memory", 2);
        status = Cell(0, 6, "Чтение датчиков…", span: 3);
        instructions = Cell(0, 7, "Базовый режим. Для графиков нужен Microsoft Edge WebView2 Runtime.", span: 3);
        instructions.AutoEllipsis = false;
        instructions.AutoSize = true;
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true, Margin = new Padding(0, 12, 0, 0)
        };
        layout.Controls.Add(actions, 0, 8);
        layout.SetColumnSpan(actions, 3);

        Button ActionButton(string caption, EventHandler handler)
        {
            var button = new Button
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Text = caption,
                Padding = new Padding(LogicalToDeviceUnits(9), LogicalToDeviceUnits(5), LogicalToDeviceUnits(9), LogicalToDeviceUnits(5)),
                FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += handler;
            actions.Controls.Add(button);
            return button;
        }
        var clean = ActionButton("Очистить ОЗУ", async (sender, _) =>
        {
            var button = (Button)sender!;
            button.Enabled = false;
            try { await cleanMemory(); }
            finally { if (!button.IsDisposed) button.Enabled = true; }
        });
        getDriver = ActionButton("Сайт PawnIO", (_, _) => openPawnIo());
        restart = ActionButton("Перезапустить Pulse", (_, _) => restartPulse(elevate));
        getDriver.Visible = restart.Visible = false;
        var remove = uninstall == null ? null : ActionButton("Удалить Pulse с ПК", (_, _) => uninstall());

        void ApplyTheme(Palette palette)
        {
            static Color Rgb(int value) => Color.FromArgb(255, Color.FromArgb(value));
            BackColor = Rgb(palette.Background);
            ForeColor = Rgb(palette.Text);
            picker.BackColor = Rgb(palette.Surface);
            picker.ForeColor = ForeColor;
            foreach (Label cell in layout.Controls.OfType<Label>())
            {
                int row = layout.GetRow(cell);
                cell.BackColor = row is >= 2 and <= 5 ? picker.BackColor : BackColor;
                cell.ForeColor = row is 1 or 7 ? Rgb(palette.Muted) : ForeColor;
            }
            title.ForeColor = values["cpuName"].ForeColor = Rgb(palette.Accent);
            values["gpuName"].ForeColor = Rgb(palette.Gpu);
            values["ramName"].ForeColor = Rgb(palette.Ram);
            foreach (Button button in actions.Controls)
            {
                button.BackColor = button == clean ? Rgb(palette.Accent) : picker.BackColor;
                button.ForeColor = button == clean ? BackColor : button == remove ? Rgb(palette.Danger) : ForeColor;
            }
        }
        ApplyTheme(Themes[picker.SelectedIndex]);
        picker.SelectionChangeCommitted += (_, _) =>
        {
            var selected = Themes[picker.SelectedIndex];
            ApplyTheme(selected);
            changeTheme(selected.Key);
        };
        layout.SizeChanged += (_, _) =>
        {
            var width = Math.Max(1, layout.ClientSize.Width - layout.Padding.Horizontal);
            instructions.MaximumSize = actions.MaximumSize = new Size(width, 0);
            temperature.Text = width < LogicalToDeviceUnits(360) ? "Темп." : "Температура";
            restart.MaximumSize = new Size(Math.Max(1, width - restart.Margin.Horizontal), 0);
        };
        Controls.Add(layout);
    }

    public void ShowSnapshot(string json)
    {
        using var document = JsonDocument.Parse(json);
        var data = document.RootElement;
        if (data.TryGetProperty("error", out var error))
        {
            status.Text = error.GetString();
            foreach (var item in values)
                if (!item.Key.EndsWith("Name")) item.Value.Text = "—";
            return;
        }

        string Number(string key, string suffix)
        {
            if (!data.TryGetProperty(key, out var item) || item.ValueKind != JsonValueKind.Number) return "—";
            var value = item.GetDouble();
            if (suffix == "°F") value = value * 1.8 + 32;
            return $"{value:0.#} {suffix}";
        }

        foreach (var key in new[] { "cpu", "gpu", "ram" })
        {
            values[key + "Name"].Text = data.GetProperty(key + "Name").GetString();
            values[key + "Temp"].Text = Number(key + "Temp", "°" + temperatureUnit);
            values[key + "Load"].Text = Number(key + "Load", "%");
        }
        values["memory"].Text = Number("used", "ГБ") + " из " + Number("total", "ГБ");
        var help = data.GetProperty("help");
        var missing = data.GetProperty("cpuTemp").ValueKind == JsonValueKind.Null || data.GetProperty("ramTemp").ValueKind == JsonValueKind.Null;
        var driver = data.GetProperty("driver").GetProperty("description").GetString();
        status.Text = $"Обновлено в {DateTime.Now:HH:mm:ss}   ·   PawnIO — {driver}";
        instructions.Text = missing ? help.GetProperty("hint").GetString() : "Базовый режим. Для графиков нужен Microsoft Edge WebView2 Runtime.";
        elevate = help.GetProperty("elevate").GetBoolean();
        getDriver.Visible = missing && help.GetProperty("download").GetBoolean();
        restart.Text = elevate ? "Перезапустить от администратора" : "Перезапустить Pulse";
        restart.Visible = missing;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { normal.Dispose(); heading.Dispose(); }
    }
}
