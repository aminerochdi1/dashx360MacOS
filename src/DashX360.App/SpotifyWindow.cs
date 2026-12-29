using System.Runtime.InteropServices;

namespace DashX360.App;

/// <summary>Hides Spotify when it comes forward by itself. Use on the main thread, where macOS keeps the state of other apps up to date.</summary>
public static class SpotifyWindow
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    /// <param name="starting">Spotify was closed before, so any window it shows is unwanted; otherwise only when it takes the focus.</param>
    /// <returns>True when Spotify had taken the focus.</returns>
    public static bool Hide(bool starting)
    {
        if (!OperatingSystem.IsMacOS()) return false;
        var id = Send(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), "com.spotify.client");
        var apps = Send(objc_getClass("NSRunningApplication"), sel_registerName("runningApplicationsWithBundleIdentifier:"), id);
        var spotify = Send(apps, sel_registerName("firstObject"));
        if (spotify == 0) return false;
        var active = Ask(spotify, sel_registerName("isActive")) != 0;
        if (active || starting && Ask(spotify, sel_registerName("isHidden")) == 0) Ask(spotify, sel_registerName("hide"));
        return active;
    }

    [DllImport(ObjC)] private static extern nint objc_getClass(string name);
    [DllImport(ObjC)] private static extern nint sel_registerName(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint target, nint selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint target, nint selector, nint value);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint target, nint selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern byte Ask(nint target, nint selector);
}
