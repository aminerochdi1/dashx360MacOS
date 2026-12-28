using System.Globalization;

namespace DashX360.App;

/// <summary>
/// One text file per start. The folder is DASHX360_LOG_DIR (set by build-mac.sh) or ~/Library/Logs/DashX360.
/// API keys and tokens must never be passed in here.
/// </summary>
public static class Log
{
    private const int KeptFiles = 10;
    private static readonly Lock Gate = new();
    private static StreamWriter? _writer;

    public static string? FilePath { get; private set; }

    public static void Start()
    {
        var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Logs", "DashX360");
        foreach (var folder in new[] { Environment.GetEnvironmentVariable("DASHX360_LOG_DIR"), fallback })
        {
            if (string.IsNullOrEmpty(folder)) continue;
            try
            {
                Directory.CreateDirectory(folder);
                FilePath = Path.Combine(folder, $"dashx360-{DateTime.Now:yyyyMMdd-HHmmss}.log");
                _writer = new StreamWriter(FilePath) { AutoFlush = true };
                foreach (var old in Directory.GetFiles(folder, "dashx360-*.log").OrderDescending().Skip(KeptFiles)) File.Delete(old);
                break;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"No log in {folder}: {e.Message}");
            }
        }
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write($"CRASH {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => Write($"Background error {e.Exception}");
        Write($"DashX360 {typeof(Log).Assembly.GetName().Version} on {Environment.OSVersion}, .NET {Environment.Version}");
    }

    public static void Write(string message)
    {
        var line = DateTime.Now.ToString("HH:mm:ss.fff ", CultureInfo.InvariantCulture) + message;
        lock (Gate)
        {
            Console.Error.WriteLine(line);
            try
            {
                _writer?.WriteLine(line);
            }
            catch (IOException)
            {
                _writer = null; // the drive was unplugged or is full
            }
        }
    }
}
