namespace DashX360.Core.Library;

public sealed class MacAppScanner(IReadOnlyList<string> folders)
{
    private const int MaxDepth = 3;

    public static IReadOnlyList<string> DefaultFolders { get; } =
    [
        "/Applications",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications"),
        "/System/Applications",
    ];

    public ScanResult Scan()
    {
        var items = new List<LibraryItem>();
        var warnings = new List<string>();
        foreach (var folder in folders)
            if (Directory.Exists(folder)) ScanFolder(folder, 0, items, warnings);
        return new ScanResult(items, warnings);
    }

    private static void ScanFolder(string folder, int depth, List<LibraryItem> items, List<string> warnings)
    {
        string[] children;
        try
        {
            children = Directory.GetDirectories(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"Could not open {folder}: {e.Message}");
            return;
        }
        foreach (var child in children)
        {
            if (Path.GetFileName(child).StartsWith('.')) continue;
            if (!child.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
            {
                if (depth + 1 < MaxDepth) ScanFolder(child, depth + 1, items, warnings);
                continue;
            }
            try
            {
                if (ReadApp(child) is { } item && items.All(i => i.Id != item.Id)) items.Add(item);
            }
            catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
            {
                warnings.Add($"Could not read {child}: {e.Message}");
            }
        }
    }

    private static LibraryItem? ReadApp(string bundle)
    {
        var contents = Path.Combine(bundle, "Contents");
        var plist = Path.Combine(contents, "Info.plist");
        if (!File.Exists(plist)) return null; // iPhone apps and broken bundles

        var info = Plist.ReadTopLevel(File.ReadAllBytes(plist));
        string? Text(string key) => info.GetValueOrDefault(key) as string;
        bool Flag(string key) => info.GetValueOrDefault(key) switch
        {
            bool value => value,
            long value => value != 0,
            string value => value is "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase)
                || value.Equals("yes", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };

        // Apple's game categories are "public.app-category.games" and "public.app-category.<genre>-games".
        var isGame = Text("LSApplicationCategoryType")?.EndsWith("games", StringComparison.OrdinalIgnoreCase) == true;
        var isUtility = Flag("LSUIElement") || Flag("LSBackgroundOnly")
            || Path.GetFileName(Path.GetDirectoryName(bundle)) == "Utilities";

        return new LibraryItem($"app:{bundle}", Path.GetFileNameWithoutExtension(bundle), ItemSource.MacApp,
            isGame ? ItemKind.Game : isUtility ? ItemKind.Utility : ItemKind.App, bundle)
        {
            BundleId = Text("CFBundleIdentifier"),
            IconPath = FindIcon(contents, Text("CFBundleIconFile") ?? Text("CFBundleIconName")),
        };
    }

    private static string? FindIcon(string contents, string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (!name.EndsWith(".icns", StringComparison.OrdinalIgnoreCase)) name += ".icns";
        var path = Path.Combine(contents, "Resources", name);
        return File.Exists(path) ? path : null;
    }
}
