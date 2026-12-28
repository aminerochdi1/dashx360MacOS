using DashX360.Core.Storage;

namespace DashX360.Core.Xbox;

public sealed record XboxAccounts(string? ActiveXuid, List<XboxProfile> Profiles);

/// <summary>Value plus the time it was fetched. IsStale is set when OpenXBL failed and old data is shown instead.</summary>
public sealed record Cached<T>(T Value, DateTimeOffset FetchedAt, bool IsStale = false);

/// <summary>
/// Saved Xbox users and their data. Each user is one OpenXBL API key, kept in the secret store under the user's XUID;
/// the JSON files hold only profile data.
/// </summary>
public sealed class XboxService(HttpClient http, JsonStore store, ISecretStore secrets, TimeProvider clock)
{
    private const string AccountsFile = "xbox-accounts.json";
    private static readonly TimeSpan ProfileLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan TitlesLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan AchievementsLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan FriendsLifetime = TimeSpan.FromMinutes(5);

    /// <summary>Redirects are off: HttpClient would send the API key along to the new address.</summary>
    public static HttpMessageHandler CreateHandler() => new SocketsHttpHandler { AllowAutoRedirect = false };

    public IReadOnlyList<XboxProfile> Profiles => Load().Profiles;

    public XboxProfile? Active => Load() is var accounts
        ? accounts.Profiles.Find(p => p.Xuid == accounts.ActiveXuid) : null;

    /// <summary>Checks the key with OpenXBL, saves it and makes its owner the active user. Also replaces a user's old key.</summary>
    public async Task<XboxProfile> AddKeyAsync(string apiKey, CancellationToken cancellation = default)
    {
        apiKey = apiKey.Trim();
        if (apiKey.Length == 0 || apiKey.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c > 126))
            throw new XboxException(XboxErrorKind.InvalidKey, "That does not look like an API key.");
        var profile = await new OpenXblClient(http, apiKey).GetProfileAsync(cancellation);
        secrets.Write(profile.Xuid, apiKey);
        SaveProfile(profile, makeActive: true);
        store.Write(CacheName(profile.Xuid, "profile"), new Cached<XboxProfile>(profile, clock.GetUtcNow()));
        return profile;
    }

    public void SwitchTo(string xuid)
    {
        var accounts = Load();
        if (accounts.Profiles.All(p => p.Xuid != xuid)) throw new ArgumentException("Unknown Xbox user.", nameof(xuid));
        store.Write(AccountsFile, accounts with { ActiveXuid = xuid });
    }

    public void Remove(string xuid)
    {
        secrets.Delete(xuid);
        var accounts = Load();
        accounts.Profiles.RemoveAll(p => p.Xuid == xuid);
        store.DeleteFolder(CacheFolder(xuid));
        store.Write(AccountsFile, accounts.ActiveXuid == xuid
            ? accounts with { ActiveXuid = accounts.Profiles.FirstOrDefault()?.Xuid } : accounts);
    }

    public async Task<Cached<XboxProfile>> GetProfileAsync(CancellationToken cancellation = default)
    {
        var result = await GetAsync("profile", ProfileLifetime, (client, _) => client.GetProfileAsync(cancellation));
        if (!result.IsStale) SaveProfile(result.Value, makeActive: false);
        return result;
    }

    public Task<Cached<IReadOnlyList<XboxTitle>>> GetTitlesAsync(CancellationToken cancellation = default) =>
        GetAsync("titles", TitlesLifetime, (client, xuid) => client.GetTitlesAsync(xuid, cancellation));

    public Task<Cached<IReadOnlyList<XboxAchievement>>> GetAchievementsAsync(XboxTitle title, CancellationToken cancellation = default) =>
        GetAsync($"achievements-{title.TitleId}", AchievementsLifetime,
            (client, xuid) => client.GetAchievementsAsync(xuid, title, cancellation));

    public Task<Cached<IReadOnlyList<XboxFriend>>> GetFriendsAsync(CancellationToken cancellation = default) =>
        GetAsync("friends", FriendsLifetime, (client, _) => client.GetFriendsAsync(cancellation));

    private async Task<Cached<T>> GetAsync<T>(string name, TimeSpan lifetime, Func<OpenXblClient, string, Task<T>> fetch)
    {
        // The user is read once, so switching while a request runs cannot file one user's data under another.
        var xuid = Load().ActiveXuid ?? throw new InvalidOperationException("No Xbox user is linked.");
        var file = CacheName(xuid, name);
        var cached = store.Read<Cached<T>>(file);
        if (cached is not null && clock.GetUtcNow() - cached.FetchedAt < lifetime) return cached;

        var key = secrets.Read(xuid)
            ?? throw new XboxException(XboxErrorKind.InvalidKey, "The API key for this user is missing. Enter it again.");
        try
        {
            var fresh = new Cached<T>(await fetch(new OpenXblClient(http, key), xuid), clock.GetUtcNow());
            store.Write(file, fresh);
            return fresh;
        }
        catch (XboxException e) when (cached is not null && e.Kind != XboxErrorKind.InvalidKey)
        {
            return cached with { IsStale = true };
        }
    }

    private XboxAccounts Load() => store.Read<XboxAccounts>(AccountsFile) ?? new XboxAccounts(null, []);

    private void SaveProfile(XboxProfile profile, bool makeActive)
    {
        var accounts = Load();
        var index = accounts.Profiles.FindIndex(p => p.Xuid == profile.Xuid);
        if (index >= 0) accounts.Profiles[index] = profile;
        else if (makeActive) accounts.Profiles.Add(profile);
        else return; // removed while the request was running
        store.Write(AccountsFile, makeActive ? accounts with { ActiveXuid = profile.Xuid } : accounts);
    }

    private static string CacheFolder(string xuid) => Path.Combine("xbox-cache", SafeName(xuid));
    private static string CacheName(string xuid, string name) => Path.Combine(CacheFolder(xuid), SafeName(name) + ".json");
    private static string SafeName(string name) => string.Concat(name.Where(c => char.IsAsciiLetterOrDigit(c) || c == '-'));
}
