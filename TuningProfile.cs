using System.Text.Json;
using Microsoft.Win32;

namespace Pulse;

// Both dashboards use this same embedded schema. Voltages are stored as integer millivolts.
internal sealed record TuningField(string Id, string Group, string Label, string Unit,
    int Min, int Max, int Step, int Initial)
{
    internal bool Accepts(int value) => value >= Min && value <= Max && Step > 0 && (value - Min) % Step == 0;
}

// These values are local references only. No driver or firmware commands are sent.
internal static class TuningProfile
{
    internal const int MaxLength = 1024;
    const string ValueName = "TuningProfile";
    static readonly JsonSerializerOptions Strict = new() { AllowDuplicateProperties = false, MaxDepth = 2 };
    internal static IReadOnlyList<TuningField> Fields { get; } = ReadFields();

    static IReadOnlyList<TuningField> ReadFields()
    {
        using var stream = typeof(TuningProfile).Assembly.GetManifestResourceStream("Pulse.ui.tuning.json")
            ?? throw new InvalidDataException("Missing tuning schema.");
        var fields = JsonSerializer.Deserialize<TuningField[]>(stream, JsonSerializerOptions.Web);
        if (fields is not { Length: 11 } || fields.Select(f => f.Id).Distinct().Count() != fields.Length ||
            fields.Any(f => !f.Accepts(f.Initial) || !f.Accepts(f.Max)))
            throw new InvalidDataException("Invalid tuning schema.");
        return Array.AsReadOnly(fields);
    }

    static bool Valid(Dictionary<string, int>? values) =>
        values?.Count == Fields.Count &&
        Fields.All(f => values.TryGetValue(f.Id, out var value) && f.Accepts(value));

    internal static Dictionary<string, int>? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > MaxLength) return null;
        try
        {
            var values = JsonSerializer.Deserialize<Dictionary<string, int>>(json, Strict);
            return Valid(values) ? values : null;
        }
        catch (JsonException) { return null; }
    }

#if WINDOWS
    internal static Dictionary<string, int> Load()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Preferences.Key);
            if (Parse(key?.GetValue(ValueName) as string) is { } values) return values;
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
        return Fields.ToDictionary(f => f.Id, f => f.Initial);
    }

    internal static bool Save(Dictionary<string, int> values)
    {
        if (!Valid(values)) return false;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(Preferences.Key);
            key.SetValue(ValueName, JsonSerializer.Serialize(values), RegistryValueKind.String);
            return true;
        }
        catch (Exception) { return false; }
    }
#endif
}
