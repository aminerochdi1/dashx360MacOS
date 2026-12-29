using Avalonia.Platform;
using DashX360.Core.Music;
using DashX360.Core.Radio;

namespace DashX360.App;

public enum RadioMode
{
    /// <summary>Plays straight through, like a real station.</summary>
    Radio,
    /// <summary>Picks songs of this station.</summary>
    StationDj,
    /// <summary>Picks songs of every music station.</summary>
    AllDj,
}

/// <summary>State of GTA V Radio while it is on screen.</summary>
public sealed class RadioState
{
    /// <summary>Mode, previous, play or pause, next, songs.</summary>
    public const int Buttons = 5;

    public bool WheelOpen { get; set; } = true;
    public double WheelOpenedAt { get; set; }
    /// <summary>The wheel closes and tunes when the shoulder button is let go.</summary>
    public bool Held { get; set; }
    /// <summary>Place on the wheel: 0 is off, then the stations.</summary>
    public int Choice { get; set; }
    /// <summary>Null when the radio is off.</summary>
    public RadioStation? Station { get; set; }
    public int Button { get; set; } = 2;
    public bool SongsOpen { get; set; }
    public int SongIndex { get; set; }
    public bool Paused { get; set; }
    /// <summary>Seconds into the station's video.</summary>
    public double Position { get; set; }
    /// <summary>Where the video was last sent, until it is really there.</summary>
    public double? Target { get; set; }
    public double AskedAt { get; set; }
    /// <summary>Last time reported while waiting for <see cref="Target"/>.</summary>
    public double Seen { get; set; }
    public double SentAt { get; set; }
    /// <summary>When the playing time last moved. It stands still while YouTube loads or shows an ad.</summary>
    public double MovedAt { get; set; } = double.NegativeInfinity;
    public string Problem { get; set; } = "";
    public HashSet<string> Broken { get; } = [];

    public int Song => Station?.SongAt(Position) ?? -1;
}

/// <summary>GTA V Radio: the game's stations from YouTube, with a wheel, a player and an automatic DJ.</summary>
public sealed partial class Dashboard
{
    /// <summary>After this many seconds without sound the reason is probably an ad.</summary>
    private const double AdSeconds = 6;
    private const double StillSeconds = 1.6;
    private const int MaxBroken = 4;

    public static IReadOnlyList<RadioStation> Stations { get; } = LoadStations();
    public static int WheelPlaces => Stations.Count + 1;

    private readonly AutoDj _dj = new(Random.Shared);
    /// <summary>A station goes on while another one plays, like in the game: seconds between the clock and its video.</summary>
    private readonly Dictionary<string, double> _broadcast = [];

    /// <summary>Not null while GTA V Radio is on screen.</summary>
    public RadioState? Radio { get; private set; }

    /// <summary>Seconds on a clock that only goes forward. Tests set their own.</summary>
    public Func<double> RadioClock { get; set; } = () => Environment.TickCount64 / 1000.0;

    private static IReadOnlyList<RadioStation> LoadStations()
    {
        using var json = AssetLoader.Open(new Uri("avares://DashX360/Assets/Radio/stations.json"));
        return RadioStation.Load(json);
    }

    /// <summary>What the radio is doing when no song can be heard, or empty.</summary>
    public string RadioStatus
    {
        get
        {
            if (Radio is not { } radio) return "";
            if (radio.Problem.Length > 0) return radio.Problem;
            if (radio.Station is not { } station) return "The radio is off.";
            if (radio.Paused) return "Paused";
            var now = RadioClock();
            if (now - radio.MovedAt < StillSeconds) return "";
            return now - Math.Max(radio.AskedAt, radio.MovedAt) < AdSeconds ? $"Tuning in to {station.Name}..."
                : $"YouTube may be showing an ad. {station.Name} starts right after.";
        }
    }

    private void OpenRadio()
    {
        Sound?.Invoke("menu");
        var last = Stations.ToList().FindIndex(s => s.Id == Settings.RadioStation);
        Radio = new RadioState { Choice = Math.Max(1, last + 1), WheelOpenedAt = RadioClock() };
    }

    private void CloseRadio()
    {
        Radio = null; // the video leaves the screen, so the sound stops too
        Sound?.Invoke("back");
    }

    private void DoRadio(RadioState radio, Command command)
    {
        if (radio.WheelOpen) DoWheel(radio, command);
        else if (radio.SongsOpen) DoSongs(radio, command);
        else
        {
            switch (command)
            {
                case Command.Back: CloseRadio(); break;
                case Command.Y or Command.PreviousTab: OpenWheel(radio); break;
                case Command.X: PressRadio(2); break;
                case Command.NextTab: PressRadio(3); break;
                case Command.Left when radio.Button > 0: radio.Button--; Sound?.Invoke("hover"); break;
                case Command.Right when radio.Button < RadioState.Buttons - 1: radio.Button++; Sound?.Invoke("hover"); break;
                case Command.Select: PressRadio(radio.Button); break;
                case Command.Up: ChangeRadioVolume(10); break;
                case Command.Down: ChangeRadioVolume(-10); break;
            }
        }
    }

    // Wheel

    private void OpenWheel(RadioState radio)
    {
        (radio.WheelOpen, radio.SongsOpen, radio.WheelOpenedAt) = (true, false, RadioClock());
        radio.Choice = radio.Station is null ? 0 : Stations.ToList().IndexOf(radio.Station) + 1;
        Sound?.Invoke("menu");
        Duck(radio, true);
    }

    private void DoWheel(RadioState radio, Command command)
    {
        switch (command)
        {
            case Command.Left or Command.Up: TurnWheel(radio, radio.Choice - 1); break;
            case Command.Right or Command.Down: TurnWheel(radio, radio.Choice + 1); break;
            case Command.Select: ChooseStation(radio); break;
            case Command.Back or Command.Y when radio.Station is not null: CloseWheel(radio); Sound?.Invoke("back"); break;
            case Command.Back: CloseRadio(); break;
            case Command.X when radio.Station is not null: PressRadio(2); break;
        }
    }

    private void TurnWheel(RadioState radio, int place)
    {
        place = (place + WheelPlaces) % WheelPlaces;
        if (place == radio.Choice) return;
        radio.Choice = place;
        Sound?.Invoke("hover");
    }

    /// <summary>Points at a place with the mouse.</summary>
    public void PointAtStation(int place)
    {
        if (Radio is not { WheelOpen: true } radio || place == radio.Choice) return;
        TurnWheel(radio, place);
        Changed?.Invoke();
    }

    public void ActivateStation(int place)
    {
        if (Radio is not { WheelOpen: true } radio) return;
        radio.Choice = place;
        ChooseStation(radio);
        Changed?.Invoke();
    }

    /// <summary>
    /// Stick and left shoulder button of a controller, many times a second. Holding the button opens the wheel, the stick points,
    /// letting go tunes.
    /// </summary>
    public void SteerRadio(double x, double y, bool held)
    {
        if (Radio is not { } radio) return;
        if (held && radio is { WheelOpen: true, Held: false } && RadioClock() - radio.WheelOpenedAt < 0.2 && radio.Station is not null) radio.Held = true;
        if (radio.WheelOpen && Math.Sqrt(x * x + y * y) > 0.6)
        {
            var turn = Math.Atan2(x, -y) / (2 * Math.PI); // 0 is up, then clockwise
            PointAtStation((int)Math.Round((turn + 1) * WheelPlaces) % WheelPlaces);
        }
        if (held || !radio.Held) return;
        radio.Held = false;
        if (!radio.WheelOpen) return;
        ChooseStation(radio);
        Changed?.Invoke();
    }

    private void ChooseStation(RadioState radio)
    {
        Sound?.Invoke("select");
        if (radio.Choice == 0)
        {
            (radio.Station, radio.Problem, radio.Held) = (null, "", false);
            return; // the wheel stays, there is nothing else to show
        }
        var station = Stations[radio.Choice - 1];
        CloseWheel(radio);
        if (station == radio.Station && radio.Problem.Length == 0) return;
        radio.Broken.Clear();
        Tune(radio, station, OnAir(station));
    }

    private void CloseWheel(RadioState radio)
    {
        (radio.WheelOpen, radio.Held) = (false, false);
        Duck(radio, false);
    }

    private void Duck(RadioState radio, bool on)
    {
        // Not while an ad may be playing.
        if (radio.Station is not null && (!on || RadioStatus.Length == 0)) PlayerCommand?.Invoke(on ? "duck:on" : "duck:off");
    }

    // Playing

    /// <summary>Where the station is now. It starts at a random moment and then goes on by the clock.</summary>
    private double OnAir(RadioStation station)
    {
        if (!_broadcast.TryGetValue(station.Id, out var offset))
            _broadcast[station.Id] = offset = Random.Shared.NextDouble() * station.Length - RadioClock();
        var position = (RadioClock() + offset) % station.Length;
        return position < 0 ? position + station.Length : position;
    }

    private void Tune(RadioState radio, RadioStation station, double position)
    {
        if (radio.Station is null && Music.State is SpotifyState.Playing) PressMusic(2); // two songs at once is one too many
        (radio.Station, radio.Problem, radio.Paused) = (station, "", false);
        Expect(radio, position);
        radio.MovedAt = double.NegativeInfinity;
        Log.Write($"Radio: {station.Name} at {position:0} s");
        if (Settings.RadioStation != station.Id) Save(Settings with { RadioStation = station.Id });
        PlayerCommand?.Invoke(Invariant($"tune:{station.Video}:{position:0.0}"));
    }

    /// <summary>Goes to a place in the station that is already playing, with a short fade.</summary>
    private void Jump(RadioState radio, double position)
    {
        radio.Paused = false;
        Expect(radio, position);
        PlayerCommand?.Invoke(Invariant($"jump:{position:0.0}"));
    }

    private void Expect(RadioState radio, double position)
    {
        (radio.Position, radio.Target) = (position, position);
        radio.AskedAt = radio.SentAt = RadioClock();
        radio.Seen = double.PositiveInfinity;
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    private void PlaySong(RadioState radio, RadioStation station, int song)
    {
        if (station == radio.Station) Jump(radio, station.Songs[song].Start);
        else Tune(radio, station, station.Songs[song].Start);
    }

    /// <summary>Talk stations have no songs to pick, so they always play straight through.</summary>
    public bool HasDj => Radio?.Station is { IsTalk: false } && Settings.RadioMode != RadioMode.Radio;

    private void NextSong(RadioState radio)
    {
        if (radio.Station is not { } station) return;
        if (HasDj)
        {
            var from = Settings.RadioMode == RadioMode.StationDj ? [station]
                : Stations.Where(s => !s.IsTalk && !radio.Broken.Contains(s.Id)).ToList();
            if (_dj.Next(from, radio.Song >= 0 ? (station.Id, radio.Song) : null) is { } next)
                PlaySong(radio, Stations.First(s => s.Id == next.Station), next.Song);
        }
        else PlaySong(radio, station, (radio.Song + 1) % station.Songs.Count);
    }

    private void PreviousSong(RadioState radio)
    {
        if (radio.Station is not { } station) return;
        var song = Math.Max(0, radio.Song);
        if (radio.Position - station.Songs[song].Start > 5) PlaySong(radio, station, song); // first back to its start, like any player
        else if (HasDj && _dj.Previous() is { } before) PlaySong(radio, Stations.First(s => s.Id == before.Station), before.Song);
        else PlaySong(radio, station, (song + station.Songs.Count - 1) % station.Songs.Count);
    }

    public void ActivateRadioButton(int button)
    {
        if (Radio is not { } radio) return;
        radio.Button = button;
        PressRadio(button);
        Changed?.Invoke();
    }

    private void PressRadio(int button)
    {
        if (Radio is not { Station: { } station } radio) return;
        Sound?.Invoke("select");
        switch (button)
        {
            case 0: Save(Settings with { RadioMode = (RadioMode)(((int)Settings.RadioMode + 1) % 3) }); break;
            case 1: PreviousSong(radio); break;
            case 2 when radio.Problem.Length > 0: Tune(radio, station, OnAir(station)); break;
            case 2:
                radio.Paused = !radio.Paused;
                if (!radio.Paused) radio.AskedAt = RadioClock();
                PlayerCommand?.Invoke(radio.Paused ? "pause" : "play");
                break;
            case 3: NextSong(radio); break;
            case 4: (radio.SongsOpen, radio.SongIndex) = (true, Math.Max(0, radio.Song)); break;
        }
    }

    private void ChangeRadioVolume(int step)
    {
        var volume = Math.Clamp(Settings.RadioVolume + step, 0, 100);
        if (volume == Settings.RadioVolume) return;
        Save(Settings with { RadioVolume = volume });
        PlayerCommand?.Invoke($"volume:{volume}");
    }

    /// <summary>A click on the timeline of the current song.</summary>
    public void SeekRadio(double part)
    {
        if (Radio is not { Station: { } station, Song: >= 0 and var song } radio) return;
        Jump(radio, station.Songs[song].Start + Math.Clamp(part, 0, 0.98) * (station.EndOf(song) - station.Songs[song].Start));
        Changed?.Invoke();
    }

    private void DoSongs(RadioState radio, Command command)
    {
        var station = radio.Station!;
        switch (command)
        {
            case Command.Up when radio.SongIndex > 0: radio.SongIndex--; Sound?.Invoke("hover"); break;
            case Command.Down when radio.SongIndex < station.Songs.Count - 1: radio.SongIndex++; Sound?.Invoke("hover"); break;
            case Command.Left or Command.PreviousTab: radio.SongIndex = Math.Max(0, radio.SongIndex - 8); Sound?.Invoke("hover"); break;
            case Command.Right or Command.NextTab: radio.SongIndex = Math.Min(station.Songs.Count - 1, radio.SongIndex + 8); Sound?.Invoke("hover"); break;
            case Command.Select: Sound?.Invoke("select"); PlaySong(radio, station, radio.SongIndex); break;
            case Command.X: PressRadio(2); break;
            case Command.Y: OpenWheel(radio); break;
            case Command.Back: radio.SongsOpen = false; Sound?.Invoke("back"); break;
        }
    }

    public void ActivateRadioSong(int song)
    {
        if (Radio is not { SongsOpen: true } radio) return;
        radio.SongIndex = song;
        Do(Command.Select);
    }

    /// <summary>State sent by the player page four times a second.</summary>
    public void OnRadioReport(PlayerReport report)
    {
        if (Radio is not { Station: { } station } radio) return;
        var now = RadioClock();
        if (report.Video != station.Video)
        {
            // The page was still loading when it was told to change the station.
            if (now - radio.SentAt < 3) return;
            radio.SentAt = now;
            PlayerCommand?.Invoke(Invariant($"tune:{station.Video}:{radio.Target ?? radio.Position:0.0}"));
            return;
        }
        if (report.Status.StartsWith("error", StringComparison.Ordinal))
        {
            if (radio.Problem.Length == 0) OnStationBroken(radio, station, report.Status);
            return;
        }
        if (report.Status == "blocked" && !radio.Paused)
        {
            (radio.Paused, radio.Problem) = (true, "");
            Changed?.Invoke();
            return;
        }
        if (report.Status == "ended" && radio.Target is null)
        {
            if (HasDj) NextSong(radio);
            else Jump(radio, 0);
            Changed?.Invoke();
            return;
        }
        // Until the video is where it was sent, its time belongs to the song before. A place that was not found is given up after a while.
        if (radio.Target is { } target)
        {
            var there = report.Current > target - 2 && report.Current < target + 12;
            var moves = report.Current > radio.Seen + 0.02;
            radio.Seen = report.Current;
            if (!report.Playing || !there && !(moves && now - radio.AskedAt > 10)) return;
            (radio.Target, radio.Position) = (null, report.Current);
            return;
        }
        if (report.Playing && report.Current > radio.Position + 0.02)
        {
            radio.MovedAt = now;
            radio.Broken.Clear();
            _broadcast[station.Id] = report.Current - now;
        }
        radio.Position = report.Current;
        if (HasDj && report.Playing && radio.Song is >= 0 and var song && station.EndOf(song) - report.Current < 1.5) NextSong(radio);
        Changed?.Invoke();
    }

    /// <summary>Says that a station cannot be played and goes on with the next one.</summary>
    private void OnStationBroken(RadioState radio, RadioStation station, string status)
    {
        Log.Write($"Radio: {station.Name}, video {station.Video}: {status}");
        if (status == "error offline")
        {
            radio.Problem = "YouTube could not be reached. Check your connection, then press X.";
            Changed?.Invoke();
            return;
        }
        radio.Broken.Add(station.Id);
        var next = Stations.Concat(Stations).SkipWhile(s => s != station).Skip(1).First(s => !radio.Broken.Contains(s.Id) || radio.Broken.Count >= Stations.Count);
        var goesOn = radio.Broken.Count < MaxBroken;
        radio.Problem = goesOn ? $"{station.Name} is not available right now. Next: {next.Name}." : "Several stations did not answer. Press Y to choose another one, or X to try again.";
        Changed?.Invoke();
        if (goesOn) _ = GoOnAsync();

        async Task GoOnAsync()
        {
            await Task.Delay(BrokenPause);
            if (Radio != radio || radio.Station != station || radio.Problem.Length == 0) return;
            Tune(radio, next, OnAir(next));
            Changed?.Invoke();
        }
    }

    public TimeSpan BrokenPause { get; set; } = TimeSpan.FromSeconds(3.5);

    /// <summary>The web view could not be created.</summary>
    private void OnRadioFailed(string reason)
    {
        if (Radio is not { } radio) return;
        (radio.Station, radio.WheelOpen) = (null, true);
        Dialog = new Dialog("GTA V Radio", $"The player could not be opened. {reason}");
    }
}
