using System.IO.MemoryMappedFiles;
using System.Threading.Channels;
using Avalonia.Media.Imaging;

namespace DashX360.App;

/// <summary>
/// A looping background: JPEG frames in one file, 60 a second. The caller says which moment it wants, so it can also run slowly.
/// Frames are decoded ahead on another thread, and only as fast as they are used.
/// </summary>
public sealed class LoopVideo : IDisposable
{
    private const double FramesPerSecond = 60;
    private const int KeptAfterUse = 3; // the renderer can still be drawing the frame before
    private readonly Channel<(long Index, Bitmap Bitmap)> _decoded =
        Channel.CreateBounded<(long, Bitmap)>(new BoundedChannelOptions(4) { SingleReader = true, SingleWriter = true });
    private readonly CancellationTokenSource _stop = new();
    private readonly Queue<Bitmap> _shown = new();
    private long _wanted;

    public LoopVideo(string path) => _ = Task.Run(() => DecodeAsync(path));

    /// <summary>The frame for a time that never goes back, or the last one that is ready. Null until the first is decoded.</summary>
    public Bitmap? FrameAt(double seconds)
    {
        Volatile.Write(ref _wanted, (long)(seconds * FramesPerSecond));
        while (_decoded.Reader.TryPeek(out var next) && (next.Index <= _wanted || _shown.Count == 0))
        {
            _decoded.Reader.TryRead(out next);
            _shown.Enqueue(next.Bitmap);
            if (_shown.Count > KeptAfterUse) _shown.Dequeue().Dispose();
        }
        return _shown.LastOrDefault();
    }

    private async Task DecodeAsync(string path)
    {
        try
        {
            using var file = MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
            using var view = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            var frames = FindFrames(view, new FileInfo(path).Length);
            for (long index = 0; frames.Count > 0; index++)
            {
                index = Math.Max(index, Volatile.Read(ref _wanted));
                var bitmap = Decode(view, frames[(int)(index % frames.Count)]);
                await _decoded.Writer.WriteAsync((index, bitmap), _stop.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Write($"Background {path}: {e.Message}"); // the drawn background stays
        }
    }

    private static unsafe List<(long Start, int Length)> FindFrames(MemoryMappedViewAccessor view, long length)
    {
        var frames = new List<(long, int)>();
        byte* data = null;
        view.SafeMemoryMappedViewHandle.AcquirePointer(ref data);
        try
        {
            for (long start = 0; start < length;)
            {
                // In JPEG data FF D9 only occurs as the end marker.
                var end = new ReadOnlySpan<byte>(data + start, (int)Math.Min(length - start, int.MaxValue)).IndexOf([(byte)0xFF, (byte)0xD9]);
                if (end < 0) break;
                frames.Add((start, end + 2));
                start += end + 2;
            }
        }
        finally { view.SafeMemoryMappedViewHandle.ReleasePointer(); }
        return frames;
    }

    private static unsafe Bitmap Decode(MemoryMappedViewAccessor view, (long Start, int Length) frame)
    {
        byte* data = null;
        view.SafeMemoryMappedViewHandle.AcquirePointer(ref data);
        try { return new Bitmap(new UnmanagedMemoryStream(data + frame.Start, frame.Length)); }
        finally { view.SafeMemoryMappedViewHandle.ReleasePointer(); }
    }

    public void Dispose()
    {
        _stop.Cancel();
        while (_decoded.Reader.TryRead(out var left)) left.Bitmap.Dispose();
        _shown.Clear(); // may be on screen; freed by the garbage collector
    }
}
