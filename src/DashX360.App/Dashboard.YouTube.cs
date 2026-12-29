using DashX360.Core.YouTube;

namespace DashX360.App;

public enum YouTubeScreen { Splash, Home, Shelves, Videos, Player }

/// <summary>A tile of Classic YouTube: a list of videos, or something to do.</summary>
public sealed record Shelf(string Title)
{
    public string Subtitle { get; init; } = "";
    public string? Thumbnail { get; init; }
    public YouTubeQuery? Query { get; init; }
    public IReadOnlyList<string>? Ids { get; init; }
    /// <summary>Video whose picture is on the tile.</summary>
    public string? Preview { get; init; }
    public Action? Activate { get; init; }
}

/// <summary>State of Classic YouTube, a recreation of the 2013 Xbox 360 app after Yomorei's version for DashX360.</summary>
public sealed class YouTubeState
{
    public static readonly string[] Tabs = ["SUBSCRIPTIONS", "VIDEOS", "CHANNELS", "WATCH LATER", "UPLOADS", "ACCOUNT & SETTINGS"];
    public const int VideosTab = 1, ChannelsTab = 2, WatchLaterTab = 3, SettingsTab = 5;

    public YouTubeScreen Screen { get; set; } = YouTubeScreen.Splash;

    public int Tab { get; set; } = VideosTab;
    public bool TabsFocused { get; set; }
    public IReadOnlyList<Shelf> Grid { get; set; } = [];
    public int GridIndex { get; set; }
    public int Columns => Tab == ChannelsTab ? 4 : 3;
    public string Message { get; set; } = "";

    /// <summary>The row of tiles behind "view all".</summary>
    public string ShelvesTitle { get; set; } = "";
    public IReadOnlyList<Shelf> Shelves { get; set; } = [];
    public int ShelfIndex { get; set; }

    public Shelf? Active { get; set; }
    public YouTubeScreen Before { get; set; }
    public List<YouTubeVideo> Videos { get; } = [];
    public int VideoIndex { get; set; }
    public string? NextPage { get; set; }
    public bool Loading { get; set; }

    public YouTubeVideo? Playing { get; set; }
    public PlayerReport Player { get; set; } = new();
    public bool MenuOpen { get; set; }
    public int MenuIndex { get; set; }
    public bool InfoOpen { get; set; }
}

public sealed partial class Dashboard
{
    private static readonly string[] MostPopular = ["9bZkp7q19f0", "d9NF2edxy-M", "AsBsBU3vn6M", "316AzLYfAzw", "aHjpOzsQ9YI", "ASO_zypdnsQ",
        "CevxZvSJLk8", "kffacxfA7G4", "pRpeEdMmmQ0", "uelHwf8o7_U", "j5-yKhDd64s", "t4H_Zoh7G5A", "KQ6zr6kCPj8", "fLexgOxsZu0", "4JipHEz53sU",
        "qMxX-QOV9tI", "wyx6JDQCslE", "My2FRPA3Gf8", "LrUvu1mlWco", "OpQFFLBMEPI", "IcrbM1l_BoI", "3O1_3zBUKM8", "n-D1EB74Ckg", "JF8BRvqGCNs", "yyDUC1LUXSU"];
    private static readonly string[] Trends = ["jofNR_WkoCE", "4hpEnLtqUDg", "qnydFmqHuVo", "M7FIvfx5J10", "Zce-QT7MGSE", "_6Au0xCg3PI", "pfxB5ut-KTs",
        "z5Otla5157c", "VlOxlSOr3_M", "dX_1B0w7Hzc", "gwUX4cSwrRk", "FHtvDA0W34I", "nGeKSiCQkPw", "GI6CfKcMhjY", "_JmA2ClUvUY", "QH2-TGUlwu4",
        "khCokQt--l4", "tLPZmPaHme0", "xG0wi1m-89o", "R55e-uHQna0", "Vw4KVoEVcr0", "kfVsfOSbJY0", "hMtZfW2z9dw", "OQSNhk5ICTI", "owGykVbfgUE"];
    private static readonly string[] RecommendedChannels = ["UCi8e0iOVk1fEOogdfu4YgfA", "UCRX7UEyE8kp35mPrgC2sosA", "UC3gNmTGu-TTbFPpfSs5kNkg",
        "UC67f2Qf7FYhtoUIF4Sf29cA", "UCn8zNIfYAQNdrFRrr8oibKw", "UCY30JRSgfhYXA6i6xX1erWg", "UC1ieoHqKW-yYgDhLHIcx28w", "UCOpcACMWblDls9Z6GERVi1A",
        "UCQMbqH7xJu5aTAPQ9y_U7WQ", "UCRRxSTgPUY0q_YToaczc2BQ"];

    private IReadOnlyList<Shelf> _videoShelves =
    [
        new("Recommended") { Preview = "M_5aX0fgEyU", Query = new("Xbox 360") },
        new("Most Popular") { Preview = "9bZkp7q19f0", Ids = MostPopular },
        new("YouTube Trends") { Preview = "jofNR_WkoCE", Ids = Trends },
        new("Gaming") { Preview = "MmB9b5njVbA", Query = new(CategoryId: "20") },
        new("Music") { Preview = "ASO_zypdnsQ", Query = new(CategoryId: "10") },
    ];
    private IReadOnlyList<Shelf>? _channelShelves;

    /// <summary>Open while Classic YouTube is on screen.</summary>
    public YouTubeState? YouTube { get; private set; }
    /// <summary>toggle, rewind, forward, louder or quieter, for the player.</summary>
    public event Action<string>? PlayerCommand;

    private void OpenYouTube()
    {
        try
        {
            if (!_services.YouTube.HasKey)
            {
                OpenYouTubeKey();
                return;
            }
        }
        catch (InvalidOperationException e)
        {
            Dialog = new Dialog("YouTube", e.Message);
            return;
        }
        Sound?.Invoke("menu");
        var state = YouTube = new YouTubeState();
        ShowTab(state);
        _ = StartAsync();
        _ = LoadPreviewsAsync();

        async Task StartAsync()
        {
            await Task.Delay(2800);
            if (YouTube != state || state.Screen != YouTubeScreen.Splash) return;
            state.Screen = YouTubeScreen.Home;
            Changed?.Invoke();
        }
    }

    private void CloseYouTube()
    {
        YouTube = null;
        Sound?.Invoke("back");
    }

    private void DoYouTube(YouTubeState state, Command command)
    {
        switch (state.Screen)
        {
            case YouTubeScreen.Splash when command is Command.Back: CloseYouTube(); break;
            case YouTubeScreen.Home: DoYouTubeHome(state, command); break;
            case YouTubeScreen.Shelves: DoShelves(state, command); break;
            case YouTubeScreen.Videos: DoVideos(state, command); break;
            case YouTubeScreen.Player: DoPlayer(state, command); break;
        }
    }

    // Home

    private void DoYouTubeHome(YouTubeState state, Command command)
    {
        int index = state.GridIndex, columns = state.Columns;
        var onTabs = state.TabsFocused || state.Grid.Count == 0;
        switch (command)
        {
            case Command.Back: CloseYouTube(); break;
            case Command.Y: OpenYouTubeSearch(); break;
            case Command.PreviousTab: MoveYouTubeTab(state, -1); break;
            case Command.NextTab: MoveYouTubeTab(state, 1); break;
            case Command.Left when onTabs || index % columns == 0: MoveYouTubeTab(state, -1); break;
            case Command.Right when onTabs || index % columns == columns - 1 || index == state.Grid.Count - 1: MoveYouTubeTab(state, 1); break;
            case Command.Down or Command.Select when onTabs && state.Grid.Count > 0: state.TabsFocused = false; Sound?.Invoke("hover"); break;
            case Command.Up when !onTabs && index < columns: state.TabsFocused = true; Sound?.Invoke("hover"); break;
            case Command.Select when !onTabs: OpenShelf(state, state.Grid[index]); break;
            case Command.Left or Command.Right or Command.Up or Command.Down when !onTabs:
                var target = index + command switch { Command.Left => -1, Command.Right => 1, Command.Up => -columns, _ => columns };
                if (target < 0 || target >= state.Grid.Count) break;
                state.GridIndex = target;
                Sound?.Invoke("hover");
                break;
        }
    }

    public void ActivateYouTubeTab(int tab)
    {
        if (YouTube is { } state) MoveYouTubeTab(state, tab - state.Tab);
        Changed?.Invoke();
    }

    public void ActivateShelf(int index)
    {
        if (YouTube is not { } state) return;
        if (state.Screen == YouTubeScreen.Shelves) state.ShelfIndex = index;
        else (state.GridIndex, state.TabsFocused) = (index, false);
        Do(Command.Select);
    }

    private void MoveYouTubeTab(YouTubeState state, int step)
    {
        var tab = Math.Clamp(state.Tab + step, 0, YouTubeState.Tabs.Length - 1);
        if (tab == state.Tab) return;
        state.Tab = tab;
        Sound?.Invoke("tab");
        ShowTab(state);
    }

    /// <summary>Fills the tiles of the current tab.</summary>
    private void ShowTab(YouTubeState state)
    {
        state.GridIndex = 0;
        state.TabsFocused = false;
        state.Message = "";
        state.Grid = state.Tab switch
        {
            YouTubeState.VideosTab => [.. _videoShelves, ViewAll("video categories", _videoShelves, "")],
            YouTubeState.ChannelsTab when _channelShelves is { } channels =>
                [.. channels.Take(7), ViewAll("recommended channels", channels, $"{channels.Count} total")],
            YouTubeState.WatchLaterTab when Settings.WatchLater.Count > 0 =>
                [new Shelf("Watch Later") { Ids = Settings.WatchLater, Preview = Settings.WatchLater[0], Subtitle = $"{Settings.WatchLater.Count} saved" }],
            YouTubeState.SettingsTab =>
            [
                new Shelf("API key") { Subtitle = "Enter another key", Activate = OpenYouTubeKey },
                new Shelf("Remove API key") { Subtitle = "From this Mac", Activate = RemoveYouTubeKey },
                new Shelf("youtube.com") { Subtitle = "Open in the browser", Activate = () => OpenExternal("https://www.youtube.com/") },
            ],
            _ => [],
        };
        if (state.Grid.Count == 0)
            state.Message = state.Tab switch
            {
                YouTubeState.ChannelsTab => "Loading...",
                YouTubeState.WatchLaterTab => "Nothing saved yet. While a video plays, press A and choose Watch Later.",
                _ => "This needs a Google sign-in, which Classic YouTube does not have.",
            };
        if (state.Tab == YouTubeState.ChannelsTab && _channelShelves is null) _ = LoadChannelsAsync(state);
        if (state.Tab == YouTubeState.WatchLaterTab && state.Grid.Count > 0) _ = LoadPreviewsAsync();

        Shelf ViewAll(string title, IReadOnlyList<Shelf> shelves, string subtitle) => new("view all")
        {
            Subtitle = subtitle,
            Activate = () =>
            {
                (state.ShelvesTitle, state.Shelves, state.ShelfIndex, state.Screen) = (title, shelves, 0, YouTubeScreen.Shelves);
                Sound?.Invoke("menu");
            },
        };
    }

    /// <summary>Gets the pictures of the tiles. They are decoration, so a failure only goes to the log.</summary>
    private async Task LoadPreviewsAsync()
    {
        try
        {
            if (YouTube is not { } state) return;
            var missing = _videoShelves.Concat(state.Grid).Where(s => s is { Preview: not null, Thumbnail: null }).Select(s => s.Preview!).Distinct().ToList();
            if (missing.Count == 0) return;
            var videos = (await Task.Run(() => _services.YouTube.GetVideosAsync(missing))).ToDictionary(v => v.Id, v => v.Thumbnail);
            Shelf With(Shelf shelf) => shelf.Preview is { } id && videos.TryGetValue(id, out var picture) ? shelf with { Thumbnail = picture } : shelf;
            _videoShelves = [.. _videoShelves.Select(With)];
            state.Grid = [.. state.Grid.Select(With)];
        }
        catch (Exception e) when (e is YouTubeException or InvalidOperationException or IOException)
        {
            Log.Write($"YouTube previews: {e}");
            if (YouTube is { } state) state.Message = e.Message;
        }
        Changed?.Invoke();
    }

    private async Task LoadChannelsAsync(YouTubeState state)
    {
        try
        {
            var channels = await Task.Run(() => _services.YouTube.GetChannelsAsync(RecommendedChannels));
            _channelShelves = [.. channels.Select(c => new Shelf(c.Title)
            {
                Thumbnail = c.Thumbnail, Query = new YouTubeQuery(ChannelId: c.Id, Order: "date"),
                Subtitle = c.Subscribers is { } count ? $"{Number(count)} subscribers" : "",
            })];
            if (state.Tab == YouTubeState.ChannelsTab) ShowTab(state);
        }
        catch (Exception e) when (e is YouTubeException or InvalidOperationException or IOException)
        {
            Log.Write($"YouTube channels: {e}");
            if (state.Tab == YouTubeState.ChannelsTab) state.Message = e.Message;
        }
        Changed?.Invoke();
    }

    public static string Number(ulong value) => value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    // Lists

    private void DoShelves(YouTubeState state, Command command)
    {
        switch (command)
        {
            case Command.Left when state.ShelfIndex > 0: state.ShelfIndex--; Sound?.Invoke("hover"); break;
            case Command.Right when state.ShelfIndex < state.Shelves.Count - 1: state.ShelfIndex++; Sound?.Invoke("hover"); break;
            case Command.Select: OpenShelf(state, state.Shelves[state.ShelfIndex]); break;
            case Command.Back or Command.X: state.Screen = YouTubeScreen.Home; Sound?.Invoke("back"); break;
            case Command.Y: OpenYouTubeSearch(); break;
        }
    }

    private void OpenShelf(YouTubeState state, Shelf shelf)
    {
        if (shelf.Activate is { } activate)
        {
            activate();
            return;
        }
        Sound?.Invoke("menu");
        if (state.Screen is not YouTubeScreen.Videos) state.Before = state.Screen is YouTubeScreen.Shelves ? YouTubeScreen.Shelves : YouTubeScreen.Home;
        (state.Active, state.Screen, state.VideoIndex, state.NextPage) = (shelf, YouTubeScreen.Videos, 0, null);
        state.Videos.Clear();
        _ = LoadVideosAsync(state, shelf, null);
    }

    private async Task LoadVideosAsync(YouTubeState state, Shelf shelf, string? next)
    {
        state.Loading = true;
        state.Message = "Loading...";
        try
        {
            var page = await Task.Run(async () => shelf.Ids is { } ids
                ? new YouTubePage(await _services.YouTube.GetVideosAsync(ids), null) : await _services.YouTube.SearchAsync(shelf.Query!, next));
            if (state.Active != shelf) return;
            state.Videos.AddRange(page.Videos.Where(v => state.Videos.All(known => known.Id != v.Id)));
            state.NextPage = page.Next;
            state.Message = state.Videos.Count > 0 ? "" : "No videos from before November 2013 found.";
        }
        catch (Exception e) when (e is YouTubeException or InvalidOperationException or IOException)
        {
            Log.Write($"YouTube {shelf.Title}: {e}");
            if (state.Active != shelf) return;
            state.Message = e.Message;
        }
        state.Loading = false;
        Changed?.Invoke();
    }

    private void DoVideos(YouTubeState state, Command command)
    {
        switch (command)
        {
            case Command.Left when state.VideoIndex > 0: state.VideoIndex--; Sound?.Invoke("hover"); break;
            case Command.Right when state.VideoIndex < state.Videos.Count - 1:
                state.VideoIndex++;
                Sound?.Invoke("hover");
                if (state.VideoIndex >= state.Videos.Count - 2 && state is { NextPage: { } next, Loading: false }) _ = LoadVideosAsync(state, state.Active!, next);
                break;
            case Command.Select when state.VideoIndex < state.Videos.Count: Play(state, state.Videos[state.VideoIndex]); break;
            case Command.Select when !state.Loading: _ = LoadVideosAsync(state, state.Active!, null); break; // try again
            case Command.Back: Leave(state.Before); break;
            case Command.X: Leave(YouTubeScreen.Home); break;
            case Command.Y: OpenYouTubeSearch(); break;
        }

        void Leave(YouTubeScreen screen)
        {
            (state.Screen, state.Active, state.Loading, state.Message) = (screen, null, false, "");
            Sound?.Invoke("back");
            var index = state.GridIndex;
            ShowTab(state); // Watch Later may have changed
            state.GridIndex = Math.Clamp(index, 0, Math.Max(0, state.Grid.Count - 1));
        }
    }

    public void ActivateVideo(int index)
    {
        if (YouTube is not { } state) return;
        state.VideoIndex = index;
        Do(Command.Select);
    }

    private void OpenYouTubeSearch()
    {
        Sound?.Invoke("menu");
        Dialog = new Dialog("Search YouTube", "Finds videos from before 22 November 2013. A controller cannot type here; use the keyboard.")
        {
            Input = "",
            Placeholder = "Search",
            SelectLabel = "Search",
            OnSelect = () =>
            {
                if (Dialog?.Input?.Trim() is not { Length: > 0 } text || YouTube is not { } state) return;
                Dialog = null;
                OpenShelf(state, new Shelf("search results") { Query = new YouTubeQuery(text) });
            },
        };
    }

    // Player

    private void Play(YouTubeState state, YouTubeVideo video)
    {
        Sound?.Invoke("select");
        if (video.MadeForKids != false)
        {
            Dialog = new Dialog("YouTube", "YouTube marks this video as made for kids, so it only plays on youtube.com.")
            {
                SelectLabel = "Open in browser",
                OnSelect = () =>
                {
                    Dialog = null;
                    OpenExternal($"https://www.youtube.com/watch?v={video.Id}");
                },
            };
            return;
        }
        (state.Playing, state.Player, state.Screen) = (video, new PlayerReport(Status: "Loading..."), YouTubeScreen.Player);
        (state.MenuOpen, state.MenuIndex, state.InfoOpen) = (false, 0, false);
        Log.Write($"YouTube plays {video.Id}");
    }

    private void DoPlayer(YouTubeState state, Command command)
    {
        switch (command)
        {
            case Command.X: PlayerCommand?.Invoke("toggle"); break;
            case Command.Y when state.MenuOpen: StopPlayer(state); Sound?.Invoke("back"); break;
            case Command.Up: PlayerCommand?.Invoke("louder"); break;
            case Command.Down: PlayerCommand?.Invoke("quieter"); break;
            case Command.Left when !state.MenuOpen: PlayerCommand?.Invoke("rewind"); break;
            case Command.Right when !state.MenuOpen: PlayerCommand?.Invoke("forward"); break;
            case Command.Left when state.MenuIndex > 0: state.MenuIndex--; Sound?.Invoke("hover"); break;
            case Command.Right when state.MenuIndex < 2: state.MenuIndex++; Sound?.Invoke("hover"); break;
            case Command.Select when !state.MenuOpen: state.MenuOpen = true; Sound?.Invoke("menu"); break;
            case Command.Select: ChooseInMenu(state, state.Playing!); break;
            case Command.Back when state.MenuOpen: state.MenuOpen = false; Sound?.Invoke("back"); break;
            case Command.Back: StopPlayer(state); Sound?.Invoke("back"); break;
        }
    }

    public void ActivatePlayerMenu(int index)
    {
        if (YouTube is not { } state) return;
        state.MenuIndex = index;
        Do(Command.Select);
    }

    public bool IsWatchLater(YouTubeVideo video) => Settings.WatchLater.Contains(video.Id);

    private void ChooseInMenu(YouTubeState state, YouTubeVideo video)
    {
        switch (state.MenuIndex)
        {
            case 0:
                StopPlayer(state);
                OpenShelf(state, new Shelf(video.Channel) { Query = new YouTubeQuery(ChannelId: video.ChannelId, Order: "date") });
                break;
            case 1:
                Save(Settings with { WatchLater = IsWatchLater(video) ? [.. Settings.WatchLater.Where(id => id != video.Id)] : [video.Id, .. Settings.WatchLater.Take(49)] });
                Sound?.Invoke("select");
                break;
            case 2:
                state.InfoOpen = !state.InfoOpen;
                Sound?.Invoke("select");
                break;
        }
    }

    private static void StopPlayer(YouTubeState state) => (state.Playing, state.Screen) = (null, YouTubeScreen.Videos);

    /// <summary>State sent by the player page twice a second.</summary>
    public void OnPlayerReport(PlayerReport report)
    {
        if (YouTube is not { Playing: { } video } state) return;
        var before = state.Player.Status;
        state.Player = report;
        if (report.Status == "ended") StopPlayer(state);
        else if (report.Status == "blocked" && before != "blocked") state.MenuOpen = true; // shows the hint to press X
        else if (report.Status.StartsWith("error", StringComparison.Ordinal))
        {
            Log.Write($"YouTube player, video {video.Id}: {report.Status}");
            StopPlayer(state);
            Dialog = new Dialog("YouTube", report.Status switch
            {
                "error offline" => "The YouTube player could not be loaded.",
                "error 100" => "This video is gone.",
                "error 101" or "error 150" => "The owner of this video does not allow playing it outside youtube.com.",
                var error => $"YouTube could not play this video ({error}).",
            })
            {
                SelectLabel = "Open in browser",
                OnSelect = () =>
                {
                    Dialog = null;
                    OpenExternal($"https://www.youtube.com/watch?v={video.Id}");
                },
            };
        }
        Changed?.Invoke();
    }

    /// <summary>The web view could not be created.</summary>
    public void OnPlayerFailed(string reason)
    {
        if (Radio is not null)
        {
            OnRadioFailed(reason);
            Changed?.Invoke();
            return;
        }
        if (YouTube is { Playing: not null } state) StopPlayer(state);
        Dialog = new Dialog("YouTube", $"The video player could not be opened. {reason}");
        Changed?.Invoke();
    }

    public void OpenPlayerLink(Uri link)
    {
        PlayerCommand?.Invoke("pause");
        OpenExternal(link.AbsoluteUri);
    }

    // Key

    private void OpenYouTubeKey()
    {
        Sound?.Invoke("menu");
        Dialog = new Dialog("YouTube API key",
            "Classic YouTube needs your own free key. In Google Cloud: create a project, enable YouTube Data API v3, then create an API key under Credentials. Paste it here.")
        {
            Input = "",
            Masked = true,
            Placeholder = "Paste with Command V, or type the key",
            SelectLabel = "Save",
            XLabel = "Paste",
            YLabel = "Open Google Cloud",
            OnY = () => OpenExternal("https://console.cloud.google.com/apis/library/youtube.googleapis.com"),
            OnSelect = () => _ = SaveYouTubeKeyAsync(),
        };
    }

    private async Task SaveYouTubeKeyAsync()
    {
        if (Dialog is not { Input: { Length: > 0 } key, Busy: false } dialog) return;
        dialog.Busy = true;
        dialog.Message = "Checking the key...";
        try
        {
            await Task.Run(() => _services.YouTube.SetKeyAsync(key));
            if (Dialog == dialog) Dialog = null;
            _channelShelves = null;
            if (YouTube is null) OpenYouTube();
            else Sound?.Invoke("select");
        }
        catch (Exception e) when (e is YouTubeException or InvalidOperationException or IOException)
        {
            Log.Write($"YouTube key: {e}");
            dialog.Busy = false;
            dialog.Message = e.Message;
        }
        Changed?.Invoke();
    }

    private void RemoveYouTubeKey() => Dialog = new Dialog("Remove API key", "Remove the YouTube API key from this Mac? Classic YouTube closes and asks for a key next time.")
    {
        SelectLabel = "Remove",
        OnSelect = () =>
        {
            Dialog = null;
            try
            {
                _services.YouTube.RemoveKey();
                CloseYouTube();
            }
            catch (InvalidOperationException e)
            {
                Dialog = new Dialog("Remove API key", e.Message);
            }
        },
    };
}
