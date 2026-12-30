using Microsoft.Win32;
using System.Text.Json;

namespace Pulse;

// One per-user setting shared by the installed, portable and basic dashboards.
internal sealed record Preferences(string Theme = "graphite", bool Motion = true, string Unit = "C", int Rate = 1000, bool Snow = false, bool Oled = false, bool? PixelFont = null, string GpuModel = "gpu", string Language = "ru", bool CheckUpdates = false)
{
    internal string WindowTheme => Oled ? "oled" : Theme;
    internal const string Key = @"Software\PulseMonitor";
    internal const string Value = "Preferences";
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    internal static Preferences? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 256) return null;
        try
        {
            var p = JsonSerializer.Deserialize<Preferences>(json, Options);
            return p is { Theme: "graphite" or "light" or "ocean" or "plum" or "ice" or "pine" or "rose" or "amber" or "sunset" or "aurora" or "pixel",
                Language: "ru" or "en", GpuModel: "gpu" or "trio" or "halo", Unit: "C" or "F", Rate: 1000 or 2000 or 5000 } ? p : null;
        }
        catch (JsonException) { return null; }
    }

    internal string ToJson() => JsonSerializer.Serialize(this, Options);

    internal static Preferences Load()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return Parse(key?.GetValue(Value) as string) ?? new();
        }
        catch (Exception) { return new(); }
    }

    internal bool Save()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            key.SetValue(Value, ToJson());
            return true;
        }
        catch (Exception) { return false; }
    }
}
