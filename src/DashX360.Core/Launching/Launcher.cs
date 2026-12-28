using System.Diagnostics;
using DashX360.Core.Library;

namespace DashX360.Core.Launching;

public interface IProcessRunner
{
    Task<(int ExitCode, string Output, string Error)> RunAsync(string file, IReadOnlyList<string> arguments, CancellationToken cancellation);
}

public sealed class ProcessRunner : IProcessRunner
{
    public async Task<(int ExitCode, string Output, string Error)> RunAsync(string file, IReadOnlyList<string> arguments, CancellationToken cancellation)
    {
        var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {file}.");
        var output = process.StandardOutput.ReadToEndAsync(cancellation);
        var error = process.StandardError.ReadToEndAsync(cancellation);
        await process.WaitForExitAsync(cancellation);
        return (process.ExitCode, await output, await error);
    }
}

/// <summary>Opens an item and completes when the user quits it, so the dashboard knows when to come back.</summary>
public sealed class Launcher(IProcessRunner runner)
{
    public TimeSpan SteamStartTimeout { get; init; } = TimeSpan.FromSeconds(90);
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <returns>False when a Steam game was requested but no process from its folder ever appeared.</returns>
    public async Task<bool> LaunchAndWaitAsync(LibraryItem item, CancellationToken cancellation = default)
    {
        if (item.Source == ItemSource.MacApp)
        {
            await OpenAsync(["-W", item.Path], cancellation); // -W returns when the app quits
            return true;
        }

        await OpenAsync([$"steam://rungameid/{item.SteamAppId}"], cancellation);
        var waited = Stopwatch.StartNew();
        while (!await IsRunningFromAsync(item.Path, cancellation))
        {
            if (waited.Elapsed > SteamStartTimeout) return false;
            await Task.Delay(PollInterval, cancellation);
        }
        while (await IsRunningFromAsync(item.Path, cancellation))
            await Task.Delay(PollInterval, cancellation);
        return true;
    }

    private async Task OpenAsync(IReadOnlyList<string> arguments, CancellationToken cancellation)
    {
        var (exitCode, _, error) = await runner.RunAsync("/usr/bin/open", arguments, cancellation);
        if (exitCode != 0) throw new InvalidOperationException($"macOS could not open the item: {error.Trim()}");
    }

    private async Task<bool> IsRunningFromAsync(string folder, CancellationToken cancellation)
    {
        var (_, output, _) = await runner.RunAsync("/bin/ps", ["-axo", "comm="], cancellation);
        var prefix = folder.TrimEnd('/') + "/";
        return output.Split('\n').Any(line => line.Trim().StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }
}
