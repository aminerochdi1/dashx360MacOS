using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace DashX360.App;

/// <summary>
/// Draws the whole dashboard. Blades use the original's 1920x1080 space; page content uses its 1280x720 space, scaled by 1.5.
/// </summary>
public sealed partial class DashboardView : Control
{
    private const double SlideSeconds = 0.200, SettleSeconds = 0.333, OpenSeconds = 1.167, PageSeconds = 0.25;
    private const int VisibleRows = 6;
    private const uint Ink = 0xFF171717, White = 0xFFFFFFFF;

    /// <summary>Per blade: content offset, content clip, and the horizontal extent of the page body.</summary>
    private static readonly (double Offset, Rect Clip, double BodyLeft, double BodyRight)[] Layouts =
    [
        (-50, new Rect(188, 40, 872, 680), 20, 1518),
        (20, new Rect(180, 48, 840, 672), 72, 1584),
        (70, new Rect(205, 48, 825, 672), 146, 1644),
        (112, new Rect(196, 48, 838, 672), 260, 1715),
        (215, new Rect(200, 48, 735, 672), 272, 1784),
    ];

    private static readonly Typeface Font = new(new FontFamily("avares://DashX360/Assets/Fonts#Open Sans"));
    private static readonly Typeface LightFont = new(new FontFamily("avares://DashX360/Assets/LightFont#Open Sans Light"));

    private readonly Dashboard _dashboard;
    private readonly ImageCache _images;
    private readonly BladeArt _art = new();
    private readonly AmbientTexture _ambient = new(), _outgoingAmbient = new();
    private readonly List<(Rect Area, Action Run)> _targets = [];
    private Matrix _matrix = Matrix.Identity, _local = Matrix.Identity;

    private double _now, _openedAt = double.NaN, _slideStart, _pageStart = double.NegativeInfinity;
    private int _shown, _from = -1;
    private bool _pageOpen;

    private StartupVideo? _film;
    private double _filmStart = double.NaN;

    /// <summary>The film has ended. Input is ignored until then.</summary>
    public event Action? FilmEnded;
    public bool IsFilmPlaying => _film is not null;

    public DashboardView(Dashboard dashboard)
    {
        _dashboard = dashboard;
        _images = new ImageCache(InvalidateVisual);
        _shown = dashboard.BladeIndex;
        ClipToBounds = true;
    }

    public void PlayFilm(StartupVideo film)
    {
        _film?.Dispose();
        (_film, _filmStart) = (film, double.NaN);
    }

    private void EndFilm()
    {
        _film?.Dispose();
        _film = null;
        FilmEnded?.Invoke();
    }

    /// <summary>Advances the animations to a time in seconds and redraws.</summary>
    public void Advance(double seconds)
    {
        _now = seconds;
        if (_film is not null)
        {
            if (double.IsNaN(_filmStart)) _filmStart = seconds;
            if (seconds - _filmStart >= _film.Length) EndFilm();
        }
        if (_film is not null)
        {
            InvalidateVisual();
            return;
        }
        if (double.IsNaN(_openedAt)) _openedAt = seconds;
        AdvanceMetro();
        AdvanceRadio();
        if (_from >= 0 && _now - _slideStart >= SettleSeconds) _from = -1;
        if (_from < 0 && _shown != _dashboard.BladeIndex)
        {
            _from = _shown;
            _shown += Math.Sign(_dashboard.BladeIndex - _shown); // far jumps pass through each blade
            _slideStart = _now;
        }
        if (_pageOpen != _dashboard.Page is not null)
        {
            _pageOpen = !_pageOpen;
            _pageStart = _now;
        }
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (IsFilmPlaying || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var point = e.GetPosition(this);
        // Last drawn is on top.
        for (var i = _targets.Count - 1; i >= 0; i--)
        {
            if (!_targets[i].Area.Contains(point)) continue;
            _targets[i].Run();
            return;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dashboard.Radio is { WheelOpen: true } && WheelPlaceAt(e.GetPosition(this)) is { } place) _dashboard.PointAtStation(place);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (!IsFilmPlaying && Math.Abs(e.Delta.Y) >= 0.1) _dashboard.Do(e.Delta.Y > 0 ? Command.Up : Command.Down);
    }

    // Drawing helpers

    private static Color Rgb(uint value) => Color.FromUInt32(value | 0xFF000000);

    private static IBrush Fill(uint argb) => new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromUInt32(argb));

    private static Color Blend(uint color, Color target, double amount)
    {
        var c = Rgb(color);
        byte Mix(byte from, byte to) => (byte)Math.Round(from + (to - from) * amount);
        return Color.FromRgb(Mix(c.R, target.R), Mix(c.G, target.G), Mix(c.B, target.B));
    }

    private static LinearGradientBrush Linear(bool vertical, params (Color Color, double Offset)[] stops)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = vertical ? new RelativePoint(0, 1, RelativeUnit.Relative) : new RelativePoint(1, 0, RelativeUnit.Relative),
        };
        foreach (var (color, offset) in stops) brush.GradientStops.Add(new GradientStop(color, offset));
        return brush;
    }

    private static RadialGradientBrush Radial(double x, double y, double radiusX, double radiusY, params (uint Color, double Offset)[] stops)
    {
        var brush = new RadialGradientBrush
        {
            Center = new RelativePoint(x, y, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(x, y, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(radiusX, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(radiusY, RelativeUnit.Relative),
        };
        foreach (var (color, offset) in stops) brush.GradientStops.Add(new GradientStop(Color.FromUInt32(color), offset));
        return brush;
    }

    private enum Align { Left, Center, Right }

    private static double Write(DrawingContext context, string text, double x, double y, double size, uint color,
        double width = 0, Align align = Align.Left, int lines = 1, double lineHeight = 0, bool shadow = false, bool light = false)
    {
        FormattedText Build(IBrush brush)
        {
            var result = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, light ? LightFont : Font, size, brush);
            if (width > 0)
            {
                result.MaxTextWidth = width;
                result.MaxLineCount = lines;
                result.Trimming = TextTrimming.CharacterEllipsis;
            }
            if (lineHeight > 0) result.LineHeight = lineHeight;
            if (align == Align.Center && lines > 1) result.TextAlignment = TextAlignment.Center;
            return result;
        }

        if (text.Length == 0) return 0;
        var formatted = Build(Fill(color));
        x += align switch { Align.Right => -formatted.Width, Align.Center when lines > 1 => -width / 2, Align.Center => -formatted.Width / 2, _ => 0 };
        if (shadow) context.DrawText(Build(Fill(0x70242424)), new Point(x + 1, y + 1));
        context.DrawText(formatted, new Point(x, y));
        return formatted.Width;
    }

    private static void Picture(DrawingContext context, Bitmap bitmap, Rect area, bool cover = false)
    {
        var size = bitmap.Size;
        double fitX = area.Width / size.Width, fitY = area.Height / size.Height;
        var scale = cover ? Math.Max(fitX, fitY) : Math.Min(fitX, fitY);
        using (cover ? context.PushClip(area) : default)
            context.DrawImage(bitmap, area.CenterRect(new Rect(size * scale)));
    }

    private void Target(Rect area, Action run) => _targets.Add((area.TransformToAABB(_local * _matrix), run));

    // Frame

    public override void Render(DrawingContext context)
    {
        _targets.Clear();
        if (_film is not null)
        {
            context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
            if (_film.FrameAt(double.IsNaN(_filmStart) ? 0 : _now - _filmStart) is { } frame)
                using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                    Picture(context, frame, new Rect(Bounds.Size), cover: true);
            return;
        }
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        var scale = Math.Min(Bounds.Width / 1920, Bounds.Height / 1080);
        if (scale <= 0) return;
        _matrix = Matrix.CreateScale(scale, scale)
            * Matrix.CreateTranslation((Bounds.Width - 1920 * scale) / 2, (Bounds.Height - 1080 * scale) / 2);
        using var transform = context.PushTransform(_matrix);
        using var clip = context.PushClip(new Rect(0, 0, 1920, 1080));
        using var quality = context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality });

        if (_dashboard.YouTube is { } youTube)
        {
            DrawYouTube(context, youTube);
            if (_dashboard.Dialog is { } message) DrawDialog(context, message);
            return;
        }
        if (_dashboard.Radio is { } radio)
        {
            DrawRadio(context, radio);
            if (_dashboard.Dialog is { } message) DrawDialog(context, message);
            return;
        }
        if (_dashboard.Spotify is { } spotify)
        {
            DrawSpotify(context, spotify);
            if (_dashboard.Dialog is { } message) DrawDialog(context, message);
            return;
        }
        var progress = Math.Clamp((_now - _pageStart) / PageSeconds, 0, 1);
        var expansion = _pageOpen ? Ease(progress) : 1 - Ease(progress);
        if (expansion < 1 && _dashboard.IsMetro) DrawMetro(context);
        else if (expansion < 1) DrawHome(context, expansion);
        if (_dashboard.Page is { } page) DrawPage(context, page, expansion);
        if (_dashboard.Dialog is { } dialog) DrawDialog(context, dialog);
    }

    private static double Ease(double value) => 1 - Math.Pow(1 - Math.Clamp(value, 0, 1), 3);

    private static double Curve(double seconds, params (double Time, double Value)[] points)
    {
        if (seconds <= points[0].Time) return points[0].Value;
        for (var i = 1; i < points.Length; i++)
            if (seconds <= points[i].Time)
                return points[i - 1].Value + (points[i].Value - points[i - 1].Value)
                    * (seconds - points[i - 1].Time) / (points[i].Time - points[i - 1].Time);
        return points[^1].Value;
    }

    // Home

    private void DrawHome(DrawingContext context, double expansion)
    {
        var opening = _now - _openedAt;
        var slide = _from >= 0 ? Ease((_now - _slideStart) / SlideSeconds) : 1;
        DrawBody(context, _shown, _ambient, opening < OpenSeconds || expansion > 0);
        if (slide < 1)
        {
            var moving = _shown > _from ? _shown : _from;
            var shift = (_art.State(_from)[BladeArt.Keys[moving]].Left - _art.State(_shown)[BladeArt.Keys[moving]].Left) * (1 - slide);
            // The clip moves with the blade; the page inside it stays where it is.
            using (context.PushTransform(Matrix.CreateTranslation(shift, 0)))
            using (context.PushGeometryClip(_art.Outgoing(_from, _shown)))
            using (context.PushTransform(Matrix.CreateTranslation(-shift, 0)))
                DrawBody(context, _from, _outgoingAmbient);
        }

        var visible = _from >= 0 ? Math.Clamp((_now - _slideStart - SlideSeconds) / (SettleSeconds - SlideSeconds), 0, 1) : 1;
        visible *= Math.Clamp((opening - 0.9) / 0.25, 0, 1) * Math.Max(0, 1 - 3 * expansion); // gone before the page text appears
        if (visible > 0)
        {
            var layout = Layouts[_shown];
            _local = Matrix.CreateScale(1.5, 1.5) * Matrix.CreateTranslation(layout.Offset, 0);
            using (context.PushTransform(_local))
            using (context.PushClip(layout.Clip))
            using (context.PushOpacity(visible))
                DrawHomeContent(context, _dashboard.Blades[_shown]);
            _local = Matrix.Identity;
        }
        DrawBlades(context, slide, expansion, opening);
    }

    private void DrawBody(DrawingContext context, int blade, AmbientTexture ambient, bool wide = false)
    {
        var colors = _dashboard.Blades[blade];
        var state = _art.State(blade);
        var full = new Rect(0, 0, 1920, 1080);
        context.FillRectangle(Fill(colors.Accent | 0xFF000000), full);
        // Normally the blades hide the page edges. While they are apart the page fills the screen.
        var body = wide ? full : new Rect(Layouts[blade].BodyLeft, 0, Layouts[blade].BodyRight - Layouts[blade].BodyLeft, 1080);
        context.FillRectangle(Linear(true, (Blend(colors.Body, Colors.White, 0.18), 0), (Blend(colors.Body, Colors.White, 0.06), 0.36),
            (Rgb(colors.Body), 0.70), (Blend(colors.Body, Colors.Black, 0.12), 1)), body);
        using (context.PushClip(body))
        using (context.PushOpacity(0.94))
        {
            context.DrawImage(ambient.Draw(colors.Body, _now), full);
            var glow = Blend(colors.Body, Colors.White, 0.48).ToUInt32() & 0x00FFFFFF;
            var sway = (1 - Math.Cos(_now * Math.PI / 42)) / 2;
            context.FillRectangle(Radial(0.47 + 0.10 * sway, 0.24 + 0.10 * sway, 0.88, 0.76,
                (0x16000000 | glow, 0), (0x09FFFFFF, 0.46), (0x00FFFFFF, 1)), full);
        }
        Band(state["top"], 0.52, 0.18, 0.12, 0.24);
        Band(state["bottom"], 0.48, 0.12, 0.22, 0.34);

        void Band(Layer layer, double opacity, double first, double middle, double last)
        {
            var mask = new ImageBrush(_images.Bundled(layer.Path)) { Stretch = Stretch.Fill };
            using (context.PushOpacity(opacity))
            using (context.PushOpacityMask(mask, layer.Bounds))
                context.FillRectangle(Linear(true, (Blend(colors.Body, Colors.Black, first), 0),
                    (Blend(colors.Body, Colors.Black, middle), 0.5), (Blend(colors.Body, Colors.Black, last), 1)), layer.Bounds);
        }
    }

    private void DrawBlades(DrawingContext context, double slide, double expansion, double opening)
    {
        var state = _art.State(_shown);
        var previous = _from >= 0 ? _art.State(_from) : state;
        var moving = _from < 0 ? _shown : Math.Max(_from, _shown);
        var runners = Curve(opening, (0.767, 0), (0.800, 1));

        using (context.PushOpacity(runners))
        {
            Draw("left runner", -800 * expansion);
            Draw("right runner", 800 * expansion);
        }
        // Far blades first, the moving one last.
        foreach (var index in Enumerable.Range(0, 5).OrderBy(i => i == moving ? 1 : 0).ThenByDescending(i => Math.Abs(i - _shown)))
        {
            var key = BladeArt.Keys[index];
            var x = (previous[key].Left - state[key].Left) * (1 - slide)
                + (index <= _shown ? -800 : 800) * expansion + OpeningOffset(index, opening);
            Draw(key, x);
            if (expansion > 0) continue;
            var target = index;
            Target(state[key].Bounds, () => _dashboard.MoveToBlade(target));
        }

        void Draw(string key, double x)
        {
            using (context.PushTransform(Matrix.CreateTranslation(x, 0)))
                context.DrawImage(_images.Bundled(state[key].Path), state[key].Bounds);
        }
    }

    /// <summary>Start-up movement of each blade, sampled from the original. The dashboard always starts on Xbox LIVE.</summary>
    private static double OpeningOffset(int blade, double seconds)
    {
        if (seconds >= OpenSeconds) return 0;
        double Games() => Curve(seconds, (0.567, 210), (0.633, 203), (0.667, 194), (0.700, 167), (0.733, 138), (0.767, 111), (0.800, 97), (1.000, 39), (1.167, 0));
        return blade switch
        {
            0 => Curve(seconds, (0.800, -60), (1.000, -42), (1.067, -26), (1.133, -9), (1.167, 0)),
            1 => Curve(seconds, (0.600, -110), (0.700, -85), (0.767, -38), (0.800, -15), (0.833, 0)),
            2 => Games(),
            3 => Math.Max(Games() - 71, Curve(seconds, (0.833, 20), (1.000, 12), (1.067, 7), (1.167, 0))),
            _ => Curve(seconds, (0.900, 80), (1.000, 68), (1.067, 30), (1.133, 7), (1.167, 0)),
        };
    }

    private void DrawHomeContent(DrawingContext context, Blade blade)
    {
        Write(context, blade.Title, 216, 48, 30, 0xF4FFFFFF, shadow: true);
        var rowsTop = 266.0;
        switch (blade.Key)
        {
            case "marketplace":
                rowsTop = 112;
                Banner(new Rect(580, 112, 372, 286), 0x74F3D2A9);
                break;
            case "system":
                rowsTop = 118;
                context.FillRectangle(Fill(0x40FFFFFF), new Rect(624, 108, 1, 486));
                context.FillRectangle(Fill(0x302B2140), new Rect(625, 108, 1, 486));
                var row = blade.Rows[blade.Index];
                Write(context, row.Heading, 650, 124, 25, Ink, 300);
                Write(context, row.Detail, 650, 184, 19, Ink, 280, lines: 8, lineHeight: 27);
                break;
            default:
                DrawProfile(context);
                if (blade.Key == "xbox live")
                {
                    rowsTop = 256;
                    Banner(new Rect(206, 406, 392, 96), 0xD85B5C5F);
                    Picture(context, _images.Icon("live"), new Rect(704, 142, 190, 102));
                }
                else
                {
                    if (blade.Key == "games") Banner(new Rect(206, 410, 392, 92), 0xD45C5F5F);
                    Picture(context, _images.Icon("logo"), new Rect(637, 104, 330, 132));
                }
                context.FillRectangle(Fill(0x32345E30), new Rect(620, 256, 364, 2));
                DrawSummary(context);
                break;
        }
        var rowHeight = blade.Key == "media" ? 38 : 42; // seven rows above the tray
        for (var i = 0; i < blade.Rows.Count; i++)
        {
            var index = i;
            DrawRow(context, new Rect(206, rowsTop + i * rowHeight, blade.Key == "marketplace" ? 362 : 408, rowHeight), blade.Rows[i], i == blade.Index && !_dashboard.TraySelected, 21, 30,
                () => _dashboard.ActivateHomeRow(index));
        }
        if (_dashboard.HasTray) DrawTray(context, blade.Key switch { "games" => 216, "xbox live" => 206, _ => 196 });
        DrawFooter(context, blade.Key switch { "system" => 930, "marketplace" => 1000, _ => 986 });

        void Banner(Rect area, uint color)
        {
            context.DrawRectangle(Fill(color), new Pen(Fill(0x87434644), 2), area, 6, 6);
            using (context.PushClip(new RoundedRect(area, 6)))
                for (var radius = 24; radius <= 72; radius += 12)
                    context.DrawEllipse(null, new Pen(Fill(0x90B8C13A), 2), area.Center.WithX(area.X), radius, radius);
            Picture(context, _images.Icon("live"), area.CenterRect(new Rect(0, 0, 176, Math.Min(70, area.Height - 20))));
        }
    }

    /// <summary>The panel on the right: real data where the original had fixed advertising text.</summary>
    private void DrawSummary(DrawingContext context)
    {
        var (heading, text) = _dashboard switch
        {
            { Profile: null } => ("Xbox LIVE", "Add your Xbox user in\nXbox Accounts to see your\nprofile, achievements\nand friends."),
            { LastPlayed: { } item } => ("Last Played", item.Title),
            _ => ("Welcome", "Open Games Library to\nstart a game."),
        };
        Write(context, heading, 624, 266, 25, Ink);
        Write(context, text, 638, 304, 24, Ink, 340, lines: 5, lineHeight: 32);
    }

    private void DrawProfile(DrawingContext context)
    {
        var card = new Rect(206, 98, 386, 140);
        var profile = _dashboard.Profile;
        using (context.PushClip(new RoundedRect(card, 8)))
        {
            context.FillRectangle(Fill(0xC4EFE6D6), card);
            context.FillRectangle(Fill(0x66F5CC52), card.WithHeight(36));
        }
        context.DrawRectangle(null, new Pen(Fill(0x8A405D3B), 1.2), card, 8, 8);
        Write(context, profile?.Gamertag ?? "Not signed in", 218, 97, 26, 0xFF111111, 330);
        Picture(context, _images.Icon("friends"), new Rect(560, 103, 20, 27));
        context.DrawRectangle(Fill(0x33FFFFFF), new Pen(Fill(0x7D5F6A62), 2), new Rect(221, 147, 76, 76));
        Picture(context, _images.Get(profile?.PictureUrl) ?? _images.Icon("gamerpic"), new Rect(222, 148, 74, 74), cover: true);
        Picture(context, _images.Icon("gscore"), new Rect(306, 145, 24, 24));
        Write(context, "amerscore", 330, 139, 24, 0xFF101010);
        Write(context, profile is null ? "-" : profile.Gamerscore.ToString("N0"), 578, 139, 24, 0xFF101010, align: Align.Right);
        Write(context, "Users", 306, 171, 24, 0xFF101010);
        Write(context, _dashboard.UserCount.ToString(), 578, 171, 24, 0xFF101010, align: Align.Right);
        Target(card, () => _dashboard.Do(Command.X));
    }

    private void DrawTray(DrawingContext context, double left)
    {
        var line = new Pen(Fill(0x743B5B2B), 2);
        var area = new Rect(left, 531, 798, 45);
        context.DrawRectangle(Linear(true, (Color.FromUInt32(0x5DFFFFFF), 0), (Color.FromUInt32(0x28FFFFFF), 0.5), (Color.FromUInt32(0x1E3B5B2B), 1)),
            _dashboard.TraySelected ? new Pen(Fill(0xE6FFFFFF), 3) : line, area, 22.5, 22.5);
        context.DrawEllipse(Radial(0.35, 0.28, 0.82, 0.82, (0x9DFFFFFF, 0), (0x4FFFFFFF, 0.5), (0x243B5B2B, 1)), line, new Point(left + 31, 554), 31, 31);
        context.DrawGeometry(Fill(0x903B5B2B), null, new PolylineGeometry([new(left + 24, 544), new(left + 24, 564), new(left + 41, 554)], true));
        Write(context, _dashboard.LastPlayed is { } item ? $"Play {item.Title}" : "No recent game", left + 82, 538, 21, 0xFF111111, 660);
        Target(area, _dashboard.ActivateTray);
    }

    private void DrawFooter(DrawingContext context, double right)
    {
        Glyph(context, 'X', 233, 652);
        Write(context, "Xbox Accounts", 256, 637, 20, White, shadow: true);
        Glyph(context, 'A', right - 14, 652);
        Write(context, "Select", right - 38, 637, 20, White, align: Align.Right, shadow: true);
        DrawNowPlaying(context, 440, right - 130, 638, 19);
    }

    private void Glyph(DrawingContext context, char letter, double x, double y)
    {
        var button = new Rect(x - 14, y - 14, 28, 28);
        if (letter is 'A' or 'X') Picture(context, _images.Icon(letter == 'A' ? "a" : "x"), button);
        else context.DrawEllipse(Radial(0.35, 0.25, 0.8, 0.8, letter == 'B' ? [(0xFFFF9A8A, 0), (0xFFC02818, 1)] : [(0xFFFFE98A, 0), (0xFFC79A10, 1)]),
            null, button.Center, 11, 11);
        Write(context, letter.ToString(), x, y - 10, 14, 0xF2FFFFFF, align: Align.Center);
    }

    private uint PageInk => _dashboard.IsMetro ? White : Ink;

    private void DrawRow(DrawingContext context, Rect area, Row row, bool selected, double size, double icon, Action run)
    {
        context.FillRectangle(Fill(0x6A315C2E), new Rect(area.X, area.Bottom - 1, area.Width, 1));
        if (selected && _dashboard.IsMetro) context.FillRectangle(TileGreen, area);
        else if (selected)
        {
            context.DrawRectangle(Linear(false, (Color.FromUInt32(0xFAFFFFFF), 0), (Color.FromUInt32(0xEEF5F0EA), 0.44), (Color.FromUInt32(0xDDE7E4DB), 1)),
                new Pen(Fill(0x6E7D857B)), area, 4, 4);
            context.FillRectangle(Fill(0x44262F24), new Rect(area.X + 2, area.Bottom - 2, area.Width - 4, 2));
        }
        var picture = new Rect(area.X + 12, area.Center.Y - icon / 2, icon, icon);
        using (context.PushOpacity(row.Dimmed && !selected ? 0.55 : 1))
        {
            Picture(context, _images.Get(row.Image) ?? _images.Icon(row.Icon), picture);
            var textTop = area.Center.Y - size * 0.68;
            var right = Write(context, row.Right, area.Right - 12, textTop, size * 0.9, PageInk, align: Align.Right);
            Write(context, row.Title, area.X + 68, textTop, size, PageInk, area.Width - 68 - 24 - right);
        }
        Target(area, run);
    }

    // Lists

    /// <summary>What is behind every full-screen page: the theme in Metro, the blade's moving light in Blades, and two dark bands.</summary>
    private void DrawBackdrop(DrawingContext context, string section)
    {
        var full = new Rect(0, 0, 1280, 720);
        var dark = Fill(0x60000000);
        if (_dashboard.IsMetro)
        {
            DrawBackground(context, section);
            context.FillRectangle(Fill(0xA0101312), full);
        }
        else
        {
            var blade = _dashboard.Blade;
            context.DrawImage(_ambient.Draw(blade.Accent, _now), full);
            context.FillRectangle(Radial(0.55, 0.35, 0.72, 0.65, (0x70FFFFFF, 0), (0x00FFFFFF, 1)), full);
            dark = Fill(Blend(blade.Accent, Colors.Black, 0.45).ToUInt32() & 0x00FFFFFF | 0x78000000);
        }
        context.FillRectangle(dark, new Rect(0, 0, 1280, 90));
        context.FillRectangle(dark, new Rect(0, 604, 1280, 116));
    }

    private void DrawPage(DrawingContext context, ListPage page, double opacity)
    {
        _local = Matrix.CreateScale(1.5, 1.5);
        using var transform = context.PushTransform(_local);
        using var fade = context.PushOpacity(Math.Max(0, 1.5 * opacity - 0.5));
        DrawBackdrop(context, page is { Section: "games", Tab: 2 } ? "apps" : page.Section);
        Write(context, page.Title, 176, 44, 30, 0xF4FFFFFF, 900, shadow: true);

        var x = 176.0;
        for (var i = 0; i < page.Tabs.Count; i++)
        {
            var tab = i;
            var width = Write(context, page.Tabs[i], x, 100, 26, i == page.Tab ? White : 0x90FFFFFF, shadow: i == page.Tab);
            Target(new Rect(x - 10, 96, width + 20, 44), () => _dashboard.SetTab(page, tab));
            x += width + 60;
        }

        if (page.Rows.Count == 0)
        {
            Write(context, page.Status, 176, 170, 24, PageInk, 900, lines: 6, lineHeight: 34);
        }
        else
        {
            if (page.Status.Length > 0) Write(context, page.Status, 176, 106, 19, PageInk, 940);
            var first = Math.Clamp(page.Index - VisibleRows / 2, 0, Math.Max(0, page.Rows.Count - VisibleRows));
            for (var i = first; i < Math.Min(first + VisibleRows, page.Rows.Count); i++)
            {
                var index = i;
                DrawRow(context, new Rect(160, 156 + (i - first) * 62, 488, 62), page.Rows[i], i == page.Index, 24, 44,
                    () => _dashboard.ActivatePageRow(index));
            }
            Write(context, $"{page.Index + 1} of {page.Rows.Count}", 648, 540, 18, PageInk, align: Align.Right);
            DrawDetail(context, page.Rows[page.Index]);
        }

        var hint = 176.0;
        foreach (var (letter, label, command) in ((char, string?, Command)[])[('X', page.XLabel, Command.X), ('Y', page.YLabel, Command.Y)])
        {
            if (label is null || page.Rows.Count == 0) continue;
            hint = Hint(letter, label, hint, command) + 40;
        }
        if (page.Title == Dashboard.MusicPage) DrawNowPlaying(context, 520, 940, 643, 19);
        HintRight('B', "Back", 640, Command.Back);
        if (page.SelectLabel.Length > 0 && page.Rows.Count > 0) HintRight('A', page.SelectLabel, 674, Command.Select);
        _local = Matrix.Identity;

        double Hint(char letter, string label, double left, Command command)
        {
            Glyph(context, letter, left + 14, 658);
            var end = left + 36 + Write(context, label, left + 36, 643, 20, White, shadow: true);
            Target(new Rect(left, 640, end - left, 34), () => _dashboard.Do(command));
            return end;
        }

        void HintRight(char letter, string label, double y, Command command)
        {
            Glyph(context, letter, 1104, y);
            var width = Write(context, label, 1080, y - 15, 21, White, align: Align.Right, shadow: true);
            Target(new Rect(1080 - width, y - 17, width + 40, 34), () => _dashboard.Do(command));
        }
    }

    private void DrawDetail(DrawingContext context, Row row)
    {
        var panel = new Rect(668, 156, 450, 372);
        context.DrawRectangle(Fill(0x38FFFFFF), new Pen(Fill(0x66265A28), 2), panel, 8, 8);
        Write(context, row.Heading, 686, 168, 25, PageInk, 414);
        context.FillRectangle(Fill(0x2CFFFFFF), new Rect(669, 216, 448, 116));
        Picture(context, _images.Get(row.Image) ?? _images.Icon(row.Icon), new Rect(686, 222, 104, 104));
        Write(context, row.Title, 806, 230, 24, PageInk, 296, lines: 2, lineHeight: 32);
        Write(context, row.Detail, 686, 346, 20, PageInk, 414, lines: 6, lineHeight: 28);
    }

    private void DrawDialog(DrawingContext context, Dialog dialog)
    {
        _targets.Clear();
        _local = Matrix.CreateScale(1.5, 1.5);
        using var transform = context.PushTransform(_local);
        context.FillRectangle(Fill(0xB0000000), new Rect(0, 0, 1280, 720));
        var box = new Rect(320, 200, 640, 300);
        context.DrawRectangle(Fill(0xFFE9ECE8), new Pen(Fill(0xFF8D948C), 2), box, 8, 8);
        using (context.PushClip(new RoundedRect(box, 8)))
            context.FillRectangle(Linear(true, (Rgb(0x5FBF3A), 0), (Rgb(0x2F8F22), 1)), new Rect(320, 200, 640, 52));
        Write(context, dialog.Title, 344, 206, 26, White, 590, shadow: true);
        Write(context, dialog.Message, 344, 272, 20, Ink, 592, lines: 4, lineHeight: 28);
        if (dialog.Input is { } input)
        {
            var field = new Rect(344, 372, 592, 44);
            context.DrawRectangle(Brushes.White, new Pen(Fill(0xFF2F8F22), 2), field, 4, 4);
            // Only the end of the key is shown, enough to recognise it.
            var masked = !dialog.Masked ? input : input.Length <= 4 ? new string('•', input.Length) : new string('•', Math.Min(input.Length - 4, 40)) + input[^4..];
            Write(context, input.Length == 0 ? dialog.Placeholder : masked, 356, 380, 20, input.Length == 0 ? 0xFF7A7A7A : Ink, 570);
        }
        var x = 936.0;
        if (dialog.SelectLabel.Length > 0) Button('A', dialog.SelectLabel, Command.Select);
        if (dialog.OnSelect is not null || dialog.SelectLabel.Length == 0)
            Button('B', dialog.SelectLabel.Length == 0 ? "Return now" : "Cancel", Command.Back);
        if (dialog.XLabel is { } label) Button('X', label, Command.X);
        if (dialog.YLabel is { } website) Button('Y', website, Command.Y);
        _local = Matrix.Identity;

        void Button(char letter, string text, Command command)
        {
            var width = Write(context, text, x, 446, 20, Ink, align: Align.Right);
            Glyph(context, letter, x - width - 20, 461);
            Target(new Rect(x - width - 40, 440, width + 46, 40), () => _dashboard.Do(command));
            x -= width + 64;
        }
    }
}
