using DashX360.Core.Storage;

namespace DashX360.App;

/// <summary>
/// The user's own pictures for GTA V Radio, made by tools/prepare_radio_files.py. They are not part of the app, because the game's
/// artwork belongs to Rockstar Games. Without them the app draws its own.
/// </summary>
public static class RadioFiles
{
    public static string Folder { get; set; } = Path.Combine(JsonStore.DefaultFolder, "GTA V Radio");

    public static string? Logo => Find("logo.png");
    public static string? Station(string id) => Find(Path.Combine("stations", id + ".png"));
    public static string? Background => Find("background.mjpg");
    public static string? BlurredBackground => Find("background-blur.mjpg");

    private static string? Find(string name) => Path.Combine(Folder, name) is var path && File.Exists(path) ? path : null;
}
