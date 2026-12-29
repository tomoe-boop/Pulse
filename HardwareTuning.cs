using System.Text.Json;

namespace Pulse;

internal sealed record HardwareKnob(string Id, string Label, string Unit, int Min, int Max, int Step,
    string Source, Func<int> Read, Action<int> Write, Action Restore, bool Fan = false)
{
    internal bool Accepts(int n) => n >= Min && n <= Max && Step > 0 && ((long)n - Min) % Step == 0;
}

internal sealed record TuningOption(string id, string label, string unit, int min, int max, int step,
    string source, int current, bool active, bool fan, bool unknown)
{
    internal string Format(int n) => fan && n == min || id == "cpuCore" && n == 0 ? "Авто" :
        unit == "В" ? $"{n / 1000m:0.000} В" : $"{n} {unit}";
}
internal sealed record TuningState(TuningOption[] controls, Dictionary<string,string> reasons,
    string message, bool success, bool canElevate = false)
{
    public string type => "tuning-state";
    internal bool Active => controls.Any(c => c.active);
    internal string? Describe(string command)
    {
        if (command == "reset") return Active ? "Вернуть исходные значения и автоматическое управление кулерами?" : null;
        var values = HardwareTuning.Parse(command);
        if (values == null) return null;
        var lines = new List<string>();
        foreach (var (id,n) in values)
        {
            var c = controls.SingleOrDefault(x => x.id == id);
            if (c == null || n < c.min || n > c.max || (n - c.min) % c.step != 0) return null;
            lines.Add($"{c.label} ({c.source})\n{c.Format(c.current)} → {c.Format(n)}");
        }
        return string.Join("\n\n", lines) + "\n\nИзменения могут вызвать перегрев, сбой и потерю данных. Сохраните работу. " +
            "При штатном выходе Pulse попытается вернуть исходные настройки. После аварийного завершения изменения могут сохраниться.\n\nПрименить?";
    }
}

// One owner, the sensor polling loop. The UI never supplies bounds or device identifiers.
internal sealed class HardwareTuning
{
    static readonly JsonSerializerOptions Strict = new() { AllowDuplicateProperties = false, MaxDepth = 2 };
    readonly Dictionary<string, HardwareKnob> knobs = [];
    readonly Dictionary<string, int> original = [], current = [];
    readonly HashSet<string> active = [], uncertain = [];
    readonly Dictionary<string,string> reasons;
    readonly Func<string,bool> fanSafe;
    internal bool HasFans => active.Any(id => knobs[id].Fan);
    internal bool Active => active.Count != 0;

    internal HardwareTuning(IEnumerable<HardwareKnob> available, Dictionary<string,string> reasons, Func<string,bool> fanSafe)
    {
        this.reasons = reasons;
        this.fanSafe = fanSafe;
        foreach (var k in available)
        {
            try
            {
                int n = k.Read();
                if (k.Min >= k.Max || !k.Accepts(n) || !k.Accepts(k.Max) || !TuningProfile.Fields.Any(f => f.Id == k.Id && f.Unit == k.Unit))
                    throw new InvalidOperationException("Некорректный диапазон драйвера.");
                knobs.Add(k.Id, k);
                original[k.Id] = current[k.Id] = n;
                reasons.Remove(k.Id);
            }
            catch (Exception ex) { reasons[k.Id] = ex.Message; }
        }
    }

    internal static Dictionary<string,int>? Parse(string json)
    {
        if (json.Length > TuningProfile.MaxLength) return null;
        try
        {
            var values = JsonSerializer.Deserialize<Dictionary<string,int>>(json, Strict);
            return values is { Count: > 0 and <= 11 } ? values : null;
        }
        catch (JsonException) { return null; }
    }

    internal TuningState State(string message = "", bool success = true) => new(
        knobs.Values.Select(k => new TuningOption(k.Id,k.Label,k.Unit,k.Min,k.Max,k.Step,k.Source,
            current[k.Id],active.Contains(k.Id),k.Fan,uncertain.Contains(k.Id))).ToArray(), new(reasons), message, success);

    void Set(HardwareKnob k, int value)
    {
        bool initial = original[k.Id] == value;
        if (initial) k.Restore();
        else k.Write(value);
        int observed = k.Read();
        if (observed != value)
            throw new InvalidOperationException($"Запрошено {value}, получено {observed} {k.Unit}.");
        current[k.Id] = observed;
        if (initial) active.Remove(k.Id);
        else active.Add(k.Id);
        uncertain.Remove(k.Id);
    }

    internal TuningState Apply(string command)
    {
        var request = Parse(command);
        if (request == null || request.Any(p => !knobs.TryGetValue(p.Key, out var k) || !k.Accepts(p.Value)))
            return State("Недопустимый параметр или значение.", false);
        if (uncertain.Count != 0) return State("Сначала повторите сброс. Состояние оборудования не подтверждено.", false);
        var changes = new Stack<(HardwareKnob knob,int before)>();
        string label = "";
        try
        {
            foreach (var (id,value) in request)
            {
                var k = knobs[id];
                label = k.Label;
                if (current[id] == value) continue;
                if (k.Fan && value != original[id] && !fanSafe(id))
                    throw new InvalidOperationException("Высокая температура или нет показаний датчика.");
                if (k.Read() != current[id])
                    throw new InvalidOperationException("Настройка изменилась вне Pulse. Перезапустите приложение.");
                changes.Push((k,current[id]));
                Set(k,value);
            }
            foreach (var (k,_) in changes)
            {
                label = k.Label;
                if (k.Read() != current[k.Id]) throw new InvalidOperationException("Драйвер изменил настройку.");
            }
            return State(changes.Count == 0 ? "Изменений нет." : $"Подтверждено настроек: {changes.Count}. Проверены значения в драйвере или Windows.");
        }
        catch (Exception ex)
        {
            string error = label + " — " + ex.Message;
            if (changes.Count == 0) return State(error, false);
            foreach (var (k,before) in changes)
            {
                try
                {
                    if (!k.Fan && current[k.Id] == before && k.Read() == before) continue;
                    Set(k,before);
                }
                catch { active.Add(k.Id); uncertain.Add(k.Id); }
            }
            return State(error + (uncertain.Count == 0 ? " Изменения отменены." :
                " Откат не подтверждён. Повторите сброс и проверьте настройки вручную."), false);
        }
    }

    internal TuningState Reset(bool fansOnly = false)
    {
        var errors = new List<string>();
        foreach (string id in active.ToArray())
        {
            var k = knobs[id];
            if (fansOnly && !k.Fan) continue;
            try
            {
                if (!k.Fan && !uncertain.Contains(id) && k.Read() != current[id])
                {
                    active.Remove(id);
                    knobs.Remove(id);
                    reasons[id] = "Изменено вне Pulse. Перезапустите приложение.";
                    errors.Add(k.Label + " изменена вне Pulse, пропускаем. Перезапустите Pulse.");
                    continue;
                }
                Set(k,original[id]);
            }
            catch (Exception ex) { uncertain.Add(id); errors.Add(k.Label + " — " + ex.Message); }
        }
        if (errors.Count != 0) return State("Сброс не подтверждён. " + string.Join(" ",errors), false);
        return fansOnly ? State("Потеря обратной связи или высокая температура. Запрошен автоматический режим кулеров.",false)
                        : State("Исходные настройки восстановлены. Для кулеров запрошен автоматический режим.");
    }

    internal TuningState? ProtectFans()
    {
        foreach (var id in active)
        {
            var k = knobs[id];
            if (!k.Fan) continue;
            try
            {
                if (!fanSafe(id) || uncertain.Contains(id) || k.Read() != current[id]) return Reset(true);
            }
            catch { return Reset(true); }
        }
        return null;
    }
}
