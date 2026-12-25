// The refresh token in the macOS Keychain (ADR-0292): a generic password per server, the app's own; nothing
// readable on disk. The viewer's settings likewise, a set per account under their own service. Elsewhere (Windows and mobile come later) the app keeps it in memory for now.
using System;
using System.Runtime.InteropServices;
using System.Text;


namespace P11.Protocol
{
public sealed class KeychainTokenStore : ITokenStore
{
    readonly string service;

    public KeychainTokenStore(string service = "P11 app") { this.service = service; }

    /// <summary>The store for this platform: the Keychain on macOS, else one in memory.</summary>
    public static ITokenStore ForPlatform(string service = "P11 app")
    {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        return new KeychainTokenStore(service);
#else
        return new MemoryTokenStore();
#endif
    }

    const string Security = "/System/Library/Frameworks/Security.framework/Security";
    const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [DllImport(Security)]
    static extern int SecKeychainAddGenericPassword(IntPtr keychain, uint serviceLength, byte[] service, uint accountLength, byte[] account,
        uint passwordLength, byte[] password, out IntPtr item);

    [DllImport(Security)]
    static extern int SecKeychainFindGenericPassword(IntPtr keychains, uint serviceLength, byte[] service, uint accountLength, byte[] account,
        out uint passwordLength, out IntPtr password, out IntPtr item);

    [DllImport(Security)]
    static extern int SecKeychainItemModifyAttributesAndData(IntPtr item, IntPtr attributes, uint length, byte[] data);

    [DllImport(Security)]
    static extern int SecKeychainItemDelete(IntPtr item);

    [DllImport(Security)]
    static extern int SecKeychainItemFreeContent(IntPtr attributes, IntPtr data);

    [DllImport(CoreFoundation)]
    static extern void CFRelease(IntPtr cf);

    static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    public string Load(string server)
    {
        var s = Bytes(service);
        var a = Bytes(server);
        int status = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)s.Length, s, (uint)a.Length, a, out uint length, out IntPtr data, out IntPtr item);
        if (status != 0) return null;
        try
        {
            var bytes = new byte[length];
            Marshal.Copy(data, bytes, 0, (int)length);
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            SecKeychainItemFreeContent(IntPtr.Zero, data);
            if (item != IntPtr.Zero) CFRelease(item);
        }
    }

    public void Save(string server, string refreshToken)
    {
        var s = Bytes(service);
        var a = Bytes(server);
        var p = Bytes(refreshToken ?? "");
        int found = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)s.Length, s, (uint)a.Length, a, out _, out IntPtr old, out IntPtr item);
        if (found == 0)
        {
            SecKeychainItemFreeContent(IntPtr.Zero, old);
            SecKeychainItemModifyAttributesAndData(item, IntPtr.Zero, (uint)p.Length, p);
            CFRelease(item);
            return;
        }
        if (SecKeychainAddGenericPassword(IntPtr.Zero, (uint)s.Length, s, (uint)a.Length, a, (uint)p.Length, p, out IntPtr added) == 0 && added != IntPtr.Zero)
            CFRelease(added);
    }

    public void Clear(string server)
    {
        var s = Bytes(service);
        var a = Bytes(server);
        if (SecKeychainFindGenericPassword(IntPtr.Zero, (uint)s.Length, s, (uint)a.Length, a, out _, out IntPtr data, out IntPtr item) != 0) return;
        SecKeychainItemFreeContent(IntPtr.Zero, data);
        SecKeychainItemDelete(item);
        CFRelease(item);
    }
}
}
