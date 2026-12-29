using System.Net;
using System.Text.Json;

namespace DashX360.Core.Updates;

/// <param name="Page">Release notes on GitHub.</param>
/// <param name="Download">Address of the disk image, or of the page when there is none.</param>
public sealed record AppRelease(Version Version, string Page, string Download);

/// <summary>Reads the latest release of this project on GitHub. Sends nothing about the user and needs no key.</summary>
public sealed class UpdateChecker(HttpClient http)
{
    public const string Repository = "https://github.com/aminerochdi1/dashx360MacOS";
    private const string Address = "https://api.github.com/repos/aminerochdi1/dashx360MacOS/releases/latest";

    /// <summary>The latest release, or null when there is none yet.</summary>
    public async Task<AppRelease?> FindLatestAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Address);
        request.Headers.Add("User-Agent", "DashX360"); // GitHub refuses requests without one
        request.Headers.Add("Accept", "application/vnd.github+json");
        using var response = await http.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var tag = json.RootElement.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v'), out var version) || version.Build < 0) return null;
        // Only addresses of this project are ever opened.
        var page = $"{Repository}/releases/tag/{Uri.EscapeDataString(tag)}";
        var download = json.RootElement.GetProperty("assets").EnumerateArray()
            .Select(a => a.GetProperty("browser_download_url").GetString() ?? "")
            .FirstOrDefault(a => a.StartsWith($"{Repository}/releases/download/", StringComparison.OrdinalIgnoreCase) && a.EndsWith(".dmg", StringComparison.OrdinalIgnoreCase));
        return new AppRelease(new Version(version.Major, version.Minor, version.Build), page, download ?? page);
    }
}
