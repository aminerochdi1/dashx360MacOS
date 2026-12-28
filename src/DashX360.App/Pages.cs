namespace DashX360.App;

public enum Command { Up, Down, Left, Right, Select, Back, PreviousTab, NextTab, X, Y }

/// <param name="Icon">Name of a bundled icon.</param>
/// <param name="Image">File path or https URL that replaces the icon once loaded.</param>
public sealed record Row(string Title, string Icon, Action? Activate = null)
{
    public string Right { get; init; } = "";
    public string Heading { get; init; } = "";
    public string Detail { get; init; } = "";
    public string? Image { get; init; }
    public bool Dimmed { get; init; }
    public object? Tag { get; init; }
}

public sealed record Blade(string Key, string Title, uint Accent, uint Body, IReadOnlyList<Row> Rows)
{
    public int Index { get; set; }
}

/// <param name="X">Left edge of the title.</param>
public sealed record MetroTab(string Key, string Title, double X, double Width, IReadOnlyList<Tile> Tiles);

/// <summary>A tile of the Metro dashboard: a picture with a label strip, or a white icon on green.</summary>
public sealed record Tile(double X, double Y, double Width, double Height, string Label, Action Activate)
{
    public double CenterY => Y + Height / 2;
    /// <summary>White icon, also shown until <see cref="Image"/> has loaded.</summary>
    public string? Icon { get; init; }
    public double IconSize { get; init; } = 58;
    /// <summary>Name of a bundled picture.</summary>
    public string? Art { get; init; }
    /// <summary>File path of the user's own game or app picture.</summary>
    public string? Image { get; init; }
    /// <summary>The image is an app icon: shown whole on green instead of filling the tile.</summary>
    public bool IsIcon { get; init; }
    public double TextSize { get; init; } = 17;
    public uint Strip { get; init; } = 0xC9000000;
}

/// <summary>A full-screen list with a detail panel, opened from a blade or tile.</summary>
public sealed class ListPage(string title)
{
    public string Title { get; set; } = title;
    public IReadOnlyList<string> Tabs { get; init; } = [];
    public int Tab { get; set; }
    public IReadOnlyList<Row> Rows { get; set; } = [];
    public int Index { get; set; }
    /// <summary>Shown in place of the list when there are no rows, or above it as a notice.</summary>
    public string Status { get; set; } = "";
    /// <summary>Which picture of a Metro theme is behind the list.</summary>
    public string Section { get; init; } = "settings";
    public string SelectLabel { get; init; } = "Select";
    public string? XLabel { get; init; }
    public string? YLabel { get; init; }
    public Action<Row>? OnX { get; init; }
    public Action<Row>? OnY { get; init; }
    public Func<ListPage, Task> Load { get; init; } = _ => Task.CompletedTask;
    public Row? Selected => Index < Rows.Count ? Rows[Index] : null;
    public int LoadId { get; set; }
}

public sealed class Dialog(string title, string message)
{
    public string Title { get; } = title;
    public string Message { get; set; } = message;
    public string SelectLabel { get; init; } = "OK";
    public string? XLabel { get; init; }
    public string? YLabel { get; init; }
    public Action? OnY { get; init; }
    public Action? OnSelect { get; init; }
    public Action? OnBack { get; init; }
    /// <summary>Not null when the dialog asks for text.</summary>
    public string? Input { get; set; }
    /// <summary>The text is an API key and is never shown in clear.</summary>
    public bool Masked { get; init; }
    public string Placeholder { get; init; } = "";
    public bool Busy { get; set; }
}
