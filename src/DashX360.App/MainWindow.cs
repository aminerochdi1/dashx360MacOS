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
        Content = _view = new DashboardView(_dashboard);
        _view.FilmEnded += OpenBlades;
        _dashboard.FilmRequested += PlayFilm;
        _dashboard.Changed += OnChanged;
        _dashboard.Sound += PlaySound;
        _dashboard.QuitRequested += Close;
        _dashboard.PasteRequested += () => _ = PasteAsync();
        _dashboard.Returned += Activate;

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
            _sdl?.Dispose();
        };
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
        if (!IsActive) return;
        var now = _clock.Elapsed.TotalSeconds;
        _view.Advance(now);
        CountFrame(now);
    }

    private void OnChanged()
    {
        var state = _dashboard.Settings.FullScreen ? WindowState.FullScreen : WindowState.Normal;
        if (_appliedFullScreen != _dashboard.Settings.FullScreen)
        {
            _appliedFullScreen = _dashboard.Settings.FullScreen;
            WindowState = state;
        }
        _view.InvalidateVisual();
    }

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
