using System.Text.Json;

namespace Pulse;

// Both dashboards use this same embedded schema. Voltages are stored as integer millivolts.
internal sealed record TuningField(string Id, string Group, string Label, string Unit,
    int Min, int Max, int Step, int Initial)
{
    internal bool Accepts(int value) => value >= Min && value <= Max && Step > 0 && (value - Min) % Step == 0;
}

// The static ranges are used only by the standalone HTML demo.
internal static class TuningProfile
{
    internal const int MaxLength = 1024;
    internal static IReadOnlyList<TuningField> Fields { get; } = ReadFields();

    static IReadOnlyList<TuningField> ReadFields()
    {
        using var stream = typeof(TuningProfile).Assembly.GetManifestResourceStream("Pulse.ui.tuning.json")
            ?? throw new InvalidDataException("Missing tuning schema.");
        var fields = JsonSerializer.Deserialize<TuningField[]>(stream, JsonSerializerOptions.Web);
        if (fields is not { Length: 13 } || fields.Select(f => f.Id).Distinct().Count() != fields.Length ||
            fields.Any(f => !f.Accepts(f.Initial) || !f.Accepts(f.Max)))
            throw new InvalidDataException("Invalid tuning schema.");
        return Array.AsReadOnly(fields);
    }

}

// Separate from the old demonstration profile. A saved value is only a candidate
// for the editor. Nothing here can issue a hardware command.
internal sealed record SavedSetting(int Value, string Context, string Source, string Label, string Unit, int Min, int Max, int Step);
internal sealed record SavedProfile(string Hardware, Dictionary<string,SavedSetting> Settings);
internal sealed class ProfileStore(string hardware, Func<string?> read, Action<string> write)
{
    internal Dictionary<string,int> Values { get; private set; } = [];
    internal string Status { get; private set; } = "Профиля пока нет";
    static readonly JsonSerializerOptions Strict = new() { AllowDuplicateProperties = false, MaxDepth = 5 };

    internal void Load(Dictionary<string,HardwareKnob> knobs, Func<string,int,bool> allowed)
    {
        Values = [];
        try
        {
            var json = read();
            if (json == null) return;
            if (json.Length > 16384) throw new InvalidDataException();
            var data = JsonSerializer.Deserialize<SavedProfile>(json, Strict);
            if (data?.Settings is not { Count: > 0 and <= 13 }) throw new InvalidDataException();
            Status = "Конфигурация ПК изменилась. Профиль недоступен.";
            if (data.Hardware != hardware) return;
            Status = "Регуляторы или диапазоны изменились. Профиль недоступен.";
            foreach (var (id,s) in data.Settings)
                if (!knobs.TryGetValue(id,out var k) || !allowed(id,s.Value) || s.Context != k.Context || s.Source != k.Source ||
                    s.Label != k.Label || s.Unit != k.Unit || s.Min != k.Min || s.Max != k.Max || s.Step != k.Step) return;
            Values = data.Settings.ToDictionary(p=>p.Key,p=>p.Value.Value);
            Status = "Сохранённый профиль";
        }
        catch { Status = "Не удалось прочитать профиль"; }
    }

    internal bool Save(Dictionary<string,HardwareKnob> knobs, Dictionary<string,int> values)
    {
        try
        {
            var settings = values.ToDictionary(p=>p.Key,p=>{
                var k = knobs[p.Key];
                return new SavedSetting(p.Value,k.Context,k.Source,k.Label,k.Unit,k.Min,k.Max,k.Step);
            });
            write(JsonSerializer.Serialize(new SavedProfile(hardware,settings)));
            Values = new(values);
            Status = "Сохранённый профиль";
            return true;
        }
        catch { return false; }
    }

#if WINDOWS
    internal static ProfileStore Windows(string hardware)
    {
        const string name = "VerifiedProfile";
        return new(hardware, ()=>{
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Preferences.Key);
            return key?.GetValue(name) as string;
        }, json=>{
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Preferences.Key);
            key.SetValue(name,json);
        });
    }
#endif
}
