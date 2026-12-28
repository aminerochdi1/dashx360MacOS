namespace DashX360.Core.Library;

public sealed class SteamScanner(string steamRoot)
{
    private const int StateFullyInstalled = 4;
    private const string SteamworksRedistributables = "228980";

    public static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Library", "Application Support", "Steam");

    public ScanResult Scan()
    {
        var items = new List<LibraryItem>();
        var warnings = new List<string>();
        if (!Directory.Exists(steamRoot))
        {
            warnings.Add($"Steam was not found at {steamRoot}.");
            return new ScanResult(items, warnings);
        }

        foreach (var library in FindLibraries(warnings))
        {
            var steamApps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamApps))
            {
                warnings.Add($"Steam library is not available: {library}");
                continue;
            }
            foreach (var manifest in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
            {
                try
                {
                    if (ReadManifest(manifest, steamApps) is { } item && items.All(i => i.Id != item.Id))
                        items.Add(item);
                }
                catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
                {
                    warnings.Add($"Could not read {manifest}: {e.Message}");
                }
            }
        }
        return new ScanResult(items, warnings);
    }

    private IEnumerable<string> FindLibraries(List<string> warnings)
    {
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(steamRoot) };
        var file = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (File.Exists(file))
        {
            try
            {
                var folders = VdfNode.Parse(File.ReadAllText(file))["libraryfolders"];
                foreach (var folder in folders?.Children.Values ?? Enumerable.Empty<VdfNode>())
                    if ((folder["path"]?.Value ?? folder.Value) is { Length: > 0 } path && Path.IsPathRooted(path))
                        libraries.Add(Path.GetFullPath(path));
            }
            catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
            {
                warnings.Add($"Could not read {file}: {e.Message}");
            }
        }
        return libraries;
    }

    private LibraryItem? ReadManifest(string manifest, string steamApps)
    {
        var state = VdfNode.Parse(File.ReadAllText(manifest))["AppState"]
            ?? throw new FormatException("AppState is missing.");
        var appId = state["appid"]?.Value;
        var name = state["name"]?.Value;
        var installDir = state["installdir"]?.Value;
        if (string.IsNullOrEmpty(appId) || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(installDir))
            throw new FormatException("appid, name or installdir is missing.");

        _ = int.TryParse(state["StateFlags"]?.Value, out var flags);
        var installPath = Path.Combine(steamApps, "common", installDir);
        if ((flags & StateFullyInstalled) == 0 || appId == SteamworksRedistributables || !Directory.Exists(installPath))
            return null;

        return new LibraryItem($"steam:{appId}", name, ItemSource.Steam, ItemKind.Game, installPath)
        {
            SteamAppId = appId,
            CoverPath = FindArtwork(appId, "library_600x900"),
            HeroPath = FindArtwork(appId, "library_hero"),
        };
    }

    /// <summary>Handles both cache layouts: "220_library_hero.jpg" and "220/[hash/]library_hero.jpg".</summary>
    private string? FindArtwork(string appId, string name)
    {
        var cache = Path.Combine(steamRoot, "appcache", "librarycache");
        foreach (var extension in new[] { ".jpg", ".png" })
        {
            var flat = Path.Combine(cache, $"{appId}_{name}{extension}");
            if (File.Exists(flat)) return flat;
            var folder = Path.Combine(cache, appId);
            if (Directory.Exists(folder)
                && Directory.EnumerateFiles(folder, name + extension, SearchOption.AllDirectories).FirstOrDefault() is { } nested)
                return nested;
        }
        return null;
    }
}

public sealed record ScanResult(IReadOnlyList<LibraryItem> Items, IReadOnlyList<string> Warnings);
