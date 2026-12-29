using System.ComponentModel;
using System.Text.Json;
using DashX360.Core.Music;

namespace DashX360.App;

/// <summary>The music list: recent songs, playlists and genres. A choice plays at once and the list stays on screen.</summary>
public sealed partial class Dashboard
{
    public const string MusicPage = "Spotify Music";
    private const string SongsFile = "spotify-recent.json", PlaylistsFile = "spotify-playlists.json", LibraryFile = "spotify-library.json";
    private const int MaxSongs = 50, MaxPlayTries = 5;

    private List<SpotifyTrack>? _songs;
    private List<SpotifyPlaylist>? _playlists, _library;
    private bool _libraryRead;
    private readonly SemaphoreSlim _lookups = new(3);
    /// <summary>Genres with their pictures, once Spotify has answered.</summary>
    private IReadOnlyList<SpotifyPlaylist>? _genres;
    /// <summary>Chosen in the list, not playing yet.</summary>
    private (string Id, int Tries)? _toPlay;
    /// <summary>The playlist or genre started last from here.</summary>
    private string? _playingList;

    // Spotify does not tell which songs were played before, so the dashboard remembers the ones it sees.
    private List<SpotifyTrack> Songs => _songs ??= _services.Store.Read<List<SpotifyTrack>>(SongsFile) ?? [];
    private List<SpotifyPlaylist> Playlists => _playlists ??= _services.Store.Read<List<SpotifyPlaylist>>(PlaylistsFile) ?? [];

    /// <summary>Cover of the last song that is not already on the Spotify tile.</summary>
    private string? RecentCover => (Songs.FirstOrDefault(s => s.Id != Music.Track?.Id) ?? Songs.FirstOrDefault())?.Artwork;

    private void Remember(SpotifyTrack track)
    {
        if (!SpotifyPlayer.IsSong(track.Id) || Songs.FirstOrDefault()?.Id == track.Id) return;
        SaveSongs([track, .. Songs.Where(s => s.Id != track.Id).Take(MaxSongs - 1)]);
    }

    private void SaveSongs(List<SpotifyTrack> songs)
    {
        _songs = songs;
        _services.Store.Write(SongsFile, songs);
        RefreshHome();
    }

    private void SavePlaylists(List<SpotifyPlaylist> playlists)
    {
        _playlists = playlists;
        _services.Store.Write(PlaylistsFile, playlists);
        RefreshHome();
    }

    private void OpenMusic(int tab) => Open(new ListPage(MusicPage)
    {
        Tabs = ["Recent", "Playlists", "Genres"],
        Tab = tab,
        Section = "home",
        SelectLabel = "Play",
        XLabel = "Remove",
        OnX = RemoveMusic,
        YLabel = "Player",
        OnY = _ => OpenSpotify(),
        Load = LoadMusicAsync,
    });

    private async Task LoadMusicAsync(ListPage page)
    {
        page.Status = "";
        page.XLabel = page.Tab == 2 ? null : "Remove";
        switch (page.Tab)
        {
            case 0:
                page.Rows = [.. Songs.Select(s => new Row(s.Title, "music", () => PlayNow(s.Id))
                    { Heading = "Song", Detail = $"{s.Artist}\n{s.Album}\n{TimeSpan.FromSeconds(s.Seconds):m\\:ss}", Image = s.Artwork, Tag = s.Id })];
                if (page.Rows.Count == 0) page.Status = "No songs yet. Songs you play in Spotify while DashX360 is open are listed here.";
                break;
            case 1:
                page.Rows =
                [
                    .. Playlists.Select(p => ListRow(p, "Added here")),
                    .. Library.Where(l => Playlists.All(p => p.Id != l.Id)).Select(l => ListRow(l, "Your library")),
                    new Row("Add a playlist", "arrivals", AddPlaylist)
                    {
                        Heading = "Add a playlist",
                        Detail = "In Spotify, open the menu of a playlist or album, choose Share, Copy link, then paste it here.",
                    },
                ];
                _ = ReadLibraryAsync();
                break;
            default:
                page.Rows = [.. (_genres ?? SpotifyCatalog.Genres).Select(g => ListRow(g, "Genre"))];
                if (_genres is null || _genres.Any(g => g.Artwork is null))
                {
                    MarkPlaying(page);
                    Changed?.Invoke();
                    await FindGenresAsync();
                    if (page.Tab != 2) return;
                    page.Rows = [.. (_genres ?? SpotifyCatalog.Genres).Select(g => ListRow(g, "Genre"))];
                }
                break;
        }
        MarkPlaying(page);

        Row ListRow(SpotifyPlaylist list, string heading) => new(list.Title, "music", () => PlayNow(list.Id))
            { Heading = heading, Detail = heading == "Genre" ? "Spotify's playlist for this genre." : "", Image = list.Artwork, Tag = list.Id };
    }

    private List<SpotifyPlaylist> Library => _library ??= _services.Store.Read<List<SpotifyPlaylist>>(LibraryFile) ?? [];

    /// <summary>Reads the playlists of the user's Spotify library once for each start of the dashboard, then their pictures.</summary>
    private async Task ReadLibraryAsync()
    {
        if (_libraryRead || !_services.Spotify.IsInstalled) return;
        _libraryRead = true;
        try
        {
            await StartHiddenAsync();
            var (playlists, error) = await _services.Spotify.ReadPlaylistsAsync();
            for (var i = 0; playlists is null && i < 8; i++) // Spotify may still be starting
            {
                await Task.Delay(1500);
                (playlists, error) = await _services.Spotify.ReadPlaylistsAsync();
            }
            if (playlists is null)
            {
                Log.Write($"Spotify playlists: {error}");
                return;
            }
            Log.Write($"Spotify playlists: {playlists.Count}");
            var pictures = Library.Where(p => p.Artwork is not null).ToDictionary(p => p.Id, p => p.Artwork);
            await ShowAsync([.. playlists.DistinctBy(p => p.Id).Select(p => p with { Artwork = pictures.GetValueOrDefault(p.Id) })]);

            await ShowAsync([.. await Task.WhenAll(Library.Select(async playlist =>
                playlist.Artwork is not null ? playlist : playlist with { Artwork = (await LookUpAsync(playlist.Id)).List?.Artwork }))]);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            Log.Write($"Spotify playlists: {e.Message}");
        }

        async Task ShowAsync(List<SpotifyPlaylist> playlists)
        {
            _library = playlists;
            _services.Store.Write(LibraryFile, playlists);
            if (Page is not { Title: MusicPage, Tab: 1 } page) return;
            var selected = page.Selected?.Tag;
            await LoadAsync(page);
            if (selected is not null && page.Rows.ToList().FindIndex(r => Equals(r.Tag, selected)) is >= 0 and var index) page.Index = index;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Gets the pictures and leaves out genres that Spotify no longer has. A genre whose picture could not be read stays without one and is
    /// tried again the next time.
    /// </summary>
    private async Task FindGenresAsync()
    {
        var found = await Task.WhenAll((_genres ?? SpotifyCatalog.Genres).Select(async genre =>
        {
            if (genre.Artwork is not null) return genre;
            var (answered, list) = await LookUpAsync(genre.Id);
            return !answered ? genre : list is null ? null : genre with { Artwork = list.Artwork };
        }));
        _genres = [.. found.OfType<SpotifyPlaylist>()];
        if (_genres.Count < found.Length) Log.Write($"Spotify: {found.Length - _genres.Count} genres are gone");
        if (_genres.Count(g => g.Artwork is null) is > 0 and var missing) Log.Write($"Spotify: {missing} genres without a picture");
    }

    /// <summary>Asks Spotify about a playlist, a few at a time and twice, because its server sometimes does not answer.</summary>
    private async Task<(bool Answered, SpotifyPlaylist? List)> LookUpAsync(string id)
    {
        await _lookups.WaitAsync();
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (attempt > 0) await Task.Delay(1000);
                try { return (true, await _services.SpotifyCatalog.FindAsync(id)); }
                catch (Exception e) when (IsLookupError(e)) { }
            }
            return (false, null);
        }
        finally { _lookups.Release(); }
    }

    private static bool IsLookupError(Exception e) => e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException;

    private void AddPlaylist()
    {
        Sound?.Invoke("menu");
        Dialog = new Dialog("Add a playlist", "Paste the link of a Spotify playlist or album. In Spotify: Share, Copy link.")
        {
            Input = "",
            Placeholder = "https://open.spotify.com/playlist/...",
            SelectLabel = "Add",
            XLabel = "Paste",
            OnSelect = () =>
            {
                if (Dialog is not { Input: { } text } dialog) return;
                if (SpotifyCatalog.ParseLink(text) is not { } id)
                {
                    dialog.Message = "That is not a link to a Spotify playlist or album. It starts with https://open.spotify.com/playlist/ or /album/.";
                    return;
                }
                Dialog = null;
                _ = AddAsync(id);
            },
        };

        async Task AddAsync(string id)
        {
            var list = new SpotifyPlaylist(id, "Playlist");
            try
            {
                // A private playlist has no public name, but Spotify can still play it.
                list = await _services.SpotifyCatalog.FindAsync(id) ?? list with { Title = "Private playlist" };
            }
            catch (Exception e) when (IsLookupError(e))
            {
                Log.Write($"Spotify playlist: {e.Message}");
            }
            SavePlaylists([list, .. Playlists.Where(p => p.Id != id)]);
            if (Page is { Title: MusicPage, Tab: 1 } page)
            {
                page.Index = 0;
                await LoadAsync(page);
            }
        }
    }

    private void RemoveMusic(Row row)
    {
        if (Page is not { Tab: < 2 } page || row.Tag is not string id) return;
        if (page.Tab == 0) SaveSongs([.. Songs.Where(s => s.Id != id)]);
        else if (Playlists.All(p => p.Id != id)) return; // in the Spotify library, not added here
        else SavePlaylists([.. Playlists.Where(p => p.Id != id)]);
        Sound?.Invoke("select");
        _ = LoadAsync(page);
    }

    /// <summary>Plays without leaving the list and without showing Spotify.</summary>
    private void PlayNow(string id)
    {
        if (!_services.Spotify.IsInstalled)
        {
            OpenSpotify(); // says that the app is missing
            return;
        }
        Sound?.Invoke("select");
        _toPlay = (id, 0);
        _playingList = SpotifyPlayer.IsSong(id) ? null : id;
        _nextMusicRead = 0;
        MarkPlaying(Page);
        _ = StartAsync();

        async Task StartAsync()
        {
            string? error = null;
            try
            {
                await StartHiddenAsync();
                await Task.Delay(20000);
                if (_toPlay == (id, 0)) error = "Spotify did not answer.";
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception)
            {
                error = e.Message;
            }
            if (error is null || _toPlay?.Id != id) return;
            Log.Write($"Spotify: {error}");
            _toPlay = null;
            MarkPlaying(Page);
            Dialog ??= new Dialog("Spotify", error);
            Changed?.Invoke();
        }
    }

    /// <summary>Plays the choice once Spotify answers. Just after starting, Spotify can miss the command, so it is repeated until something plays.</summary>
    private void PlayChoice(SpotifyStatus status)
    {
        if (_toPlay is not { } choice || status.State is SpotifyState.Closed or SpotifyState.Unknown) return;
        if (status.State is SpotifyState.Denied)
        {
            _toPlay = null;
            Dialog = new Dialog("Spotify", "macOS does not allow DashX360 to control Spotify. In System Settings, Privacy & Security, Automation, turn on Spotify under DashX360.")
            {
                SelectLabel = "Open Settings",
                OnSelect = () =>
                {
                    Dialog = null;
                    ShowSpotify();
                },
            };
            return;
        }
        if (choice.Tries >= MaxPlayTries || choice.Tries > 0 && status.State is SpotifyState.Playing)
        {
            _toPlay = null;
            return;
        }
        _toPlay = (choice.Id, choice.Tries + 1);
        KeepSpotifyHidden?.Invoke(4, false);
        SendMusic(Music, async () =>
        {
            var error = await _services.Spotify.PlayAsync(choice.Id);
            Log.Write(error is null ? "Spotify: played with its own tool" : $"Spotify: played with AppleScript, because: {error}");
        });
    }

    /// <summary>Writes "Playing" next to what plays. The order stays as it is while the list is open.</summary>
    private void MarkPlaying(ListPage? page)
    {
        if (page is not { Title: MusicPage }) return;
        page.Rows = [.. page.Rows.Select(row => row with
        {
            Right = row.Tag is not string id ? ""
                : _toPlay?.Id == id ? "Starting..."
                : Music.State == SpotifyState.Playing && (id == Music.Track?.Id || id == _playingList) ? "Playing" : "",
        })];
    }
}
