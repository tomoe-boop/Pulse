using System.Text.Json;

namespace Pulse;

// The basic dashboard consumes the same sensor snapshot as the WebView2 page.
sealed class BasicView : TableLayoutPanel
{
    readonly Dictionary<string, Label> values = new();
    readonly Label status;
    readonly Label instructions;
    readonly Button getDriver;
    readonly Button restart;
    bool elevate;
    readonly Font heading;
    readonly Font normal;

    public BasicView(Action openPawnIo, Action<bool> restartPulse, Action? uninstall)
    {
        Dock = DockStyle.Fill;
        BackColor = Color.FromArgb(15, 16, 19);
        ForeColor = Color.WhiteSmoke;
        Padding = new Padding(20);
        ColumnCount = 3;
        RowCount = 9;
        AutoScroll = true;
        AutoScrollMinSize = new Size(0, 495);
        heading = new Font("Segoe UI", 15, FontStyle.Bold);
        normal = new Font("Segoe UI", 11);
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26));
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26));
        for (int i = 0; i < RowCount; i++) RowStyles.Add(new RowStyle(SizeType.Percent, 100f / RowCount));

        Label Cell(int column, int row, string text, string? key = null, int span = 1)
        {
            var label = new Label
            {
                Text = text, Dock = DockStyle.Fill, AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0),
                Font = row == 0 ? heading : normal, Margin = new Padding(2),
                BackColor = row is >= 2 and <= 5 ? Color.FromArgb(28, 29, 35) : BackColor
            };
            Controls.Add(label, column, row);
            if (span > 1) SetColumnSpan(label, span);
            if (key != null) values.Add(key, label);
            return label;
        }

        Cell(0, 0, "Pulse   /   Обзор системы", span: 3);
        Cell(0, 1, "Устройство");
        Cell(1, 1, "Температура");
        Cell(2, 1, "Загрузка");
        void Device(int row, string key, string name, Color accent)
        {
            Cell(0, row, name, key + "Name").ForeColor = accent;
            Cell(1, row, "—", key + "Temp");
            Cell(2, row, "—", key + "Load");
        }
        Device(2, "cpu", "Процессор", Color.FromArgb(255, 128, 76));
        Device(3, "gpu", "Видеокарта", Color.FromArgb(177, 138, 250));
        Device(4, "ram", "Оперативная память", Color.FromArgb(79, 212, 194));
        Cell(0, 5, "Занято памяти");
        Cell(1, 5, "—", "memory", 2);
        status = Cell(0, 6, "Чтение датчиков…", span: 3);
        instructions = Cell(0, 7, "Базовый режим. Для графиков нужен Microsoft Edge WebView2 Runtime.", span: 3);
        instructions.ForeColor = Color.Silver;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true };
        Controls.Add(actions, 0, 8);
        SetColumnSpan(actions, 3);
        Button ActionButton(string caption, Action handler)
        {
            var button = new Button
            {
                AutoSize = true, Visible = false, Text = caption, Font = normal,
                BackColor = Color.FromArgb(43, 45, 54), ForeColor = ForeColor, FlatStyle = FlatStyle.Flat
            };
            button.Click += (_, _) => handler();
            actions.Controls.Add(button);
            return button;
        }
        getDriver = ActionButton("Сайт PawnIO", openPawnIo);
        restart = ActionButton("Перезапустить Pulse", () => restartPulse(elevate));
        if (uninstall != null)
        {
            var remove = ActionButton("Удалить Pulse с ПК", uninstall);
            remove.ForeColor = Color.Salmon;
            remove.Visible = true;
        }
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

        string Number(string key, string suffix) =>
            data.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.Number
                ? $"{item.GetDouble():0.#} {suffix}" : "—";

        foreach (var key in new[] { "cpu", "gpu", "ram" })
        {
            values[key + "Name"].Text = data.GetProperty(key + "Name").GetString();
            values[key + "Temp"].Text = Number(key + "Temp", "°C");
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
