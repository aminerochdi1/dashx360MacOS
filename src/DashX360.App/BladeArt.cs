using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;

namespace DashX360.App;

public sealed record Layer(
    [property: JsonPropertyName("file")] string File,
    [property: JsonPropertyName("x")] double X, [property: JsonPropertyName("y")] double Y,
    [property: JsonPropertyName("w")] double Width, [property: JsonPropertyName("h")] double Height,
    [property: JsonPropertyName("left")] double Left)
{
    public string Path => "Blades/" + File;
    public Rect Bounds => new(X, Y, Width, Height);
}

/// <summary>Blade images and outlines written by tools/prepare_assets.py.</summary>
public sealed class BladeArt
{
    public static readonly string[] Keys = ["marketplace", "xbox live", "games", "media", "system"];

    private readonly Data _data;
    private readonly Dictionary<string, Geometry> _outlines = [];

    private sealed record Data(
        [property: JsonPropertyName("states")] Dictionary<string, Dictionary<string, Layer>> States,
        [property: JsonPropertyName("outlines")] Dictionary<string, double[]> Outlines);

    public BladeArt()
    {
        using var stream = AssetLoader.Open(new Uri("avares://DashX360/Assets/Blades/blades.json"));
        _data = JsonSerializer.Deserialize<Data>(stream) ?? throw new InvalidDataException("blades.json is empty.");
    }

    public IReadOnlyDictionary<string, Layer> State(int blade) => _data.States[Keys[blade]];

    /// <summary>Area on the outgoing side of the moving blade, at the blade's final position.</summary>
    public Geometry Outgoing(int from, int to)
    {
        var key = $"{Keys[from]}>{Keys[to]}";
        if (_outlines.TryGetValue(key, out var cached)) return cached;
        double outside = to > from ? -1920 : 3840;
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(new Point(outside, 0), isFilled: true);
            var points = _data.Outlines[key];
            for (var i = 0; i < points.Length; i++) context.LineTo(new Point(points[i], i * 4));
            context.LineTo(new Point(outside, 1080));
            context.EndFigure(isClosed: true);
        }
        return _outlines[key] = geometry;
    }
}
