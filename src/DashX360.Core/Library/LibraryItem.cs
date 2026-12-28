namespace DashX360.Core.Library;

public enum ItemSource { Steam, MacApp }

public enum ItemKind { Game, App, Utility }

/// <summary>One launchable tile. Id is stable across scans: "steam:220" or "app:/Applications/Foo.app".</summary>
public sealed record LibraryItem(string Id, string Title, ItemSource Source, ItemKind Kind, string Path)
{
    public string? SteamAppId { get; init; }
    public string? BundleId { get; init; }
    public string? CoverPath { get; init; }
    public string? HeroPath { get; init; }
    public string? IconPath { get; init; }
}
