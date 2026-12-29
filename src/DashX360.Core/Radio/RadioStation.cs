using System.Text.Json;

namespace DashX360.Core.Radio;

/// <param name="Start">Seconds into the station's video.</param>
public sealed record RadioSong(double Start, string Artist, string Title);

/// <summary>A station: one long YouTube video and where each song starts in it.</summary>
/// <param name="Badge">Short text shown when there is no logo.</param>
public sealed record RadioStation(string Id, string Name, string Badge, string Genre, string Host, string Video, double Length, IReadOnlyList<RadioSong> Songs)
{
    public bool IsTalk => Genre == "Talk";

    /// <summary>The song playing at a time, or -1 before the first one.</summary>
    public int SongAt(double seconds)
    {
        for (var i = Songs.Count - 1; i >= 0; i--)
            if (seconds >= Songs[i].Start) return i;
        return -1;
    }

    public double EndOf(int song) => song + 1 < Songs.Count ? Songs[song + 1].Start : Length;

    public static IReadOnlyList<RadioStation> Load(Stream json) =>
        JsonSerializer.Deserialize<List<RadioStation>>(json, JsonSerializerOptions.Web) ?? [];
}

/// <summary>Picks songs in random order. Nothing comes twice before everything has played.</summary>
public sealed class AutoDj(Random random)
{
    private readonly List<(string Station, int Song)> _left = [];
    private readonly Stack<(string Station, int Song)> _played = new();
    private string _scope = "";

    public (string Station, int Song)? Next(IReadOnlyList<RadioStation> stations, (string Station, int Song)? current)
    {
        var scope = string.Join(',', stations.Select(s => s.Id));
        if (scope != _scope)
        {
            _scope = scope;
            _left.Clear();
        }
        if (_left.Count == 0) _left.AddRange(stations.SelectMany(s => s.Songs.Select((_, i) => (s.Id, i))));
        if (current is { } playing)
        {
            _played.Push(playing);
            if (_left.Count > 1) _left.Remove(playing);
        }
        if (_left.Count == 0) return null;
        var pick = random.Next(_left.Count);
        var next = _left[pick];
        _left.RemoveAt(pick);
        return next;
    }

    public (string Station, int Song)? Previous() => _played.TryPop(out var song) ? song : null;
}
