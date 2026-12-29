using System.Text.Json;
using DashX360.Core.Updates;

namespace DashX360.App;

/// <summary>Software Update: the installed version and the latest one on GitHub.</summary>
public sealed partial class Dashboard
{
    private static readonly Version Installed = typeof(Dashboard).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, v.Build) : new Version(0, 0, 0);

    private AppRelease? _latest;
    private bool _checkingUpdate;
    private string _updateError = "";

    /// <summary>A newer version than the installed one, or null.</summary>
    public AppRelease? Update => _latest is { } latest && latest.Version > Installed ? latest : null;

    private Row UpdateRow() => new("Software Update", "downloads", OpenUpdate)
    {
        Right = _checkingUpdate ? "Checking..." : Update is { } update ? $"{update.Version} available" : Installed.ToString(),
        Heading = "Software Update",
        Detail = $"Installed: version {Installed}\n\n" + (_checkingUpdate ? "Checking GitHub..."
            : Update is { } newer ? $"Version {newer.Version} is available. Select to get it."
            : _updateError.Length > 0 ? _updateError
            : _latest is not null ? "This is the latest version. Select to check again." : "Select to check for a newer version."),
    };

    private void OpenUpdate()
    {
        if (_checkingUpdate) return;
        if (Update is not { } update)
        {
            Sound?.Invoke("select");
            _ = CheckForUpdateAsync(answer: true);
            return;
        }
        Sound?.Invoke("menu");
        Dialog = new Dialog("Software Update", $"Version {update.Version} is available. You have {Installed}. After the download, quit DashX360, open the disk image and drag the new version to Applications.")
        {
            SelectLabel = "Download",
            OnSelect = () =>
            {
                Dialog = null;
                OpenExternal(update.Download);
            },
            YLabel = "What's new",
            OnY = () => OpenExternal(update.Page),
        };
    }

    /// <param name="answer">The user asked, so the result is shown even when there is nothing new.</param>
    private async Task CheckForUpdateAsync(bool answer)
    {
        if (_checkingUpdate) return;
        _checkingUpdate = true;
        ShowUpdate();
        try
        {
            _latest = await _services.Updates.FindLatestAsync();
            _updateError = "";
            Log.Write($"Update: installed {Installed}, latest {_latest?.Version.ToString() ?? "none"}");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Write($"Update: {e.Message}");
            _updateError = "GitHub could not be reached. Check your connection, then select to try again.";
        }
        _checkingUpdate = false;
        ShowUpdate();
        if (!answer || Dialog is not null) return;
        if (Update is not null) OpenUpdate();
        else Dialog = new Dialog("Software Update", _updateError.Length > 0 ? _updateError : $"DashX360 {Installed} is the latest version.");
        Changed?.Invoke();
    }

    private void ShowUpdate()
    {
        RefreshHome();
        if (Page is { Title: "System" } page) _ = LoadAsync(page);
        Changed?.Invoke();
    }
}
