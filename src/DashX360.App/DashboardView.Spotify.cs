using Avalonia;
using Avalonia.Media;
using DashX360.Core.Music;

namespace DashX360.App;

/// <summary>Draws the Spotify page and the line with the current song, in the 1280x720 space.</summary>
public sealed partial class DashboardView
{
    private static readonly Rect Cover = new(110, 132, 420, 420);
    private static readonly Rect SongLine = new(586, 396, 584, 6);

    private void DrawSpotify(DrawingContext context, SpotifyPage page)
    {
        _local = Matrix.CreateScale(1.5, 1.5);
        using var transform = context.PushTransform(_local);
        DrawBackdrop(context, "home");
        var music = _dashboard.Music;
        var track = music.State is SpotifyState.Playing or SpotifyState.Paused ? music.Track : null;
        var cover = _images.Get(track?.Artwork, 640);
        Write(context, "Spotify", 110, 26, 34, 0xF4FFFFFF, light: true, shadow: true);

        context.DrawRectangle(TileGreen, null, new RoundedRect(Cover), new BoxShadows(new BoxShadow { OffsetX = 6, OffsetY = 8, Blur = 24, Color = Color.FromUInt32(0x80000000) }));
        if (cover is not null) Picture(context, cover, Cover, cover: true);
        else Picture(context, _images.Bundled("Metro/music.png"), Cover.Deflate(120));

        if (track is null)
        {
            Write(context, Message(), 586, 236, 25, PageInk, 584, lines: 7, lineHeight: 36);
        }
        else
        {
            Write(context, track.Title, 584, 150, 40, PageInk, 590, lines: 2, lineHeight: 52, light: true);
            var below = 150 + 52 * (Lines(track.Title, 40, 590) > 1 ? 2 : 1) + 8;
            Write(context, track.Artist, 586, below, 25, PageInk, 584);
            Write(context, track.Album, 586, below + 38, 19, PageInk & 0xB8FFFFFF, 584);

            var position = _dashboard.MusicPosition;
            context.DrawRectangle(Fill(PageInk & 0x40FFFFFF), null, SongLine, 3, 3);
            var done = SongLine.WithWidth(SongLine.Width * Math.Clamp(position / Math.Max(1, track.Seconds), 0, 1));
            context.DrawRectangle(TileGreen, null, done, 3, 3);
            context.DrawEllipse(Brushes.White, new Pen(Fill(0xFF0C970C), 2), new Point(done.Right, SongLine.Center.Y), 8, 8);
            Write(context, Time(position), SongLine.X, 410, 17, PageInk);
            Write(context, Time(track.Seconds), SongLine.Right, 410, 17, PageInk, align: Align.Right);
            Write(context, $"Volume {music.Volume}%", SongLine.Center.X, 410, 17, PageInk & 0xB8FFFFFF, align: Align.Center);
            for (var part = 0; part < 100; part++) // a click anywhere on the line goes to that place
            {
                var target = (part + 0.5) / 100;
                Target(new Rect(SongLine.X + SongLine.Width * part / 100, SongLine.Y - 14, SongLine.Width / 100, 34), () => _dashboard.SeekMusic(target));
            }
        }

        if (music.State is SpotifyState.Playing or SpotifyState.Paused or SpotifyState.Stopped)
            for (var i = 0; i < SpotifyPage.Buttons; i++) DrawMusicButton(context, i, page.Index == i, music);
        if (page.Error.Length > 0) Write(context, page.Error, 586, 562, 16, PageInk, 584, lines: 2, lineHeight: 21);

        var x = 110.0;
        Hint('A', music.State is SpotifyState.Closed && !page.Starting ? "Start Spotify" : "Select", Command.Select);
        Hint('B', "Back", Command.Back);
        Hint('X', music.State is SpotifyState.Playing ? "Pause" : "Play", Command.X);
        Hint('Y', music.State is SpotifyState.Denied ? "Open Privacy settings" : "Open Spotify", Command.Y);
        Write(context, "Up and down: volume", 1170, 645, 17, 0xC8FFFFFF, align: Align.Right, shadow: true);
        _local = Matrix.Identity;

        string Message() => music.State switch
        {
            SpotifyState.Denied => "macOS does not allow DashX360 to control Spotify. Open System Settings, Privacy & Security, Automation, and turn on Spotify under DashX360.",
            SpotifyState.Stopped => "Nothing is playing. Press Y to open Spotify and choose something, or A on the play button to continue.",
            SpotifyState.Closed when !page.Starting => "Spotify is closed. Press A to start it.",
            SpotifyState.Closed => "Starting Spotify...",
            _ => "Connecting to Spotify...\n\nIf macOS asks whether DashX360 may control Spotify, press Allow.",
        };

        void Hint(char letter, string label, Command command)
        {
            Glyph(context, letter, x + 14, 658);
            var width = Write(context, label, x + 36, 643, 20, White, shadow: true);
            Target(new Rect(x, 640, width + 38, 34), () => _dashboard.Do(command));
            x += width + 66;
        }
    }

    private static int Lines(string text, double size, double width) =>
        new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, LightFont, size, null) { MaxTextWidth = width }.Height > size * 2 ? 2 : 1;

    private const string ShuffleShape = "M-12,-7 H-6 L5,7 H12 M-12,7 H-6 L5,-7 H12 M8,-11 L12,-7 L8,-3 M8,3 L12,7 L8,11",
        PreviousShape = "M10,-11 V11 L-6,0 Z M-10,-11 H-7 V11 H-10 Z", NextShape = "M-10,-11 V11 L6,0 Z M7,-11 H10 V11 H7 Z",
        PauseShape = "M-11,-14 H-3 V14 H-11 Z M3,-14 H11 V14 H3 Z", PlayShape = "M-9,-15 L16,0 L-9,15 Z",
        RepeatShape = "M-12,1 V-7 H11 M7,-11 L11,-7 L7,-3 M12,-1 V7 H-11 M-7,3 L-11,7 L-7,11",
        RecentShape = "M12,0 A12,12 0 1 1 -12,0 A12,12 0 1 1 12,0 M0,-7 V0 L5,4",
        SongsShape = "M-11,-8 H-10 M-11,0 H-10 M-11,8 H-10 M-5,-8 H11 M-5,0 H11 M-5,8 H11";

    private void DrawMusicButton(DrawingContext context, int index, bool selected, SpotifyStatus music)
    {
        var on = index switch { 0 => music.Shuffle, 4 => music.Repeat, _ => false };
        MusicButton(context, new Point(index == 5 ? 1142 : 706 + index * 86, 494), index == 2 ? 36 : 28, selected, index switch
        {
            0 => ShuffleShape,
            1 => PreviousShape,
            2 => music.State == SpotifyState.Playing ? PauseShape : PlayShape,
            3 => NextShape,
            4 => RepeatShape,
            _ => RecentShape,
        }, stroke: index is 0 or 4 or 5, faded: index is 0 or 4 && !on, dot: on, () => _dashboard.ActivateMusicButton(index));
    }

    /// <summary>A round player button.</summary>
    private void MusicButton(DrawingContext context, Point center, double radius, bool selected, string shape, bool stroke, bool faded, bool dot, Action run)
    {
        context.DrawEllipse(selected ? TileGreen : Fill(0x70000000), new Pen(Fill(selected ? White : 0x90FFFFFF), selected ? 3 : 1.5), center, radius, radius);
        var ink = Fill(faded ? 0x8CFFFFFF : White);
        using (context.PushTransform(Matrix.CreateTranslation(center.X, center.Y)))
            context.DrawGeometry(stroke ? null : ink, stroke ? new Pen(ink, 2.6, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round) : null, Geometry.Parse(shape));
        if (dot) context.DrawEllipse(Brushes.White, null, new Point(center.X, center.Y + radius + 8), 3, 3);
        Target(new Rect(center.X - radius, center.Y - radius, radius * 2, radius * 2), run);
    }

    /// <summary>The current song at the bottom of both dashboards. A click opens the Spotify page.</summary>
    private void DrawNowPlaying(DrawingContext context, double left, double right, double y, double size)
    {
        if (_dashboard.NowPlaying is not { } track) return;
        var text = track.Artist.Length > 0 ? $"{track.Title}  -  {track.Artist}" : track.Title;
        var icon = size * 1.1;
        var width = Write(context, text, left + icon + 8, y, size, 0xF0FFFFFF, right - left - icon - 8, shadow: true);
        Picture(context, _images.Bundled("Metro/music.png"), new Rect(left, y + size * 0.68 - icon / 2, icon, icon));
        Target(new Rect(left, y - 4, width + icon + 12, size * 1.36 + 8), _dashboard.ActivateNowPlaying);
    }
}
