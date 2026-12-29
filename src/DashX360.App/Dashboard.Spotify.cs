using System.ComponentModel;
using DashX360.Core.Music;

namespace DashX360.App;

/// <summary>State of the Spotify page while it is on screen.</summary>
public sealed class SpotifyPage
{
    /// <summary>Shuffle, previous, play or pause, next, repeat, music list.</summary>
    public const int Buttons = 6;
    public int Index { get; set; } = 2;
    public bool Starting { get; set; }
    public string Error { get; set; } = "";
}

/// <summary>Spotify: the real app plays, the dashboard shows and controls it.</summary>
public sealed partial class Dashboard
{
    private const double PageInterval = 1, HomeInterval = 5, AwayInterval = 30;

    private double _musicTime, _musicReadAt, _nextMusicRead;
    private bool _readingMusic;
    private int _musicChanges;
    private bool _away;

    /// <summary>For how many seconds Spotify may come forward by itself, and whether it is just starting. Zero seconds ends the watch.</summary>
    public event Action<double, bool>? KeepSpotifyHidden;

    /// <summary>Not null while the Spotify page is on screen.</summary>
    public SpotifyPage? Spotify { get; private set; }
    public SpotifyStatus Music { get; private set; } = new(SpotifyState.Unknown);

    /// <summary>Seconds into the song. Runs on between two reads.</summary>
    public double MusicPosition => Music.Track is not { } track ? 0
        : Math.Clamp(Music.Position + (Music.State == SpotifyState.Playing ? _musicTime - _musicReadAt : 0), 0, Math.Max(0, track.Seconds));

    /// <summary>The song for the line on the dashboard, or null.</summary>
    public SpotifyTrack? NowPlaying => Settings.NowPlaying && Music.State == SpotifyState.Playing ? Music.Track : null;

    /// <summary>
    /// Called on every frame, and a few times a second while another app is in front, so songs played during a game are remembered too.
    /// Before the user has opened Spotify here once, nothing is read, so macOS
    /// does not ask for permission out of nowhere.
    /// </summary>
    public void UpdateMusic(double seconds, bool active = true)
    {
        _musicTime = seconds;
        if (active && _away) _nextMusicRead = 0;
        _away = !active;
        if (_readingMusic || seconds < _nextMusicRead || (Spotify is null || _away) && !Settings.SpotifyAllowed && _toPlay is null) return;
        _ = ReadMusicAsync();
    }

    private async Task ReadMusicAsync()
    {
        _readingMusic = true;
        var changes = _musicChanges;
        try
        {
            var status = await Task.Run(_services.Spotify.ReadAsync);
            if (changes != _musicChanges) return; // a button was pressed since; the next read has the result
            var song = Music.Track?.Id;
            if (status.State != Music.State) Log.Write($"Spotify is {status.State}");
            (Music, _musicReadAt) = (status, _musicTime);
            if (Spotify is { } page)
            {
                page.Error = "";
                if (status.State is not SpotifyState.Closed) page.Starting = false;
            }
            if (status is { State: SpotifyState.Playing, Track: { } playing }) Remember(playing);
            PlayChoice(status);
            MarkPlaying(Page);
            if (status.State is SpotifyState.Stopped or SpotifyState.Paused or SpotifyState.Playing && !Settings.SpotifyAllowed)
                Save(Settings with { SpotifyAllowed = true });
            else if (status.State is SpotifyState.Denied && Settings.SpotifyAllowed)
                Save(Settings with { SpotifyAllowed = false });
            else if (song != status.Track?.Id) RefreshHome(); // the music tile shows the cover
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            Log.Write($"Spotify: {e.Message}");
            if (Spotify is { } page) page.Error = e.Message;
        }
        finally
        {
            _readingMusic = false;
            _nextMusicRead = changes != _musicChanges ? _musicTime + 0.3 : _musicTime + (_toPlay is not null ? PageInterval : _away ? AwayInterval : Spotify is null && Page is not { Title: MusicPage } ? HomeInterval : PageInterval);
        }
        Changed?.Invoke();
    }

    private void OpenSpotify()
    {
        if (!_services.Spotify.IsInstalled)
        {
            Sound?.Invoke("menu");
            Dialog = new Dialog("Spotify", "The Spotify app is not installed on this Mac. It plays the music; DashX360 shows and controls it.")
            {
                SelectLabel = "Get Spotify",
                OnSelect = () =>
                {
                    Dialog = null;
                    OpenExternal("https://www.spotify.com/download/mac/");
                },
            };
            return;
        }
        Sound?.Invoke("menu");
        Spotify = new SpotifyPage();
        _nextMusicRead = 0;
        StartSpotify(Spotify);
    }

    private void StartSpotify(SpotifyPage page)
    {
        page.Starting = true;
        _ = RunAsync();

        async Task RunAsync()
        {
            try
            {
                await StartHiddenAsync();
                await Task.Delay(8000);
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception)
            {
                Log.Write($"Spotify: {e.Message}");
                page.Error = e.Message;
            }
            page.Starting = false;
            Changed?.Invoke();
        }
    }

    private async Task StartHiddenAsync()
    {
        if (await _services.Spotify.StartAsync()) KeepSpotifyHidden?.Invoke(8, true);
    }

    private void DoSpotify(SpotifyPage page, Command command)
    {
        switch (command)
        {
            case Command.Back: CloseSpotify(); break;
            case Command.Y: ShowSpotify(); break;
            case Command.Select or Command.X when Music.State is SpotifyState.Closed && !page.Starting:
                Sound?.Invoke("select");
                StartSpotify(page);
                break;
            case Command.X: PressMusic(2); break;
            case Command.PreviousTab: PressMusic(1); break;
            case Command.NextTab: PressMusic(3); break;
            case Command.Left when page.Index > 0: page.Index--; Sound?.Invoke("hover"); break;
            case Command.Right when page.Index < SpotifyPage.Buttons - 1: page.Index++; Sound?.Invoke("hover"); break;
            case Command.Select: PressMusic(page.Index); break;
            case Command.Up: ChangeMusicVolume(10); break;
            case Command.Down: ChangeMusicVolume(-10); break;
        }
    }

    public void ActivateMusicButton(int index)
    {
        if (Spotify is not { } page) return;
        page.Index = index;
        PressMusic(index);
        Changed?.Invoke();
    }

    public void SeekMusic(double part)
    {
        if (Music.Track is not { } track) return;
        var position = Math.Clamp(part, 0, 1) * track.Seconds;
        SendMusic(Music with { Position = position }, () => _services.Spotify.SeekAsync(position));
        Changed?.Invoke();
    }

    /// <summary>Shows the result at once and sends the command; the next read corrects it if needed.</summary>
    private void PressMusic(int button)
    {
        if (button == 5)
        {
            if (Page is { Title: MusicPage }) CloseSpotify();
            else
            {
                Spotify = null;
                OpenMusic(0);
            }
            return;
        }
        if (Music.State is not (SpotifyState.Stopped or SpotifyState.Paused or SpotifyState.Playing)) return;
        _toPlay = null;
        var spotify = _services.Spotify;
        var now = Music with { Position = MusicPosition };
        Sound?.Invoke("select");
        switch (button)
        {
            case 0: SendMusic(now with { Shuffle = !now.Shuffle }, () => spotify.SetShuffleAsync(!now.Shuffle)); break;
            case 1: SendMusic(now, spotify.PreviousAsync); break;
            case 2:
                SendMusic(now with { State = now.State == SpotifyState.Playing ? SpotifyState.Paused : now.Track is null ? now.State : SpotifyState.Playing }, spotify.PlayPauseAsync);
                break;
            case 3: SendMusic(now, spotify.NextAsync); break;
            case 4: SendMusic(now with { Repeat = !now.Repeat }, () => spotify.SetRepeatAsync(!now.Repeat)); break;
        }
    }

    private void ChangeMusicVolume(int step)
    {
        if (Music.Track is null) return;
        var volume = Math.Clamp(Music.Volume + step, 0, 100);
        SendMusic(Music with { Position = MusicPosition, Volume = volume }, () => _services.Spotify.SetVolumeAsync(volume));
    }

    private void SendMusic(SpotifyStatus expected, Func<Task> command)
    {
        (Music, _musicReadAt) = (expected, _musicTime);
        _musicChanges++;
        _ = RunAsync();

        async Task RunAsync()
        {
            try
            {
                await Task.Run(command);
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception)
            {
                Log.Write($"Spotify: {e.Message}");
                if (Spotify is { } page) page.Error = e.Message;
            }
            _musicChanges++; // drops a read that started before the command ended
            _nextMusicRead = _musicTime + 0.3;
        }
    }

    private void CloseSpotify()
    {
        Spotify = null;
        Sound?.Invoke("back");
        MarkPlaying(Page);
    }

    private void ShowSpotify()
    {
        KeepSpotifyHidden?.Invoke(0, false);
        if (Music.State is SpotifyState.Denied) OpenExternal("x-apple.systempreferences:com.apple.preference.security?Privacy_Automation");
        else OpenExternal("-a", "Spotify");
    }

    private void ToggleNowPlaying() => Save(Settings with { NowPlaying = !Settings.NowPlaying });

    public void ActivateNowPlaying()
    {
        OpenSpotify();
        Changed?.Invoke();
    }
}
