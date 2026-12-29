using DashX360.Core.Library;
using DashX360.Core.Updates;
using DashX360.Core.Xbox;

namespace DashX360.App;

/// <summary>State and behaviour of the dashboard. Everything here runs on the UI thread; slow work goes through Task.Run.</summary>
public sealed partial class Dashboard
{
    private const string SettingsFile = "settings.json";
    private const int MaxRecent = 20;

    private readonly Services _services;
    private IReadOnlyList<LibraryItem> _items = [];
    private string _libraryStatus = "Looking for games and apps...";
    private CancellationTokenSource? _playing;

    public Dashboard(Services services)
    {
        _services = services;
        Settings = services.Store.Read<Settings>(SettingsFile) ?? new Settings();
        Profile = services.Xbox.Active;
        Blades = BuildBlades();
        Tabs = BuildTabs();
    }

    public event Action? Changed;
    public event Action<string>? Sound;
    public event Action<Film>? FilmRequested;
    public event Action? QuitRequested;
    public event Action? PasteRequested;
    /// <summary>The launched game or app has quit and the dashboard should come back to the front.</summary>
    public event Action? Returned;

    public Settings Settings { get; private set; }
    public XboxProfile? Profile { get; private set; }
    public IReadOnlyList<Blade> Blades { get; private set; }
    public int BladeIndex { get; private set; } = 1;
    public Blade Blade => Blades[BladeIndex];
    public bool TraySelected { get; private set; }
    public Stack<ListPage> Pages { get; } = new();
    public ListPage? Page => Pages.TryPeek(out var page) ? page : null;
    public Dialog? Dialog { get; private set; }

    public int UserCount => _services.Xbox.Profiles.Count;
    public LibraryItem? LastPlayed => Settings.Recent.Select(FindItem).FirstOrDefault(i => i is not null);
    public bool HasTray => Blade.Key is "xbox live" or "games" or "media";

    public async Task StartAsync() => await Task.WhenAll(ScanAsync(), RefreshProfileAsync(), CheckForUpdateAsync(answer: false));

    public void Do(Command command)
    {
        if (Dialog is not null) DoDialog(Dialog, command);
        else if (YouTube is { } youTube) DoYouTube(youTube, command);
        else if (Radio is { } radio) DoRadio(radio, command);
        else if (Spotify is { } spotify) DoSpotify(spotify, command);
        else if (Page is not null) DoPage(Page, command);
        else if (IsMetro) DoMetro(command);
        else DoHome(command);
        Changed?.Invoke();
    }

    // Home

    public void MoveToBlade(int index)
    {
        index = Math.Clamp(index, 0, Blades.Count - 1);
        if (index == BladeIndex) return;
        Sound?.Invoke($"blade{Math.Min(index, BladeIndex)}");
        BladeIndex = index;
        TraySelected = false;
        Changed?.Invoke();
    }

    public void ActivateHomeRow(int index)
    {
        TraySelected = false;
        Blade.Index = index;
        Do(Command.Select);
    }

    public void ActivateTray()
    {
        TraySelected = true;
        Do(Command.Select);
    }

    private void DoHome(Command command)
    {
        switch (command)
        {
            case Command.Left or Command.PreviousTab: MoveToBlade(BladeIndex - 1); break;
            case Command.Right or Command.NextTab: MoveToBlade(BladeIndex + 1); break;
            case Command.Up when TraySelected: TraySelected = false; Sound?.Invoke("hover"); break;
            case Command.Up when Blade.Index > 0: Blade.Index--; Sound?.Invoke("hover"); break;
            case Command.Down when Blade.Index < Blade.Rows.Count - 1: Blade.Index++; Sound?.Invoke("hover"); break;
            case Command.Down when HasTray && !TraySelected: TraySelected = true; Sound?.Invoke("hover"); break;
            case Command.Select when TraySelected:
                if (LastPlayed is { } item) Launch(item);
                break;
            case Command.Select: Blade.Rows[Blade.Index].Activate?.Invoke(); break;
            case Command.X: OpenAccounts(); break;
        }
    }

    private IReadOnlyList<Blade> BuildBlades() =>
    [
        new("marketplace", "Marketplace", 0xE75E0C, 0xDE5B0F,
        [
            new("Steam Store", "store", () => OpenExternal("steam://store")),
            new("Active Downloads", "downloads", () => OpenExternal("steam://open/downloads")),
            new("App Store", "arrivals", () => OpenExternal("-a", "App Store")),
        ]),
        new("xbox live", "Xbox LIVE", 0xF9B71B, 0xDA9739,
        [
            new("Friends", "friends", OpenFriends),
            new("Achievements", "achievements", OpenAchievements),
            new("Xbox Accounts", "account", OpenAccounts),
        ]),
        new("games", "Games", 0x2CB52A, 0x2FB22F,
        [
            new("Games Library", "games", () => OpenLibrary(0)),
            new("Achievements", "achievements", OpenAchievements),
            new("Played Games", "played", OpenRecent),
        ]) { Index = 0 },
        new("media", "Media", 0x2294DE, 0x2596DC,
        [
            new("Spotify", "music", OpenSpotify),
            new("GTA V Radio", "videos", OpenRadio) { Image = RadioFiles.Logo },
            new("Music", "music", () => OpenExternal("-a", "Music")),
            new("Pictures", "pictures", () => OpenExternal("-a", "Photos")),
            new("Videos", "videos", () => OpenExternal("-a", "TV")),
            new("YouTube", "videos", OpenYouTube),
            new("Applications", "store", () => OpenLibrary(2)),
        ]),
        new("system", "System", 0x8F58D6, 0x905BD4, BuildSystemRows()),
    ];

    private IReadOnlyList<Row> BuildSystemRows() =>
    [
        new("Xbox Accounts", "account", OpenAccounts)
            { Heading = "Xbox Accounts", Detail = "Add an OpenXBL API key, switch between Xbox users, or remove one." },
        new("Full Screen", "settings", () => Save(Settings with { FullScreen = !Settings.FullScreen }))
            { Right = Settings.FullScreen ? "On" : "Off", Heading = "Full Screen", Detail = "Fill the whole display. You can also press Command F." },
        new("Dashboard Style", "store", ToggleStyle)
            { Right = Settings.Style, Heading = "Dashboard Style", Detail = "Blades (2005) or Metro (2011). You can also press Command D." },
        new("Volume", "sound", ChangeVolume)
            { Right = Settings.VolumeName, Heading = "Volume", Detail = "Dashboard sounds and startup videos: Off, Low, Medium or High. Games and apps are not affected." },
        new("Now Playing", "music", ToggleNowPlaying)
            { Right = Settings.NowPlaying ? "On" : "Off", Heading = "Now Playing", Detail = "Show the song Spotify is playing at the bottom of the dashboard. Open Spotify once from Media or music first." },
        new("Startup Video", "videos", OpenFilms)
            { Heading = "Startup Video", Detail = $"Choose the startup played when the dashboard opens.\n\nNow: {CurrentFilm?.Title ?? "Off"}" },
        new("Refresh Library", "refresh", () => _ = ScanAsync())
            { Heading = "Refresh Library", Detail = $"{_items.Count(i => KindOf(i) == ItemKind.Game)} games and {_items.Count(i => KindOf(i) == ItemKind.App)} apps found on this Mac." },
        UpdateRow(),
        new("About", "arrivals", () => OpenExternal(UpdateChecker.Repository))
            { Heading = "About DashX360", Detail = "Mac version by Mohammed Amine Rochdi.\n\nBased on DashX360 by ZivvoZ, inspired by Microsoft's Xbox 360 dashboards. Not affiliated with Microsoft." },
        new("Quit DashX360", "power", () => QuitRequested?.Invoke())
            { Heading = "Quit DashX360", Detail = "Go back to macOS." },
    ];

    private void ChangeVolume()
    {
        Save(Settings with { Volume = (Settings.Volume + 1) % Settings.Volumes.Count });
        Sound?.Invoke("select");
    }

    private Film? CurrentFilm => Film.All.FirstOrDefault(f => f.Id == Settings.StartupFilm);

    private void OpenFilms() => Open(new ListPage("Startup Video")
    {
        XLabel = "Preview",
        OnX = row =>
        {
            if (row.Tag is Film film) FilmRequested?.Invoke(film);
        },
        Index = Math.Max(0, Film.All.ToList().FindIndex(f => f.Id == Settings.StartupFilm)),
        Load = page =>
        {
            page.Rows =
            [
                .. Film.All.Select(f => new Row(f.Title, "videos", () => Choose(f.Id))
                {
                    Right = f.Id == Settings.StartupFilm ? "Selected" : "",
                    Heading = "Startup",
                    Detail = "Select to play it when the dashboard opens. Press X to watch it now.",
                    Tag = f,
                }),
                new Row("Off", "power", () => Choose(""))
                {
                    Right = CurrentFilm is null ? "Selected" : "",
                    Heading = "No startup video",
                    Detail = "The dashboard opens straight away.",
                },
            ];
            return Task.CompletedTask;

            void Choose(string id)
            {
                Save(Settings with { StartupFilm = id });
                Sound?.Invoke("select");
                _ = LoadAsync(page);
            }
        },
    });

    public void ToggleFullScreen() => Save(Settings with { FullScreen = !Settings.FullScreen });

    private void Save(Settings settings)
    {
        Settings = settings;
        _services.Store.Write(SettingsFile, settings);
        RefreshHome();
        if (Page is { Title: "System" } page) _ = LoadAsync(page);
        Changed?.Invoke();
    }

    private void RefreshHome()
    {
        Blades = [.. Blades.Take(4), Blades[4] with { Rows = BuildSystemRows() }];
        Tabs = BuildTabs();
    }

    // Lists

    private void DoPage(ListPage page, Command command)
    {
        switch (command)
        {
            case Command.Up when page.Index > 0: page.Index--; Sound?.Invoke("hover"); break;
            case Command.Down when page.Index < page.Rows.Count - 1: page.Index++; Sound?.Invoke("hover"); break;
            case Command.Left or Command.PreviousTab when page.Tabs.Count > 0: SetTab(page, page.Tab - 1); break;
            case Command.Right or Command.NextTab when page.Tabs.Count > 0: SetTab(page, page.Tab + 1); break;
            case Command.Select: page.Selected?.Activate?.Invoke(); break;
            case Command.X when page.Selected is { } row: page.OnX?.Invoke(row); break;
            case Command.Y when page.Selected is { } row: page.OnY?.Invoke(row); break;
            case Command.Back:
                Pages.Pop();
                Sound?.Invoke("back");
                break;
        }
    }

    public void ActivatePageRow(int index)
    {
        if (Page is not { } page || index >= page.Rows.Count) return;
        page.Index = index;
        Do(Command.Select);
    }

    public void SetTab(ListPage page, int tab)
    {
        if (tab < 0 || tab >= page.Tabs.Count || tab == page.Tab) return;
        page.Tab = tab;
        page.Index = 0;
        Sound?.Invoke("hover");
        _ = LoadAsync(page);
    }

    private void Open(ListPage page)
    {
        Pages.Push(page);
        Sound?.Invoke("menu");
        _ = LoadAsync(page);
    }

    private async Task LoadAsync(ListPage page)
    {
        var id = ++page.LoadId;
        try
        {
            await page.Load(page);
        }
        catch (Exception e) when (e is XboxException or InvalidOperationException or IOException)
        {
            Log.Write($"{page.Title}: {e}");
            if (id != page.LoadId) return;
            page.Rows = [];
            page.Status = e is XboxException { Kind: XboxErrorKind.InvalidKey }
                ? e.Message + " Open Xbox Accounts to enter a new key." : e.Message;
        }
        page.Index = Math.Clamp(page.Index, 0, Math.Max(0, page.Rows.Count - 1));
        Changed?.Invoke();
    }

    // Library

    private LibraryItem? FindItem(string id) => _items.FirstOrDefault(i => i.Id == id);
    private ItemKind KindOf(LibraryItem item) => Settings.Kinds.GetValueOrDefault(item.Id, item.Kind);

    private async Task ScanAsync()
    {
        _libraryStatus = "Looking for games and apps...";
        try
        {
            var result = await Task.Run(_services.Library.Scan);
            _items = result.Items;
            _libraryStatus = string.Join(" ", result.Warnings.Take(2));
            Log.Write($"Library: {_items.Count(i => i.Source == ItemSource.Steam)} Steam games, {_items.Count(i => i.Source == ItemSource.MacApp)} Mac apps");
            foreach (var warning in result.Warnings) Log.Write($"Library warning: {warning}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _libraryStatus = "The library could not be read: " + e.Message;
            Log.Write($"Library error: {e}");
        }
        RefreshHome();
        if (Page is { Title: "Games Library" or "Played Games" or "My Pins" or "System" } page) await LoadAsync(page);
        Changed?.Invoke();
    }

    private void OpenLibrary(int tab) => Open(new ListPage("Games Library")
    {
        Tabs = ["All Games", "Steam", "Apps"],
        Tab = tab,
        Section = "games",
        SelectLabel = "Play",
        XLabel = "Pin / Unpin",
        OnX = row => TogglePin((LibraryItem)row.Tag!),
        YLabel = "Move to Games / Apps",
        OnY = row => MoveItem((LibraryItem)row.Tag!),
        Load = page =>
        {
            page.Rows = [.. _items.Where(i => page.Tab switch
            {
                0 => KindOf(i) == ItemKind.Game,
                1 => i.Source == ItemSource.Steam,
                _ => KindOf(i) == ItemKind.App,
            }).Select(ItemRow)];
            page.Status = page.Rows.Count > 0 ? "" : _libraryStatus.Length > 0 ? _libraryStatus
                : page.Tab == 0 ? "No games found. In Apps, press Y to move an app here." : "Nothing found.";
            return Task.CompletedTask;
        },
    });

    private void OpenRecent() => Open(new ListPage("Played Games")
    {
        Section = "games",
        SelectLabel = "Play",
        Load = page =>
        {
            page.Rows = [.. Settings.Recent.Select(FindItem).OfType<LibraryItem>().Select(ItemRow)];
            page.Status = page.Rows.Count > 0 ? "" : "Games you start from here will be listed.";
            return Task.CompletedTask;
        },
    });

    private Row ItemRow(LibraryItem item) => new(item.Title, KindOf(item) == ItemKind.Game ? "games" : "store", () => Launch(item))
    {
        Heading = item.Source == ItemSource.Steam ? "Steam Game" : KindOf(item) == ItemKind.Game ? "Mac Game" : "Mac App",
        Detail = item.Path,
        Right = Settings.Pins.Contains(item.Id) ? "Pinned" : "",
        Image = item.CoverPath ?? item.IconPath,
        Tag = item,
    };

    private void MoveItem(LibraryItem item)
    {
        var kinds = new Dictionary<string, ItemKind>(Settings.Kinds)
            { [item.Id] = KindOf(item) == ItemKind.Game ? ItemKind.App : ItemKind.Game };
        Save(Settings with { Kinds = kinds });
        Sound?.Invoke("select");
        if (Page is { } page) _ = LoadAsync(page);
    }

    // Launching

    private void Launch(LibraryItem item)
    {
        if (_playing is not null) return;
        Sound?.Invoke("select");
        Save(Settings with { Recent = [item.Id, .. Settings.Recent.Where(id => id != item.Id).Take(MaxRecent - 1)] });
        Log.Write($"Launch {item.Id}");
        var cancel = _playing = new CancellationTokenSource();
        Dialog = new Dialog(item.Title, "Running. The dashboard comes back when you quit it.")
        {
            SelectLabel = "",
            OnBack = cancel.Cancel,
        };
        _ = WaitAsync();

        async Task WaitAsync()
        {
            string? error = null;
            try
            {
                if (!await _services.Launcher.LaunchAndWaitAsync(item, cancel.Token)) error = $"{item.Title} did not start.";
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                error = e.Message;
            }
            _playing = null;
            Log.Write($"Launch ended {item.Id}: {error ?? (cancel.IsCancellationRequested ? "returned early" : "quit")}");
            Dialog = error is null ? null : new Dialog(item.Title, error);
            if (!cancel.IsCancellationRequested) Returned?.Invoke();
            Changed?.Invoke();
        }
    }

    private void OpenExternal(params string[] arguments)
    {
        Sound?.Invoke("select");
        _ = RunAsync();

        async Task RunAsync()
        {
            string? error = null;
            try
            {
                var (exitCode, _, message) = await _services.Processes.RunAsync("/usr/bin/open", arguments, CancellationToken.None);
                if (exitCode != 0) error = message.Trim();
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                error = e.Message;
            }
            if (error is null) return;
            Log.Write($"open {string.Join(' ', arguments)}: {error}");
            Dialog = new Dialog("Could not open it", arguments[0].StartsWith("steam:", StringComparison.Ordinal) && error.Contains("kLSApplicationNotFoundErr", StringComparison.Ordinal)
                ? "Steam is not installed on this Mac." : error);
            Changed?.Invoke();
        }
    }

    // Xbox

    private async Task RefreshProfileAsync()
    {
        Profile = _services.Xbox.Active;
        Changed?.Invoke();
        if (Profile is null) return;
        try
        {
            var result = await Task.Run(() => _services.Xbox.GetProfileAsync());
            if (result.Value.Xuid == _services.Xbox.Active?.Xuid) Profile = result.Value;
        }
        catch (Exception e) when (e is XboxException or InvalidOperationException or IOException)
        {
            Log.Write($"Xbox profile: {e}"); // the saved profile stays on screen; the Xbox pages explain what is wrong
        }
        Changed?.Invoke();
    }

    private bool RequireAccount()
    {
        if (_services.Xbox.Active is not null) return true;
        OpenAddKey();
        return false;
    }

    private static string Notice(bool stale) => stale ? "OpenXBL is unavailable or over its hourly limit. Showing saved data." : "";

    private void OpenFriends()
    {
        if (!RequireAccount()) return;
        Open(new ListPage("Friends")
        {
            SelectLabel = "",
            Status = "Loading...",
            Load = async page =>
            {
                var friends = await Task.Run(() => _services.Xbox.GetFriendsAsync());
                page.Rows = [.. friends.Value.Select(f => new Row(f.Gamertag, "friends")
                {
                    Heading = f.IsOnline ? "Online" : "Offline",
                    Detail = f.PresenceText,
                    Right = f.IsOnline ? "Online" : "",
                    Dimmed = !f.IsOnline,
                    Image = f.PictureUrl,
                })];
                page.Title = $"Friends ({friends.Value.Count(f => f.IsOnline)} online)";
                page.Status = page.Rows.Count == 0 ? "No friends to show." : Notice(friends.IsStale);
            },
        });
    }

    private void OpenAchievements()
    {
        if (!RequireAccount()) return;
        Open(new ListPage("Achievements")
        {
            Status = "Loading...",
            Load = async page =>
            {
                var titles = await Task.Run(() => _services.Xbox.GetTitlesAsync());
                page.Rows = [.. titles.Value.Where(t => t.TotalGamerscore > 0 || t.EarnedAchievements > 0).Select(t =>
                    new Row(t.Name, "played", () => OpenTitle(t))
                    {
                        Right = $"{t.EarnedGamerscore} G",
                        Heading = t.IsXbox360 ? "Xbox 360" : "Xbox One and later",
                        Detail = $"{t.EarnedGamerscore} of {t.TotalGamerscore} G\n{t.EarnedAchievements} achievements unlocked"
                            + (t.LastPlayed is { } played ? $"\nLast played {played.LocalDateTime:d MMM yyyy}" : ""),
                        Image = t.ImageUrl,
                    })];
                page.Status = page.Rows.Count == 0 ? "No games with achievements." : Notice(titles.IsStale);
            },
        });
    }

    private void OpenTitle(XboxTitle title) => Open(new ListPage(title.Name)
    {
        SelectLabel = "",
        Status = "Loading...",
        Load = async page =>
        {
            var achievements = await Task.Run(() => _services.Xbox.GetAchievementsAsync(title));
            page.Rows = [.. achievements.Value.OrderByDescending(a => a.Unlocked).ThenByDescending(a => a.UnlockedAt).Select(a =>
                new Row(a.Name, "achievements")
                {
                    Right = $"{a.Gamerscore} G",
                    Heading = a.Unlocked ? "Unlocked" : "Locked",
                    Detail = a.Description + (a.UnlockedAt is { } date ? $"\n\n{date.LocalDateTime:d MMM yyyy}" : ""),
                    Dimmed = !a.Unlocked,
                    Image = a.ImageUrl,
                })];
            page.Status = page.Rows.Count == 0 ? "No achievements to show."
                : achievements.IsStale ? Notice(true) : title.IsXbox360 ? "Xbox 360 games list unlocked achievements only." : "";
        },
    });

    private void OpenAccounts() => Open(new ListPage("Xbox Accounts")
    {
        XLabel = "Remove",
        OnX = row =>
        {
            if (row.Tag is XboxProfile profile) ConfirmRemove(profile);
        },
        Load = page =>
        {
            var active = _services.Xbox.Active?.Xuid;
            page.Rows =
            [
                .. _services.Xbox.Profiles.Select(p => new Row(p.Gamertag, "friends", () => SwitchTo(p))
                {
                    Right = p.Xuid == active ? "Signed in" : "",
                    Heading = p.Gamertag,
                    Detail = $"{p.Gamerscore:N0} G\n\n" + (p.Xuid == active ? "This is the current user." : "Select to switch to this user."),
                    Image = p.PictureUrl,
                    Tag = p,
                }),
                new Row("Add an Xbox user", "account", OpenAddKey)
                {
                    Heading = "Add an Xbox user",
                    Detail = "Sign in at xbl.io with the Xbox user's Microsoft account, create an API key, then paste it here.",
                },
                new Row("Open xbl.io", "arrivals", OpenKeyWebsite)
                {
                    Heading = "OpenXBL website",
                    Detail = "Opens https://xbl.io/ in your browser, to sign in and create an API key.",
                },
            ];
            return Task.CompletedTask;
        },
    });

    private void SwitchTo(XboxProfile profile)
    {
        _services.Xbox.SwitchTo(profile.Xuid);
        Sound?.Invoke("select");
        AccountsChanged();
    }

    private void AccountsChanged()
    {
        if (Page is { } page) _ = LoadAsync(page);
        _ = RefreshProfileAsync();
    }

    private void ConfirmRemove(XboxProfile profile) => Dialog = new Dialog("Remove Xbox user",
        $"Remove {profile.Gamertag} from this Mac? The API key and saved data are deleted. You can add the key again later.")
    {
        SelectLabel = "Remove",
        OnSelect = () =>
        {
            Dialog = null;
            try
            {
                _services.Xbox.Remove(profile.Xuid);
            }
            catch (InvalidOperationException e)
            {
                Dialog = new Dialog("Remove Xbox user", e.Message);
            }
            AccountsChanged();
        },
    };

    private void OpenAddKey()
    {
        Sound?.Invoke("menu");
        Dialog = new Dialog("OpenXBL API key",
            "Sign in at xbl.io with the Xbox user's Microsoft account and create a personal API key on your profile page (not an app key). Then paste it here.")
        {
            Input = "",
            Masked = true,
            Placeholder = "Paste with Command V, or type the key",
            SelectLabel = "Save",
            XLabel = "Paste",
            YLabel = "Open xbl.io",
            OnY = OpenKeyWebsite,
            OnSelect = () => _ = SaveKeyAsync(),
        };
    }

    /// <summary>Opens the key website in the browser. An open API key window stays, ready for the key.</summary>
    private void OpenKeyWebsite() => OpenExternal("https://xbl.io/");

    public void TypeText(string text)
    {
        if (Dialog is not { Input: not null, Busy: false } dialog) return;
        dialog.Input += string.Concat(text.Where(c => !char.IsControl(c) && !(dialog.Masked && char.IsWhiteSpace(c))));
        if (dialog.Input.Length > 200) dialog.Input = dialog.Input[..200];
        Changed?.Invoke();
    }

    public void DeleteCharacter()
    {
        if (Dialog is not { Input.Length: > 0, Busy: false } dialog) return;
        dialog.Input = dialog.Input[..^1];
        Changed?.Invoke();
    }

    private async Task SaveKeyAsync()
    {
        if (Dialog is not { Input: { } key, Busy: false } dialog) return;
        dialog.Busy = true;
        dialog.Message = "Checking the key...";
        try
        {
            await Task.Run(() => _services.Xbox.AddKeyAsync(key));
            if (Dialog == dialog) Dialog = null;
            Sound?.Invoke("select");
            AccountsChanged();
        }
        catch (Exception e) when (e is XboxException or InvalidOperationException or IOException)
        {
            Log.Write($"Adding an Xbox user: {e}");
            dialog.Busy = false;
            dialog.Message = e.Message;
        }
        Changed?.Invoke();
    }

    private void DoDialog(Dialog dialog, Command command)
    {
        switch (command)
        {
            case Command.Back:
                Dialog = null;
                dialog.OnBack?.Invoke();
                Sound?.Invoke("back");
                break;
            case Command.Select when dialog.OnSelect is not null: dialog.OnSelect(); break;
            case Command.Select when dialog.SelectLabel.Length > 0: Dialog = null; break;
            case Command.X when dialog.Input is not null: PasteRequested?.Invoke(); break;
            case Command.Y: dialog.OnY?.Invoke(); break;
        }
    }
}
