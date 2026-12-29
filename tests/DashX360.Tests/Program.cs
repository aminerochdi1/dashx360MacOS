using System.Net;
using DashX360.Core.Launching;
using DashX360.Core.Library;
using DashX360.Core.Music;
using DashX360.Core.Radio;
using DashX360.Core.Storage;
using DashX360.Core.Updates;
using DashX360.Core.Xbox;
using DashX360.Core.YouTube;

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
    ("radio: song at a time, DJ without repeats, going back", root =>
    {
        RadioStation Station(string id, int songs, string genre = "Rock") =>
            new(id, id, id, genre, "", "video", songs * 100 + 50, [.. Enumerable.Range(0, songs).Select(i => new RadioSong(50 + i * 100, "Artist", $"{i}"))]);
        var station = Station("a", 3);
        Equal((-1, 0, 0, 1, 2), (station.SongAt(10), station.SongAt(50), station.SongAt(149.9), station.SongAt(150), station.SongAt(9999)));
        Equal((150.0, 350.0), (station.EndOf(0), station.EndOf(2)));
        var dj = new AutoDj(new Random(1));
        RadioStation[] both = [station, Station("b", 2)];
        (string, int)? now = ("a", 0);
        var heard = new List<(string, int)> { ("a", 0) };
        for (var i = 0; i < 4; i++) heard.Add((now = dj.Next(both, now))!.Value);
        Equal(5, heard.Distinct().Count());
        Equal(heard[3], dj.Previous()!.Value);
        Equal("b", dj.Next([both[1]], null)!.Value.Station); // another choice of stations starts over
        return Task.CompletedTask;
    }),
    ("update: latest release, own addresses only, no release", async root =>
    {
        var gitHub = new FakeGitHub { Body = """{"tag_name":"v1.10.0","assets":[{"browser_download_url":"https://example.com/x.dmg"},{"browser_download_url":"https://github.com/aminerochdi1/dashx360MacOS/releases/download/v1.10.0/DashX360MacOS-1.10.0-arm64.dmg"}]}""" };
        var updates = new UpdateChecker(new HttpClient(gitHub));
        var latest = (await updates.FindLatestAsync())!;
        Equal(true, latest.Version > new Version(1, 9, 0)); // as numbers, not as text
        Equal("https://github.com/aminerochdi1/dashx360MacOS/releases/download/v1.10.0/DashX360MacOS-1.10.0-arm64.dmg", latest.Download);
        Equal("https://github.com/aminerochdi1/dashx360MacOS/releases/tag/v1.10.0", latest.Page);
        gitHub.Body = """{"tag_name":"v1.10.0","assets":[]}""";
        Equal(latest.Page, (await updates.FindLatestAsync())!.Download);
        gitHub.Body = null;
        Equal(null, await updates.FindLatestAsync());
    }),
    ("spotify: answer, French decimals, denied, closed", async root =>
    {
        var runner = new ScriptRunner();
        var spotify = new SpotifyPlayer(runner, () => "/Applications/Spotify.app");
        runner.Answer = (0, string.Join('\u001f', "playing", "spotify:track:1", "Title - with dash", "Artist", "Album", "http://i.scdn.co/image/a", "253000", "61500", "70", "true", "false") + "\n", "");
        var status = await spotify.ReadAsync();
        Equal(SpotifyState.Playing, status.State);
        Equal("Title - with dash", status.Track!.Title);
        Equal("https://i.scdn.co/image/a", status.Track.Artwork!);
        Equal((253.0, 61.5, 70, true, false), (status.Track.Seconds, status.Position, status.Volume, status.Shuffle, status.Repeat));
        await spotify.SeekAsync(12.7);
        Equal(true, runner.Last!.EndsWith("set player position to 12"));
        await spotify.SetVolumeAsync(140);
        Equal(true, runner.Last!.EndsWith("set sound volume to 100"));
        runner.Answer = (0, "", "");
        Equal(null, await spotify.PlayAsync("spotify:track:4uLU6hMCjMI75M1A2tKUQC"));
        Equal("spotify:track:4uLU6hMCjMI75M1A2tKUQC", runner.Last!); // by Spotify's tool, not AppleScript
        runner.Tool = (1, "", "Spotify is not running");
        Equal((false, false), (SpotifyPlayer.IsSong("spotify:ad:1"), SpotifyPlayer.IsSong("spotify:track:1\" & quit")));
        Equal("Spotify is not running", await spotify.PlayAsync("spotify:playlist:6gS3HhOiI17QNojjPuPzqc"));
        Equal(true, runner.Last!.EndsWith("play track \"spotify:playlist:6gS3HhOiI17QNojjPuPzqc\""));
        runner.Tool = (0, """{"items":[{"uri":"spotify:playlist:1a","name":"Road trip","type":"playlist"},{"uri":"spotify:folder:2","name":"Folder","type":"folder"}],"has_more":false}""", "");
        Equal("spotify:playlist:1a Road trip", string.Join(',', (await spotify.ReadPlaylistsAsync()).Playlists!.Select(p => $"{p.Id} {p.Title}")));
        runner.Page = offset => offset == 0 ? string.Join(',', Enumerable.Range(0, 50).Select(i => $$"""{"uri":"spotify:playlist:a{{i}}","name":"P"}""")) : """{"uri":"spotify:playlist:last","name":"P"}""";
        Equal(51, (await spotify.ReadPlaylistsAsync()).Playlists!.Count);
        runner.Page = null;
        runner.Tool = (0, "changed", "");
        Equal(true, (await spotify.ReadPlaylistsAsync()).Playlists is null);
        runner.Answer = (0, "true\n", "");
        await spotify.StartAsync();
        Equal(true, runner.Last!.EndsWith("is running")); // no "open", which would show the window
        Equal("spotify:playlist:6gS3HhOiI17QNojjPuPzqc", SpotifyCatalog.ParseLink(" https://open.spotify.com/intl-fr/playlist/6gS3HhOiI17QNojjPuPzqc?si=abc ")!);
        Equal("spotify:album:1a", SpotifyCatalog.ParseLink("spotify:album:1a")!);
        Equal(null, SpotifyCatalog.ParseLink("https://example.com/playlist/1a"));
        Equal(SpotifyCatalog.Genres.Count, SpotifyCatalog.Genres.Select(g => g.Id).Distinct().Count());
        runner.Answer = (1, "", "execution error: Not authorized to send Apple events to Spotify. (-1743)");
        Equal(SpotifyState.Denied, (await spotify.ReadAsync()).State);
        runner.Answer = (1, "", "execution error: Spotify got an error: Can't get current track. (-1728)");
        Equal(SpotifyState.Stopped, (await spotify.ReadAsync()).State);
        runner.Answer = (0, "closed\n", "");
        Equal(SpotifyState.Closed, (await spotify.ReadAsync()).State);
    }),
    ("youtube: key, era, order, cache, errors", async root =>
    {
        var api = new FakeYouTube();
        var youTube = new YouTubeService(new HttpClient(api), new JsonStore(root), new MemorySecrets(), TimeProvider.System);
        Equal(false, youTube.HasKey);
        api.Error = """{"error":{"code":400,"message":"API key not valid.","details":[{"reason":"API_KEY_INVALID"}]}}""";
        await Rejects("Google did not accept this API key.", () => youTube.SetKeyAsync("bad"));
        Equal(false, youTube.HasKey);
        api.Error = null;
        await youTube.SetKeyAsync("good");
        var page = await youTube.SearchAsync(new YouTubeQuery("cats & dogs"));
        Equal("b,a", string.Join(",", page.Videos.Select(v => v.Id))); // c is from 2014, d cannot be embedded
        Equal(253.0, page.Videos[1].Seconds);
        Equal(6_164_332_217UL, page.Videos[1].Views!.Value);
        Equal("next", page.Next);
        Equal(true, api.Last!.Contains("q=cats%20%26%20dogs"));
        var requests = api.Requests;
        api.Error = """{"error":{"errors":[{"reason":"quotaExceeded"}]}}""";
        await youTube.SearchAsync(new YouTubeQuery("cats & dogs"));
        Equal(requests, api.Requests); // from the cache
        await new YouTubeService(new HttpClient(api), new JsonStore(root), new MemorySecrets(), TimeProvider.System).SearchAsync(new YouTubeQuery("cats & dogs"));
        Equal(requests, api.Requests); // also after a restart
        await Rejects("The YouTube limit of this key is used up for today. It resets at midnight Pacific time.", () => youTube.SearchAsync(new YouTubeQuery("other")));

        static async Task Rejects(string message, Func<Task> run)
        {
            try { await run(); }
            catch (YouTubeException e) { Equal(message, e.Message); return; }
            throw new Exception("no error");
        }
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

sealed class FakeGitHub : HttpMessageHandler
{
    public string? Body { get; set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation) =>
        Task.FromResult(Body is null ? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound) : new HttpResponseMessage { Content = new StringContent(Body) });
}

sealed class ScriptRunner : IProcessRunner
{
    public (int, string, string) Answer { get; set; }
    public (int, string, string)? Tool { get; set; }
    public Func<int, string>? Page { get; set; }
    public string? Last { get; private set; }
    public Task<(int, string, string)> RunAsync(string file, IReadOnlyList<string> arguments, CancellationToken cancellation)
    {
        Last = arguments[^1];
        if (Page is not null) return Task.FromResult((0, $"{{\"items\":[{Page(int.Parse(arguments[arguments.ToList().IndexOf("--offset") + 1]))}]}}", ""));
        return Task.FromResult(file.EndsWith("spotify_cli") ? Tool ?? Answer : Answer);
    }
}

sealed class FakeYouTube : HttpMessageHandler
{
    public string? Error { get; set; }
    public string? Last { get; private set; }
    public int Requests { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        Requests++;
        if (Error is not null) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent(Error) });
        static string Video(string id, int year, string embeddable) => $$"""{"id":"{{id}}","snippet":{"title":"T","channelTitle":"C","channelId":"U","publishedAt":"{{year}}-07-15T07:46:32Z","thumbnails":{"default":{"url":"https://i/{{id}}" } } },"status":{"privacyStatus":"public","embeddable":{{embeddable}},"madeForKids":false},"contentDetails":{"duration":"PT4M13S","definition":"hd"},"statistics":{"viewCount":"6164332217" } }""";
        if (request.RequestUri!.AbsolutePath.EndsWith("/search")) Last = request.RequestUri.AbsoluteUri;
        var body = request.RequestUri.AbsolutePath.EndsWith("/search")
            ? """{"nextPageToken":"next","items":[{"id":{"videoId":"d"}},{"id":{"videoId":"b"}},{"id":{"videoId":"c"}},{"id":{"videoId":"a"}}]}"""
            : $$"""{"items":[{{Video("a", 2012, "true")}},{{Video("b", 2011, "true")}},{{Video("c", 2014, "true")}},{{Video("d", 2010, "false")}}]}""";
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
    }
}
