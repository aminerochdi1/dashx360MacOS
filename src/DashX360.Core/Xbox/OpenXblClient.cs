using System.Globalization;
using System.Text.Json;

namespace DashX360.Core.Xbox;

/// <summary>
/// Client for the unofficial OpenXBL API (https://xbl.io). A key gives access to the account that created it.
/// The free tier allows 150 requests per hour, so callers should go through <see cref="XboxService"/>, which caches.
/// </summary>
public sealed class OpenXblClient(HttpClient http, string apiKey)
{
    /// <summary>The documented address, then the older one that many clients still use. Same paths and answers.</summary>
    private static readonly string[] BaseUrls = ["https://api.xbl.io/v2", "https://xbl.io/api/v2"];
    private static string? _workingUrl;
    private const int MaxPages = 20;

    /// <summary>Requests left this hour, as last reported by OpenXBL.</summary>
    public int? RemainingRequests { get; private set; }

    public async Task<XboxProfile> GetProfileAsync(CancellationToken cancellation = default)
    {
        var content = await GetAsync("/account", cancellation);
        var user = Items(content, "profileUsers").FirstOrDefault();
        var xuid = Text(user, "id");
        if (xuid is null) throw Unexpected("/account");
        var settings = Items(user, "settings")
            .Where(s => Text(s, "id") is not null)
            .GroupBy(s => Text(s, "id")!)
            .ToDictionary(g => g.Key, g => Text(g.First(), "value"));
        return new XboxProfile(xuid,
            settings.GetValueOrDefault("Gamertag") ?? xuid,
            int.TryParse(settings.GetValueOrDefault("Gamerscore"), CultureInfo.InvariantCulture, out var score) ? score : 0,
            Https(settings.GetValueOrDefault("GameDisplayPicRaw")));
    }

    public async Task<IReadOnlyList<XboxTitle>> GetTitlesAsync(string xuid, CancellationToken cancellation = default)
    {
        var content = await GetAsync($"/titles/{xuid}", cancellation);
        var titles = new List<XboxTitle>();
        foreach (var title in Items(content, "titles"))
        {
            var devices = Items(title, "devices").Select(d => d.GetString()).ToList();
            if (devices is ["Win32"] || Text(title, "titleId") is not { } id) continue; // plain PC programs
            var achievement = Child(title, "achievement");
            titles.Add(new XboxTitle(id, Text(title, "name") ?? id, devices.Contains("Xbox360"),
                Https(Text(title, "displayImage")),
                Number(achievement, "currentAchievements"), Number(achievement, "totalAchievements"),
                Number(achievement, "currentGamerscore"), Number(achievement, "totalGamerscore"),
                Date(Child(title, "titleHistory"), "lastTimePlayed")));
        }
        return titles;
    }

    /// <remarks>For Xbox 360 titles OpenXBL returns only the achievements the player has unlocked.</remarks>
    public async Task<IReadOnlyList<XboxAchievement>> GetAchievementsAsync(string xuid, XboxTitle title, CancellationToken cancellation = default)
    {
        if (title.IsXbox360)
        {
            var content = await GetAsync($"/achievements/x360/{xuid}/title/{title.TitleId}", cancellation);
            var unlocked = Items(content, "achievements").Select(Read360).ToList();
            if (unlocked.Count > 0) return unlocked;
            // Backward-compatible games also list newer consoles; their achievements may be on the modern endpoint.
        }

        var achievements = new List<XboxAchievement>();
        string? continuation = null;
        for (var page = 0; page < MaxPages; page++)
        {
            var path = $"/achievements/player/{xuid}/{title.TitleId}";
            if (continuation is not null) path += "?continuationToken=" + Uri.EscapeDataString(continuation);
            var content = await GetAsync(path, cancellation);
            achievements.AddRange(Items(content, "achievements").Select(ReadModern));
            continuation = Text(Child(content, "pagingInfo"), "continuationToken");
            if (string.IsNullOrEmpty(continuation)) break;
        }
        return achievements;
    }

    public async Task<IReadOnlyList<XboxFriend>> GetFriendsAsync(CancellationToken cancellation = default)
    {
        var content = await GetAsync("/friends", cancellation);
        return [.. Items(content, "people")
            .Where(p => Text(p, "xuid") is not null)
            .Select(p => new XboxFriend(Text(p, "xuid")!, Text(p, "gamertag") ?? "Unknown", Number(p, "gamerScore"),
                Text(p, "presenceState") == "Online", Text(p, "presenceText") ?? "", Https(Text(p, "displayPicRaw")),
                Bool(p, "isFavorite")))
            .OrderByDescending(f => f.IsOnline).ThenBy(f => f.Gamertag, StringComparer.OrdinalIgnoreCase)];
    }

    private static XboxAchievement Read360(JsonElement a)
    {
        var unlocked = !a.TryGetProperty("unlocked", out _) || Bool(a, "unlocked");
        return new XboxAchievement(Text(a, "id") ?? "", Text(a, "name") ?? "",
            (unlocked ? Text(a, "description") : Text(a, "lockedDescription")) ?? "",
            unlocked, unlocked ? Date(a, "timeUnlocked") : null, Number(a, "gamerscore"), null);
    }

    private static XboxAchievement ReadModern(JsonElement a)
    {
        var unlocked = Text(a, "progressState") == "Achieved";
        var score = Items(a, "rewards").FirstOrDefault(r => Text(r, "type") == "Gamerscore");
        var icon = Items(a, "mediaAssets").FirstOrDefault(m => Text(m, "type") == "Icon");
        return new XboxAchievement(Text(a, "id") ?? "", Text(a, "name") ?? "",
            (unlocked ? Text(a, "description") : Text(a, "lockedDescription")) ?? "",
            unlocked, unlocked ? Date(Child(a, "progression"), "timeUnlocked") : null,
            Number(score, "value"), Https(Text(icon, "url")));
    }

    private async Task<JsonElement> GetAsync(string path, CancellationToken cancellation)
    {
        XboxException? failure = null, rejected = null;
        // Start with the address that worked last time.
        foreach (var baseUrl in BaseUrls.OrderByDescending(url => url == _workingUrl))
        {
            try
            {
                var result = await GetAsync(new Uri(baseUrl + path), cancellation);
                _workingUrl = baseUrl;
                return result;
            }
            catch (XboxException e) when (e.Kind == XboxErrorKind.InvalidKey)
            {
                rejected ??= e; // one address may know a key that the other does not
            }
            catch (XboxException e) when (e.Kind == XboxErrorKind.Unavailable)
            {
                failure = failure is null ? e : new XboxException(e.Kind, $"{failure.Message} {e.Message}", new AggregateException(failure, e));
            }
        }
        throw rejected ?? failure!;
    }

    private async Task<JsonElement> GetAsync(Uri address, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Add("X-Authorization", apiKey);
        request.Headers.Add("Accept", "application/json");
        request.Headers.Add("Accept-Language", "en-US");
        request.Headers.Add("User-Agent", "DashX360-Mac/0.1");
        XboxException Failed(string reason, Exception? inner = null) => new(XboxErrorKind.Unavailable, $"{address.Host}: {reason}.", inner);
        try
        {
            using var response = await http.SendAsync(request, cancellation);
            if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var values)
                && int.TryParse(values.First(), CultureInfo.InvariantCulture, out var remaining))
                RemainingRequests = remaining;

            var status = (int)response.StatusCode;
            var isJson = response.Content.Headers.ContentType?.MediaType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true;
            if (status == 429) throw new XboxException(XboxErrorKind.RateLimited, "The OpenXBL hourly request limit is used up.");
            // A 403 web page comes from a firewall in front of OpenXBL and says nothing about the key.
            if (status == 401 || status == 403 && isJson)
            {
                // OpenXBL's own explanation, without the key in case it is repeated there.
                var reason = (await response.Content.ReadAsStringAsync(cancellation)).Replace(apiKey, "...");
                throw new XboxException(XboxErrorKind.InvalidKey, $"OpenXBL did not accept this API key (error {status}).",
                    new InvalidOperationException($"{address.Host} answered: {(isJson ? reason[..Math.Min(reason.Length, 300)] : "a web page")}"));
            }
            if (status is >= 300 and < 400) throw Failed($"moved to {response.Headers.Location?.Host ?? "another address"}");
            if (!response.IsSuccessStatusCode) throw Failed($"error {status}");

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
            var root = document.RootElement;
            return (Child(root, "content") is { ValueKind: JsonValueKind.Object } content ? content : root).Clone();
        }
        catch (JsonException e)
        {
            throw Failed("the answer was not data", e);
        }
        catch (HttpRequestException e)
        {
            throw Failed($"no connection ({e.GetBaseException().Message.TrimEnd('.')})", e);
        }
        catch (TaskCanceledException e) when (!cancellation.IsCancellationRequested)
        {
            throw Failed("no answer in time", e);
        }
    }

    private static XboxException Unexpected(string path) =>
        new(XboxErrorKind.Unavailable, $"OpenXBL returned an unexpected answer for {path}.");

    private static JsonElement Child(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var value) ? value : default;

    private static IEnumerable<JsonElement> Items(JsonElement e, string name) =>
        Child(e, name) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];

    private static string? Text(JsonElement e, string name) => Child(e, name) switch
    {
        { ValueKind: JsonValueKind.String } value => value.GetString(),
        { ValueKind: JsonValueKind.Number } value => value.GetRawText(),
        _ => null,
    };

    private static int Number(JsonElement e, string name) =>
        int.TryParse(Text(e, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private static bool Bool(JsonElement e, string name) => Child(e, name).ValueKind == JsonValueKind.True;

    private static DateTimeOffset? Date(JsonElement e, string name) =>
        DateTimeOffset.TryParse(Text(e, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var value)
        && value.Year > 1 ? value : null;

    private static string? Https(string? url) =>
        url?.StartsWith("http://", StringComparison.OrdinalIgnoreCase) == true ? "https://" + url[7..] : url;
}
