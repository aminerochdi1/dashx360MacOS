using System.Text;
using DashX360.Core.Launching;
using DashX360.Core.Library;
using DashX360.Core.Storage;
using DashX360.Core.Xbox;

const string Usage = """
    dashx360 scan [--all]           list games and apps (--all includes utilities)
    dashx360 launch <id>            open an item and wait until you quit it
    dashx360 xbox add               link an Xbox user with an OpenXBL API key
    dashx360 xbox users             list linked users
    dashx360 xbox switch <gamertag>
    dashx360 xbox remove <gamertag>
    dashx360 xbox profile
    dashx360 xbox games
    dashx360 xbox achievements <titleId>
    dashx360 xbox friends
    """;

try
{
    return args switch
    {
        ["scan"] => Scan(all: false),
        ["scan", "--all"] => Scan(all: true),
        ["launch", var id] => await Launch(id),
        ["xbox", .. var rest] => await Xbox(rest),
        _ => Fail(Usage),
    };
}
catch (Exception e) when (e is XboxException or InvalidOperationException)
{
    return Fail(e.Message);
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}

static ScanResult ScanLibrary() =>
    new LibraryService(new SteamScanner(SteamScanner.DefaultRoot), new MacAppScanner(MacAppScanner.DefaultFolders)).Scan();

static int Scan(bool all)
{
    var result = ScanLibrary();
    foreach (var group in result.Items.Where(i => all || i.Kind != ItemKind.Utility).GroupBy(i => i.Kind).OrderBy(g => g.Key))
    {
        Console.WriteLine($"\n{group.Key} ({group.Count()})");
        foreach (var item in group)
            Console.WriteLine($"  {item.Title,-40} {((item.CoverPath ?? item.IconPath) is null ? "no art" : "art   ")}  {item.Id}");
    }
    foreach (var warning in result.Warnings) Console.Error.WriteLine($"warning: {warning}");
    return 0;
}

static async Task<int> Launch(string id)
{
    if (ScanLibrary().Items.FirstOrDefault(i => i.Id == id) is not { } item) return Fail($"No item with id {id}.");
    Console.WriteLine($"Opening {item.Title}...");
    if (!await new Launcher(new ProcessRunner()).LaunchAndWaitAsync(item)) return Fail("The game did not start.");
    Console.WriteLine($"{item.Title} has quit.");
    return 0;
}

static async Task<int> Xbox(string[] command)
{
    using var http = new HttpClient(XboxService.CreateHandler()) { Timeout = TimeSpan.FromSeconds(30) };
    var xbox = new XboxService(http, new JsonStore(JsonStore.DefaultFolder), new KeychainStore(), TimeProvider.System);
    XboxProfile? Find(string gamertag) =>
        xbox.Profiles.FirstOrDefault(p => p.Gamertag.Equals(gamertag, StringComparison.OrdinalIgnoreCase));

    switch (command)
    {
        case ["add"]:
            Console.Write("OpenXBL API key (hidden): ");
            var added = await xbox.AddKeyAsync(ReadHidden());
            Console.WriteLine($"Linked {added.Gamertag}, {added.Gamerscore} G.");
            return 0;
        case ["users"]:
            foreach (var profile in xbox.Profiles)
                Console.WriteLine($"{(profile.Xuid == xbox.Active?.Xuid ? "*" : " ")} {profile.Gamertag}");
            return 0;
        case ["switch", var gamertag]:
            if (Find(gamertag) is not { } target) return Fail($"{gamertag} is not linked.");
            xbox.SwitchTo(target.Xuid);
            return 0;
        case ["remove", var gamertag]:
            if (Find(gamertag) is not { } removed) return Fail($"{gamertag} is not linked.");
            xbox.Remove(removed.Xuid);
            return 0;
        case ["profile"]:
            var own = await xbox.GetProfileAsync();
            Console.WriteLine($"{own.Value.Gamertag}  {own.Value.Gamerscore} G  {own.Value.PictureUrl}{Stale(own.IsStale)}");
            return 0;
        case ["games"]:
            var titles = await xbox.GetTitlesAsync();
            foreach (var t in titles.Value)
                Console.WriteLine($"{t.TitleId,-12} {(t.IsXbox360 ? "360" : "One+")}  {t.EarnedGamerscore,5}/{t.TotalGamerscore,-5} G  {t.Name}");
            Console.Write(Stale(titles.IsStale));
            return 0;
        case ["achievements", var titleId]:
            if ((await xbox.GetTitlesAsync()).Value.FirstOrDefault(t => t.TitleId == titleId) is not { } title)
                return Fail($"No game with title ID {titleId}.");
            var achievements = await xbox.GetAchievementsAsync(title);
            foreach (var a in achievements.Value)
                Console.WriteLine($"[{(a.Unlocked ? "x" : " ")}] {a.Gamerscore,4} G  {a.Name}: {a.Description}");
            Console.Write(Stale(achievements.IsStale));
            return 0;
        case ["friends"]:
            var friends = await xbox.GetFriendsAsync();
            foreach (var f in friends.Value)
                Console.WriteLine($"{(f.IsOnline ? "online " : "offline")}  {f.Gamertag,-20} {f.PresenceText}");
            Console.Write(Stale(friends.IsStale));
            return 0;
        default:
            return Fail(Usage);
    }
}

static string Stale(bool stale) => stale ? "\n(OpenXBL is unavailable or over its limit; showing saved data)\n" : "";

static string ReadHidden()
{
    if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
    var text = new StringBuilder();
    while (Console.ReadKey(intercept: true) is var key && key.Key != ConsoleKey.Enter)
    {
        if (key.Key == ConsoleKey.Backspace) text.Length = Math.Max(0, text.Length - 1);
        else if (!char.IsControl(key.KeyChar)) text.Append(key.KeyChar);
    }
    Console.WriteLine();
    return text.ToString();
}
