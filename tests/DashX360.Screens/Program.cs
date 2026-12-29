using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using DashX360.App;
using DashX360.Core.Launching;
using DashX360.Core.Library;
using DashX360.Core.Music;
using DashX360.Core.Radio;
using DashX360.Core.Storage;
using DashX360.Core.Updates;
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
RadioFiles.Folder = args.Length > 1 ? args[1] : Path.Combine(root, "none"); // pictures made by tools/prepare_radio_files.py
var spotifyInstalled = false;
var xbox = new XboxService(new HttpClient(new SampleApi()), store, new MemorySecrets(), TimeProvider.System);
var youTube = new YouTubeService(new HttpClient(new SampleApi()), store, new MemorySecrets(), TimeProvider.System);
var dashboard = new Dashboard(new Services(new LibraryService(new SteamScanner(steam), new MacAppScanner([apps])), new Launcher(processes), processes, xbox, youTube, new SpotifyPlayer(processes, () => spotifyInstalled ? "/Applications/Spotify.app" : null), new SpotifyCatalog(new HttpClient(new SampleApi())), new UpdateChecker(new HttpClient(new SampleApi())), store));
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
for (var i = 0; i < 5; i++) dashboard.Do(Command.Down);
dashboard.Do(Command.Select); Shoot("13b-films", 1);
dashboard.Do(Command.Down); dashboard.Do(Command.Select);
Assert(dashboard.Settings.StartupFilm == Film.All[2].Id, "choose a film");
dashboard.Do(Command.Back); Shoot("13c-system", 1); for (var i = 0; i < 5; i++) dashboard.Do(Command.Up);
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

// GTA V Radio
foreach (var station in Dashboard.Stations)
{
    Assert(station.Video.Length == 11 && station.Songs.Count > 0 && station.Host.Length > 0 && station.Badge.Length is > 0 and < 7, station.Name);
    Assert(station.Songs.Zip(station.Songs.Skip(1)).All(p => p.First.Start < p.Second.Start) && station.Songs[^1].Start < station.Length, station.Name + ": song times");
}
Assert(Dashboard.Stations.Count == 25 && Dashboard.Stations.Select(s => s.Id).Distinct().Count() == 25, "25 stations");
var radioTime = 1000.0;
var told = new List<string>();
dashboard.RadioClock = () => radioTime;
dashboard.BrokenPause = TimeSpan.FromMilliseconds(400);
dashboard.PlayerCommand += told.Add;
void Report(double current, string status = "", bool playing = true, string? video = null) =>
    dashboard.OnRadioReport(new PlayerReport(current, 0, playing, status, null, video ?? dashboard.Radio!.Station!.Video));
void Listen(double from) { Report(from); radioTime += 0.25; Report(from + 0.25); }
dashboard.MoveToTab(6); var radioTile = dashboard.Tabs[6].Tiles.ToList().FindIndex(t => t.Label == "GTA V Radio"); Shoot("90-metro-radio-tile", 1.5);
dashboard.ActivateTile(radioTile); Assert(dashboard.Radio is { WheelOpen: true, Station: null }, "opens with the wheel"); Shoot("91-radio-wheel", 0.6);
dashboard.SteerRadio(1, 0, false); Assert(dashboard.Radio!.Choice is 6 or 7, "the stick points to the right"); dashboard.SteerRadio(0, -1, false); Assert(dashboard.Radio.Choice == 0, "up is off");
dashboard.SteerRadio(0, 0, false);
var rock = Dashboard.Stations[0];
dashboard.ActivateStation(1); Assert(dashboard.Radio is { WheelOpen: false } && dashboard.Radio.Station == rock && told[^1].StartsWith("tune:" + rock.Video), "tunes");
Assert(dashboard.RadioStatus.StartsWith("Tuning in to"), "says that it loads"); Shoot("92-radio-tuning", 0.5);
radioTime += 7; Report(0); Assert(dashboard.RadioStatus.Contains("showing an ad"), "says that there may be an ad"); Shoot("93-radio-ad", 0.1);
radioTime += 10; Report(0); Assert(dashboard.RadioStatus.Contains("showing an ad") && dashboard.Radio.Target is not null, "waits for the ad");
Listen(dashboard.Radio.Target!.Value); Assert(dashboard.RadioStatus == "" && dashboard.Radio.Song == rock.SongAt(dashboard.Radio.Position), "plays");
dashboard.ActivateRadioButton(4); dashboard.Radio.SongIndex = 1; Shoot("94-radio-songs", 0.4); dashboard.Do(Command.Select);
Assert(told[^1] == $"jump:{rock.Songs[1].Start}.0", "plays a chosen song"); Report(rock.Songs[4].Start); Assert(dashboard.Radio.Song == 1, "the old time does not count while it jumps");
Listen(rock.Songs[1].Start); dashboard.Do(Command.Back); Listen(rock.Songs[1].Start + 60); Shoot("95-radio-player", 0.4);
dashboard.Do(Command.NextTab); Assert(told[^1] == $"jump:{rock.Songs[2].Start}.0", "next song in order"); Listen(rock.Songs[2].Start);
dashboard.ActivateRadioButton(1); Assert(told[^1] == $"jump:{rock.Songs[1].Start}.0", "previous song"); Listen(rock.Songs[1].Start);
dashboard.Do(Command.X); Assert(told[^1] == "pause" && dashboard.RadioStatus == "Paused", "pause"); dashboard.Do(Command.X); Assert(told[^1] == "play", "play");
dashboard.Do(Command.Down); Assert(told[^1] == "volume:90" && dashboard.Settings.RadioVolume == 90, "volume"); dashboard.Do(Command.Up);
Report(rock.EndOf(1) - 1); Assert(dashboard.Radio.Target is null, "the radio plays on by itself");
dashboard.ActivateRadioButton(0); Listen(rock.Songs[3].Start); Report(rock.EndOf(3) - 1); Assert(dashboard.Radio.Station == rock && told[^1].StartsWith("jump:"), "the DJ picks a song of the station");
Listen(dashboard.Radio.Target!.Value); dashboard.ActivateRadioButton(0); var stations = new HashSet<string>();
for (var i = 0; i < 40; i++) { dashboard.ActivateRadioButton(3); Listen(dashboard.Radio!.Target!.Value); stations.Add(dashboard.Radio.Station!.Id); Assert(!dashboard.Radio.Station.IsTalk, "no talk"); }
Assert(stations.Count > 5, "the DJ mixes the stations"); dashboard.ActivateRadioButton(0);
dashboard.Do(Command.PreviousTab); dashboard.SteerRadio(0, 0, true); Assert(told[^1] == "duck:on", "quieter while the wheel is open"); dashboard.SteerRadio(0, 1, true);
var pointed = dashboard.Radio!.Choice; Shoot("96-radio-wheel-playing", 0.6); dashboard.SteerRadio(0, 0, false);
Assert(!dashboard.Radio.WheelOpen && dashboard.Radio.Station == Dashboard.Stations[pointed - 1], "letting go tunes");
var gone = dashboard.Radio.Station!; Report(0, "error 150", false); Assert(dashboard.RadioStatus.Contains("not available"), "says that a station is gone"); Shoot("97-radio-gone", 0.1);
Wait(() => dashboard.Radio.Station != gone); Assert(dashboard.RadioStatus.StartsWith("Tuning in"), "goes on with the next station");
radioTime += 4; told.Clear(); Report(0, video: "other"); Assert(told.Count == 1 && told[0].StartsWith("tune:"), "sends the station again when the page missed it");
Listen(dashboard.Radio.Target!.Value); dashboard.Do(Command.X); dashboard.Do(Command.X); var onAir = dashboard.Radio.Position; var left = dashboard.Radio.Station!;
dashboard.Do(Command.Y); dashboard.ActivateStation(1); Listen(dashboard.Radio.Target!.Value); radioTime += 100; dashboard.Do(Command.Y); dashboard.ActivateStation(Dashboard.Stations.ToList().IndexOf(left) + 1);
Assert(Math.Abs(dashboard.Radio.Target!.Value - (onAir + 100.25) % left.Length) < 1, "a station goes on while another one plays");
dashboard.Do(Command.Y); dashboard.ActivateStation(0); Assert(dashboard.Radio is { Station: null, WheelOpen: true }, "off"); dashboard.Do(Command.Back); Assert(dashboard.Radio is null, "leaves");
dashboard.ActivateTile(radioTile); dashboard.ActivateStation(6); Listen(dashboard.Radio!.Target!.Value);
if (args.Length > 1) for (var second = 0.0; second < 3; second += 0.05) { view.Advance(time += 0.05); Dispatcher.UIThread.RunJobs(); window.CaptureRenderedFrame(); Thread.Sleep(5); }
radioTime += 0.25; Report(dashboard.Radio.Position + 0.3); Shoot("98-radio-background", 0.1);
dashboard.Do(Command.Y); Shoot("99-radio-wheel-open", 0.6); dashboard.Do(Command.Back); dashboard.Do(Command.Back); Assert(dashboard.Radio is null, "closed");
told.Clear();

// Spotify
void Music(string answer)
{
    processes.Spotify = answer;
    var read = processes.Scripts.Count(s => s.Contains("character id 31"));
    Wait(() => { dashboard.UpdateMusic(time += 0.5); return processes.Scripts.Count(s => s.Contains("character id 31")) > read + 1; });
    Thread.Sleep(30); Dispatcher.UIThread.RunJobs();
}
string Song(string state, string title) => string.Join('\u001f', state, "spotify:track:" + title.Replace(" ", ""), title, "Sample Artist", "Sample Album", "", "253000", "61000", "70", "true", "false");
dashboard.UpdateMusic(time += 10); Dispatcher.UIThread.RunJobs();
Assert(processes.Scripts.Count == 0, "Spotify is not asked before the user opens it");
dashboard.MoveToTab(5); dashboard.ActivateTile(2);
Assert(dashboard.Spotify is null && dashboard.Dialog is not null, "says when Spotify is missing"); dashboard.Do(Command.Back);
spotifyInstalled = true;
dashboard.ActivateTile(2); Assert(dashboard.Spotify is not null, "opens the Spotify page"); Shoot("70-spotify-connecting", 0.5);
Music("closed"); Shoot("71-spotify-starting", 0.1);
Music(Song("playing", "A Sample Song With a Title That Is Long Enough for Two Lines")); Shoot("72-spotify-metro", 0.1);
Assert(dashboard.Settings.SpotifyAllowed && dashboard.Music.State == SpotifyState.Playing, "connected");
dashboard.Do(Command.X); Assert(dashboard.Music.State == SpotifyState.Paused, "pause shows at once");
Wait(() => processes.Scripts[^1].EndsWith("to playpause"));
dashboard.Do(Command.NextTab); Wait(() => processes.Scripts[^1].EndsWith("to next track"));
dashboard.Do(Command.Up); Wait(() => processes.Scripts[^1].EndsWith("sound volume to 80"));
dashboard.Do(Command.Right); dashboard.Do(Command.Right); dashboard.Do(Command.Select); Wait(() => processes.Scripts[^1].EndsWith("repeating to true"));
Shoot("73-spotify-paused", 0.1);
window.MouseDown(new Point(586 + 292, 399), Avalonia.Input.MouseButton.Left); Wait(() => processes.Scripts[^1].EndsWith("player position to 127") || processes.Scripts[^1].EndsWith("player position to 125"));
Music("stopped"); Shoot("74-spotify-stopped", 0.1);
Music(Song("playing", "Short Song")); dashboard.Do(Command.Back); Assert(dashboard.Spotify is null, "back"); Shoot("75-metro-now-playing", 1.5);
Assert(dashboard.NowPlaying is not null && dashboard.Tabs[5].Tiles[2].Label.Contains("Short Song"), "song on the dashboard");
Music(Song("playing", "Another Song")); Music(Song("playing", "Short Song"));
dashboard.ActivateTile(3); Assert(dashboard.Page!.Rows.Select(r => r.Title).SequenceEqual(["Short Song", "Another Song", "A Sample Song With a Title That Is Long Enough for Two Lines"]), "recent songs, newest first, once each");
dashboard.Do(Command.Down); dashboard.Do(Command.Select); Assert(dashboard.Spotify is null && dashboard.Page!.Rows[1].Right == "Starting...", "a song starts without leaving the list");
dashboard.UpdateMusic(time += 1); Wait(() => processes.Scripts.Any(s => s.EndsWith("play spotify:track:AnotherSong")));
Music(Song("playing", "Another Song"));
Assert(processes.Scripts.Count(s => s.StartsWith("play spotify")) == 1, "the song is started once");
Assert(dashboard.Page!.Rows[1] is { Title: "Another Song", Right: "Playing" }, "the playing song is marked"); Shoot("79-music-recent", 1);
dashboard.Do(Command.X); Dispatcher.UIThread.RunJobs(); Assert(dashboard.Page!.Rows.Count == 2, "remove");
dashboard.Do(Command.NextTab); Wait(() => dashboard.Page!.Rows.Count == 2 && dashboard.Page.Rows[0].Image is not null); Assert(dashboard.Page!.Rows[0].Title == "My road trip", "own playlists");
dashboard.Do(Command.X); Assert(dashboard.Page!.Rows.Count == 2, "library playlists stay");
dashboard.Do(Command.Down); dashboard.Do(Command.Select); Assert(dashboard.Dialog is not null, "add a playlist");
dashboard.TypeText("nonsense"); dashboard.Do(Command.Select); Assert(dashboard.Dialog!.Message.StartsWith("That is not"), "wrong link"); dashboard.Do(Command.Back);
dashboard.Do(Command.Select); dashboard.TypeText("https://open.spotify.com/playlist/1abc?si=x"); Shoot("79b-add-playlist", 0.1);
dashboard.Do(Command.Select); Wait(() => dashboard.Page!.Rows.Count == 3); Assert(dashboard.Page!.Rows[0].Title == "Sample playlist", "playlist name");
dashboard.Do(Command.Select); dashboard.UpdateMusic(time += 1); Wait(() => processes.Scripts.Any(s => s.EndsWith("play spotify:playlist:1abc")));
Music(Song("playing", "Short Song")); Assert(dashboard.Page!.Rows[0].Right == "Playing", "playlist is marked"); Shoot("80-music-playlists", 0.1);
dashboard.Do(Command.NextTab); Wait(() => dashboard.Page!.Rows.Count == SpotifyCatalog.Genres.Count - 1, 5000); Assert(dashboard.Page!.Rows.Count(r => r.Image is null) == 1, "one failed answer costs one picture"); Shoot("81-music-genres", 0.5);
dashboard.Do(Command.Y); Assert(dashboard.Spotify is not null, "player"); dashboard.Do(Command.Back); Assert(dashboard.Page is not null, "back to the list");
dashboard.Do(Command.Back); Shoot("82-metro-music", 1);
Music(Song("playing", "Short Song"));
dashboard.ToggleStyle(); dashboard.MoveToBlade(3); Shoot("76-blades-now-playing", 3);
dashboard.ActivateHomeRow(0); Assert(dashboard.Spotify is not null, "row in the Media blade"); Music(Song("playing", "Short Song")); Shoot("77-spotify-blades", 0.1);
dashboard.Do(Command.Back); dashboard.MoveToBlade(4);
var updateRow = dashboard.Blade.Rows.ToList().FindIndex(r => r.Title == "Software Update");
Assert(dashboard.Update is null, "an older release is not an update");
dashboard.ActivateHomeRow(updateRow); Wait(() => dashboard.Dialog is not null); Assert(dashboard.Dialog!.Message.Contains("is the latest version"), "up to date"); dashboard.Do(Command.Back);
Shoot("78-system", 3);
SampleApi.LatestVersion = "v9.0.0"; dashboard.ActivateHomeRow(updateRow); Wait(() => dashboard.Dialog is not null); Shoot("78b-update", 0.5);
dashboard.Do(Command.Select); Assert(processes.Opened == UpdateChecker.Repository + "/releases/download/a.dmg" && dashboard.Dialog is null, "opens the download"); Shoot("78c-system-update", 0.5);
dashboard.ToggleStyle();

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
    public string Spotify { get; set; } = "closed";
    public List<string> Scripts { get; } = [];
    public Task<(int, string, string)> RunAsync(string file, IReadOnlyList<string> arguments, CancellationToken cancellation)
    {
        if (file.EndsWith("open")) Opened = arguments[^1];
        if (file.EndsWith("spotify_cli"))
        {
            Scripts.Add(string.Join(' ', arguments));
            return Task.FromResult((0, """{"items":[{"uri":"spotify:playlist:9z","name":"My road trip","type":"playlist"}],"has_more":false}""", ""));
        }
        if (file.EndsWith("osascript"))
        {
            Scripts.Add(arguments[^1]);
            return Task.FromResult((0, arguments[^1].Contains("character id 31") ? Spotify + "\n" : "", ""));
        }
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
    public static string LatestVersion { get; set; } = "v1.0.0";
    private const string Picture = "avares://DashX360/Assets/Metro/forza.jpg";
    private static string[] Ids(HttpRequestMessage request) =>
        Uri.UnescapeDataString(request.RequestUri!.Query.Split("id=")[^1]).Split(',');

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        if (request.RequestUri!.Query.Contains(SpotifyCatalog.Genres[5].Id.Split(':')[2])) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.GatewayTimeout));
        if (request.RequestUri!.Host == "api.github.com")
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($$"""{"tag_name":"{{LatestVersion}}","assets":[{"browser_download_url":"{{UpdateChecker.Repository}}/releases/download/a.dmg"}]}""") });
        if (request.RequestUri!.Host == "open.spotify.com")
            return Task.FromResult(request.RequestUri.Query.Contains(SpotifyCatalog.Genres[3].Id.Split(':')[2]) ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($$"""{"title":"Sample playlist","thumbnail_url":"{{Picture}}"}""") });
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
