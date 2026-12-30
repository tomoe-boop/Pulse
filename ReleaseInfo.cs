using System.Text.Json;
using System.Text.RegularExpressions;

namespace Pulse;

internal record ReleaseInfo(Version Version, Uri Url, long Size, string Digest)
{
    internal const string Repo="tomoe-boop/Pulse";
    internal const string Latest=$"https://api.github.com/repos/{Repo}/releases/latest";

    static string? Text(JsonElement obj,string key) =>
        obj.ValueKind==JsonValueKind.Object && obj.TryGetProperty(key,out var value) &&
        value.ValueKind==JsonValueKind.String ? value.GetString() : null;

    static Version? Number(string? value)
    {
        if (value is null) return null;
        if (value.StartsWith("Pulse ",StringComparison.OrdinalIgnoreCase)) value=value[6..];
        if (value.StartsWith('v') || value.StartsWith('V')) value=value[1..];
        return Version.TryParse(value,out var v) && v.Build>=0 && v.Revision<0 && value==v.ToString() ? v : null;
    }

    // Only the historical "Pulse" tag may use a version from the release title.
    // Never infer a version from arbitrary release notes, a filename or a prerelease suffix.
    static (Version version,string tag) ReadVersion(JsonElement root)
    {
        if (root.ValueKind!=JsonValueKind.Object ||
            !root.TryGetProperty("draft",out var draft) || draft.ValueKind!=JsonValueKind.False ||
            !root.TryGetProperty("prerelease",out var preview) || preview.ValueKind!=JsonValueKind.False ||
            Text(root,"tag_name") is not string tag) throw new InvalidDataException();
        var title=Number(Text(root,"name"));
        var version=tag=="Pulse" ? title : Number(tag);
        if (version==null || (title!=null && title!=version) ||
            (tag!="Pulse" && tag!=version.ToString() && tag!="v"+version && tag!="V"+version))
            throw new InvalidDataException();
        return (version,tag);
    }

    static ReleaseInfo Installer(JsonElement root,Version version,string tag)
    {
        if (!root.TryGetProperty("assets",out var assets) || assets.ValueKind!=JsonValueKind.Array)
            throw new InvalidDataException();
        ReleaseInfo? installer=null;
        foreach (var file in assets.EnumerateArray())
        {
            var name=Text(file,"name");
            // GitHub normalizes "Pulse-Setup (2).exe" to "Pulse-Setup.2.exe".
            if (name==null || !Regex.IsMatch(name,@"\APulse-Setup(?:\.[0-9]{1,6})?\.exe\z")) continue;
            var url=$"https://github.com/{Repo}/releases/download/{tag}/{name}";
            var digest=Text(file,"digest");
            if (installer!=null || Text(file,"state")!="uploaded" ||
                !file.TryGetProperty("size",out var bytes) || bytes.ValueKind!=JsonValueKind.Number ||
                !bytes.TryGetInt64(out long size) || size is <=0 or >268435456 ||
                Text(file,"browser_download_url")!=url ||
                digest?.Length!=71 || !digest.StartsWith("sha256:",StringComparison.Ordinal) ||
                !digest[7..].All(Uri.IsHexDigit)) throw new InvalidDataException();
            installer=new(version,new Uri(url),size,digest[7..]);
        }
        return installer ?? throw new InvalidDataException();
    }

    internal static ReleaseInfo? Parse(string json, Version current, Action<Version>? found=null)
    {
        using var doc=JsonDocument.Parse(json);
        var (version,tag)=ReadVersion(doc.RootElement);
        if (version<=current) return null;
        found?.Invoke(version);
        return Installer(doc.RootElement,version,tag);
    }
}
