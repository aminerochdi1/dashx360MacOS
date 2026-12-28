using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace DashX360.App;

public sealed record Film(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("fps")] double FramesPerSecond,
    [property: JsonPropertyName("gain")] float Gain = 1)
{
    /// <summary>The bundled films, listed in Assets/Startup/films.json.</summary>
    public static IReadOnlyList<Film> All { get; } = LoadAll();

    private static List<Film> LoadAll()
    {
        var index = new Uri("avares://DashX360/Assets/Startup/films.json");
        if (!AssetLoader.Exists(index)) return [];
        using var stream = AssetLoader.Open(index);
        return JsonSerializer.Deserialize<List<Film>>(stream) ?? [];
    }
}

/// <summary>
/// A start-up film as JPEG frames in one file, so no video player is needed. Made by tools/add_startup_film.py.
/// Frames are decoded ahead on another thread; late ones are skipped so the picture stays with the sound.
/// </summary>
public sealed class StartupVideo : IDisposable
{
    private const int KeptAfterUse = 3; // the renderer can still be drawing the frame before
    private readonly Film _film;
    private readonly Channel<(int Index, Bitmap Bitmap)> _decoded =
        Channel.CreateBounded<(int, Bitmap)>(new BoundedChannelOptions(8) { SingleReader = true, SingleWriter = true });
    private readonly CancellationTokenSource _stop = new();
    private readonly Queue<Bitmap> _shown = new();
    private readonly byte[] _data;
    private readonly List<(int Start, int Length)> _frames = [];
    private volatile int _wanted;

    public double Length => _frames.Count / _film.FramesPerSecond;

    public StartupVideo(Film film)
    {
        _film = film;
        using var stream = AssetLoader.Open(new Uri($"avares://DashX360/Assets/Startup/{film.Id}.mjpg"));
        _data = new byte[stream.Length];
        stream.ReadExactly(_data);
        for (var start = 0; start < _data.Length;)
        {
            // In JPEG data FF D9 only occurs as the end marker.
            var end = _data.AsSpan(start).IndexOf([(byte)0xFF, (byte)0xD9]);
            if (end < 0) break;
            _frames.Add((start, end + 2));
            start += end + 2;
        }
        _ = Task.Run(DecodeAsync);
    }

    /// <summary>The frame for a time, or the last one that is ready. Null until the first is decoded.</summary>
    public Bitmap? FrameAt(double seconds)
    {
        _wanted = (int)(seconds * _film.FramesPerSecond);
        while (_decoded.Reader.TryPeek(out var next) && (next.Index <= _wanted || _shown.Count == 0))
        {
            _decoded.Reader.TryRead(out next);
            _shown.Enqueue(next.Bitmap);
            if (_shown.Count > KeptAfterUse) _shown.Dequeue().Dispose();
        }
        return _shown.LastOrDefault();
    }

    private async Task DecodeAsync()
    {
        try
        {
            for (var index = 0; index < _frames.Count; index++)
            {
                if (index < _wanted) continue;
                var bitmap = new Bitmap(new MemoryStream(_data, _frames[index].Start, _frames[index].Length));
                await _decoded.Writer.WriteAsync((index, bitmap), _stop.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Write($"Start-up film: {e}");
        }
        _decoded.Writer.TryComplete();
    }

    public void Dispose()
    {
        _stop.Cancel();
        while (_decoded.Reader.TryRead(out var left)) left.Bitmap.Dispose();
        _shown.Clear(); // may be on screen; freed by the garbage collector
    }
}
