using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;

namespace DashX360.App;

public sealed class MainWindow : Window
{
    private readonly Dashboard _dashboard;
    private readonly DashboardView _view;
    private readonly Panel _layers;
    private YouTubePlayer? _player;
    private string? _playing;
    private bool _menuOpen;
    private (double X, double Y) _mouse;
    private double _wokenAt;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _timer;
    private Sdl? _sdl;

    public MainWindow(Services services)
    {
        Title = "DashX360";
        (Width, Height, MinWidth, MinHeight) = (1280, 720, 640, 360);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brushes.Black;
        Focusable = true;

        _dashboard = new Dashboard(services);
        _view = new DashboardView(_dashboard);
        Content = _layers = new Panel { Children = { _view } };
        _dashboard.PlayerCommand += command => _player?.Send(command);
        _view.FilmEnded += OpenBlades;
        _dashboard.FilmRequested += PlayFilm;
        _dashboard.Changed += OnChanged;
        _dashboard.Sound += PlaySound;
        _dashboard.QuitRequested += Close;
        _dashboard.PasteRequested += () => _ = PasteAsync();
        _dashboard.Returned += Activate;
        _dashboard.KeepSpotifyHidden += KeepSpotifyHidden;

        // 60 frames a second while in front; when a game is in front the dashboard only watches for its own activation.
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(1000.0 / 60), DispatcherPriority.Render, (_, _) => Tick());
        Activated += (_, _) =>
        {
            _timer.Interval = TimeSpan.FromMilliseconds(1000.0 / 60);
            (_frames, _countedFrom) = (0, _clock.Elapsed.TotalSeconds);
        };
        Deactivated += (_, _) => _timer.Interval = TimeSpan.FromMilliseconds(250);
        Opened += (_, _) =>
        {
            Log.Write($"Window opened at scale {RenderScaling}");
            _sdl = new Sdl();
            OnChanged();
            _timer.Start();
            if (Film.All.FirstOrDefault(f => f.Id == _dashboard.Settings.StartupFilm) is { } film) PlayFilm(film);
            else OpenBlades();
            Focus();
            _ = _dashboard.StartAsync();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _player?.Dispose();
            _sdl?.Dispose();
        };
    }

    private DispatcherTimer? _spotifyWatch;

    private void KeepSpotifyHidden(double seconds, bool starting)
    {
        _spotifyWatch?.Stop();
        if (seconds <= 0) return;
        var end = _clock.Elapsed.TotalSeconds + seconds;
        var watch = _spotifyWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
        watch.Tick += (_, _) =>
        {
            if (SpotifyWindow.Hide(starting)) Activate();
            if (_clock.Elapsed.TotalSeconds > end) watch.Stop();
        };
        watch.Start();
    }

    private int _frames;
    private double _countedFrom;

    /// <summary>Logs the redraw rate every 30 seconds while the dashboard is in front.</summary>
    private void CountFrame(double now)
    {
        _frames++;
        if (now - _countedFrom < 30) return;
        Log.Write($"Redraw rate: {_frames / (now - _countedFrom):0} per second");
        (_frames, _countedFrom) = (0, now);
    }

    private void Tick()
    {
        foreach (var command in _sdl?.Poll(IsActive, DateTime.UtcNow) ?? [])
        {
            if (!_view.IsFilmPlaying) _dashboard.Do(command);
        }
        var now = _clock.Elapsed.TotalSeconds;
        _dashboard.UpdateMusic(now, IsActive);
        if (_sdl is { } sdl && IsActive) _dashboard.SteerRadio(sdl.Stick.X, sdl.Stick.Y, sdl.WheelHeld);
        if (!IsActive) return;
        _view.Advance(now);
        CountFrame(now);
        if (_player is null) return;
        UpdatePlayer(); // follows the window size
        var mouse = YouTubePlayer.Mouse();
        if (mouse == _mouse || now - _wokenAt < 0.5) return;
        (_mouse, _wokenAt) = (mouse, now);
        _player.Send("wake"); // shows the control bar
    }

    private void OnChanged()
    {
        var state = _dashboard.Settings.FullScreen ? WindowState.FullScreen : WindowState.Normal;
        if (_appliedFullScreen != _dashboard.Settings.FullScreen)
        {
            _appliedFullScreen = _dashboard.Settings.FullScreen;
            WindowState = state;
        }
        UpdatePlayer();
        _view.InvalidateVisual();
    }

    /// <summary>The video is a system view that always covers the dashboard, so it exists only while a video plays and is moved out of the way of menus.</summary>
    private void UpdatePlayer()
    {
        // One player for the whole radio: changing the station keeps it.
        var video = _dashboard.YouTube?.Playing;
        var station = _dashboard.Radio?.Station;
        var playing = station is not null ? "radio" : video?.Id;
        if (playing != _playing)
        {
            _playing = playing;
            _menuOpen = false;
            if (_player is { } old)
            {
                _player = null;
                old.Dispose();
                _layers.Children.Remove(old.View);
                Focus();
            }
            if (playing is null) return;
            try
            {
                _player = station is not null
                    ? new YouTubePlayer("Radio/player.html", FormattableString.Invariant($"v={station.Video}&start={_dashboard.Radio!.Position:0}&volume={_dashboard.Settings.RadioVolume}"), OnPlayerReport, _dashboard.OpenPlayerLink)
                    : new YouTubePlayer("YouTube/player.html", $"v={Uri.EscapeDataString(video!.Id)}&title={Uri.EscapeDataString(video.Title)}&details={Uri.EscapeDataString($"{video.Channel}  |  {video.Published:d MMM yyyy}")}", OnPlayerReport, _dashboard.OpenPlayerLink);
                _player.View.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
                _player.View.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
                _layers.Children.Add(_player.View);
            }
            catch (Exception e)
            {
                Log.Write($"YouTube player: {e}");
                _dashboard.OnPlayerFailed(e.Message);
                return;
            }
        }
        if (_player is not null && _dashboard.YouTube is { } state && state.MenuOpen != _menuOpen)
        {
            _menuOpen = state.MenuOpen;
            _player.Send(_menuOpen ? "menu" : "bar");
        }
        if (_player is { } player && _view.PlayerArea is { } area)
            (player.View.Margin, player.View.Width, player.View.Height) = (new Avalonia.Thickness(area.X, area.Y, 0, 0), area.Width, area.Height);
    }

    private void OnPlayerReport(PlayerReport report)
    {
        if (report.Key is null && _dashboard.Radio is not null) _dashboard.OnRadioReport(report);
        else if (report.Key is null) _dashboard.OnPlayerReport(report);
        else if (WebKeys.TryGetValue(report.Key, out var command)) _dashboard.Do(command);
    }

    /// <summary>Keys pressed while the web view has the focus, by their browser names.</summary>
    private static readonly Dictionary<string, Command> WebKeys = new()
    {
        ["ArrowUp"] = Command.Up, ["ArrowDown"] = Command.Down, ["ArrowLeft"] = Command.Left, ["ArrowRight"] = Command.Right,
        ["Enter"] = Command.Select, [" "] = Command.Select, ["Escape"] = Command.Back, ["Backspace"] = Command.Back, ["b"] = Command.Back,
        ["x"] = Command.X, ["y"] = Command.Y, ["PageUp"] = Command.PreviousTab, ["PageDown"] = Command.NextTab,
    };

    private bool? _appliedFullScreen;

    private bool _opened;

    /// <summary>The blades slide in once; a film previewed later returns to the page it was started from.</summary>
    private void OpenBlades()
    {
        if (_opened) return;
        _opened = true;
        PlaySound("open");
    }

    private void PlayFilm(Film film)
    {
        Log.Write($"Film {film.Id}");
        _view.PlayFilm(new StartupVideo(film));
        if (_dashboard.Settings.Gain > 0) _sdl?.PlayFilm(film.Id, _dashboard.Settings.Gain * film.Gain);
    }

    private void PlaySound(string name)
    {
        if (_dashboard.IsMetro) name = name == "open" ? "metro-menu" : "metro-" + name;
        if (_dashboard.Settings.Gain > 0) _sdl?.Play(name, _dashboard.Settings.Gain);
    }

    private async Task PasteAsync()
    {
        if (Clipboard is { } clipboard && await clipboard.TryGetTextAsync() is { } text) _dashboard.TypeText(text);
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (_dashboard.Dialog?.Input is not null && e.Text is { } text)
        {
            _dashboard.TypeText(text);
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_view.IsFilmPlaying && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            return;
        }
        var typing = _dashboard.Dialog?.Input is not null;
        var modified = e.KeyModifiers.HasFlag(KeyModifiers.Meta) || e.KeyModifiers.HasFlag(KeyModifiers.Control);
        e.Handled = true;
        if (modified)
        {
            if (e.Key == Key.V && typing) _ = PasteAsync();
            else if (e.Key == Key.O && typing) _dashboard.Do(Command.Y); // plain letters go into the key field
            else if (e.Key == Key.F) _dashboard.ToggleFullScreen();
            else if (e.Key == Key.D && _dashboard.Dialog is null) _dashboard.ToggleStyle();
            else e.Handled = false;
            return;
        }
        if (typing && e.Key is not (Key.Enter or Key.Escape))
        {
            if (e.Key == Key.Back) _dashboard.DeleteCharacter();
            else e.Handled = false; // arrives as text
            return;
        }
        Command? command = e.Key switch
        {
            Key.Up => Command.Up,
            Key.Down => Command.Down,
            Key.Left => Command.Left,
            Key.Right => Command.Right,
            Key.Enter or Key.Space => Command.Select,
            Key.Escape or Key.Back or Key.B => Command.Back,
            Key.PageUp => Command.PreviousTab,
            Key.PageDown => Command.NextTab,
            Key.X => Command.X,
            Key.Y => Command.Y,
            _ => null,
        };
        if (command is { } known) _dashboard.Do(known);
        else e.Handled = false;
    }
}
