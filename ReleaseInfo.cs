using System.Text.Json;

namespace Pulse;

internal record ReleaseInfo(Version Version, Uri Url, long Size, string Digest)
{
    internal const string Repo="tomoe-boop/Pulse";
    internal static ReleaseInfo? Parse(string json, Version current)
    {
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        string? tag=root.GetProperty("tag_name").GetString();
        if(root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean() ||
           tag is not ['v',..] || !Version.TryParse(tag[1..],out var version) ||
           version.Build<0 || version.Revision>=0 || tag!="v"+version) throw new InvalidDataException();
        if(version<=current) return null;
        var file=root.GetProperty("assets").EnumerateArray().Single(a=>a.GetProperty("name").GetString()=="Pulse-Setup.exe");
        var size=file.GetProperty("size").GetInt64();
        var digest=file.GetProperty("digest").GetString();
        var url=$"https://github.com/{Repo}/releases/download/{tag}/Pulse-Setup.exe";
        if(size is <=0 or > 268435456 || file.GetProperty("browser_download_url").GetString()!=url ||
           digest?.Length!=71 || !digest.StartsWith("sha256:",StringComparison.Ordinal) ||
           !digest[7..].All(Uri.IsHexDigit)) throw new InvalidDataException();
        return new(version,new Uri(url),size,digest[7..]);
    }
}
