using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace DashX360.App;

/// <summary>The slowly moving light behind a blade page. Same formula as the original BladeAmbientTexture.</summary>
public sealed class AmbientTexture
{
    private const int Width = 384, Height = 216;
    private readonly WriteableBitmap _bitmap = new(new PixelSize(Width, Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
    private readonly double[] _wave = new double[Width];
    private double _drawnAt = double.NaN;
    private uint _drawnTint;

    public unsafe WriteableBitmap Draw(uint tint, double seconds)
    {
        if (tint == _drawnTint && Math.Abs(seconds - _drawnAt) < 1.0 / 30) return _bitmap;
        (_drawnTint, _drawnAt) = (tint, seconds);
        double red = tint >> 16 & 255, green = tint >> 8 & 255, blue = tint & 255;
        var phase = seconds * 0.8;
        var drift = 0.11 * Math.Cos(phase * 0.73);
        for (var x = 0; x < Width; x++) _wave[x] = 0.12 * Math.Sin((x / 383.0 - 0.51) * 6.2 + phase * 0.6);
        using var frame = _bitmap.Lock();
        for (var y = 0; y < Height; y++)
        {
            var row = (byte*)frame.Address + y * frame.RowBytes;
            var v = (y / 215.0 - 0.49) * 1.7;
            double warp = 0.14 * Math.Sin(v * 3 + phase), b = v + drift;
            for (var x = 0; x < Width; x++, row += 4)
            {
                var u = (x / 383.0 - 0.51) * 2;
                var a = u + warp;
                var radius = Math.Sqrt(a * a * 0.83 + b * b);
                var band = (radius - 0.65 - _wave[x]) * 4.2;
                var ribbon = Math.Exp(-band * band);
                var light = 0.69 + ribbon * 0.57 + Math.Sin(u * 3.4 + v * 2.8 + phase * 0.8) * 0.08 + Math.Sin(radius * 9 - phase) * 0.045;
                row[0] = (byte)Math.Clamp(blue * light + ribbon * 5, 0, 255);
                row[1] = (byte)Math.Clamp(green * light + ribbon * 25, 0, 255);
                row[2] = (byte)Math.Clamp(red * light + ribbon * 18, 0, 255);
                row[3] = 255;
            }
        }
        return _bitmap;
    }
}
