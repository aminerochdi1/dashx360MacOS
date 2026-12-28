namespace DashX360.Core.Library;

public sealed class LibraryService(SteamScanner steam, MacAppScanner apps)
{
    /// <summary>Bundle identifier set by build-mac.sh; the dashboard does not list itself.</summary>
    private const string OwnBundleId = "io.github.dashx360-mac";

    public ScanResult Scan()
    {
        var steamResult = steam.Scan();
        var appResult = apps.Scan();
        var steamTitles = steamResult.Items.Select(i => i.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Steam can add an .app shortcut for a game; the Steam entry already covers it.
        var items = steamResult.Items
            .Concat(appResult.Items.Where(i => i.BundleId != OwnBundleId && !steamTitles.Contains(i.Title)))
            .OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        return new ScanResult(items, [.. steamResult.Warnings, .. appResult.Warnings]);
    }
}
