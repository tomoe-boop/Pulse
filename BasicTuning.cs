using System.Globalization;

namespace Pulse;

sealed partial class BasicView
{
    TableLayoutPanel BuildTuning(out Action<Palette> applyTheme)
    {
        var pane = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2, Padding = new Padding(LogicalToDeviceUnits(16))
        };
        pane.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pane.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        void Row(Control first, Control? second = null)
        {
            int row = pane.RowCount++;
            pane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            pane.Controls.Add(first, 0, row);
            if (second == null) pane.SetColumnSpan(first, 2);
            else pane.Controls.Add(second, 1, row);
        }
        Label Caption(string text) => new()
        {
            AutoSize = true, Dock = DockStyle.Fill, Text = text, UseMnemonic = false,
            Padding = new Padding(6, 5, 6, 2), Margin = Padding.Empty
        };

        // This draft is independent of the sensor snapshots and survives tab changes.
        var draft = TuningProfile.Load();
        var sliders = new Dictionary<string, TrackBar>();
        var titles = new Dictionary<string, Label>();
        var note = Caption("Локальный профиль Pulse. Значения сохраняются только в приложении и не меняют работу оборудования.");
        var result = Caption("");
        Row(note);
        foreach (var (group, name) in new[] { ("gpu", "Видеокарта"), ("cpu", "Процессор (CPU)"), ("ram", "Оперативная память (ОЗУ)") })
        {
            var title = Caption(name);
            title.Margin = new Padding(0, 12, 0, 4);
            title.Font = heading;
            titles[group] = title;
            Row(title);
            foreach (var field in TuningProfile.Fields.Where(f => f.Group == group))
            {
                var value = Caption("");
                value.TextAlign = ContentAlignment.MiddleRight;
                Row(Caption(field.Label), value);
                var slider = new TrackBar
                {
                    AccessibleName = name + " · " + field.Label, Dock = DockStyle.Fill,
                    AutoSize = false, Height = LogicalToDeviceUnits(30), TickStyle = TickStyle.None,
                    Minimum = 0, Maximum = (field.Max - field.Min) / field.Step, SmallChange = 1,
                    Value = (draft.GetValueOrDefault(field.Id, field.Initial) - field.Min) / field.Step,
                    Margin = new Padding(0, 0, 0, 3)
                };
                sliders[field.Id] = slider;
                void RefreshValue()
                {
                    int raw = field.Min + slider.Value * field.Step;
                    draft[field.Id] = raw;
                    string number = field.Unit == "В"
                        ? (raw / 1000m).ToString("0.000", CultureInfo.GetCultureInfo("ru-RU"))
                        : raw.ToString();
                    value.Text = (number + " " + field.Unit).TrimEnd();
                }
                RefreshValue();
                slider.ValueChanged += (_, _) =>
                {
                    RefreshValue();
                    result.Text = "Чтобы сохранить изменения, нажмите «Применить».";
                };
                Row(slider);
            }
        }

        var actions = new FlowLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 12, 0, 0)
        };
        var save = ActionButton(actions, "Применить", (_, _) =>
        {
            result.Text = TuningProfile.Save(draft)
                ? "Профиль сохранён в Pulse. Параметры оборудования не изменены."
                : "Не удалось сохранить профиль. Попробуйте ещё раз.";
        });
        var reset = ActionButton(actions, "Сбросить по умолчанию", (_, _) =>
        {
            foreach (var field in TuningProfile.Fields)
                sliders[field.Id].Value = (field.Initial - field.Min) / field.Step;
            result.Text = "Выбраны значения по умолчанию. Для сохранения нажмите «Применить».";
        });
        Row(result);
        Row(actions);
        pane.SizeChanged += (_, _) =>
        {
            int width = Math.Max(1, pane.ClientSize.Width - pane.Padding.Horizontal);
            note.MaximumSize = result.MaximumSize = actions.MaximumSize = new Size(width, 0);
        };
        applyTheme = palette =>
        {
            foreach (Control control in pane.Controls)
                control.BackColor = Rgb(palette.Surface);
            note.BackColor = result.BackColor = actions.BackColor = Rgb(palette.Background);
            note.ForeColor = Rgb(palette.Muted);
            titles["gpu"].ForeColor = Rgb(palette.Gpu);
            titles["cpu"].ForeColor = Rgb(palette.Accent);
            titles["ram"].ForeColor = Rgb(palette.Ram);
            save.BackColor = Rgb(palette.Accent);
            save.ForeColor = Rgb(palette.Background);
            reset.BackColor = Rgb(palette.Surface);
            reset.ForeColor = Rgb(palette.Text);
        };
        return pane;
    }
}
