using System.Runtime.InteropServices;
using System.Text;

namespace DashX360.Core.Storage;

public interface ISecretStore
{
    string? Read(string account);
    void Write(string account, string secret);
    void Delete(string account);
}

/// <summary>Stores secrets in the macOS login keychain.</summary>
public sealed class KeychainStore(string service = "DashX360") : ISecretStore
{
    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const int ItemNotFound = -25300;

    private readonly byte[] _service = Encoding.UTF8.GetBytes(service);

    public string? Read(string account)
    {
        var name = Encoding.UTF8.GetBytes(account);
        var status = SecKeychainFindGenericPassword(0, (uint)_service.Length, _service, (uint)name.Length, name,
            out var length, out var data, out var item);
        if (status == ItemNotFound) return null;
        Check(status);
        try
        {
            return Marshal.PtrToStringUTF8(data, (int)length);
        }
        finally
        {
            _ = SecKeychainItemFreeContent(0, data);
            CFRelease(item);
        }
    }

    public void Write(string account, string secret)
    {
        Delete(account);
        var name = Encoding.UTF8.GetBytes(account);
        var value = Encoding.UTF8.GetBytes(secret);
        Check(SecKeychainAddGenericPassword(0, (uint)_service.Length, _service, (uint)name.Length, name,
            (uint)value.Length, value, 0));
    }

    public void Delete(string account)
    {
        var name = Encoding.UTF8.GetBytes(account);
        var status = SecKeychainFindGenericPassword(0, (uint)_service.Length, _service, (uint)name.Length, name,
            out _, out var data, out var item);
        if (status == ItemNotFound) return;
        Check(status);
        _ = SecKeychainItemFreeContent(0, data);
        status = SecKeychainItemDelete(item);
        CFRelease(item);
        Check(status);
    }

    private static void Check(int status)
    {
        if (status != 0) throw new InvalidOperationException($"Keychain error {status}.");
    }

    [DllImport(Security)]
    private static extern int SecKeychainFindGenericPassword(nint keychain, uint serviceLength, byte[] service,
        uint accountLength, byte[] account, out uint passwordLength, out nint password, out nint item);

    [DllImport(Security)]
    private static extern int SecKeychainAddGenericPassword(nint keychain, uint serviceLength, byte[] service,
        uint accountLength, byte[] account, uint passwordLength, byte[] password, nint item);

    [DllImport(Security)]
    private static extern int SecKeychainItemDelete(nint item);

    [DllImport(Security)]
    private static extern int SecKeychainItemFreeContent(nint attributes, nint data);

    [DllImport(CoreFoundation)]
    private static extern void CFRelease(nint value);
}
