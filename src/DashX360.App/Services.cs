using DashX360.Core.Launching;
using DashX360.Core.Library;
using DashX360.Core.Music;
using DashX360.Core.Storage;
using DashX360.Core.Updates;
using DashX360.Core.Xbox;
using DashX360.Core.YouTube;

namespace DashX360.App;

public sealed record Services(LibraryService Library, Launcher Launcher, IProcessRunner Processes, XboxService Xbox, YouTubeService YouTube, SpotifyPlayer Spotify, SpotifyCatalog SpotifyCatalog, UpdateChecker Updates, JsonStore Store)
{
    public static Services CreateDefault()
    {
        var store = new JsonStore(JsonStore.DefaultFolder);
        var runner = new ProcessRunner();
        var keychain = new KeychainStore();
        var http = new HttpClient(XboxService.CreateHandler()) { Timeout = TimeSpan.FromSeconds(30) };
        return new Services(
            new LibraryService(new SteamScanner(SteamScanner.DefaultRoot), new MacAppScanner(MacAppScanner.DefaultFolders)),
            new Launcher(runner), runner,
            new XboxService(http, store, keychain, TimeProvider.System),
            new YouTubeService(http, store, keychain, TimeProvider.System),
            new SpotifyPlayer(runner, SpotifyPlayer.FindApp),
            new SpotifyCatalog(http),
            new UpdateChecker(http),
            store);
    }
}

public sealed record Settings
{
    public static readonly IReadOnlyList<(string Name, float Gain)> Volumes = [("Off", 0), ("Low", 0.35f), ("Medium", 0.7f), ("High", 1)];

    public float Gain => Volumes[Math.Clamp(Volume, 0, Volumes.Count - 1)].Gain;
    public string VolumeName => Volumes[Math.Clamp(Volume, 0, Volumes.Count - 1)].Name;

    public bool FullScreen { get; init; } = true;
    /// <summary>Id of the film played when the dashboard opens, or empty for none.</summary>
    public string StartupFilm { get; init; } = "xbox-360-2005";
    /// <summary>Index into <see cref="Volumes"/>.</summary>
    public int Volume { get; init; } = 2;
    /// <summary>"Blades" or "Metro".</summary>
    public string Style { get; init; } = "Blades";
    /// <summary>Background of the Metro dashboard: empty for the plain one, a bundled theme or a file name in the Themes folder.</summary>
    public string Theme { get; init; } = "";
    /// <summary>Ids of pinned items, in the order they were pinned.</summary>
    public List<string> Pins { get; init; } = [];
    /// <summary>Shows the current Spotify song on the dashboard.</summary>
    public bool NowPlaying { get; init; } = true;
    /// <summary>The user has opened Spotify here and macOS allowed it.</summary>
    public bool SpotifyAllowed { get; init; }
    /// <summary>Id of the station heard last in GTA V Radio.</summary>
    public string RadioStation { get; init; } = "";
    public int RadioVolume { get; init; } = 100;
    public RadioMode RadioMode { get; init; }
    /// <summary>YouTube video ids, last saved first.</summary>
    public List<string> WatchLater { get; init; } = [];
    /// <summary>Item ids, most recent first.</summary>
    public List<string> Recent { get; init; } = [];
    /// <summary>Items the user moved between Games and Apps.</summary>
    public Dictionary<string, ItemKind> Kinds { get; init; } = [];
}
