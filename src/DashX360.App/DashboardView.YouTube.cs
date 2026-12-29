using Avalonia;
using Avalonia.Media;

namespace DashX360.App;

/// <summary>Draws Classic YouTube in the original's 1280x720 space. The video itself is a web view above this control.</summary>
public sealed partial class DashboardView
{
    private const double CarouselSeconds = 0.18;
    private static readonly Rect SmallPlayer = new(320, 88, 640, 360);
    private static readonly (string Icon, string Label)[] PlayerMenu = [("channel", "More from\nchannel"), ("later", "Watch\nLater"), ("info", "Info")];

    private double _splashStart = double.NaN, _carouselFrom, _carouselTo, _carouselStart;
    private object? _carouselOwner;

    /// <summary>Where the web view belongs in this control, or null when no video plays.</summary>
    public Rect? PlayerArea => _dashboard.Radio is { Station: not null } ? RadioVideo.TransformToAABB(Matrix.CreateScale(1.5, 1.5) * _matrix) : _dashboard is { Dialog: null, YouTube: { Playing: not null } state }
        ? (state.MenuOpen ? SmallPlayer : new Rect(0, 0, 1280, 720)).TransformToAABB(Matrix.CreateScale(1.5, 1.5) * _matrix) : null;

    private void DrawYouTube(DrawingContext context, YouTubeState state)
    {
        _local = Matrix.CreateScale(1.5, 1.5);
        using var transform = context.PushTransform(_local);
        var full = new Rect(0, 0, 1280, 720);
        context.FillRectangle(Brushes.Black, full);
        if (state.Screen != YouTubeScreen.Splash) _splashStart = double.NaN;
        switch (state.Screen)
        {
            case YouTubeScreen.Splash:
                if (double.IsNaN(_splashStart)) _splashStart = _now;
                var time = _now - _splashStart;
                using (context.PushOpacity(Math.Clamp(time / 0.5, 0, 1) * Math.Clamp((2.8 - time) / 0.3, 0, 1)))
                    Picture(context, _images.Bundled("YouTube/splash.jpg"), full);
                break;
            case YouTubeScreen.Player: DrawPlayer(context, state); break;
            default:
                Picture(context, _images.Bundled("YouTube/background.png"), full);
                using (context.PushOpacity(0.78)) Picture(context, _images.Bundled("YouTube/logo.png"), new Rect(1093, 42, 115, 48));
                if (state.Screen == YouTubeScreen.Home) DrawYouTubeHome(context, state);
                else if (state.Screen == YouTubeScreen.Shelves) DrawShelves(context, state);
                else DrawVideos(context, state);
                break;
        }
        _local = Matrix.Identity;
    }

    private void DrawYouTubeHome(DrawingContext context, YouTubeState state)
    {
        var x = 154.0;
        for (var i = 0; i < YouTubeState.Tabs.Length; i++)
        {
            var tab = i;
            var width = Write(context, YouTubeState.Tabs[i], x, 145, 23, i == state.Tab ? White : 0xFFA6A7B9, light: true);
            if (i == state.Tab && state.TabsFocused) context.FillRectangle(Brushes.White, new Rect(x, 181, width, 2));
            Target(new Rect(x - 12, 140, width + 24, 44), () => _dashboard.ActivateYouTubeTab(tab));
            x += width + 28;
        }

        var (left, pitch) = state.Columns == 4 ? (264.0, 188.0) : (150.0, 326.0);
        for (var i = 0; i < state.Grid.Count; i++)
        {
            var index = i;
            var shelf = state.Grid[i];
            var selected = i == state.GridIndex && !state.TabsFocused;
            var area = new Rect(left + 4 + i % state.Columns * pitch, 208 + i / state.Columns * 188, pitch - 8, 180);
            DrawThumbnail(context, shelf.Thumbnail, area, cover: true);
            var height = shelf.Subtitle.Length > 0 ? 64 : 50;
            var ink = selected ? 0xFF111111 : 0xFFEEEEEE;
            context.FillRectangle(Fill(selected ? 0xDDFFFFFF : 0xD0000000), new Rect(area.X, area.Bottom - height, area.Width, height));
            Write(context, shelf.Title, area.X + 12, area.Bottom - height + (shelf.Subtitle.Length > 0 ? 5 : 10), 20, ink, area.Width - 24, light: !selected);
            Write(context, shelf.Subtitle, area.X + 12, area.Bottom - 30, 15, ink & 0xCCFFFFFF, area.Width - 24);
            if (selected) context.DrawRectangle(null, new Pen(Brushes.White, 2), area.Deflate(1));
            Target(area, () => _dashboard.ActivateShelf(index));
        }
        if (state.Message.Length > 0) Write(context, state.Message, 154, state.Grid.Count > 0 ? 596 : 220, state.Grid.Count > 0 ? 18 : 24, White, 978, lines: 3, lineHeight: 32, light: true);
        YouTubeHints(context, 66, ('A', "Select", Command.Select), ('B', "Exit", Command.Back), ('Y', "Search", Command.Y));
    }

    private void DrawShelves(DrawingContext context, YouTubeState state)
    {
        YouTubeTitle(context, state.ShelvesTitle, $"{state.ShelfIndex + 1} of {state.Shelves.Count}");
        var offset = Carousel(state.Shelves, state.ShelfIndex * 214);
        for (var i = 0; i < state.Shelves.Count; i++)
        {
            var index = i;
            var shelf = state.Shelves[i];
            var card = new Rect(70 + i * 214 - offset, 235, 202, 332);
            if (card.Right < 0 || card.X > 1280) continue;
            var ink = Card(context, card, i == state.ShelfIndex);
            DrawThumbnail(context, shelf.Thumbnail, new Rect(card.X + 2, card.Y + 2, 198, 198), cover: true);
            Write(context, shelf.Title, card.X + 12, card.Y + 210, 20, ink, 178);
            Write(context, shelf.Subtitle, card.X + 12, card.Y + 262, 16, ink & 0xB3FFFFFF, 178);
            Target(card, () => _dashboard.ActivateShelf(index));
        }
        YouTubeHints(context, 66, ('A', "Select", Command.Select), ('B', "Back", Command.Back), ('X', "YouTube Home", Command.X), ('Y', "Search", Command.Y));
    }

    private void DrawVideos(DrawingContext context, YouTubeState state)
    {
        YouTubeTitle(context, state.Active?.Title.ToLowerInvariant() ?? "", state.Videos.Count == 0 ? "" : $"{state.VideoIndex + 1} of {state.Videos.Count}{(state.NextPage is null ? "" : "+")}");
        Write(context, state.Message, 77, 194, 18, White, 1100, lines: 2, light: true);
        var offset = Carousel(state.Active ?? (object)state, state.VideoIndex * 367);
        for (var i = 0; i < state.Videos.Count; i++)
        {
            var index = i;
            var video = state.Videos[i];
            var card = new Rect(77 + i * 367 - offset, 235, 355, 332);
            if (card.Right < 0 || card.X > 1280) continue;
            var ink = Card(context, card, i == state.VideoIndex);
            var picture = new Rect(card.X + 2, card.Y + 2, 351, 197);
            DrawThumbnail(context, video.Thumbnail, picture, cover: false);
            var length = Time(video.Seconds);
            context.FillRectangle(Fill(0xC0000000), new Rect(picture.Right - 12 - length.Length * 8, picture.Bottom - 24, 12 + length.Length * 8, 24));
            Write(context, length, picture.Right - 5, picture.Bottom - 22, 14, White, align: Align.Right);
            Write(context, video.Title, card.X + 12, card.Y + 206, 19, ink, 331, lines: 2, lineHeight: 25);
            Write(context, video.Channel + (video.Views is { } views ? $" | {Dashboard.Number(views)} views" : ""), card.X + 12, card.Y + 262, 16, ink & 0xB3FFFFFF, 331);
            if (video.IsHd)
            {
                context.FillRectangle(Fill(0xFF666666), new Rect(card.X + 12, card.Y + 291, 24, 18));
                Write(context, "HD", card.X + 24, card.Y + 292, 12, White, align: Align.Center);
            }
            Target(card, () => _dashboard.ActivateVideo(index));
        }
        YouTubeHints(context, 77, ('A', state.Videos.Count > 0 ? "Play" : "Try again", Command.Select), ('B', "Back", Command.Back),
            ('X', "YouTube Home", Command.X), ('Y', "Search", Command.Y));
    }

    private void DrawPlayer(DrawingContext context, YouTubeState state)
    {
        if (!state.MenuOpen || state.Playing is not { } video) return;
        var player = state.Player;
        var duration = player.Duration > 0 ? player.Duration : video.Seconds;
        Write(context, player.Status switch
        {
            "blocked" => "Press X to play",
            "" => player.Playing ? "" : "Paused",
            var status => status,
        }, 215, 20, 16, 0xFFCCCCCC);
        Write(context, Time(duration), 1065, 20, 16, White, align: Align.Right);
        context.FillRectangle(Fill(0xFF666666), new Rect(215, 46, 850, 2));
        context.FillRectangle(Fill(0xFFEBEBEB), new Rect(215, 46, 850 * Math.Clamp(player.Current / Math.Max(1, duration), 0, 1), 2));
        Write(context, Time(player.Current), 215, 54, 16, White);

        Write(context, video.Title, 640, 456, 20, White, 960, Align.Center);
        if (state.InfoOpen)
            Write(context, $"{video.Channel} | {video.Published:d MMM yyyy}{(video.Views is { } views ? $" | {Dashboard.Number(views)} views" : "")}", 640, 484, 16, 0xFFDDDDDD, 960, Align.Center);
        for (var i = 0; i < PlayerMenu.Length; i++)
        {
            var index = i;
            var selected = i == state.MenuIndex;
            var area = new Rect(640 - PlayerMenu.Length * 61 + i * 122 + 1, 514, 120, 118);
            context.DrawRectangle(Fill(selected ? 0xFF181818 : 0xFF080808), new Pen(Fill(selected ? White : 0xFF191919), 2), area.Deflate(1));
            Picture(context, _images.Bundled($"YouTube/{PlayerMenu[i].Icon}.png"), new Rect(area.X + 34, area.Y + 14, 52, 41));
            var label = i == 1 && _dashboard.IsWatchLater(video) ? "Saved" : PlayerMenu[i].Label;
            Write(context, label, area.X + 10, area.Bottom - 10 - 21 * (label.Contains('\n') ? 2 : 1), 15, White, 104, lines: 2, lineHeight: 21);
            Target(area, () => _dashboard.ActivatePlayerMenu(index));
        }
        YouTubeHints(context, 66, ('A', "Select", Command.Select), ('B', "Full Screen", Command.Back), ('X', player.Playing ? "Pause" : "Play", Command.X), ('Y', "Stop", Command.Y));
        Write(context, "Up and down: volume", 1214, 658, 15, 0xFFAAAAAA, align: Align.Right);
    }

    // Parts

    private static void YouTubeTitle(DrawingContext context, string title, string position)
    {
        Write(context, title, 77, 106, 34, White, 960, light: true);
        Write(context, position, 77, 158, 18, 0xFFDDDDDD, light: true);
    }

    private static uint Card(DrawingContext context, Rect card, bool selected)
    {
        context.FillRectangle(Fill(selected ? 0xFFF2F2F2 : 0xFF080808), card);
        if (selected) context.DrawRectangle(null, new Pen(Brushes.White, 2), card.Deflate(1));
        return selected ? 0xFF151515 : 0xFFEEEEEE;
    }

    private void DrawThumbnail(DrawingContext context, string? address, Rect area, bool cover)
    {
        context.FillRectangle(Brushes.Black, area);
        if (_images.Get(address) is { } picture) Picture(context, picture, area, cover);
    }

    private static string Time(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Clamp(double.IsFinite(seconds) ? seconds : 0, 0, 1e6));
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";
    }

    /// <summary>Slides to the selected card. A new list starts in place.</summary>
    private double Carousel(object owner, double target)
    {
        var current = _carouselFrom + (_carouselTo - _carouselFrom) * Ease((_now - _carouselStart) / CarouselSeconds);
        if (owner != _carouselOwner) (_carouselOwner, _carouselFrom, _carouselTo) = (owner, target, target);
        else if (target != _carouselTo) (_carouselFrom, _carouselTo, _carouselStart) = (current, target, _now);
        return _carouselFrom + (_carouselTo - _carouselFrom) * Ease((_now - _carouselStart) / CarouselSeconds);
    }

    private void YouTubeHints(DrawingContext context, double x, params (char Letter, string Label, Command Command)[] hints)
    {
        foreach (var (letter, label, command) in hints)
        {
            var color = letter switch { 'A' => 0xFF6CB344, 'B' => 0xFFD73A3A, 'X' => 0xFF277DB8, _ => 0xFFE0C33C };
            context.DrawEllipse(Fill(color), null, new Point(x + 12, 670), 12, 12);
            Write(context, letter.ToString(), x + 12, 659, 16, White, align: Align.Center);
            var width = Write(context, label, x + 31, 656.5, 19, White, light: true);
            Target(new Rect(x, 650, width + 34, 40), () => _dashboard.Do(command));
            x += width + 51;
        }
    }
}
