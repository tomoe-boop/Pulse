using System.Text.Json;

namespace Pulse;

sealed partial class BasicView
{
    internal Action<string>? RequestTuning;
    Action<JsonElement>? showGpuReadings;
    internal Action<TuningState> SetTuning { get; private set; } = null!;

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
        var draft = new Dictionary<string,int>();
        var options = new Dictionary<string,TuningOption>();
        var labels = new Dictionary<string,Label>();
        var values = new Dictionary<string,Label>();
        showGpuReadings = data =>
        {
            if (!data.TryGetProperty("nvidia",out var flag) || flag.ValueKind!=JsonValueKind.True)
            {
                foreach (string key in new[]{"gpuVoltage","gpuTempLimit"})
                    if (!options.ContainsKey(key)) values[key].Text="—";
                return;
            }
            if (!options.ContainsKey("gpuVoltage"))
                values["gpuVoltage"].Text=data.TryGetProperty("gpuCoreVoltage",out var v) &&
                    v.ValueKind==JsonValueKind.Number ? $"{v.GetDouble():0.000} В" : "—";
            if (!options.ContainsKey("gpuTempLimit"))
                values["gpuTempLimit"].Text=data.TryGetProperty("nvThermal",out var t) &&
                    t.ValueKind==JsonValueKind.Object && t.TryGetProperty("target",out var target) &&
                    target.ValueKind==JsonValueKind.Number ? $"{target.GetInt32()} °C" : "—";
        };
        bool loading = false;
        Button? applyButton = null;
        Button? resetButton = null;
        var sliders = new Dictionary<string, TrackBar>();
        var titles = new Dictionary<string, Label>();
        var note = Caption("Проверяем возможности оборудования…");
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
                labels[field.Id] = Caption(field.Label);
                values[field.Id] = value;
                Row(labels[field.Id], value);
                var slider = new TrackBar
                {
                    AccessibleName = name + " · " + field.Label, Dock = DockStyle.Fill,
                    AutoSize = false, Height = LogicalToDeviceUnits(30), TickStyle = TickStyle.None,
                    Minimum = 0, Enabled = false, Margin = new Padding(0, 0, 0, 3)
                };
                sliders[field.Id] = slider;
                slider.ValueChanged += (_, _) =>
                {
                    if (loading || !options.TryGetValue(field.Id,out var o)) return;
                    int n = o.min + slider.Value * o.step;
                    value.Text = o.Format(n);
                    if (n == o.current) draft.Remove(field.Id);
                    else draft[field.Id] = n;
                    applyButton!.Enabled = draft.Count > 0;
                    resetButton!.Enabled = draft.Count > 0 || options.Values.Any(x => x.active);
                    result.Text = draft.Count > 0 ? "Для записи в драйвер или Windows нажмите «Применить»." : "";
                };
                Row(slider);
            }
        }

        var actions = new FlowLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 12, 0, 0)
        };
        TuningState? last = null;
        var save = applyButton = ActionButton(actions, "Применить", (_, _) =>
            RequestTuning?.Invoke(JsonSerializer.Serialize(draft)));
        var reset = resetButton = ActionButton(actions, "Сбросить по умолчанию", (_, _) =>
        {
            if (last?.Active == true) RequestTuning?.Invoke("reset");
            else if (last != null) SetTuning(last with {message = "Черновик сброшен."});
        });
        var load = ActionButton(actions, "Загрузить профиль", (_,_) =>
        {
            if (last?.saved == null || draft.Count != 0) return;
            foreach (var (id,n) in last.saved)
            {
                var o = options[id];
                sliders[id].Value = (n-o.min)/o.step;
            }
            result.Text = draft.Count == 0 ? "Значения совпадают." : "Проверьте профиль и нажмите «Применить».";
        });
        var voltage = ActionButton(actions, "Проверить доступ к напряжению ЦП", (_,_) =>
        {
            if (draft.Count==0) RequestTuning?.Invoke("voltage-probe");
            else result.Text="Сначала примените или сбросьте черновик.";
        });
        voltage.Enabled=false;
        var verify = ActionButton(actions, "Проверить", (_,_) => RequestTuning?.Invoke("verify"));
        foreach (var bar in sliders.Values) bar.ValueChanged += (_,_) =>
        {
            if (loading) return;
            load.Enabled = draft.Count == 0 && last?.saved?.Count > 0 && !last.Active;
            verify.Enabled = draft.Count == 0 && (last?.Active == true || last?.saved?.Count > 0);
        };
        load.Enabled = verify.Enabled = save.Enabled = reset.Enabled = false;
        SetTuning = state =>
        {
            loading = true;
            last = state;
            options = state.controls.ToDictionary(o => o.id);
            voltage.Visible=state.voltageTool!="" && !options.ContainsKey("cpuVoltage");
            voltage.Enabled=!state.Active;
            draft.Clear();
            save.Enabled = false;
            reset.Enabled = state.Active;
            load.Enabled = state.saved?.Count > 0 && !state.Active;
            verify.Enabled = state.Active || load.Enabled;
            note.Text = (state.Active ? "Крестик свернёт Pulse в трей. Полный выход — через меню значка.\n" : "") + state.machine + "\n" + state.profile +
                "\nСброс возвращает настройки начала сеанса. Для изменений в BIOS / UEFI нужна перезагрузка ПК.";
            result.Text = state.message;
            foreach (var f in TuningProfile.Fields)
            {
                var bar = sliders[f.Id];
                bar.Enabled = options.TryGetValue(f.Id,out var o) && !o.unknown;
                bar.Visible = bar.Enabled;
                if (o?.unknown == true)
                {
                    labels[f.Id].Text = f.Label + " · Проверьте вручную и повторите сброс.";
                    values[f.Id].Text = "—";
                    continue;
                }
                if (o == null)
                {
                    labels[f.Id].Text = f.Label + " · " + state.reasons.GetValueOrDefault(f.Id,"Недоступно");
                    values[f.Id].Text = "—";
                    continue;
                }
                labels[f.Id].Text = o.label + " · " + o.source;
                bar.Maximum = (o.max - o.min)/o.step;
                bar.Value = (o.current-o.min)/o.step;
                values[f.Id].Text = o.Format(o.current);
            }
            loading = false;
        };
        Row(result);
        Row(actions);
        pane.SizeChanged += (_, _) =>
        {
            int width = Math.Max(1, pane.ClientSize.Width - pane.Padding.Horizontal);
            foreach (var label in labels.Values) label.MaximumSize = new Size(Math.Max(100,width-110),0);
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
            load.BackColor = verify.BackColor = reset.BackColor = Rgb(palette.Surface);
            load.ForeColor = verify.ForeColor = reset.ForeColor = Rgb(palette.Text);
        };
        return pane;
    }
}
