using System.Net;
using DashX360.Core.Launching;
using DashX360.Core.Library;
using DashX360.Core.Storage;
using DashX360.Core.Xbox;

// A plain console runner: xUnit comes from NuGet, and the core is meant to build offline.
var tests = new (string Name, Func<string, Task> Run)[]
{
    ("vdf: nesting, escapes, comments", _ =>
    {
        var node = VdfNode.Parse("// c\n\"A\" { \"p\" \"C:\\\\x \\\"q\\\"\" b { c 1 } }");
        Equal("C:\\x \"q\"", node["a"]?["P"]?.Value);
        Equal("1", node["A"]?["b"]?["c"]?.Value);
        Throws<FormatException>(() => VdfNode.Parse("\"A\" { \"b\" "));
        return Task.CompletedTask;
    }),
    ("steam: installed games from two libraries, art, exclusions", root =>
    {
        var steam = Path.Combine(root, "Steam");
        var second = Path.Combine(root, "ORICO");
        Put(steam, "steamapps/libraryfolders.vdf", $"\"libraryfolders\" {{ \"0\" {{ \"path\" \"{steam}\" }} \"1\" {{ \"path\" \"{second}\" }} \"2\" {{ \"path\" \"{root}/unplugged\" }} }}");
        Game(steam, "220", "Half-Life 2", 4);
        Game(second, "400", "Portal", 6);
        Game(steam, "500", "Downloading", 1026);
        Game(steam, "228980", "Steamworks Common Redistributables", 4);
        Put(steam, "steamapps/appmanifest_9.acf", "\"AppState\" {");
        Put(steam, "appcache/librarycache/220_library_600x900.jpg", "x");
        Put(steam, "appcache/librarycache/400/abc123/library_600x900.jpg", "x");
        var result = new SteamScanner(steam).Scan();
        Equal("Half-Life 2,Portal", string.Join(",", result.Items.Select(i => i.Title).Order()));
        Equal(true, result.Items.All(i => i.CoverPath is not null));
        Equal(2, result.Warnings.Count); // unplugged library, damaged manifest
        return Task.CompletedTask;
    }),
    ("apps: xml and binary plists, kinds, icons, duplicates", root =>
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "../../../fixtures");
        var apps = Path.Combine(root, "Applications");
        App(apps, "Chess", File.ReadAllBytes(Path.Combine(fixtures, "game.bplist")));
        App(apps, "Notes", File.ReadAllBytes(Path.Combine(fixtures, "app.xml")));
        App(apps, "Folder/Agent", File.ReadAllBytes(Path.Combine(fixtures, "agent.bplist")));
        App(apps, "Portal", File.ReadAllBytes(Path.Combine(fixtures, "app.xml")));
        App(apps, "Broken", "bplist00garbage"u8.ToArray());
        App(apps, "Short", "bplist00"u8.ToArray());
        Put(apps, "Chess.app/Contents/Resources/Icône.icns", "x");
        var steam = Path.Combine(root, "Steam");
        Game(steam, "400", "Portal", 4);
        var result = new LibraryService(new SteamScanner(steam), new MacAppScanner([apps])).Scan();
        Equal("Agent:Utility,Chess:Game,Notes:App,Portal:Game", string.Join(",", result.Items.Select(i => $"{i.Title}:{i.Kind}")));
        Equal(ItemSource.Steam, result.Items.Single(i => i.Title == "Portal").Source);
        Equal(true, result.Items.Single(i => i.Title == "Chess").IconPath is not null);
        Equal("com.test.chess", result.Items.Single(i => i.Title == "Chess").BundleId);
        Equal(2, result.Warnings.Count);
        return Task.CompletedTask;
    }),
    ("icns: picks a PNG of a useful size", _ =>
    {
        static byte[] Entry(string type, int width)
        {
            var png = new byte[40];
            new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }.CopyTo(png, 0);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), width);
            return [.. System.Text.Encoding.ASCII.GetBytes(type), 0, 0, 0, 48, .. png];
        }
        byte[] file = [.. "icns"u8, 0, 0, 0, 0, .. Entry("ic07", 128), .. Entry("ic09", 512), .. Entry("ic08", 256), .. Entry("ic10", 1024)];
        Equal(256, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(Icns.FindPng(file).AsSpan(16)));
        Equal(null, Icns.FindPng([.. "icns"u8, 0, 0, 0, 0, .. "is32"u8, 0xFF, 0xFF, 0xFF, 0xFF]));
        return Task.CompletedTask;
    }),
    ("launcher: waits for a steam game to start and quit", async _ =>
    {
        const string path = "/Volumes/My Disk/common/Portal";
        var runner = new FakeRunner("", $"/sbin/launchd\n{path}/Portal.app/Contents/MacOS/portal\n", "/sbin/launchd\n" + path + " 2/x\n");
        var launcher = new Launcher(runner) { PollInterval = TimeSpan.Zero };
        var item = new LibraryItem("steam:400", "Portal", ItemSource.Steam, ItemKind.Game, path) { SteamAppId = "400" };
        Equal(true, await launcher.LaunchAndWaitAsync(item));
        Equal("steam://rungameid/400", runner.Opened);
        launcher = new Launcher(new FakeRunner("")) { PollInterval = TimeSpan.Zero, SteamStartTimeout = TimeSpan.FromMilliseconds(20) };
        Equal(false, await launcher.LaunchAndWaitAsync(item));
    }),
    ("xbox: second address, and errors that say what happened", async root =>
    {
        var api = new FakeApi { NewAddressDown = true };
        var client = new OpenXblClient(new HttpClient(api), "key-a");
        Equal("Alice", (await client.GetProfileAsync()).Gamertag);
        api.OldAddressDown = true;
        try { await client.GetProfileAsync(); throw new Exception("expected an error"); }
        catch (XboxException e)
        {
            Equal(XboxErrorKind.Unavailable, e.Kind);
            Equal(true, e.Message.Contains("api.xbl.io: error 403") && e.Message.Contains("no connection (refused)"));
            Equal(false, e.ToString().Contains("key-a"));
        }
        api.NewAddressDown = false;
        Equal("Alice", (await client.GetProfileAsync()).Gamertag);
    }),
    ("xbox: users, switching, 360 and modern achievements, friends", async root =>
    {
        var api = new FakeApi();
        var secrets = new MemorySecrets();
        var clock = new FakeClock();
        var xbox = new XboxService(new HttpClient(api), new JsonStore(root), secrets, clock);

        Equal("Alice", (await xbox.AddKeyAsync(" key-a\n")).Gamertag);
        Equal(32241, xbox.Active!.Gamerscore);
        await xbox.AddKeyAsync("key-b");
        Equal("Bob", xbox.Active!.Gamertag);
        Equal("key-a", secrets.Read("1"));
        await ThrowsXbox(XboxErrorKind.InvalidKey, () => xbox.AddKeyAsync("wrong"));
        await ThrowsXbox(XboxErrorKind.InvalidKey, () => xbox.AddKeyAsync("two words"));
        Equal("Bob", xbox.Active!.Gamertag);

        xbox.SwitchTo("1");
        var titles = (await xbox.GetTitlesAsync()).Value;
        Equal("Halo 3:True,Forza:False", string.Join(",", titles.Select(t => $"{t.Name}:{t.IsXbox360}")));
        Equal("https://img/h.png", titles[0].ImageUrl);

        var halo = (await xbox.GetAchievementsAsync(titles[0])).Value.Single();
        Equal((true, 25, true), (halo.Unlocked, halo.Gamerscore, halo.UnlockedAt is not null));
        var forza = (await xbox.GetAchievementsAsync(titles[1])).Value; // two pages
        Equal("First:True:10,Second:False:20", string.Join(",", forza.Select(a => $"{a.Name}:{a.Unlocked}:{a.Gamerscore}")));
        Equal("secret", forza[1].Description);

        Equal("Zed:True,Amy:False", string.Join(",", (await xbox.GetFriendsAsync()).Value.Select(f => $"{f.Gamertag}:{f.IsOnline}")));

        // Cached within its lifetime, stale data on a rate limit, and separate per user.
        var calls = api.Calls;
        await xbox.GetFriendsAsync();
        Equal(calls, api.Calls);
        clock.Now += TimeSpan.FromMinutes(6);
        api.Limited = true;
        Equal(true, (await xbox.GetFriendsAsync()).IsStale);
        xbox.SwitchTo("2");
        await ThrowsXbox(XboxErrorKind.RateLimited, () => xbox.GetFriendsAsync());

        xbox.Remove("2");
        Equal("Alice", xbox.Active!.Gamertag);
        Equal(null, secrets.Read("2"));
        Equal(false, Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Any(f => File.ReadAllText(f).Contains("key-")));
    }),
};

var failed = 0;
foreach (var (name, run) in tests)
{
    var root = Directory.CreateTempSubdirectory("dashx360-").FullName;
    try { await run(root); Console.WriteLine($"ok    {name}"); }
    catch (Exception e) { failed++; Console.WriteLine($"FAIL  {name}\n      {e}"); }
    finally { Directory.Delete(root, true); }
}
return failed;

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected <{expected}>, got <{actual}>");
}
static void Throws<T>(Action action) where T : Exception
{
    try { action(); } catch (T) { return; }
    throw new Exception($"expected {typeof(T).Name}");
}
static async Task ThrowsXbox(XboxErrorKind kind, Func<Task> action)
{
    try { await action(); } catch (XboxException e) { Equal(kind, e.Kind); return; }
    throw new Exception($"expected {kind}");
}
static void Put(string root, string path, string text)
{
    path = Path.Combine(root, path);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
}
static void Game(string library, string id, string name, int state)
{
    Put(library, $"steamapps/appmanifest_{id}.acf", $"\"AppState\" {{ \"appid\" \"{id}\" \"name\" \"{name}\" \"StateFlags\" \"{state}\" \"installdir\" \"{name}\" }}");
    Directory.CreateDirectory(Path.Combine(library, "steamapps", "common", name));
}
static void App(string folder, string name, byte[] plist)
{
    var contents = Path.Combine(folder, name + ".app", "Contents");
    Directory.CreateDirectory(contents);
    File.WriteAllBytes(Path.Combine(contents, "Info.plist"), plist);
}

sealed class FakeRunner(params string[] processLists) : IProcessRunner
{
    private int _next;
    public string? Opened { get; private set; }
    public Task<(int, string, string)> RunAsync(string file, IReadOnlyList<string> arguments, CancellationToken cancellation)
    {
        if (file.EndsWith("/open")) { Opened = arguments[^1]; return Task.FromResult((0, "", "")); }
        return Task.FromResult((0, processLists[Math.Min(_next++, processLists.Length - 1)], ""));
    }
}

sealed class MemorySecrets : ISecretStore
{
    private readonly Dictionary<string, string> _values = [];
    public string? Read(string account) => _values.GetValueOrDefault(account);
    public void Write(string account, string secret) => _values[account] = secret;
    public void Delete(string account) => _values.Remove(account);
}

sealed class FakeClock : TimeProvider
{
    public DateTimeOffset Now = new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

sealed class FakeApi : HttpMessageHandler
{
    public int Calls;
    public bool Limited, NewAddressDown, OldAddressDown;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        Calls++;
        if (NewAddressDown && request.RequestUri!.Host == "api.xbl.io")
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("<html>", null, "text/html") });
        if (OldAddressDown && request.RequestUri!.Host == "xbl.io") throw new HttpRequestException("refused");
        var key = request.Headers.GetValues("X-Authorization").Single();
        if (key is not ("key-a" or "key-b")) return Reply(HttpStatusCode.Unauthorized, "{}");
        if (Limited) return Reply(HttpStatusCode.TooManyRequests, "{}");
        var (id, name) = key == "key-a" ? ("1", "Alice") : ("2", "Bob");
        return request.RequestUri!.PathAndQuery.Replace("/api/v2", "").Replace("/v2", "") switch
        {
            "/account" => Ok($$"""{"profileUsers":[{"id":"{{id}}","settings":[{"id":"Gamertag","value":"{{name}}"},{"id":"Gamerscore","value":"32241"},{"id":"GameDisplayPicRaw","value":"http://img/p.png"}]}]}"""),
            "/titles/1" => Ok("""{"titles":[{"titleId":"11","name":"Halo 3","displayImage":"http://img/h.png","devices":["Xbox360"],"achievement":{"currentAchievements":1,"totalAchievements":0,"currentGamerscore":25,"totalGamerscore":1000},"titleHistory":{"lastTimePlayed":"2026-01-02T03:04:05Z"}},{"titleId":"22","name":"Forza","devices":["XboxOne"],"achievement":null},{"titleId":"33","name":"Notepad","devices":["Win32"]}]}"""),
            "/achievements/x360/1/title/11" => Ok("""{"achievements":[{"id":5,"name":"Landfall","description":"d","lockedDescription":"l","unlocked":true,"gamerscore":25,"timeUnlocked":"2008-01-02T03:04:05Z"}]}"""),
            "/achievements/player/1/22" => Ok("""{"achievements":[{"id":"1","name":"First","progressState":"Achieved","progression":{"timeUnlocked":"2020-01-01T00:00:00Z"},"description":"d","rewards":[{"type":"Gamerscore","value":"10"}],"mediaAssets":[]}],"pagingInfo":{"continuationToken":"a b"}}"""),
            "/achievements/player/1/22?continuationToken=a%20b" => Ok("""{"achievements":[{"id":"2","name":"Second","progressState":"NotStarted","progression":{"timeUnlocked":"0001-01-01T00:00:00Z"},"description":"d","lockedDescription":"secret","rewards":[{"type":"Gamerscore","value":"20"}]}],"pagingInfo":{"continuationToken":null}}"""),
            "/friends" => Ok("""{"people":[{"xuid":"8","gamertag":"Amy","gamerScore":"5","presenceState":"Offline","presenceText":"Last seen"},{"xuid":"9","gamertag":"Zed","gamerScore":"7","presenceState":"Online","presenceText":"Halo"}]}"""),
            _ => Reply(HttpStatusCode.NotFound, "{}"),
        };
    }

    private static Task<HttpResponseMessage> Ok(string content) => Reply(HttpStatusCode.OK, $"{{\"content\":{content},\"code\":200}}");
    private static Task<HttpResponseMessage> Reply(HttpStatusCode status, string body) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
}
