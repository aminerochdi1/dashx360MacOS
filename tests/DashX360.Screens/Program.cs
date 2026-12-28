using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using DashX360.App;
using DashX360.Core.Launching;
using DashX360.Core.Library;
using DashX360.Core.Storage;
using DashX360.Core.Xbox;
using DashX360.Core.YouTube;

// Draws the dashboard off screen with sample data: dotnet run --project tests/DashX360.Screens -- <output folder>
var output = args.Length > 0 ? args[0] : "screens";
Directory.CreateDirectory(output);
var root = Directory.CreateTempSubdirectory("dashx360-").FullName;
AppBuilder.Configure<Application>().UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();

var steam = Path.Combine(root, "Steam");
var apps = Path.Combine(root, "Applications");
foreach (var (id, name) in new[] { ("220", "Half-Life 2"), ("400", "Portal"), ("620", "Portal 2"), ("413150", "Stardew Valley"), ("367520", "Hollow Knight"),
    ("1145360", "Hades"), ("105600", "Terraria"), ("289070", "Sid Meier's Civilization VI: A Very Long Edition Name") })
{
    Directory.CreateDirectory(Path.Combine(steam, "steamapps/common", name));
    File.WriteAllText(Path.Combine(steam, $"steamapps/appmanifest_{id}.acf"),
        $"\"AppState\" {{ \"appid\" \"{id}\" \"name\" \"{name}\" \"StateFlags\" \"4\" \"installdir\" \"{name}\" }}");
}
// A Steam picture and an app icon, to see both kinds of tile.
var cache = Path.Combine(steam, "appcache/librarycache");
Directory.CreateDirectory(cache);
foreach (var (id, name, width, height) in new[] { ("289070", "library_hero", 1920, 620), ("1145360", "library_hero", 1920, 620), ("220", "library_600x900", 600, 900) })
    Sample(Path.Combine(cache, $"{id}_{name}.png"), width, height);
foreach (var name in new[] { "Safari", "Blender", "Visual Studio Code" })
{
    Directory.CreateDirectory(Path.Combine(apps, name + ".app/Contents"));
    File.WriteAllText(Path.Combine(apps, name + ".app/Contents/Info.plist"), "<plist><dict><key>CFBundleIdentifier</key><string>x</string></dict></plist>");
}

var store = new JsonStore(Path.Combine(root, "data"));
var processes = new BlockedProcesses();
var xbox = new XboxService(new HttpClient(new SampleApi()), store, new MemorySecrets(), TimeProvider.System);
var youTube = new YouTubeService(new HttpClient(new SampleApi()), store, new MemorySecrets(), TimeProvider.System);
var dashboard = new Dashboard(new Services(new LibraryService(new SteamScanner(steam), new MacAppScanner([apps])), new Launcher(processes), processes, xbox, youTube, store));
var view = new DashboardView(dashboard);
var window = new Window { Width = 1280, Height = 720, Content = view, SizeToContent = SizeToContent.Manual };
window.Show();
var time = 100.0;

foreach (var each in Film.All)
{
    var film = new StartupVideo(each);
    for (var second = 0.0; second < film.Length; second += 0.1) { film.FrameAt(second); Thread.Sleep(1); }
    Console.WriteLine($"{each.Title}: {film.Length:0.0} s");
    film.Dispose();
}
if (Film.All.Count > 0)
{
    view.PlayFilm(new StartupVideo(Film.All[1]));
    foreach (var second in new[] { 1.5, 2.5, 6.0 })
    {
        while (time < 100 + second) { view.Advance(time += 1.0 / 60); Dispatcher.UIThread.RunJobs(); window.CaptureRenderedFrame(); }
        dashboard.Do(Command.Down); dashboard.Do(Command.Up);
        window.MouseDown(new Point(300, 300), Avalonia.Input.MouseButton.Left);
        Assert(view.IsFilmPlaying, "the film cannot be skipped");
        window.CaptureRenderedFrame()!.Save(Path.Combine(output, $"film-{second:0.0}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
    view.Advance(time += 6);
    Assert(!view.IsFilmPlaying, "the film ends by itself");
}
Shoot("00-opening", 0.8);
Shoot("01-live-signed-out", 2);
dashboard.Do(Command.Select);
dashboard.TypeText("0123456789abcdef-wxyz");
Shoot("02-api-key", 1);
dashboard.Do(Command.Y);
Assert(processes.Opened == "https://xbl.io/" && dashboard.Dialog?.Input?.Length > 0, "the website opens and the key window stays");
dashboard.Do(Command.Select);
Wait(() => dashboard.Dialog is null);
await_(dashboard.StartAsync());
Shoot("03-live", 1);
dashboard.Do(Command.Right);
Shoot("04-slide-start", 0.001); Shoot("05-slide-mid", 0.05); Shoot("06-slide-late", 0.08);
Shoot("07-games", 1);
dashboard.Do(Command.Left);
Shoot("08-back-start", 0.001); Shoot("09-back-mid", 0.06);
Shoot("10-live", 1);
dashboard.Do(Command.Left); Shoot("11-marketplace", 1);
dashboard.MoveToBlade(3); Shoot("12-media", 2);
dashboard.Do(Command.Right); Shoot("13-system", 1);
for (var i = 0; i < 4; i++) dashboard.Do(Command.Down);
dashboard.Do(Command.Select); Shoot("13b-films", 1);
dashboard.Do(Command.Down); dashboard.Do(Command.Select);
Assert(dashboard.Settings.StartupFilm == Film.All[2].Id, "choose a film");
dashboard.Do(Command.Back); Shoot("13c-system", 1); for (var i = 0; i < 4; i++) dashboard.Do(Command.Up);
dashboard.MoveToBlade(2); Shoot("14-games", 2);
dashboard.Do(Command.Select); Shoot("15-page-opening", 0.05); Shoot("16-library", 1);
for (var i = 0; i < 5; i++) dashboard.Do(Command.Down);
Shoot("17-library-scrolled", 1);
dashboard.Do(Command.Select); Shoot("18-running", 1);
Assert(dashboard.Dialog is not null && processes.Opened!.StartsWith("steam://rungameid/"), "launch");
dashboard.Do(Command.Back); Wait(() => dashboard.Dialog is null);
dashboard.Do(Command.Right); dashboard.Do(Command.Right); Shoot("19-apps", 1);
dashboard.Do(Command.Y); dashboard.Do(Command.Left); dashboard.Do(Command.Left);
Assert(dashboard.Page!.Rows.Count == 9, "moved an app to games");
dashboard.Do(Command.Back);
dashboard.Do(Command.Down); dashboard.Do(Command.Select); Wait(() => dashboard.Page!.Rows.Count > 0); Shoot("20-achievements", 1);
dashboard.Do(Command.Select); Wait(() => dashboard.Page!.Rows.Count > 0); Shoot("21-title", 1);
dashboard.Do(Command.Back); dashboard.Do(Command.Back);
dashboard.MoveToBlade(1); dashboard.Do(Command.Select); Wait(() => dashboard.Page!.Rows.Count > 0); Shoot("22-friends", 1);
dashboard.Do(Command.Back); dashboard.Do(Command.X); Shoot("23-accounts", 1);
dashboard.Do(Command.X); Shoot("24-remove", 1);
dashboard.Do(Command.Back); dashboard.Do(Command.Back);
dashboard.MoveToBlade(2); dashboard.Do(Command.Down); dashboard.Do(Command.Down); dashboard.Do(Command.Down); Shoot("25-tray", 2);
Assert(dashboard.TraySelected && dashboard.LastPlayed is not null, "last played");
// Click on the System blade, then on its second row.
window.MouseDown(new Point(1165, 300), Avalonia.Input.MouseButton.Left);
Assert(dashboard.BladeIndex == 4, "click on a blade");
Shoot("26-clicked", 3);
var volume = dashboard.Settings.Volume;
window.MouseDown(new Point(300 + 143, 118 + 42 * 3 + 20), Avalonia.Input.MouseButton.Left);
Assert(dashboard.Settings.Volume != volume, "click on a row");

// Metro
dashboard.ToggleStyle();
Assert(dashboard.IsMetro && dashboard.TabIndex == 1, "metro opens on home");
Shoot("30-metro-home", 2); Thread.Sleep(500); Shoot("30-metro-home", 0.5);
dashboard.Do(Command.Right); Shoot("31-metro-feature", 1);
Assert(dashboard.TileIndex == 3, "right of Open Tray is the big tile");
dashboard.Do(Command.Down); Assert(dashboard.TileIndex == 4, "below it");
dashboard.Do(Command.Up); dashboard.Do(Command.Right); dashboard.Do(Command.Right);
Assert(dashboard.TabIndex == 2 && dashboard.TileIndex == 0, "past the edge is the next tab");
Shoot("32-metro-slide", 0.21); Shoot("33-metro-social", 1);
dashboard.Do(Command.Left); Assert(dashboard.TabIndex == 1 && dashboard.TileIndex == 6, "back at the right edge");
for (var i = 0; i < dashboard.Tabs.Count; i++)
{
    dashboard.MoveToTab(i);
    Shoot($"34-metro-{dashboard.Tabs[i].Key}", 1.5);
    // Every tile can be reached from the first one without leaving the tab.
    var reached = new HashSet<int> { dashboard.TileIndex };
    for (var random = new Random(1); reached.Count < dashboard.Tabs[i].Tiles.Count && random.Next() >= 0;)
    {
        dashboard.Do((Command)random.Next(4));
        if (dashboard.TabIndex != i) dashboard.MoveToTab(i);
        reached.Add(dashboard.TileIndex);
        Assert(time++ < 100000, $"tiles of {dashboard.Tabs[i].Key}: only {string.Join(',', reached)}");
    }
}
dashboard.MoveToTab(4); dashboard.Do(Command.Select); Shoot("35-metro-library", 1);
dashboard.Do(Command.X); Assert(dashboard.Settings.Pins.Count == 1 && dashboard.Page!.Selected!.Right == "Pinned", "pin");
dashboard.Do(Command.Back);
dashboard.MoveToTab(1); dashboard.ActivateTile(1); Shoot("36-metro-pins", 1);
Assert(dashboard.Page!.Rows.Count == 1 && dashboard.Tabs[1].Tiles[3].Label == dashboard.Page.Rows[0].Title, "the pin is the big tile");
dashboard.Do(Command.Back);
dashboard.MoveToTab(2); dashboard.ActivateTile(1); Shoot("37-metro-themes", 1);
dashboard.Do(Command.Down); dashboard.Do(Command.Down); dashboard.Do(Command.Select); dashboard.Do(Command.Back);
Assert(dashboard.Settings.Theme == "halo-4", "choose a theme");
dashboard.MoveToTab(1); Shoot("38-metro-theme", 1); Thread.Sleep(500); Shoot("38-metro-theme", 1);
dashboard.MoveToTab(0); dashboard.Do(Command.Select); dashboard.TypeText("half life"); dashboard.DeleteCharacter(); Shoot("39-metro-search", 1);
for (var i = 0; i < 9; i++) dashboard.DeleteCharacter();
dashboard.TypeText("portal 2"); dashboard.Do(Command.Select); Shoot("40-metro-results", 1);
Assert(dashboard.Page!.Rows.Count == 2, "one game and the web search");
dashboard.Do(Command.Back);
dashboard.MoveToTab(7); dashboard.ActivateTile(0); Shoot("41-metro-system", 1);
dashboard.Do(Command.Back);
Shoot("42", 1);
window.MouseDown(new Point(313, 130), Avalonia.Input.MouseButton.Left); Assert(dashboard.TabIndex == 1, "click on a tab");
Shoot("42", 1);
window.MouseDown(new Point(1230, 300), Avalonia.Input.MouseButton.Left); Assert(dashboard.TabIndex == 2, "click on the next tab's edge");
Assert(store.Read<Settings>("settings.json") is { Style: "Metro", Theme: "halo-4", Pins.Count: 1 }, "settings are saved");

// Classic YouTube
var sent = new List<string>();
dashboard.PlayerCommand += sent.Add;
dashboard.MoveToTab(1); dashboard.ActivateTile(8);
Assert(dashboard.YouTube is null && dashboard.Dialog?.Input is not null, "asks for a key first");
Shoot("50-youtube-key", 1);
dashboard.TypeText("sample-key"); dashboard.Do(Command.Select);
Wait(() => dashboard.YouTube is not null); Shoot("51-youtube-splash", 0.1); Shoot("51-youtube-splash", 1);
Wait(() => dashboard.YouTube!.Screen == YouTubeScreen.Home, 5000); Shoot("52-youtube-home", 0.5);
dashboard.Do(Command.Right); Assert(dashboard.YouTube!.GridIndex == 1, "next tile");
dashboard.Do(Command.Select); Wait(() => dashboard.YouTube!.Videos.Count > 0); Shoot("53-youtube-videos", 1);
dashboard.Do(Command.Right); dashboard.Do(Command.Right); Shoot("54-youtube-carousel", 0.05); Shoot("55-youtube-third", 1);
dashboard.Do(Command.Select);
Assert(dashboard.YouTube!.Playing is not null && view.PlayerArea is { Width: > 1279 }, "plays on the full screen");
dashboard.Do(Command.Left); dashboard.Do(Command.X); Assert(sent.SequenceEqual(["rewind", "toggle"]), "player commands");
dashboard.OnPlayerReport(new PlayerReport(63, 253, true));
dashboard.Do(Command.Select); dashboard.Do(Command.Right); dashboard.Do(Command.Select);
Assert(dashboard.Settings.WatchLater.Count == 1, "watch later");
dashboard.Do(Command.Right); dashboard.Do(Command.Select); Shoot("56-youtube-menu", 1);
Assert(view.PlayerArea is { Width: > 639 and < 641 }, "the video leaves room for the menu");
dashboard.Do(Command.Back); Assert(!dashboard.YouTube!.MenuOpen, "back to full screen");
dashboard.OnPlayerReport(new PlayerReport(Status: "blocked")); Assert(dashboard.YouTube!.MenuOpen, "hint when autoplay is blocked");
dashboard.OnPlayerReport(new PlayerReport(Status: "error 150")); Shoot("57-youtube-error", 1);
Assert(dashboard.Dialog is not null && dashboard.YouTube!.Playing is null, "error closes the player");
dashboard.Do(Command.Back);
dashboard.Do(Command.Select); dashboard.OnPlayerReport(new PlayerReport(Status: "ended")); Assert(dashboard.YouTube!.Screen == YouTubeScreen.Videos, "back to the list at the end");
dashboard.Do(Command.Y); dashboard.TypeText("cat video"); dashboard.Do(Command.Select); Wait(() => dashboard.YouTube!.Videos.Count > 0); Shoot("58-youtube-search", 1);
dashboard.Do(Command.X);
dashboard.Do(Command.NextTab); Wait(() => dashboard.YouTube!.Grid.Count > 0); Shoot("59-youtube-channels", 1);
for (var i = 0; i < 3; i++) dashboard.Do(Command.Right);
dashboard.Do(Command.Down); dashboard.Do(Command.Select); Assert(dashboard.YouTube!.Screen == YouTubeScreen.Shelves, "view all"); Shoot("60-youtube-view-all", 1);
dashboard.Do(Command.Select); Wait(() => dashboard.YouTube!.Videos.Count > 0); dashboard.Do(Command.Back);
Assert(dashboard.YouTube!.Screen == YouTubeScreen.Shelves, "back to the channels"); dashboard.Do(Command.Back);
dashboard.Do(Command.NextTab); Wait(() => dashboard.YouTube!.Grid[0].Thumbnail is not null); Shoot("61-youtube-later", 0.5); Thread.Sleep(300); Shoot("61-youtube-later", 0.5); Assert(dashboard.YouTube!.Grid.Count == 1, "saved video");
dashboard.Do(Command.NextTab); Shoot("62-youtube-uploads", 1);
dashboard.Do(Command.NextTab); Shoot("63-youtube-settings", 1);
dashboard.Do(Command.Back); Assert(dashboard.YouTube is null, "exit");

using (var sdl = new Sdl())
{
    foreach (var sound in new[] { "open", "blade0", "select", "metro-tab" }) sdl.Play(sound, 0.7f);
    Assert(sdl.Poll(true, DateTime.UtcNow).Count == 0, "no controller input");
}

var watch = System.Diagnostics.Stopwatch.StartNew();
for (var i = 0; i < 60; i++) { view.Advance(time += 1.0 / 60); window.CaptureRenderedFrame(); }
Console.WriteLine($"{watch.Elapsed.TotalMilliseconds / 60:0.0} ms per frame, drawn on the CPU");
Directory.Delete(root, true);
return 0;

void Shoot(string name, double seconds)
{
    view.Advance(time);
    for (var left = seconds; left > 0; left -= 0.25) view.Advance(time += Math.Min(0.25, left));
    Dispatcher.UIThread.RunJobs();
    window.CaptureRenderedFrame()!.Save(Path.Combine(output, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
}
static void Sample(string path, int width, int height)
{
    using var bitmap = new SkiaSharp.SKBitmap(width, height);
    using var canvas = new SkiaSharp.SKCanvas(bitmap);
    using var paint = new SkiaSharp.SKPaint();
    for (var i = 0; i < 12; i++)
    {
        paint.Color = SkiaSharp.SKColor.FromHsv(200 + i * 10, 70, 35 + i * 5);
        canvas.DrawCircle(width / 2f, height / 2f, width * (12 - i) / 18f, paint);
    }
    using var file = File.Create(path);
    bitmap.Encode(file, SkiaSharp.SKEncodedImageFormat.Png, 90);
}
void Wait(Func<bool> done, int milliseconds = 2000)
{
    for (var i = 0; i < milliseconds / 10 && !done(); i++) { Thread.Sleep(10); Dispatcher.UIThread.RunJobs(); }
    Assert(done(), "timed out");
}
void await_(Task task) { Wait(() => task.IsCompleted); task.GetAwaiter().GetResult(); }
void Assert(bool condition, string what) { if (!condition) throw new Exception("failed: " + what); }

sealed class BlockedProcesses : IProcessRunner
{
    public string? Opened { get; private set; }
    public Task<(int, string, string)> RunAsync(string file, IReadOnlyList<string> arguments, CancellationToken cancellation)
    {
        if (file.EndsWith("open")) Opened = arguments[^1];
        return Task.FromResult((0, "", ""));
    }
}

sealed class MemorySecrets : ISecretStore
{
    private readonly Dictionary<string, string> _values = [];
    public string? Read(string account) => _values.GetValueOrDefault(account);
    public void Write(string account, string secret) => _values[account] = secret;
    public void Delete(string account) => _values.Remove(account);
}

sealed class SampleApi : HttpMessageHandler
{
    private const string Picture = "avares://DashX360/Assets/Metro/forza.jpg";
    private static string[] Ids(HttpRequestMessage request) =>
        Uri.UnescapeDataString(request.RequestUri!.Query.Split("id=")[^1]).Split(',');

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        var body = request.RequestUri!.AbsolutePath.Replace("/api/v2", "").Replace("/v2", "") switch
        {
            "/account" => """{"profileUsers":[{"id":"1","settings":[{"id":"Gamertag","value":"SamplePlayer"},{"id":"Gamerscore","value":"32241"}]}]}""",
            "/titles/1" => """{"titles":[{"titleId":"11","name":"Sample Shooter 3","devices":["Xbox360"],"achievement":{"currentAchievements":31,"currentGamerscore":725,"totalGamerscore":1000},"titleHistory":{"lastTimePlayed":"2024-01-02T03:04:05Z"}},{"titleId":"22","name":"Sample Racing","devices":["XboxOne"],"achievement":{"currentAchievements":4,"currentGamerscore":90,"totalGamerscore":1000}}]}""",
            "/achievements/x360/1/title/11" => """{"achievements":[{"id":5,"name":"First Steps","description":"Finish the first mission on any difficulty.","unlocked":true,"gamerscore":25,"timeUnlocked":"2008-01-02T03:04:05Z"},{"id":6,"name":"Marksman","description":"Get 50 long shots.","unlocked":true,"gamerscore":50,"timeUnlocked":"2009-01-02T03:04:05Z"}]}""",
            "/friends" => """{"people":[{"xuid":"8","gamertag":"Amy","presenceState":"Offline","presenceText":"Last seen 2h ago"},{"xuid":"9","gamertag":"Zed","presenceState":"Online","presenceText":"Playing Sample Racing"},{"xuid":"7","gamertag":"Milo","presenceState":"Online","presenceText":"Home"}]}""",
            "/youtube/v3/channels" => $$"""{"items":[{{string.Join(',', Ids(request).Select((id, i) => $$"""{"id":"{{id}}","snippet":{"title":"Sample Channel {{i + 1}}"},"statistics":{"subscriberCount":"{{(i + 1) * 1234567}}" } }"""))}}]}""",
            "/youtube/v3/search" => $$"""{"items":[{{string.Join(',', Enumerable.Range(1, 9).Select(i => $$"""{"id":{"videoId":"found{{i}}" } }"""))}}]}""",
            "/youtube/v3/videos" => $$"""{"items":[{{string.Join(',', Ids(request).Select((id, i) => $$"""{"id":"{{id}}","snippet":{"title":"Sample video {{i + 1}} with a title that needs two lines or more","channelTitle":"Sample Channel","channelId":"U1","publishedAt":"2012-07-15T07:46:32Z","thumbnails":{"medium":{"url":"{{Picture}}" } } },"status":{"privacyStatus":"public","embeddable":true,"madeForKids":false},"contentDetails":{"duration":"PT{{i + 1}}M13S","definition":"{{(i % 2 == 0 ? "hd" : "sd")}}"},"statistics":{"viewCount":"{{(i + 3) * 7654321}}" } }"""))}}]}""",
            _ => "{}",
        };
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(request.RequestUri.Host.EndsWith("googleapis.com") ? body : $"{{\"content\":{body},\"code\":200}}") });
    }
}
