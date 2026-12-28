using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using DashX360.Core.Storage;

namespace DashX360.Core.YouTube;

public sealed record YouTubeVideo(string Id, string Title, string Channel, string ChannelId, DateTimeOffset Published,
    string? Thumbnail, double Seconds, ulong? Views, bool IsHd, bool? MadeForKids);

public sealed record YouTubePage(IReadOnlyList<YouTubeVideo> Videos, string? Next);

public sealed record YouTubeChannel(string Id, string Title, string? Thumbnail, ulong? Subscribers);

public sealed record YouTubeQuery(string Text = "", string? CategoryId = null, string? ChannelId = null, string? Order = null);

public sealed class YouTubeException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// YouTube Data API v3, limited to videos from before 22 November 2013, the Xbox 360 era.
/// A key gets 100 searches a day by default, so answers are kept for a day.
/// </summary>
public sealed class YouTubeService(HttpClient http, JsonStore store, ISecretStore secrets, TimeProvider clock)
{
    private const string Account = "youtube-api-key", CacheFile = "youtube-cache.json", ProbeVideo = "9bZkp7q19f0";
    private static readonly DateTimeOffset Cutoff = new(2013, 11, 22, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    private readonly Lock _gate = new();
    private Dictionary<string, Entry>? _cache;
    private string? _key;

    private sealed record Entry(DateTimeOffset SavedAt, JsonNode Value);

    public bool HasKey => Key is not null;
    private string? Key => _key ??= secrets.Read(Account);

    /// <summary>Checks the key with a cheap request before keeping it.</summary>
    public async Task SetKeyAsync(string key)
    {
        await GetAsync($"videos?part=id&id={ProbeVideo}", key);
        secrets.Write(Account, key);
        _key = key;
    }

    public void RemoveKey()
    {
        secrets.Delete(Account);
        _key = null;
    }

    public async Task<YouTubePage> SearchAsync(YouTubeQuery query, string? page = null)
    {
        var path = "search?part=snippet&type=video&videoEmbeddable=true&maxResults=25&publishedBefore=2013-11-22T00:00:00Z"
            + "&q=" + Uri.EscapeDataString(query.Text) + Parameter("videoCategoryId", query.CategoryId)
            + Parameter("channelId", query.ChannelId) + Parameter("order", query.Order) + Parameter("pageToken", page);
        return await CachedAsync(path, async () =>
        {
            using var answer = await GetAsync(path);
            var ids = Items(answer.RootElement).Select(i => Text(Child(i, "id"), "videoId")).OfType<string>().Distinct().ToList();
            return new YouTubePage(await FetchVideosAsync(ids), Text(answer.RootElement, "nextPageToken"));
        });

        static string Parameter(string name, string? value) => value is null ? "" : $"&{name}={Uri.EscapeDataString(value)}";
    }

    /// <summary>In the order of the ids, without the ones that are gone, private, too new or not allowed outside youtube.com.</summary>
    public Task<IReadOnlyList<YouTubeVideo>> GetVideosAsync(IReadOnlyList<string> ids) =>
        CachedAsync("videos " + string.Join(',', ids), () => FetchVideosAsync(ids));

    public Task<IReadOnlyList<YouTubeChannel>> GetChannelsAsync(IReadOnlyList<string> ids) =>
        CachedAsync("channels " + string.Join(',', ids), async () =>
        {
            using var answer = await GetAsync("channels?part=snippet,statistics&maxResults=50&id=" + Uri.EscapeDataString(string.Join(',', ids)));
            var channels = Items(answer.RootElement).ToDictionary(c => Text(c, "id") ?? "", c => new YouTubeChannel(Text(c, "id") ?? "",
                Text(Child(c, "snippet"), "title") ?? "", Thumbnail(c, "high"), Count(Child(c, "statistics"), "subscriberCount")));
            return (IReadOnlyList<YouTubeChannel>)[.. ids.Where(channels.ContainsKey).Select(id => channels[id])];
        });

    private async Task<IReadOnlyList<YouTubeVideo>> FetchVideosAsync(IReadOnlyList<string> ids)
    {
        var videos = new Dictionary<string, YouTubeVideo>();
        foreach (var batch in ids.Chunk(50))
        {
            using var answer = await GetAsync("videos?part=snippet,status,contentDetails,statistics&id=" + Uri.EscapeDataString(string.Join(',', batch)));
            foreach (var item in Items(answer.RootElement))
            {
                JsonElement snippet = Child(item, "snippet"), status = Child(item, "status"), details = Child(item, "contentDetails");
                if (Text(item, "id") is not { } id || !DateTimeOffset.TryParse(Text(snippet, "publishedAt"), CultureInfo.InvariantCulture, out var published)
                    || published >= Cutoff || Flag(status, "embeddable") != true || Text(status, "privacyStatus") != "public") continue;
                videos[id] = new YouTubeVideo(id, Text(snippet, "title") ?? "", Text(snippet, "channelTitle") ?? "", Text(snippet, "channelId") ?? "",
                    published, Thumbnail(item, "medium"), Duration(Text(details, "duration")), Count(Child(item, "statistics"), "viewCount"),
                    Text(details, "definition") == "hd", Flag(status, "madeForKids"));
            }
        }
        return [.. ids.Where(videos.ContainsKey).Select(id => videos[id])];
    }

    private async Task<T> CachedAsync<T>(string name, Func<Task<T>> fetch)
    {
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            _cache ??= store.Read<Dictionary<string, Entry>>(CacheFile) ?? [];
            if (_cache.TryGetValue(name, out var entry) && now - entry.SavedAt < Lifetime && entry.Value.Deserialize<T>() is { } saved) return saved;
        }
        var value = await fetch();
        lock (_gate)
        {
            foreach (var old in _cache.Where(e => now - e.Value.SavedAt >= Lifetime).Select(e => e.Key).ToList()) _cache.Remove(old);
            _cache[name] = new Entry(now, JsonSerializer.SerializeToNode(value)!);
            store.Write(CacheFile, _cache);
        }
        return value;
    }

    private async Task<JsonDocument> GetAsync(string path, string? key = null)
    {
        key ??= Key ?? throw new YouTubeException("There is no YouTube API key yet.");
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/youtube/v3/" + path);
        request.Headers.Add("x-goog-api-key", key);
        try
        {
            using var response = await http.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode) throw Rejected(response.StatusCode, body.Replace(key, "..."));
            return JsonDocument.Parse(body);
        }
        catch (JsonException e)
        {
            throw new YouTubeException("YouTube sent an answer that is not data.", e);
        }
        catch (HttpRequestException e)
        {
            throw new YouTubeException("No connection to YouTube.", e);
        }
        catch (TaskCanceledException e)
        {
            throw new YouTubeException("YouTube did not answer in time.", e);
        }
    }

    private static YouTubeException Rejected(HttpStatusCode status, string body)
    {
        bool Says(params string[] reasons) => reasons.Any(r => body.Contains(r, StringComparison.OrdinalIgnoreCase));
        var message = Says("quotaExceeded", "RATE_LIMIT_EXCEEDED", "dailyLimitExceeded")
                ? "The YouTube limit of this key is used up for today. It resets at midnight Pacific time."
            : Says("SERVICE_DISABLED", "accessNotConfigured") ? "YouTube Data API v3 is not enabled for this key's project. Enable it in Google Cloud, wait a minute and try again."
            : Says("API_KEY_INVALID", "API key not valid", "keyInvalid") ? "Google did not accept this API key."
            : Says("_BLOCKED", "blocked") ? "The restrictions of this key block DashX360. Allow YouTube Data API v3 and no application restriction."
            : $"YouTube refused the request (error {(int)status}).";
        return new YouTubeException(message, new InvalidOperationException($"{(int)status}: {body[..Math.Min(body.Length, 400)]}"));
    }

    private static double Duration(string? text)
    {
        try
        {
            return text is null ? 0 : XmlConvert.ToTimeSpan(text).TotalSeconds;
        }
        catch (FormatException)
        {
            return 0;
        }
    }

    private static string? Thumbnail(JsonElement item, string size)
    {
        var all = Child(Child(item, "snippet"), "thumbnails");
        return Text(Child(all, size), "url") ?? Text(Child(all, "default"), "url");
    }

    private static JsonElement Child(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var value) ? value : default;
    private static IEnumerable<JsonElement> Items(JsonElement e) => Child(e, "items") is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];
    private static string? Text(JsonElement e, string name) => Child(e, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
    private static bool? Flag(JsonElement e, string name) => Child(e, name).ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null };
    private static ulong? Count(JsonElement e, string name) => ulong.TryParse(Text(e, name), CultureInfo.InvariantCulture, out var value) ? value : null;
}
