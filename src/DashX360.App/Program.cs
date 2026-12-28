using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace DashX360.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        Log.Start();
        try
        {
            var result = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            Log.Write("Quit");
            return result;
        }
        catch (Exception e)
        {
            Log.Write($"CRASH {e}");
            throw;
        }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<DashApplication>().UsePlatformDetect();
}

public sealed class DashApplication : Application
{
    public DashApplication() => Name = "DashX360";

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow(Services.CreateDefault());
        base.OnFrameworkInitializationCompleted();
    }
}
