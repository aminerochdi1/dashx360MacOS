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

/// <summary>A full-screen list with a detail panel, opened from a blade.</summary>
public sealed class ListPage(string title)
{
    public string Title { get; set; } = title;
    public IReadOnlyList<string> Tabs { get; init; } = [];
    public int Tab { get; set; }
    public IReadOnlyList<Row> Rows { get; set; } = [];
    public int Index { get; set; }
    /// <summary>Shown in place of the list when there are no rows, or above it as a notice.</summary>
    public string Status { get; set; } = "";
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
    /// <summary>Not null for the API key dialog. Never shown in clear.</summary>
    public string? Input { get; set; }
    public bool Busy { get; set; }
}
