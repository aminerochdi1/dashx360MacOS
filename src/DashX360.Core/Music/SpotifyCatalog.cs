using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DashX360.Core.Music;

/// <param name="Id">For example spotify:playlist:6gS3HhOiI17QNojjPuPzqc.</param>
public sealed record SpotifyPlaylist(string Id, string Title, string? Artwork = null);

/// <summary>Playlists and genres. Names and pictures come from Spotify's public link previews (oEmbed), which need no key.</summary>
public sealed partial class SpotifyCatalog(HttpClient http)
{
    /// <summary>Spotify's own "The Sound of ..." playlists, one for each genre.</summary>
    public static readonly IReadOnlyList<SpotifyPlaylist> Genres =
    [
        new("spotify:playlist:6gS3HhOiI17QNojjPuPzqc", "Pop"),
        new("spotify:playlist:7dowgSWOmvdpwNkGFMUs6e", "Rock"),
        new("spotify:playlist:6MXkE0uYF4XwU4VTtyrpfP", "Hip Hop"),
        new("spotify:playlist:6s5MoZzR70Qef7x4bVxDO1", "Rap"),
        new("spotify:playlist:1Wc17kLi2R2EsIACx5ElYt", "French Hip Hop"),
        new("spotify:playlist:60SHtDyagDjPnUpC7x1UD9", "Trap"),
        new("spotify:playlist:1rLnwJimWCmjp3f0mEbnkY", "R&B"),
        new("spotify:playlist:1YUIw9n6voqxPzawnEf3A2", "Soul"),
        new("spotify:playlist:0MBvtOIm5fuBbRHEltDY8A", "Funk"),
        new("spotify:playlist:0ZVSWcJIf7cvycEn9HUvps", "Disco"),
        new("spotify:playlist:3pDxuMpz94eDs7WFqudTbZ", "EDM"),
        new("spotify:playlist:6AzCASXpbvX5o3F8yaj1y0", "House"),
        new("spotify:playlist:5vBxJ3Y2DbAna3xBJpGz0z", "Trance"),
        new("spotify:playlist:1KEVi9iz4neinmHtysrz7A", "Afrobeats"),
        new("spotify:playlist:0TcXdt4sbITbwCwwFbKYyd", "Reggae"),
        new("spotify:playlist:0VKCDh1qcRXjMfDhGEXihm", "Reggaeton"),
        new("spotify:playlist:5tRvNV4dHaAbqPORml4YFS", "Latin Pop"),
        new("spotify:playlist:3T1Rft817cZ3pguTvaWaz3", "K-Pop"),
        new("spotify:playlist:4mijVkpSXJziPiOrK7YX4M", "Country"),
        new("spotify:playlist:4JuKjgd76AZn2fUaeXNCuo", "Folk"),
        new("spotify:playlist:6NbtuNCQqvy9FXg1eYNqjJ", "Classic Rock"),
        new("spotify:playlist:4XXr357Jej7eUBh7XPK8hb", "Indie Rock"),
        new("spotify:playlist:17qQT0G3yFjOJ02wWZaNCw", "Punk"),
        new("spotify:playlist:3pBfUFu8MkyiCYyZe849Ks", "Metal"),
        new("spotify:playlist:3RtFvzIXD7ulUCXkWdIOWW", "Cool Jazz"),
        new("spotify:playlist:3HYK6ri0GkvRcM6GkKh0hJ", "Classical"),
        new("spotify:playlist:2RmQ1WAONeEih0FWEK7CW5", "Soundtrack"),
    ];

    /// <summary>The id in a link or address of a playlist or album, or null.</summary>
    public static string? ParseLink(string text) =>
        Link().Match(text.Trim()) is { Success: true } match ? $"spotify:{match.Groups[1].Value}:{match.Groups[2].Value}" : null;

    [GeneratedRegex(@"^(?:spotify:|https://open\.spotify\.com/(?:intl-[a-z-]+/)?)(playlist|album)[:/]([A-Za-z0-9]+)(?:\?.*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    /// <summary>Null when Spotify does not show it publicly: deleted, or a private playlist.</summary>
    public async Task<SpotifyPlaylist?> FindAsync(string id)
    {
        var parts = id.Split(':');
        using var response = await http.GetAsync("https://open.spotify.com/oembed?url=" + Uri.EscapeDataString($"https://open.spotify.com/{parts[1]}/{parts[2]}"));
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest) return null;
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var title = json.RootElement.GetProperty("title").GetString();
        var artwork = json.RootElement.TryGetProperty("thumbnail_url", out var url) ? url.GetString() : null;
        return string.IsNullOrEmpty(title) ? null : new SpotifyPlaylist(id, title, artwork);
    }
}
