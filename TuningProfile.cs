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
        if (fields is not { Length: 11 } || fields.Select(f => f.Id).Distinct().Count() != fields.Length ||
            fields.Any(f => !f.Accepts(f.Initial) || !f.Accepts(f.Max)))
            throw new InvalidDataException("Invalid tuning schema.");
        return Array.AsReadOnly(fields);
    }

}
