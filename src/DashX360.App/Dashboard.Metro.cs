using DashX360.Core.Library;
using DashX360.Core.Storage;

namespace DashX360.App;

/// <summary>The Metro dashboard: tabs of tiles instead of blades. Lists, dialogs and launching are shared.</summary>
public sealed partial class Dashboard
{
    public static readonly string ThemesFolder = Path.Combine(JsonStore.DefaultFolder, "Themes");
    private static readonly (string Id, string Title)[] BundledThemes =
        [("batman-arkham-asylum", "Batman Arkham Asylum"), ("halo-4", "Halo 4"), ("resident-evil-6", "Resident Evil 6"), ("stockholm-underground", "Stockholm Underground")];

    private readonly int[] _tileIndexes = new int[8];

    public bool IsMetro => Settings.Style == "Metro";
    public IReadOnlyList<MetroTab> Tabs { get; private set; } = [];
    public int TabIndex { get; private set; } = 1;
    public int TileIndex => Math.Clamp(_tileIndexes[TabIndex], 0, Tabs[TabIndex].Tiles.Count - 1);

    public void ToggleStyle()
    {
        if (YouTube is not null || Spotify is not null || Radio is not null) return;
        Pages.Clear();
        Save(Settings with { Style = IsMetro ? "Blades" : "Metro" });
        Sound?.Invoke("menu");
    }

    public void MoveToTab(int index, int tile = 0)
    {
        index = Math.Clamp(index, 0, Tabs.Count - 1);
        if (index == TabIndex) return;
        (TabIndex, _tileIndexes[index]) = (index, tile);
        Sound?.Invoke("tab");
        Changed?.Invoke();
    }

    public void ActivateTile(int index)
    {
        _tileIndexes[TabIndex] = index;
        Do(Command.Select);
    }

    private void DoMetro(Command command)
    {
        var tiles = Tabs[TabIndex].Tiles;
        var tile = tiles[TileIndex];
        switch (command)
        {
            case Command.PreviousTab: MoveToTab(TabIndex - 1); break;
            case Command.NextTab: MoveToTab(TabIndex + 1); break;
            case Command.Select: tile.Activate(); break;
            case Command.X: OpenAccounts(); break;
            case Command.Up or Command.Down or Command.Left or Command.Right:
                if (Neighbour(tiles, tile, command) is { } next)
                {
                    _tileIndexes[TabIndex] = next;
                    Sound?.Invoke("hover");
                }
                else if (command is Command.Left && TabIndex > 0) Enter(TabIndex - 1, t => -(t.X + t.Width));
                else if (command is Command.Right && TabIndex < Tabs.Count - 1) Enter(TabIndex + 1, t => t.X);
                break;
        }

        // Moving past the edge lands on the nearest tile of the next tab.
        void Enter(int tab, Func<Tile, double> edge)
        {
            var target = Tabs[tab].Tiles.Index().OrderBy(t => edge(t.Item)).ThenBy(t => Math.Abs(t.Item.CenterY - tile.CenterY)).First();
            MoveToTab(tab, target.Index);
        }
    }

    /// <summary>The closest tile in that direction that shares part of the row or column.</summary>
    private static int? Neighbour(IReadOnlyList<Tile> tiles, Tile from, Command command)
    {
        var sideways = command is Command.Left or Command.Right;
        return tiles.Index().Where(t => t.Item != from && Gap(t.Item) > -1 && Overlap(t.Item) > 10)
            .OrderBy(t => Gap(t.Item)).ThenBy(t => sideways ? t.Item.Y : t.Item.X).Select(t => (int?)t.Index).FirstOrDefault();

        double Gap(Tile to) => command switch
        {
            Command.Left => from.X - (to.X + to.Width),
            Command.Right => to.X - (from.X + from.Width),
            Command.Up => from.Y - (to.Y + to.Height),
            _ => to.Y - (from.Y + from.Height),
        };
        double Overlap(Tile to) => sideways
            ? Math.Min(from.Y + from.Height, to.Y + to.Height) - Math.Max(from.Y, to.Y)
            : Math.Min(from.X + from.Width, to.X + to.Width) - Math.Max(from.X, to.X);
    }

    // Tiles. Positions are the original's, in its 1280x502 content area.

    private IReadOnlyList<MetroTab> BuildTabs()
    {
        var own = Settings.Pins.Concat(Settings.Recent).Distinct().Select(FindItem).OfType<LibraryItem>().ToList();
        var games = own.Concat(_items).Where(i => KindOf(i) == ItemKind.Game).Distinct().ToList();
        var home = own.Concat(games).Distinct().ToList();
        var apps = own.Where(i => KindOf(i) != ItemKind.Game).ToList();

        return
        [
            new("bing", "bing", 180, 58, [new Tile(377, 134, 585, 92, "", OpenSearch)]),
            new("home", "home", 274, 78,
            [
                new(224, 31, 185, 131, "Open Tray", OpenTray) { Icon = "tray", IconSize = 74 },
                new(224, 164, 185, 131, "My Pins", OpenPins) { Icon = "pin", IconSize = 38 },
                new(224, 297, 185, 131, "Recent", OpenRecent) { Icon = "clock", IconSize = 36 },
                Own(home, 0, new(411, 31, 466, 263, "Halo 4", FindGame("Halo")) { Art = "halo" }),
                Own(home, 1, new(411, 296, 231, 133, "Dexter", OpenApp("TV")) { Art = "dexter" }),
                Own(home, 2, new(644, 296, 233, 133, "Maroon 5", OpenApp("Music")) { Art = "maroon5" }),
                Own(home, 3, new(879, 31, 179, 131, "Dance Central", FindGame("dance")) { Art = "kinect", TextSize = 16 }),
                Own(home, 4, new(879, 164, 179, 131, "Sports", Open("https://www.espn.com/")) { Art = "sports", TextSize = 16, Strip = 0xFF6F1414 }),
                new(879, 297, 179, 131, "", OpenYouTube) { Art = "youtube" },
            ]),
            new("social", "social", 388, 86,
            [
                new(224, 31, 177, 122, "Friends", OpenFriends) { Icon = "friends", TextSize = 13 },
                new(224, 154, 177, 122, "Themes", OpenThemes) { Icon = "preferences", TextSize = 13 },
                new(224, 277, 177, 122, "Sign in or Out", OpenAccounts) { Icon = "signin", TextSize = 13 },
                new(759, 277, 177, 122, "Achievements", OpenAchievements) { Icon = "gamerscore", TextSize = 13 },
            ]),
            new("video", "video", 512, 82,
            [
                new(236, 76, 146, 148, "My Video\nApps", OpenApp("TV")) { Icon = "videoapps", IconSize = 66, TextSize = 20 },
                new(236, 226, 146, 148, "Video\nMarketplace", OpenApp("TV")) { Icon = "videomarket", TextSize = 20 },
                new(384, 73, 308, 301, "The Dark Knight", OpenApp("TV")) { Art = "darkknight", TextSize = 19 },
                new(694, 73, 148, 150, "Netflix", Open("https://www.netflix.com/")) { Art = "netflix", TextSize = 16 },
                new(844, 73, 198, 150, "Recent", OpenRecent) { Icon = "clock", IconSize = 44, TextSize = 20 },
                new(694, 225, 148, 149, "Kung Fu Panda 2", OpenApp("TV")) { Art = "kungfu", TextSize = 15 },
                new(844, 225, 198, 149, "HBO", Open("https://www.hbo.com/")) { Art = "hbovideo", TextSize = 16 },
            ]),
            new("games", "games", 634, 94,
            [
                new(258, 74, 155, 153, "My Games", () => OpenLibrary(0)) { Icon = "mygames", IconSize = 72, TextSize = 20 },
                new(258, 229, 155, 149, "Game\nMarketplace", () => OpenExternal("steam://store")) { Icon = "gamemarket", TextSize = 20 },
                Own(games, 0, new(415, 74, 400, 303, "Forza Horizon", FindGame("Forza Horizon")) { Art = "forza", TextSize = 24 }),
                Own(games, 1, new(817, 74, 200, 151, "Minecraft", Open("https://www.minecraft.net/")) { Art = "minecraft", TextSize = 20 }),
                Own(games, 2, new(817, 227, 200, 150, "Black Ops II", FindGame("Black Ops II")) { Art = "blackops", TextSize = 20 }),
            ]),
            new("music", "music", 776, 88,
            [
                new(236, 76, 148, 148, "Music Player", OpenApp("Music")) { Icon = "music", TextSize = 20 },
                new(236, 226, 148, 148, "Genres", () => OpenMusic(2)) { Icon = "musicmarket", TextSize = 20 },
                new(386, 76, 306, 298, Music.Track is { } song ? $"Spotify: {song.Title}" : "Spotify", OpenSpotify)
                    { Image = Music.Track?.Artwork, Icon = "music", IconSize = 120, TextSize = 20 },
                new(694, 76, 158, 148, "Recent Music", () => OpenMusic(0))
                    { Art = RecentCover is null ? "evanescence" : null, Image = RecentCover, Icon = "music", TextSize = 18 },
                new(854, 76, 188, 148, "Pictures", OpenApp("Photos")) { Icon = "preferences", TextSize = 20 },
                new(694, 226, 348, 148, "Playlists", () => OpenMusic(1))
                    { Art = Playlists.Count == 0 ? "panchiko" : null, Image = Playlists.FirstOrDefault()?.Artwork, Icon = "music", TextSize = 22 },
            ]),
            new("apps", "apps", 896, 68,
            [
                new(236, 76, 148, 148, "My Apps", () => OpenLibrary(2)) { Icon = "myapps", IconSize = 72, TextSize = 20 },
                new(236, 226, 148, 148, "Browse\nApps", OpenApp("App Store")) { Icon = "appmarket", TextSize = 20 },
                Own(apps, 0, new(386, 76, 306, 298, "HBO GO", Open("https://www.hbo.com/")) { Art = "hbo", TextSize = 19 }),
                Own(apps, 1, new(694, 76, 158, 148, "Netflix", Open("https://www.netflix.com/")) { Art = "netflix" }),
                new(854, 76, 188, 148, "", OpenYouTube) { Art = "youtubeapps" },
                new(694, 226, 158, 148, "GTA V Radio", OpenRadio) { Image = RadioFiles.Logo, IsIcon = true, Icon = "music", TextSize = 18 },
                Own(apps, 2, new(854, 226, 188, 148, "ESPN", Open("https://www.espn.com/")) { Art = "sports", Strip = 0xFF6F1414 }),
            ]),
            new("settings", "settings", 994, 128,
            [
                Setting(0, Update is null ? "System" : "System: update", "system", OpenSystem),
                Setting(1, "Preferences", "preferences", OpenThemes),
                Setting(2, "Profile", "friends", OpenAccounts),
                Setting(3, "Startup Video", "videoapps", OpenFilms),
                Setting(4, $"Volume: {Settings.VolumeName}", "music", ChangeVolume),
                Setting(5, "Blades Dashboard", "myapps", ToggleStyle),
                Setting(6, "Refresh Library", "tray", OpenSystemAndRefresh),
                Setting(7, "Turn Off", "turnoff", () => QuitRequested?.Invoke()),
            ]),
        ];

        // A game or app of the user takes the place of the original's advertisement.
        Tile Own(List<LibraryItem> items, int index, Tile original)
        {
            if (index >= items.Count) return original;
            var item = items[index];
            var wide = original.Width > original.Height * 1.2;
            var picture = (wide ? item.HeroPath : null) ?? item.CoverPath ?? item.HeroPath;
            return original with
            {
                Label = item.Title, Activate = () => Launch(item), Art = null, Strip = 0xC9000000,
                Image = picture ?? item.IconPath, IsIcon = picture is null, Icon = KindOf(item) == ItemKind.Game ? "mygames" : "myapps",
                TextSize = Math.Min(original.TextSize, 18),
            };
        }

        Tile Setting(int place, string label, string icon, Action activate) =>
            new(224 + place % 4 * 203.6, 31 + place / 4 * 194.3, 201.6, 192.3, label, activate) { Icon = icon, IconSize = 81, TextSize = 20 };

        Action Open(string address) => () => OpenExternal(address);
        Action OpenApp(string name) => () => OpenExternal("-a", name);
        Action FindGame(string name) => Open("https://store.steampowered.com/search/?term=" + Uri.EscapeDataString(name));
    }

    private void OpenTray()
    {
        if (LastPlayed is { } item) Launch(item);
        else OpenLibrary(0);
    }

    private void OpenSystem() => Open(new ListPage("System")
    {
        Load = page =>
        {
            page.Rows = BuildSystemRows();
            return Task.CompletedTask;
        },
    });

    private void OpenSystemAndRefresh()
    {
        OpenSystem();
        Page!.Index = Page.Rows.ToList().FindIndex(r => r.Title == "Refresh Library");
        _ = ScanAsync();
    }

    private void OpenPins() => Open(new ListPage("My Pins")
    {
        Section = "games",
        SelectLabel = "Play",
        XLabel = "Unpin",
        OnX = row => TogglePin((LibraryItem)row.Tag!),
        Load = page =>
        {
            page.Rows = [.. Settings.Pins.Select(FindItem).OfType<LibraryItem>().Select(ItemRow)];
            page.Status = page.Rows.Count > 0 ? "" : "Nothing pinned yet. In My Games or My Apps, press X on a game or app to pin it. Pins come first on the home tiles.";
            return Task.CompletedTask;
        },
    });

    private void TogglePin(LibraryItem item)
    {
        Save(Settings with { Pins = Settings.Pins.Contains(item.Id) ? [.. Settings.Pins.Where(id => id != item.Id)] : [.. Settings.Pins, item.Id] });
        Sound?.Invoke("select");
        if (Page is { } page) _ = LoadAsync(page);
    }

    // Search

    private void OpenSearch()
    {
        Sound?.Invoke("menu");
        Dialog = new Dialog("Search", "Type the name of a game or app. A controller cannot type here; use the keyboard.")
        {
            Input = "",
            Placeholder = "Search your games and apps",
            SelectLabel = "Search",
            OnSelect = () =>
            {
                if (Dialog?.Input?.Trim() is not { Length: > 0 } text) return;
                Dialog = null;
                OpenResults(text);
            },
        };
    }

    private void OpenResults(string text) => Open(new ListPage($"Search: {text}")
    {
        SelectLabel = "Open",
        Load = page =>
        {
            page.Rows =
            [
                .. _items.Where(i => i.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase)).Select(ItemRow),
                new Row("Search the web", "arrivals", () => OpenExternal("https://www.bing.com/search?q=" + Uri.EscapeDataString(text)))
                    { Heading = "Bing", Detail = $"Search for \"{text}\" in your browser." },
            ];
            return Task.CompletedTask;
        },
    });

    // Themes

    /// <summary>Address or path of the background for a section (home, games, apps, settings), or null for the plain one.</summary>
    public string? Background(string section) => Settings.Theme switch
    {
        "" => null,
        var id when BundledThemes.Any(t => t.Id == id) => ThemeAsset(id, section),
        var file => Path.Combine(ThemesFolder, Path.GetFileName(file)),
    };

    private static string ThemeAsset(string id, string section) => $"avares://DashX360/Assets/Metro/theme-{id}-{section}.jpg";

    private static IEnumerable<string> OwnThemes()
    {
        Directory.CreateDirectory(ThemesFolder);
        return Directory.EnumerateFiles(ThemesFolder).Select(f => Path.GetFileName(f)!)
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp").Order(StringComparer.CurrentCultureIgnoreCase);
    }

    private void OpenThemes() => Open(new ListPage("Themes")
    {
        Load = page =>
        {
            page.Rows =
            [
                Theme("", "Xbox 360", null),
                .. BundledThemes.Select(t => Theme(t.Id, t.Title, ThemeAsset(t.Id, "home"))),
                .. OwnThemes().Select(f => Theme(f, Path.GetFileNameWithoutExtension(f), Path.Combine(ThemesFolder, f))),
                new Row("Add your own", "pictures", () => OpenExternal(ThemesFolder))
                {
                    Heading = "Your own theme",
                    Detail = "Opens the Themes folder. Put a 1920 x 1080 picture in it, then open this page again.",
                },
            ];
            return Task.CompletedTask;

            Row Theme(string id, string title, string? image) => new(title, "pictures", () =>
            {
                Save(Settings with { Theme = id });
                Sound?.Invoke("select");
                _ = LoadAsync(page);
            })
            {
                Right = Settings.Theme == id ? "Selected" : "",
                Heading = "Theme",
                Detail = IsMetro ? "Select to use it as the background." : "Themes are shown by the Metro dashboard. Change it under System, Dashboard Style.",
                Image = image,
            };
        },
    });
}
