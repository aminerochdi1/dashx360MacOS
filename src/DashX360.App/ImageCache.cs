using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using DashX360.Core.Library;

namespace DashX360.App;

/// <summary>Loads bundled icons at once and files or https images in the background.</summary>
public sealed class ImageCache(Action loaded)
{
    private const int DecodeWidth = 480;
    private const int MaxImages = 300;
    private const int MaxBytes = 20_000_000;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    private readonly Dictionary<string, Bitmap> _bundled = [];
    private readonly Dictionary<(string Source, int Width), Bitmap?> _images = [];
    private readonly SemaphoreSlim _slots = new(4);

    public Bitmap Bundled(string path)
    {
        if (!_bundled.TryGetValue(path, out var bitmap))
            _bundled[path] = bitmap = new Bitmap(AssetLoader.Open(new Uri($"avares://DashX360/Assets/{path}")));
        return bitmap;
    }

    public Bitmap Icon(string name) => Bundled($"Icons/{name}.png");

    /// <summary>Null while loading or when the image is not usable; the caller shows an icon instead.</summary>
    public Bitmap? Get(string? source, int width = DecodeWidth)
    {
        if (source is null) return null;
        var key = (source, width);
        if (_images.TryGetValue(key, out var bitmap)) return bitmap;
        if (_images.Count >= MaxImages) _images.Clear(); // bitmaps may still be on screen, so the GC frees them
        _images[key] = null;
        _ = LoadAsync(source, width);
        return null;
    }

    private async Task LoadAsync(string source, int width)
    {
        await _slots.WaitAsync();
        try
        {
            var bitmap = await Task.Run(async () =>
            {
                var data = await ReadAsync(source);
                return data is null ? null : Bitmap.DecodeToWidth(new MemoryStream(data), width);
            });
            if (bitmap is null) return;
            _images[(source, width)] = bitmap;
            Dispatcher.UIThread.Post(loaded);
        }
        catch (Exception e)
        {
            Log.Write($"Image {source}: {e.Message}"); // the icon stays
        }
        finally
        {
            _slots.Release();
        }
    }

    private static async Task<byte[]?> ReadAsync(string source)
    {
        if (source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            using var response = await Http.GetAsync(source, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxBytes) return null;
            await response.Content.LoadIntoBufferAsync(MaxBytes);
            return await response.Content.ReadAsByteArrayAsync();
        }
        if (source.StartsWith("avares://", StringComparison.Ordinal))
        {
            using var asset = new MemoryStream();
            using (var stream = AssetLoader.Open(new Uri(source))) await stream.CopyToAsync(asset);
            return asset.ToArray();
        }
        if (!Path.IsPathRooted(source)) return null;
        var data = await File.ReadAllBytesAsync(source);
        return source.EndsWith(".icns", StringComparison.OrdinalIgnoreCase) ? Icns.FindPng(data) : data;
    }
}
