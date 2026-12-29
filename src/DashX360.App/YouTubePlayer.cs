using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Platform;

namespace DashX360.App;

/// <summary>What the player page reports: its state, or a key that was pressed in it.</summary>
public sealed record PlayerReport(double Current = 0, double Duration = 0, bool Playing = false, string Status = "", string? Key = null, string Video = "");

/// <summary>
/// YouTube's own embedded player in a web view. YouTube only plays for pages that say where they are from, so the page
/// comes from a small server that answers on this Mac alone.
/// </summary>
public sealed class YouTubePlayer : IDisposable
{
    private readonly HttpListener _server;
    private readonly byte[] _page;

    /// <param name="page">A page in Assets.</param>
    /// <param name="query">What the page reads from its address.</param>
    public YouTubePlayer(string page, string query, Action<PlayerReport> report, Action<Uri> openLink)
    {
        (_server, var address) = StartServer();
        using (var asset = AssetLoader.Open(new Uri($"avares://DashX360/Assets/{page}")))
        {
            _page = new byte[asset.Length];
            asset.ReadExactly(_page);
        }
        _ = ServeAsync();

        View = new NativeWebView { Background = Avalonia.Media.Brushes.Black };
        View.WebMessageReceived += (_, e) =>
        {
            try
            {
                if (e.Body is { } body && JsonSerializer.Deserialize<PlayerReport>(body, JsonSerializerOptions.Web) is { } message) report(message);
            }
            catch (JsonException exception)
            {
                Log.Write($"YouTube player: {exception.Message}");
            }
        };
        View.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (e.Request is { Scheme: "https" } link) openLink(link);
        };
        View.Source = new Uri($"{address}?{query}");
    }

    public NativeWebView View { get; }

    public async void Send(string command)
    {
        try
        {
            await View.InvokeScript($"typeof command === 'function' && command({JsonSerializer.Serialize(command)})");
        }
        catch (Exception e)
        {
            Log.Write($"YouTube player command {command}: {e.Message}"); // the page may still be loading
        }
    }

    /// <summary>
    /// Position of the mouse on the screen. The video does not tell the app when the mouse moves over it, so the window asks for it.
    /// </summary>
    public static (double X, double Y) Mouse()
    {
        if (!OperatingSystem.IsMacOS()) return default;
        var now = CGEventCreate(0);
        if (now == 0) return default;
        var point = CGEventGetLocation(now);
        CFRelease(now);
        return (point.X, point.Y);
    }

    private readonly record struct CGPoint(double X, double Y);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern nint CGEventCreate(nint source);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern CGPoint CGEventGetLocation(nint value);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(nint value);

    public static (HttpListener Server, string Address) StartServer()
    {
        for (var attempt = 0; ; attempt++)
        {
            var address = $"http://localhost:{Random.Shared.Next(49152, 65536)}/";
            var server = new HttpListener();
            server.Prefixes.Add(address);
            try
            {
                server.Start();
                return (server, address);
            }
            catch (HttpListenerException) when (attempt < 20)
            {
                server.Close(); // the port is taken
            }
        }
    }

    private async Task ServeAsync()
    {
        try
        {
            while (_server.IsListening)
            {
                var context = await _server.GetContextAsync();
                using var response = context.Response;
                if (context.Request is not { HttpMethod: "GET", Url.AbsolutePath: "/" })
                {
                    response.StatusCode = 404;
                    continue;
                }
                response.ContentType = "text/html; charset=utf-8";
                response.ContentLength64 = _page.Length;
                await response.OutputStream.WriteAsync(_page);
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or IOException)
        {
            if (_server.IsListening) Log.Write($"YouTube player page: {e.Message}");
        }
    }

    public void Dispose()
    {
        View.Source = new Uri("about:blank"); // stops the sound at once
        _server.Close();
    }
}
