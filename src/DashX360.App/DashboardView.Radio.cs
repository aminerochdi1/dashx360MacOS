using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using DashX360.Core.Radio;

namespace DashX360.App;

/// <summary>Draws GTA V Radio in the 1280x720 space. The video is a web view above this control, so nothing is drawn where it is.</summary>
public sealed partial class DashboardView
{
    private const double WheelSeconds = 0.35, WheelRadius = 246, SlowMotion = 0.3;
    private const int VisibleSongs = 8;
    private static readonly Point WheelCenter = new(660, 344);
    /// <summary>YouTube asks for a player of at least 200x200.</summary>
    private static readonly Rect WheelVideo = new(20, 436, 356, 200), PlayerVideo = new(64, 150, 512, 288);
    private static readonly IBrush RadioRing = Fill(0xFF7CC35A);

    private LoopVideo? _road, _softRoad;
    private bool _radioOpen;
    /// <summary>0 with the wheel closed, 1 with it open: how blurred, dark and slow the background is.</summary>
    private double _wheel = 1;
    private double _roadTime, _roadDrawnAt;

    private Rect RadioVideo => _dashboard.Radio is { WheelOpen: true } ? WheelVideo : PlayerVideo;

    /// <summary>Runs the background: slowly while the wheel is open, as in the game.</summary>
    private void AdvanceRadio()
    {
        if (_radioOpen != _dashboard.Radio is not null)
        {
            _radioOpen = !_radioOpen;
            _road?.Dispose();
            _softRoad?.Dispose();
            (_road, _softRoad, _wheel, _roadTime) = (null, null, 1, 0);
            if (_radioOpen && RadioFiles.Background is { } road) _road = new LoopVideo(road);
            if (_radioOpen && RadioFiles.BlurredBackground is { } soft) _softRoad = new LoopVideo(soft);
        }
        var passed = Math.Clamp(_now - _roadDrawnAt, 0, 0.1);
        _roadDrawnAt = _now;
        if (_dashboard.Radio is not { } radio) return;
        _wheel = Math.Clamp(_wheel + (radio.WheelOpen ? 1 : -1) * passed / WheelSeconds, 0, 1);
        _roadTime += passed * (1 + (SlowMotion - 1) * Ease(_wheel));
    }

    private void DrawRadio(DrawingContext context, RadioState radio)
    {
        _local = Matrix.CreateScale(1.5, 1.5);
        using var transform = context.PushTransform(_local);
        var full = new Rect(0, 0, 1280, 720);
        var wheel = Ease(_wheel);
        // Without the user's own film: the dashboard's moving light. It slows down in the same way.
        var sharp = _road?.FrameAt(_roadTime);
        var soft = wheel > 0 ? _softRoad?.FrameAt(_roadTime) : null;
        if (sharp is null) context.DrawImage(_ambient.Draw(0x2E7A4F, _roadTime * 2), full);
        else if (wheel < 1 || soft is null) Picture(context, sharp, full, cover: true);
        if (soft is not null)
            using (context.PushOpacity(wheel))
                Picture(context, soft, full, cover: true);
        context.FillRectangle(Fill((uint)(0x66 + 0x2C * wheel) << 24), full);

        if (radio.WheelOpen) DrawWheel(context, radio);
        else DrawRadioPlayer(context, radio);
        if (radio.Station is not null) context.DrawRectangle(Brushes.Black, new Pen(Fill(0x80FFFFFF), 1), RadioVideo.Inflate(1));
        _local = Matrix.Identity;
    }

    private void DrawWheel(DrawingContext context, RadioState radio)
    {
        var opened = Ease(_wheel);
        // The chosen one comes last, so it is on top of its neighbours.
        foreach (var place in Enumerable.Range(0, Dashboard.WheelPlaces).OrderBy(p => p == radio.Choice))
        {
            var index = place;
            var angle = 2 * Math.PI * place / Dashboard.WheelPlaces;
            var center = WheelCenter + new Point(Math.Sin(angle), -Math.Cos(angle)) * (WheelRadius * (0.86 + 0.14 * opened));
            var chosen = place == radio.Choice;
            var station = place == 0 ? null : Dashboard.Stations[place - 1];
            var size = chosen ? 40.0 : 27;
            if (chosen)
            {
                context.DrawEllipse(Fill(0xD8101312), new Pen(RadioRing, 3), center, size, size);
            }
            else if (station is not null && station == radio.Station) context.DrawEllipse(null, new Pen(Fill(0xB0FFFFFF), 1.5), center, size + 1, size + 1);
            using (context.PushOpacity(chosen ? 1 : 0.78)) DrawStation(context, station, center, chosen ? 60 : 46);
            Target(new Rect(center.X - 30, center.Y - 30, 60, 60), () => _dashboard.ActivateStation(index));
        }

        var choice = radio.Choice == 0 ? null : Dashboard.Stations[radio.Choice - 1];
        Write(context, choice?.Name ?? "Radio Off", WheelCenter.X, 252, 30, White, 370, Align.Center, 2, 38, shadow: true, light: true);
        if (choice is not null)
        {
            Write(context, choice.Genre, WheelCenter.X, 338, 18, 0xFF9BDB7C, 340, Align.Center, shadow: true);
            Write(context, choice.Host, WheelCenter.X, 364, 15, 0xC0FFFFFF, 330, Align.Center, shadow: true);
            if (choice == radio.Station)
            {
                var status = _dashboard.RadioStatus;
                var song = radio.Song >= 0 ? choice.Songs[radio.Song] : null;
                Write(context, status.Length > 0 ? status : song?.Title ?? "On air", WheelCenter.X, 398, 17, White, 330, Align.Center, 2, 23, shadow: true);
                if (status.Length == 0 && song is not null)
                    Write(context, song.Artist, WheelCenter.X, 398 + 23 * Lines(song.Title, 17, 330) + 2, 15, 0xC0FFFFFF, 320, Align.Center, shadow: true);
            }
        }
        DrawRadioTitle(context);
        RadioHints(context, ('A', radio.Choice == 0 ? "Turn off" : "Tune in", Command.Select), ('B', radio.Station is null ? "Back" : "Close wheel", Command.Back));
        Write(context, "Point with the stick, the mouse or the arrows", 1216, 668, 16, 0xC0FFFFFF, align: Align.Right, shadow: true);
    }

    private void DrawRadioTitle(DrawingContext context)
    {
        var left = 64.0;
        if (_images.Get(RadioFiles.Logo, 256) is { } logo)
        {
            Picture(context, logo, new Rect(58, 26, 84, 72));
            left = 156;
        }
        Write(context, "GTA V Radio", left, 38, 34, White, light: true, shadow: true);
    }

    private void DrawRadioPlayer(DrawingContext context, RadioState radio)
    {
        DrawRadioTitle(context);
        if (radio.Station is not { } station) return;
        var status = _dashboard.RadioStatus;
        var song = radio.Song;

        if (radio.SongsOpen) DrawSongs(context, radio, station);
        else
        {
            DrawStation(context, station, new Point(676, 196), 92);
            Write(context, station.Name, 740, 160, 25, White, 476, shadow: true);
            Write(context, $"{station.Genre}  |  {station.Host}", 740, 200, 16, 0xFF9BDB7C, 476, shadow: true);
            if (status.Length > 0) Write(context, status, 630, 268, 24, White, 586, lines: 3, lineHeight: 33, shadow: true);
            else if (song < 0) Write(context, "On air", 630, 268, 30, White, 586, shadow: true, light: true);
            else
            {
                Write(context, station.Songs[song].Title, 628, 256, 34, White, 590, lines: 2, lineHeight: 43, shadow: true, light: true);
                var below = 256 + 43 * Lines(station.Songs[song].Title, 34, 590) + 6;
                Write(context, station.Songs[song].Artist, 630, below, 21, 0xE0FFFFFF, 586, shadow: true);
            }
        }

        // Timeline of the song, not of the hours-long video.
        var line = new Rect(64, 494, 1152, 6);
        double start = song < 0 ? 0 : station.Songs[song].Start, end = song < 0 ? station.Songs[0].Start : station.EndOf(song);
        var done = Math.Clamp((radio.Position - start) / Math.Max(1, end - start), 0, 1);
        context.DrawRectangle(Fill(0x50FFFFFF), null, line, 3, 3);
        context.DrawRectangle(RadioRing, null, line.WithWidth(line.Width * done), 3, 3);
        context.DrawEllipse(Brushes.White, new Pen(RadioRing, 2), new Point(line.X + line.Width * done, line.Center.Y), 8, 8);
        Write(context, Time(radio.Position - start), line.X, 506, 16, White, shadow: true);
        Write(context, Time(end - start), line.Right, 506, 16, White, align: Align.Right, shadow: true);
        for (var part = 0; song >= 0 && part < 100; part++)
        {
            var target = part / 100.0;
            Target(new Rect(line.X + line.Width * part / 100, line.Y - 12, line.Width / 100, 30), () => _dashboard.SeekRadio(target));
        }

        var shapes = new[] { ShuffleShape, PreviousShape, radio.Paused || radio.Problem.Length > 0 ? PlayShape : PauseShape, NextShape, SongsShape };
        for (var i = 0; i < RadioState.Buttons; i++)
        {
            var button = i;
            MusicButton(context, new Point(640 + (i - 2) * 92, 564), i == 2 ? 36 : 28, radio.Button == i && !radio.SongsOpen, shapes[i],
                stroke: i is 0 or 4, faded: i == 0 && !_dashboard.HasDj, dot: i == 0 && _dashboard.HasDj, () => _dashboard.ActivateRadioButton(button));
        }
        var mode = station.IsTalk ? "Talk station: plays straight through" : _dashboard.Settings.RadioMode switch
        {
            RadioMode.Radio => "Radio: plays straight through",
            RadioMode.StationDj => "Auto DJ: this station",
            _ => "Auto DJ: all stations",
        };
        Write(context, mode, 64, 552, 17, 0xE0FFFFFF, 350, shadow: true);
        Write(context, $"Volume {_dashboard.Settings.RadioVolume}%", 1216, 552, 17, 0xE0FFFFFF, align: Align.Right, shadow: true);
        if (radio.SongsOpen) RadioHints(context, ('A', "Play", Command.Select), ('B', "Close list", Command.Back), ('X', radio.Paused ? "Play" : "Pause", Command.X), ('Y', "Stations", Command.Y));
        else RadioHints(context, ('A', "Select", Command.Select), ('B', "Back", Command.Back), ('X', radio.Paused ? "Play" : "Pause", Command.X), ('Y', "Stations", Command.Y));
        Write(context, radio.SongsOpen ? "" : "Hold LB for the wheel", 1216, 668, 16, 0xC0FFFFFF, align: Align.Right, shadow: true);
    }

    private void DrawSongs(DrawingContext context, RadioState radio, RadioStation station)
    {
        var first = Math.Clamp(radio.SongIndex - VisibleSongs / 2, 0, Math.Max(0, station.Songs.Count - VisibleSongs));
        for (var i = first; i < Math.Min(first + VisibleSongs, station.Songs.Count); i++)
        {
            var index = i;
            var area = new Rect(608, 116 + (i - first) * 42, 608, 40);
            var chosen = i == radio.SongIndex;
            context.FillRectangle(chosen ? TileGreen : Fill(0x60000000), area);
            var time = Write(context, i == radio.Song ? "Playing" : Time(station.EndOf(i) - station.Songs[i].Start), area.Right - 12, area.Y + 9, 15, 0xE0FFFFFF, align: Align.Right);
            var song = station.Songs[i];
            Write(context, song.Artist.Length > 0 ? $"{song.Title}  -  {song.Artist}" : song.Title, area.X + 14, area.Y + 7, 18, White, area.Width - 48 - time);
            Target(area, () => _dashboard.ActivateRadioSong(index));
        }
        Write(context, $"{station.Name}  {radio.SongIndex + 1} of {station.Songs.Count}", 1216, 76, 17, 0xE0FFFFFF, align: Align.Right, shadow: true);
    }

    /// <summary>The user's logo of a station, or a round badge with its short name.</summary>
    private void DrawStation(DrawingContext context, RadioStation? station, Point center, double size)
    {
        if (_images.Get(RadioFiles.Station(station?.Id ?? "off"), 256) is { } logo)
        {
            Picture(context, logo, new Rect(center.X - size / 2, center.Y - size / 2, size, size));
            return;
        }
        var radius = size * 0.47;
        context.DrawEllipse(Fill(0x9A101312), new Pen(Brushes.White, size / 24), center, radius, radius);
        if (station is null)
        {
            var edge = radius * 0.7;
            context.DrawLine(new Pen(Brushes.White, size / 24), center + new Point(-edge, -edge), center + new Point(edge, edge));
            return;
        }
        var text = Math.Min(size * 0.36, size * 1.12 / station.Badge.Length);
        Write(context, station.Badge, center.X, center.Y - text * 0.68, text, White, align: Align.Center);
    }

    private void RadioHints(DrawingContext context, params (char Letter, string Label, Command Command)[] hints)
    {
        var x = 64.0;
        foreach (var (letter, label, command) in hints)
        {
            Glyph(context, letter, x + 14, 680);
            var width = Write(context, label, x + 36, 665, 20, White, shadow: true);
            Target(new Rect(x, 662, width + 38, 34), () => _dashboard.Do(command));
            x += width + 66;
        }
    }

    /// <summary>The place on the wheel under the mouse, or null when it is in the middle or outside.</summary>
    private int? WheelPlaceAt(Point point)
    {
        if (!(Matrix.CreateScale(1.5, 1.5) * _matrix).TryInvert(out var inverse)) return null;
        var from = inverse.Transform(point) - WheelCenter;
        var distance = Math.Sqrt(from.X * from.X + from.Y * from.Y);
        if (distance is < WheelRadius * 0.72 or > WheelRadius * 1.2) return null;
        var turn = Math.Atan2(from.X, -from.Y) / (2 * Math.PI);
        return (int)Math.Round((turn + 1) * Dashboard.WheelPlaces) % Dashboard.WheelPlaces;
    }
}
