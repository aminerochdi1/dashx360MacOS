using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using DashX360.Core.Launching;

namespace DashX360.Core.Music;

public enum SpotifyState
{
    Unknown,
    /// <summary>Spotify is installed but not running.</summary>
    Closed,
    /// <summary>Running with nothing chosen.</summary>
    Stopped,
    Paused,
    Playing,
    /// <summary>The user did not allow DashX360 to control Spotify.</summary>
    Denied,
}

public sealed record SpotifyTrack(string Id, string Title, string Artist, string Album, string? Artwork, double Seconds);

public sealed record SpotifyStatus(SpotifyState State, SpotifyTrack? Track = null, double Position = 0, int Volume = 0, bool Shuffle = false, bool Repeat = false);

/// <summary>
/// Controls the Spotify app on this Mac with its AppleScript commands. Needs no key and no Premium; macOS asks the user once for permission.
/// </summary>
public sealed partial class SpotifyPlayer(IProcessRunner runner, Func<string?> findApp)
{
    private const char Separator = '\u001f';

    // Asking whether Spotify runs does not start it; anything else would. Numbers are made whole with div, because AppleScript writes
    // decimals with the comma or the point of the user's language. Names start with "the" to stay clear of words that scripts reserve.
    private const string StatusScript = """
        if application "Spotify" is not running then return "closed"
        set theBreak to character id 31
        tell application "Spotify"
            if player state is playing then
                set theState to "playing"
            else if player state is paused then
                set theState to "paused"
            else
                return "stopped"
            end if
            set theTrack to current track
            set theId to id of theTrack
            set theTitle to name of theTrack
            set theArtist to artist of theTrack
            set theAlbum to album of theTrack
            set theCover to ""
            try
                set theCover to artwork url of theTrack
            end try
            set theLength to duration of theTrack
            set thePosition to player position
            set theVolume to sound volume
            set theShuffle to shuffling
            set theRepeat to repeating
        end tell
        set theLength to (theLength div 1) as text
        set thePosition to ((thePosition * 1000) div 1) as text
        return theState & theBreak & theId & theBreak & theTitle & theBreak & theArtist & theBreak & theAlbum & theBreak & theCover & theBreak & theLength & theBreak & thePosition & theBreak & (theVolume as text) & theBreak & (theShuffle as text) & theBreak & (theRepeat as text)
        """;

    public bool IsInstalled => findApp() is not null;

    /// <summary>Folder of the Spotify app, or null.</summary>
    public static string? FindApp() => new[] { "/Applications", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications") }
        .Select(folder => Path.Combine(folder, "Spotify.app")).FirstOrDefault(Directory.Exists);

    /// <summary>Starts Spotify without showing its window. Does nothing when it already runs, because opening a running app brings its window back.</summary>
    /// <returns>True when it was closed.</returns>
    public async Task<bool> StartAsync()
    {
        if (await RunAsync("return application \"Spotify\" is running") is ("true", _)) return false;
        var (exitCode, _, error) = await runner.RunAsync("/usr/bin/open", ["-g", "-j", "-a", "Spotify"], CancellationToken.None);
        if (exitCode != 0) throw new InvalidOperationException($"Spotify could not be started: {error.Trim()}");
        return true;
    }

    public async Task<SpotifyStatus> ReadAsync()
    {
        // Without the app, macOS would show a window asking where Spotify is.
        if (!IsInstalled) return new SpotifyStatus(SpotifyState.Closed);
        var (output, denied) = await RunAsync(StatusScript);
        if (denied) return new SpotifyStatus(SpotifyState.Denied);
        if (output is null or "stopped") return new SpotifyStatus(SpotifyState.Stopped);
        if (output == "closed") return new SpotifyStatus(SpotifyState.Closed);
        var parts = output.Split(Separator);
        if (parts.Length != 11) throw new InvalidOperationException("Spotify sent an answer that could not be read.");
        // Spotify gives some picture addresses without encryption; the same server has them with it.
        var artwork = parts[5].StartsWith("http://", StringComparison.Ordinal) ? "https://" + parts[5][7..] : parts[5];
        return new SpotifyStatus(parts[0] == "playing" ? SpotifyState.Playing : SpotifyState.Paused,
            new SpotifyTrack(parts[1], parts[2], parts[3], parts[4], artwork.StartsWith("https://", StringComparison.Ordinal) ? artwork : null, Number(parts[6]) / 1000),
            Number(parts[7]) / 1000, (int)Number(parts[8]), parts[9] == "true", parts[10] == "true");
    }

    /// <summary>Songs and podcast episodes can be played again by their id; adverts and files on this Mac cannot.</summary>
    public static bool IsSong(string id) => SongId().IsMatch(id);

    [GeneratedRegex("^spotify:(track|episode):[A-Za-z0-9]+$")]
    private static partial Regex SongId();

    [GeneratedRegex("^spotify:(playlist|album):[A-Za-z0-9]+$")]
    private static partial Regex ListId();

    /// <summary>
    /// Plays a song, playlist or album. The AppleScript command "play track" also brings Spotify's window to the front, a known fault of
    /// Spotify, so the command-line tool inside Spotify 1.3 and later comes first. The tool is not documented and can be missing or change.
    /// </summary>
    /// <returns>Null, or why the tool could not do it and AppleScript was used.</returns>
    public async Task<string?> PlayAsync(string id)
    {
        if (!IsSong(id) && !ListId().IsMatch(id)) throw new ArgumentException("Not something Spotify can play.", nameof(id));
        var (output, error) = await RunToolAsync("play", id);
        if (output is not null) return null;
        await CommandAsync($"play track \"{id}\"");
        return error;
    }

    /// <summary>The playlists in the user's Spotify library, or null with the reason. Needs Spotify to be running.</summary>
    public async Task<(IReadOnlyList<SpotifyPlaylist>? Playlists, string Error)> ReadPlaylistsAsync()
    {
        const int pageSize = 50, maxPages = 20;
        var found = new List<SpotifyPlaylist>();
        for (var page = 0; page < maxPages; page++)
        {
            var (output, error) = await RunToolAsync("library", "list", "--type", "playlist", "--limit", $"{pageSize}", "--offset", $"{page * pageSize}", "--format", "json");
            if (output is null) return (null, error);
            try
            {
                using var json = JsonDocument.Parse(output);
                var items = json.RootElement.GetProperty("items");
                var before = found.Count;
                foreach (var item in items.EnumerateArray())
                    if (item.GetProperty("uri").GetString() is { } uri && ListId().IsMatch(uri) && found.All(p => p.Id != uri))
                        found.Add(new SpotifyPlaylist(uri, item.GetProperty("name").GetString() ?? "Playlist"));
                // A full page means there can be more, whatever has_more says; a page with nothing new is the end.
                var more = json.RootElement.TryGetProperty("has_more", out var flag) && flag.ValueKind == JsonValueKind.True;
                if (found.Count == before || !more && items.GetArrayLength() < pageSize) break;
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                return (null, "Spotify's tool sent an answer that could not be read.");
            }
        }
        return (found, "");
    }

    private async Task<(string? Output, string Error)> RunToolAsync(params string[] arguments)
    {
        if (findApp() is not { } app) return (null, "Spotify is not installed.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            var (exitCode, output, error) = await runner.RunAsync(Path.Combine(app, "Contents", "MacOS", "spotify_cli"), arguments, timeout.Token);
            return exitCode == 0 ? (output, "") : (null, error.Trim());
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return (null, "This version of Spotify has no command-line tool.");
        }
        catch (OperationCanceledException)
        {
            return (null, "Spotify's tool did not answer.");
        }
    }

    public Task PlayPauseAsync() => CommandAsync("playpause");
    public Task NextAsync() => CommandAsync("next track");
    public Task PreviousAsync() => CommandAsync("previous track");
    public Task SetVolumeAsync(int percent) => CommandAsync($"set sound volume to {Math.Clamp(percent, 0, 100)}");
    public Task SeekAsync(double seconds) => CommandAsync($"set player position to {(int)Math.Max(0, seconds)}");
    public Task SetShuffleAsync(bool on) => CommandAsync($"set shuffling to {(on ? "true" : "false")}");
    public Task SetRepeatAsync(bool on) => CommandAsync($"set repeating to {(on ? "true" : "false")}");

    private Task CommandAsync(string command) => RunAsync($"if application \"Spotify\" is running then tell application \"Spotify\" to {command}");

    private async Task<(string? Output, bool Denied)> RunAsync(string script)
    {
        var (exitCode, output, error) = await runner.RunAsync("/usr/bin/osascript", ["-e", script], CancellationToken.None);
        if (exitCode == 0) return (output.TrimEnd('\n'), false);
        if (error.Contains("-1743", StringComparison.Ordinal)) return (null, true); // not allowed by the user
        if (error.Contains("-1728", StringComparison.Ordinal)) return (null, false); // there is no current track
        if (error.Contains("-600", StringComparison.Ordinal)) return ("closed", false); // quit in the meantime
        throw new InvalidOperationException(error.Trim());
    }

    private static double Number(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0;
}
