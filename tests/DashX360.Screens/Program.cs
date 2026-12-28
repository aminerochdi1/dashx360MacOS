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
foreach (var name in new[] { "Safari", "Blender", "Visual Studio Code" })
{
    Directory.CreateDirectory(Path.Combine(apps, name + ".app/Contents"));
    File.WriteAllText(Path.Combine(apps, name + ".app/Contents/Info.plist"), "<plist><dict><key>CFBundleIdentifier</key><string>x</string></dict></plist>");
}

var store = new JsonStore(Path.Combine(root, "data"));
var processes = new BlockedProcesses();
var xbox = new XboxService(new HttpClient(new SampleApi()), store, new MemorySecrets(), TimeProvider.System);
var dashboard = new Dashboard(new Services(new LibraryService(new SteamScanner(steam), new MacAppScanner([apps])), new Launcher(processes), processes, xbox, store));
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
for (var i = 0; i < 3; i++) dashboard.Do(Command.Down);
dashboard.Do(Command.Select); Shoot("13b-films", 1);
dashboard.Do(Command.Down); dashboard.Do(Command.Select);
Assert(dashboard.Settings.StartupFilm == Film.All[2].Id, "choose a film");
dashboard.Do(Command.Back); Shoot("13c-system", 1); for (var i = 0; i < 3; i++) dashboard.Do(Command.Up);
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
window.MouseDown(new Point(300 + 143, 118 + 42 * 2 + 20), Avalonia.Input.MouseButton.Left);
Assert(dashboard.Settings.Volume != volume, "click on a row");

using (var sdl = new Sdl())
{
    foreach (var sound in new[] { "open", "blade0", "select" }) sdl.Play(sound, 0.7f);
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
void Wait(Func<bool> done)
{
    for (var i = 0; i < 200 && !done(); i++) { Thread.Sleep(10); Dispatcher.UIThread.RunJobs(); }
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
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        var body = request.RequestUri!.AbsolutePath.Replace("/api/v2", "").Replace("/v2", "") switch
        {
            "/account" => """{"profileUsers":[{"id":"1","settings":[{"id":"Gamertag","value":"SamplePlayer"},{"id":"Gamerscore","value":"32241"}]}]}""",
            "/titles/1" => """{"titles":[{"titleId":"11","name":"Sample Shooter 3","devices":["Xbox360"],"achievement":{"currentAchievements":31,"currentGamerscore":725,"totalGamerscore":1000},"titleHistory":{"lastTimePlayed":"2024-01-02T03:04:05Z"}},{"titleId":"22","name":"Sample Racing","devices":["XboxOne"],"achievement":{"currentAchievements":4,"currentGamerscore":90,"totalGamerscore":1000}}]}""",
            "/achievements/x360/1/title/11" => """{"achievements":[{"id":5,"name":"First Steps","description":"Finish the first mission on any difficulty.","unlocked":true,"gamerscore":25,"timeUnlocked":"2008-01-02T03:04:05Z"},{"id":6,"name":"Marksman","description":"Get 50 long shots.","unlocked":true,"gamerscore":50,"timeUnlocked":"2009-01-02T03:04:05Z"}]}""",
            "/friends" => """{"people":[{"xuid":"8","gamertag":"Amy","presenceState":"Offline","presenceText":"Last seen 2h ago"},{"xuid":"9","gamertag":"Zed","presenceState":"Online","presenceText":"Playing Sample Racing"},{"xuid":"7","gamertag":"Milo","presenceState":"Online","presenceText":"Home"}]}""",
            _ => "{}",
        };
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{{\"content\":{body},\"code\":200}}") });
    }
}
