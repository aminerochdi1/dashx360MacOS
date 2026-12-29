using Avalonia;
using Avalonia.Media;

namespace DashX360.App;

/// <summary>Draws the Metro dashboard in the original's 1280x720 space.</summary>
public sealed partial class DashboardView
{
    private const double TabSeconds = 0.42, FocusSeconds = 0.16, BlurSeconds = 0.12, FocusScale = 0.07;
    private const double ContentTop = 146, ContentHeight = 502, PreviewWidth = 104, PreviewOpacity = 0.36;

    private static readonly LinearGradientBrush TileGreen = Diagonal((0xFF1EA91E, 0), (0xFF0C970C, 0.28), (0xFF028D02, 0.58), (0xFF007D00, 1));
    private static readonly LinearGradientBrush TileShade = Linear(true, (Color.FromUInt32(0x00000000), 0), (Color.FromUInt32(0x24000000), 0.58), (Color.FromUInt32(0xB0000000), 1));

    private int _tabShown = 1, _tabFrom = -1;
    private (int Tab, int Tile) _focus = (-1, -1), _blurred = (-1, -1);
    private double _tabStart, _focusStart;

    private static LinearGradientBrush Diagonal(params (uint Color, double Offset)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(1, 1, RelativeUnit.Relative) };
        foreach (var (color, offset) in stops) brush.GradientStops.Add(new GradientStop(Color.FromUInt32(color), offset));
        return brush;
    }

    private static double EaseInOut(double value) => value < 0.5 ? 8 * Math.Pow(value, 4) : 1 - Math.Pow(2 - 2 * value, 4) / 2;

    private void AdvanceMetro()
    {
        if (_tabFrom >= 0 && _now - _tabStart >= TabSeconds) _tabFrom = -1;
        if (_tabFrom < 0 && _tabShown != _dashboard.TabIndex) (_tabFrom, _tabShown, _tabStart) = (_tabShown, _dashboard.TabIndex, _now);
        var focus = (_dashboard.TabIndex, _dashboard.TileIndex);
        if (focus != _focus) (_blurred, _focus, _focusStart) = (_focus, focus, _now);
    }

    private void DrawMetro(DrawingContext context)
    {
        _local = Matrix.CreateScale(1.5, 1.5);
        using var transform = context.PushTransform(_local);
        DrawBackground(context, "home");

        var opening = Ease((_now - _openedAt) / 0.5);
        using var fade = context.PushOpacity(opening);
        var tabs = _dashboard.Tabs;
        for (var i = 0; i < tabs.Count; i++)
        {
            var index = i;
            Write(context, tabs[i].Title, tabs[i].X + tabs[i].Width / 2, 111, 27, i == _dashboard.TabIndex ? 0xF2FFFFFF : 0x70FFFFFF, align: Align.Center, light: true);
            Target(new Rect(tabs[i].X - 12, 108, tabs[i].Width + 24, 44), () => _dashboard.MoveToTab(index));
        }
        DrawGamertag(context);

        var progress = _tabFrom >= 0 ? EaseInOut((_now - _tabStart) / TabSeconds) : 1;
        var direction = Math.Sign(_tabShown - _tabFrom);
        using (context.PushClip(new Rect(0, ContentTop, 1280, ContentHeight)))
        {
            if (_tabFrom >= 0) DrawTab(context, _tabFrom, -1280 * direction * progress, false);
            DrawTab(context, _tabShown, 1280 * direction * (1 - progress) * (_tabFrom >= 0 ? 1 : 0), true);
        }
        DrawPreview(context, _tabShown - 1, new Rect(0, ContentTop, PreviewWidth, ContentHeight), -PreviewWidth * (1 - progress));
        DrawPreview(context, _tabShown + 1, new Rect(1280 - PreviewWidth, ContentTop, PreviewWidth, ContentHeight), PreviewWidth * (1 - progress));

        Hint('A', 0xFF6CB344, "Select", 121, Command.Select);
        Hint('X', 0xFF3F7FC4, "Xbox Accounts", 206, Command.X);
        DrawNowPlaying(context, 740, 1184, 681.5, 15);
        _local = Matrix.Identity;

        void Hint(char letter, uint color, string label, double x, Command command)
        {
            context.DrawEllipse(Fill(color), null, new Point(x, 692), 9, 9);
            Write(context, letter.ToString(), x, 683.5, 12, White, align: Align.Center);
            var width = Write(context, label, x + 14, 681.5, 15, White, shadow: true);
            Target(new Rect(x - 12, 676, width + 30, 32), () => _dashboard.Do(command));
        }
    }

    private void DrawBackground(DrawingContext context, string section)
    {
        var full = new Rect(0, 0, 1280, 720);
        context.FillRectangle(Linear(true, (Rgb(0x3C4143), 0), (Rgb(0x666B6D), 0.42), (Rgb(0xC7C9C8), 1)), full);
        if (_images.Get(_dashboard.Background(section), 1920) is { } theme)
        {
            Picture(context, theme, full, cover: true);
            context.FillRectangle(Fill(0x33000000), full);
        }
        if (section == "home" && _dashboard.Tabs[_dashboard.TabIndex].Key == "bing")
        {
            Picture(context, _images.Bundled("Metro/bing.jpg"), full, cover: true);
            context.FillRectangle(Fill(0x48000000), full);
        }
        using (context.PushOpacity(0.08))
            context.FillRectangle(Radial(0.28, 0.22, 0.85, 0.7, (0xCCFFFFFF, 0), (0x66FFFFFF, 0.45), (0x00FFFFFF, 1)), full);
    }

    /// <summary>The name and the Gamerscore take turns next to the picture.</summary>
    private void DrawGamertag(DrawingContext context)
    {
        var profile = _dashboard.Profile;
        var turn = _now % 14;
        var score = profile is null ? 0 : Curve(turn, (8, 0), (8.28, 1), (13.72, 1), (14, 0));
        using (context.PushOpacity(1 - score))
            Write(context, profile?.Gamertag ?? "Sign in", 1135, 48, 19, 0xF0FFFFFF, align: Align.Right, shadow: true);
        if (score > 0)
            using (context.PushOpacity(score))
                Write(context, $"{profile!.Gamerscore:N0} G", 1135, 48, 19, 0xF0FFFFFF, align: Align.Right, shadow: true);
        var picture = new Rect(1153, 46, 31, 31);
        context.FillRectangle(TileGreen, picture);
        Picture(context, _images.Get(profile?.PictureUrl) ?? _images.Icon("gamerpic"), picture, cover: true);
        Target(new Rect(980, 40, 210, 42), () => _dashboard.Do(Command.X));
    }

    /// <summary>A strip of the tab before or after at the edge of the screen.</summary>
    private void DrawPreview(DrawingContext context, int tab, Rect area, double shift)
    {
        if (tab < 0 || tab >= _dashboard.Tabs.Count) return;
        var content = _dashboard.Tabs[tab];
        var crop = area.X > 0 ? content.Tiles.Min(t => t.X) : content.Key switch
        {
            "video" or "music" or "apps" => 938,
            "games" => 913,
            _ => 910,
        };
        using (context.PushClip(area))
        using (context.PushOpacity(PreviewOpacity))
            DrawTab(context, tab, area.X - crop + shift, false);
        Target(area, () => _dashboard.MoveToTab(tab));
    }

    private void DrawTab(DrawingContext context, int index, double shift, bool active)
    {
        var tab = _dashboard.Tabs[index];
        var outer = _local;
        _local = Matrix.CreateTranslation(shift, ContentTop) * outer;
        using var move = context.PushTransform(Matrix.CreateTranslation(shift, ContentTop));
        switch (tab.Key)
        {
            case "bing": DrawSearch(context); break;
            case "social":
                using (context.PushOpacity(0.96)) Picture(context, _images.Bundled("Metro/avatars.png"), new Rect(443, 118, 300, 256));
                using (context.PushOpacity(0.82)) Picture(context, _images.Bundled("Metro/fun.png"), new Rect(759, 109, 230, 156));
                break;
        }
        // The selected tile is larger, so it goes on top.
        foreach (var (i, tile) in tab.Tiles.Index().OrderBy(t => active && t.Index == _dashboard.TileIndex))
        {
            var scale = 1 + FocusScale * ((index, i) == _focus && active ? Ease((_now - _focusStart) / FocusSeconds)
                : (index, i) == _blurred ? 1 - Math.Clamp((_now - _focusStart) / BlurSeconds, 0, 1) : 0);
            var area = new Rect(tile.X, tile.Y, tile.Width, tile.Height);
            if (tab.Key != "bing") // the search box is drawn above
                using (context.PushTransform(Matrix.CreateTranslation(-area.Center.X, -area.Center.Y) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(area.Center.X, area.Center.Y)))
                    DrawTile(context, tile, area, (scale - 1) / FocusScale);
            var target = i;
            if (active) Target(area, () => _dashboard.ActivateTile(target));
        }
        _local = outer;
    }

    private void DrawTile(DrawingContext context, Tile tile, Rect area, double focus)
    {
        if (focus > 0)
            context.DrawRectangle(Fill(0xFF000000), null, new RoundedRect(area),
                new BoxShadows(new BoxShadow { OffsetX = 6, OffsetY = 6, Blur = 18, Color = Color.FromArgb((byte)(focus * 107), 0, 0, 0) }));
        using var clip = context.PushClip(area);
        var image = tile.Art is { } art ? _images.Bundled($"Metro/{art}.jpg") : _images.Get(tile.Image, tile.IsIcon ? 480 : 1200);
        var lines = tile.Label.Count(c => c == '\n') + 1;
        if (image is not null && !tile.IsIcon)
        {
            context.FillRectangle(Brushes.White, area);
            Picture(context, image, area, cover: true);
            context.FillRectangle(TileShade, area);
        }
        else
        {
            context.FillRectangle(TileGreen, area);
            var center = area.Center.WithY(area.Center.Y - (lines > 1 ? 19 : 10));
            var size = image is null ? tile.IconSize : Math.Min(area.Height * 0.62, 190);
            var box = new Rect(center.X - size / 2, center.Y - size / 2, size, size);
            if (image is not null) Picture(context, image, box);
            else if (tile.Icon == "clock") Clock(box.Inflate(-2));
            else if (tile.Icon == "gamerscore") 
            {
                context.DrawEllipse(null, new Pen(Brushes.White, size / 11), box.Deflate(size / 22));
                Write(context, "G", box.Center.X, box.Center.Y - size * 0.44, size * 0.64, White, align: Align.Center);
            }
            else Picture(context, _images.Bundled($"Metro/{tile.Icon}.png"), box);
        }
        if (tile.Label.Length == 0) return;
        var strip = tile.Image is not null || tile.Art is not null;
        var height = Math.Max(30, tile.TextSize * 1.36 + 7);
        if (strip) context.FillRectangle(Fill(tile.Strip), new Rect(area.X, area.Bottom - height, area.Width, height));
        var text = tile.TextSize * 1.36;
        Write(context, tile.Label, area.X + (strip ? 8 : 12), strip ? area.Bottom - height / 2 - text / 2 : area.Bottom - 9 - text * lines,
            tile.TextSize, White, area.Width - 16, lines: lines);

        void Clock(Rect face)
        {
            var pen = new Pen(Fill(0xE8FFFFFF), face.Width / 8, lineCap: PenLineCap.Round);
            context.DrawEllipse(null, pen, face);
            var middle = face.Center;
            context.DrawLine(pen, middle.WithY(face.Y + face.Height * 0.2), middle);
            context.DrawLine(pen, middle, middle.WithX(middle.X + face.Width * 0.24));
        }
    }

    private void DrawSearch(DrawingContext context)
    {
        Write(context, "Search your games, apps and the web", 378, 102, 19, 0xE0FFFFFF, light: true, shadow: true);
        Write(context, "bing", 198, 142, 44, 0xF2FFFFFF, light: true, shadow: true);
        context.DrawRectangle(Fill(0xC8000000), new Pen(Fill(0xC9FFFFFF), 2), new Rect(378, 135, 583, 90));
        var pen = new Pen(Fill(0xF2FFFFFF), 5, lineCap: PenLineCap.Round);
        context.DrawEllipse(null, pen, new Point(903, 175), 14, 14);
        context.DrawLine(pen, new Point(913, 186), new Point(926, 199));
    }
}
