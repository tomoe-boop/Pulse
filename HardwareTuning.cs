using System.Text.Json;

namespace Pulse;

internal sealed record HardwareKnob(string Id, string Label, string Unit, int Min, int Max, int Step,
    string Source, Func<int> Read, Action<int> Write, Action Restore, bool Fan = false, string Context = "", Func<bool>? Available = null, Func<string?>? Blocked = null)
{
    internal bool Accepts(int n) => n >= Min && n <= Max && Step > 0 && ((long)n - Min) % Step == 0;
}

internal sealed record TuningOption(string id, string label, string unit, int min, int max, int step,
    string source, int current, bool active, bool fan, bool unknown)
{
    internal string Format(int n) => fan && n == min || id == "cpuCore" && n == 0 ? "Авто" :
        unit=="1/1024 V" ? $"{n*1000m/1024:0.000} мВ" : unit == "мкВ" ? $"{n / 1000000m:0.00000} В" : unit == "В" ? $"{n / 1000m:0.000} В" : $"{n} {unit}";
}
internal sealed record TuningState(TuningOption[] controls, Dictionary<string,string> reasons,
    string message, bool success, bool canElevate = false,
    Dictionary<string,int>? saved = null, string profile = "", string machine = "", bool vendorInstalled = false)
{
    public string type => "tuning-state";
    public string voltageTool => CpuVoltage.Tool(machine.Split('·')[0]);
    internal bool Active => controls.Any(c => c.active);
    internal string? Describe(string command, bool english=false)
    {
        if (command == "reset") return Active ? (english ? "Restore original settings and automatic fan control?" : "Вернуть исходные значения и автоматическое управление кулерами?") : null;
        var values = HardwareTuning.Parse(command);
        if (values == null) return null;
        var lines = new List<string>();
        foreach (var (id,n) in values)
        {
            var c = controls.SingleOrDefault(x => x.id == id);
            if (c == null || n < c.min || n > c.max || (n - c.min) % c.step != 0) return null;
            if(english)
            {
                static string Display(string v) => v.Replace("Авто","Auto").Replace("МГц","MHz").Replace("Вт","W").Replace(" В"," V").Replace(',','.');
                lines.Add($"{id} ({c.source})\n{Display(c.Format(c.current))} → {Display(c.Format(n))}");
                continue;
            }
            lines.Add($"{c.label} ({c.source})\n{c.Format(c.current)} → {c.Format(n)}");
        }
        if(english)
        {
            if(values.ContainsKey("cpuVoltage"))
                lines.Add("Undervolting may cause crashes and data loss. Voltage depends on load. Do not run other tuning tools.");
            return string.Join("\n\n", lines)+"\n\nSave your work. Changes may cause overheating, crashes and data loss. Closing the window minimizes Pulse to the tray. On exit Pulse will try to restore settings. Changes can persist after a crash.\n\nApply?";
        }
        if (values.ContainsKey("cpuVoltage"))
            lines.Add("Снижение напряжения может вызвать зависание или потерю данных. Проверяется параметр контроллера, фактическое напряжение меняется с нагрузкой. Не запускайте другие программы настройки ЦП.");
        return string.Join("\n\n", lines) + "\n\nИзменения могут вызвать перегрев, сбой и потерю данных. Сохраните работу. " +
            "Крестик свернёт Pulse в трей. При полном выходе Pulse попытается вернуть исходные настройки. После аварийного завершения изменения могут сохраниться.\n\nПрименить?";
    }
}

// One owner, the sensor polling loop. The UI never supplies bounds or device identifiers.
internal sealed class HardwareTuning
{
    static readonly JsonSerializerOptions Strict = new() { AllowDuplicateProperties = false, MaxDepth = 2 };
    readonly Dictionary<string, HardwareKnob> knobs = [];
    readonly Dictionary<string, int> original = [], current = [];
    readonly Dictionary<string,(int min,int max)> limits = [];
    readonly HashSet<string> active = [], uncertain = [];
    readonly HashSet<string> unreadable = [];
    long nextProtectionRetry;
    long nextVoltageRead;
    int? pendingVoltage;
    readonly Dictionary<string,string> reasons;
    readonly Func<string,bool> thermalSafe;
    readonly ProfileStore? store;
    readonly string machine;
    internal bool HasFans => active.Any(id => knobs[id].Fan);
    internal bool Active => active.Count != 0;
    internal bool NeedsProtection => active.Any(TuningSafety.Protected);
    internal bool NeedsGroup(string group) => group switch
    {
        "gpu" => active.Any(id=>id.StartsWith("gpu",StringComparison.Ordinal)),
        "cpu" => active.Contains("cpuFan") || active.Contains("cpuVoltage"),
        "ram" => active.Contains("ramFan"),
        "board" => active.Contains("cpuFan") || active.Contains("ramFan"),
        _ => false
    };
    bool Allowed(string id,int value) => knobs.TryGetValue(id,out var k) && k.Blocked?.Invoke()==null && k.Accepts(value) &&
        value >= limits[id].min && value <= limits[id].max;

    internal HardwareTuning(IEnumerable<HardwareKnob> available, Dictionary<string,string> reasons, Func<string,bool> thermalSafe, ProfileStore? store = null, string machine = "")
    {
        this.store = store;
        this.machine = machine;
        this.reasons = reasons;
        this.thermalSafe = thermalSafe;
        foreach (var k in available)
        {
            try
            {
                int n = k.Read();
                if (k.Min >= k.Max || !k.Accepts(n) || !k.Accepts(k.Max) || !TuningProfile.Fields.Any(f => f.Id == k.Id && f.Unit == k.Unit))
                    throw new InvalidOperationException("Некорректный диапазон драйвера.");
                var range = TuningSafety.Bounds(k,n);
                if (range.min >= range.max)
                    throw new InvalidOperationException("Защита Pulse исключает доступные изменения.");
                knobs.Add(k.Id, k);
                limits.Add(k.Id,range);
                original[k.Id] = current[k.Id] = n;
                reasons.Remove(k.Id);
            }
            catch (Exception ex) { reasons[k.Id] = ex.Message; }
        }
        LoadProfile();
    }

    internal Func<HardwareKnob>? VoltageProbe { get; init; }

    internal TuningState ConnectVoltage()
    {
        const string id="cpuVoltage";
        if (Active || knobs.ContainsKey(id) || VoltageProbe==null)
            return State("Для подключения сбросьте активные настройки и проверьте поддержку ЦП.",false);
        if (!thermalSafe(id)) return State("Нужна свежая температура ЦП ниже 80 °C.",false);
        try
        {
            var k=VoltageProbe();
            int initial=k.Read();
            if (k.Id!=id || k.Fan || k.Max!=initial || !k.Accepts(initial) || k.Min>=initial ||
                !(k.Unit=="мкВ" && k.Step==6250 && k.Min>=800000 && k.Max<=1350000 ||
                  k.Unit=="мВ" && k.Step is 1 or 2 or 5 or 10 && k.Min>=-150 && k.Max<=0 ||
                  k.Unit=="1/1024 V" && k.Step==1 && k.Min==-20 && k.Max==0 ||
                  k.Unit=="PSM" && k.Step==1 && k.Min>=-30 && k.Max<=0 && k.Max-k.Min<=5))
                throw new InvalidOperationException("Нет допустимого диапазона изменения напряжения.");
            var range=TuningSafety.Bounds(k,initial);
            knobs.Add(id,k);
            limits.Add(id,range);
            original[id]=current[id]=initial;
            reasons.Remove(id);
            LoadProfile();
            return State(k.Source+" подключён. Изменений пока нет. Доступно только снижение и возврат к исходному значению.");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            reasons[id]=ex is InvalidOperationException or TimeoutException ? ex.Message :
                "Интерфейс управления недоступен. Проверьте версию и состояние утилиты производителя.";
            return State(reasons[id],false);
        }
    }

    void LoadProfile()
    {
        store?.Load(knobs,Allowed);
    }

    internal static Dictionary<string,int>? Parse(string json)
    {
        if (json.Length > TuningProfile.MaxLength) return null;
        try
        {
            var values = JsonSerializer.Deserialize<Dictionary<string,int>>(json, Strict);
            return values is { Count: > 0 and <= 13 } ? values : null;
        }
        catch (JsonException) { return null; }
    }

    internal TuningState State(string message = "", bool success = true)
    {
        var unavailable=new Dictionary<string,string>(reasons);
        var options=new List<TuningOption>();
        foreach (var k in knobs.Values)
        {
            var blocked=k.Blocked?.Invoke();
            if (blocked!=null && !active.Contains(k.Id))
            {
                unavailable[k.Id]=blocked;
                continue;
            }
            options.Add(new(k.Id,k.Label,k.Unit,limits[k.Id].min,limits[k.Id].max,k.Step,k.Source,
                current[k.Id],active.Contains(k.Id),k.Fan,blocked!=null || uncertain.Contains(k.Id)));
        }
        var saved=store?.Values;
        if (saved!=null && saved.Keys.Any(id=>unavailable.ContainsKey(id))) saved=null;
        return new(options.ToArray(),unavailable,message,success,
            saved:saved,profile:store?.Status ?? "",machine:machine);
    }

    internal TuningState Verify()
    {
        List<string> errors = [];
        var expected = Active ? active.ToDictionary(id=>id,id=>current[id]) : store?.Values;
        if (expected is not { Count: > 0 }) return State("Нет настроек для сравнения.",false);
        var options = State().controls;
        foreach (var (id,n) in expected)
        {
            var option = options.FirstOrDefault(x=>x.id==id);
            if (option == null) { errors.Add("Регулятор недоступен."); continue; }
            try
            {
                if (knobs[id].Available?.Invoke() == false)
                {
                    errors.Add(option.label + " — изменился план или источник питания. Перезапустите Pulse.");
                    continue;
                }
                int actual = knobs[id].Read();
                if (actual != n || uncertain.Contains(id))
                    errors.Add($"{option.label} — ожидалось {option.Format(n)}, считано {option.Format(actual)}.");
            }
            catch (Exception ex) { errors.Add(option.label + " — " + ex.Message); }
        }
        return errors.Count == 0 ? State($"Проверено настроек: {expected.Count}. Все значения совпадают.")
            : State(string.Join(" ",errors),false);
    }

    void Set(HardwareKnob k, int value)
    {
        bool initial = original[k.Id] == value;
        if (k.Id=="cpuVoltage") pendingVoltage=value;
        if (initial) k.Restore();
        else k.Write(value);
        int observed = k.Read();
        if (observed != value)
            throw new InvalidOperationException($"Запрошено {value}, получено {observed} {k.Unit}.");
        if (k.Id=="cpuVoltage") pendingVoltage=null;
        current[k.Id] = observed;
        if (initial) active.Remove(k.Id);
        else active.Add(k.Id);
        uncertain.Remove(k.Id);
        unreadable.Remove(k.Id);
    }

    internal TuningState Apply(string command)
    {
        var request = Parse(command);
        if (request == null || request.Any(p => !Allowed(p.Key,p.Value)))
            return State("Недопустимый параметр или значение.", false);
        if (uncertain.Count != 0) return State("Сначала повторите сброс. Состояние оборудования не подтверждено.", false);
        var changes = new Stack<(HardwareKnob knob,int before)>();
        string label = "";
        try
        {
            // Reject the whole request before the first write if any device is unsafe.
            foreach (var (id,value) in request)
            {
                if (TuningSafety.Protected(id) && value != original[id] && !thermalSafe(id))
                    return State(knobs[id].Label + " — высокая температура или нет свежих показаний.",false);
            }
            foreach (var (id,value) in request)
            {
                var k = knobs[id];
                label = k.Label;
                if (k.Available?.Invoke() == false)
                    throw new InvalidOperationException("Сменился план или источник питания. Перезапустите Pulse.");
                if (current[id] == value) continue;
                if (TuningSafety.Protected(id) && value != original[id] && !thermalSafe(id))
                    throw new InvalidOperationException("Высокая температура или нет показаний датчика.");
                if (k.Read() != current[id])
                    throw new InvalidOperationException("Настройка изменилась вне Pulse. Перезапустите приложение.");
                if (id=="cpuVoltage" && value!=original[id] && !thermalSafe(id))
                    throw new InvalidOperationException("Данные температуры ЦП устарели во время проверки.");
                changes.Push((k,current[id]));
                Set(k,value);
            }
            foreach (var id in active.Union(request.Keys))
            {
                var k = knobs[id];
                label = k.Label;
                if (k.Available?.Invoke() == false || k.Read() != current[k.Id]) throw new InvalidOperationException("Драйвер изменил настройку.");
            }
            if (changes.Count == 0) return State("Изменений нет.");
            string confirmed = $"Подтверждено настроек: {changes.Count}.";
            if (request.ContainsKey("cpuVoltage")) confirmed+=" Уставка прочитана повторно. Vcore зависит от нагрузки.";
            if (store == null || !Active) return State(confirmed);
            var values = active.ToDictionary(id=>id,id=>current[id]);
            return store.Save(knobs,values) ? State(confirmed + " Профиль сохранён.")
                : State(confirmed + " Настройки применены, но сохранить профиль не удалось.",false);
        }
        catch (Exception ex)
        {
            string error = label + " — " + ex.Message;
            if (changes.Count == 0) return State(error, false);
            foreach (var (k,before) in changes)
            {
                try
                {
                    if (k.Id=="cpuVoltage")
                    {
                        // Never overwrite an unrecognized external value, even during rollback.
                        int live=k.Read();
                        if (live!=current[k.Id] && live!=pendingVoltage)
                            throw new InvalidOperationException("Стороннее изменение напряжения.");
                        if (live==before && current[k.Id]==before) { pendingVoltage=null; continue; }
                    }
                    else if (!k.Fan && current[k.Id] == before)
                    {
                        try { if (k.Read() == before) continue; }
                        catch { /* A failed read must not suppress the rollback attempt. */ }
                    }
                    Set(k,before);
                }
                catch { active.Add(k.Id); uncertain.Add(k.Id); }
            }
            return State(error + (uncertain.Count == 0 ? " Изменения отменены." :
                " Откат не подтверждён. Повторите сброс и проверьте настройки вручную."), false);
        }
    }

    internal TuningState Reset(bool protective = false)
    {
        var errors = new List<string>();
        nextProtectionRetry = 0;
        foreach (string id in active.ToArray())
        {
            var k = knobs[id];
            if (protective && !TuningSafety.Protected(id)) continue;
            try
            {
                if (!k.Fan && (id=="cpuVoltage" || !uncertain.Contains(id) || unreadable.Contains(id)))
                {
                    // A read failure alone does not grant permission to overwrite
                    // a different setting when the adapter becomes available again.
                    unreadable.Add(id);
                    int observed = k.Read();
                    unreadable.Remove(id);
                    if (id=="cpuVoltage" && observed==original[id])
                    {
                        pendingVoltage=null;
                        current[id]=observed;
                        active.Remove(id);
                        uncertain.Remove(id);
                        continue;
                    }
                    if (observed != current[id] && !(id=="cpuVoltage" && observed==pendingVoltage))
                    {
                        active.Remove(id);
                        uncertain.Remove(id);
                        knobs.Remove(id);
                        LoadProfile();
                        reasons[id] = "Изменено вне Pulse. Перезапустите приложение.";
                        errors.Add(k.Label + " изменена вне Pulse, пропускаем. Перезапустите Pulse.");
                        continue;
                    }
                }
                Set(k,original[id]);
            }
            catch (Exception ex) { uncertain.Add(id); errors.Add(k.Label + " — " + ex.Message); }
        }
        if (errors.Count != 0)
        {
            if (protective && NeedsProtection) nextProtectionRetry = Environment.TickCount64 + 5000;
            return State("Сброс не подтверждён. " + string.Join(" ",errors), false);
        }
        return protective ? State("Защита Pulse вернула исходные параметры защищаемых устройств из-за перегрева или потери показаний.",false)
                        : State("Исходные настройки восстановлены. Для кулеров запрошен автоматический режим.");
    }

    internal TuningState? Protect(bool readFailed = false)
    {
        if (Environment.TickCount64 < nextProtectionRetry) return null;
        if (readFailed && NeedsProtection) return Reset(true);
        foreach (var id in active)
        {
            var k = knobs[id];
            if (!TuningSafety.Protected(id)) continue;
            try
            {
                if (!thermalSafe(id) || uncertain.Contains(id) || (k.Fan && k.Read() != current[id])) return Reset(true);
                if(id=="cpuVoltage" && k.Source.StartsWith("Pulse · PawnIO",StringComparison.Ordinal)
                    && Environment.TickCount64>=nextVoltageRead)
                {
                    nextVoltageRead=Environment.TickCount64+5000;
                    if(k.Read()!=current[id]) return Reset(true);
                }
            }
            catch { return Reset(true); }
        }
        return null;
    }
}
