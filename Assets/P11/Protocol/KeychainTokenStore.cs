// What the app keeps in the Keychain of macOS and iOS (ADR-0292, ADR-0298): the refresh token and opt-in login of each server, viewer settings and
// seen notices, all in one generic password, so macOS asks the User's leave once for a new build and not once for each (kam: "why should I
// enter the password MULTIPLE TIMES"); nothing readable on disk. On Android the
// same item is encrypted by a key of the Android Keystore (P11 todo 2.1.5). Elsewhere (Windows comes later) the app keeps it in memory for now.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace P11.Protocol
{
public sealed class KeychainTokenStore : ITokenStore
{
    /// <summary>The Keychain's status for an item that is not there; any other failure (the User said no) is not that.</summary>
    const int NotFound = -25300;
    const string Account = "app";

    /// <summary>One read and write of the item at a time, in this app.</summary>
    static readonly object One = new object();

    readonly string part, item;

    /// <summary>A part of the app's one Keychain item, its keys apart from the other parts'.</summary>
    public KeychainTokenStore(string part = "tokens", string item = "P11")
    {
        this.part = part;
        this.item = item;
    }

    /// <summary>Android's secure store, given by the app as it starts.</summary>
    public static ISecureItems Android;

    /// <summary>The store for this platform: the Keychain on macOS and iOS, Android's own, else one in memory.</summary>
    public static ITokenStore ForPlatform(string part = "tokens")
    {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX || UNITY_IOS || UNITY_ANDROID
        return new KeychainTokenStore(part);
#else
        return new MemoryTokenStore();
#endif
    }

    static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    public string Load(string server)
    {
        TryLoad(server, out var value);
        return value;
    }

    // Distinguish an empty slot from denied access when verifying a save or removal.
    public bool TryLoad(string server, out string value)
    {
        lock (One)
        {
            var all = Read();
            value = (string)all?[part]?[server];
            return all != null;
        }
    }

    public void Save(string server, string refreshToken) => Change(all =>
    {
        if (!(all[part] is JObject mine)) all[part] = mine = new JObject();
        mine[server] = refreshToken ?? "";
    });

    public void Clear(string server) => Change(all => (all[part] as JObject)?.Remove(server));

    /// <summary>The item read, changed and written back; not written when nothing changed, nor when it could not be read, so what
    /// it holds is never lost.</summary>
    void Change(Action<JObject> change)
    {
        lock (One)
        {
            using var alone = Alone();
            var all = Read();
            if (all == null) return;
            var before = all.ToString(Formatting.None);
            change(all);
            var after = all.ToString(Formatting.None);
            if (after != before) Write(after);
        }
    }

    /// <summary>The item to this app alone while it changes: a second P11 open changes the same one. After 2 s without it, on
    /// without waiting.</summary>
    FileStream Alone()
    {
        var path = Path.Combine(Path.GetTempPath(), $"com.prompteleven.p11.{item}.lock");
        for (int i = 0; i < 40; i++)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { Thread.Sleep(50); }
            catch (UnauthorizedAccessException) { return null; }
        }
        return null;
    }

    /// <summary>The item's text, empty when it is not ours to read as JSON.</summary>
    static JObject Parsed(IntPtr data, int length)
    {
        var bytes = new byte[length];
        Marshal.Copy(data, bytes, 0, length);
        try { return JObject.Parse(Encoding.UTF8.GetString(bytes)); }
        catch (JsonException) { return new JObject(); }
    }

#if UNITY_IOS && !UNITY_EDITOR
    // Plugins/iOS/P11Keychain.mm: iOS has none of macOS's calls below
    [DllImport("__Internal")]
    static extern int p11_keychain_read(string service, string account, out IntPtr bytes, out int length);

    [DllImport("__Internal")]
    static extern int p11_keychain_write(string service, string account, byte[] bytes, int length);

    [DllImport("__Internal")]
    static extern int p11_keychain_delete(string service, string account);

    [DllImport("__Internal")]
    static extern void p11_keychain_free(IntPtr bytes);

    /// <summary>What the item holds, empty when there is none; null when the Keychain did not let it be read.</summary>
    JObject Read()
    {
        int status = p11_keychain_read(item, Account, out IntPtr data, out int length);
        if (status == NotFound) return new JObject();
        if (status != 0) return null;
        try { return Parsed(data, length); }
        finally { p11_keychain_free(data); }
    }

    void Write(string text)
    {
        var p = Bytes(text);
        p11_keychain_write(item, Account, p, p.Length);
    }

    /// <summary>The whole item gone (the tests' own).</summary>
    public void Delete() => p11_keychain_delete(item, Account);
#elif UNITY_ANDROID && !UNITY_EDITOR
    /// <summary>What the item holds, empty when there is none; null when it could not be read.</summary>
    JObject Read()
    {
        var text = Android?.Read(item);
        if (text == null) return null;
        try { return text == "" ? new JObject() : JObject.Parse(text); }
        catch (JsonException) { return new JObject(); }
    }

    void Write(string text) => Android?.Write(item, text);

    /// <summary>The whole item gone (the tests' own).</summary>
    public void Delete() => Android?.Delete(item);
#else
    const string Security = "/System/Library/Frameworks/Security.framework/Security";
    const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [DllImport(Security)]
    static extern int SecKeychainAddGenericPassword(IntPtr keychain, uint serviceLength, byte[] service, uint accountLength, byte[] account,
        uint passwordLength, byte[] password, out IntPtr item);

    [DllImport(Security)]
    static extern int SecKeychainFindGenericPassword(IntPtr keychains, uint serviceLength, byte[] service, uint accountLength, byte[] account,
        out uint passwordLength, out IntPtr password, out IntPtr item);

    /// <summary>The item found without its content, which asks the User nothing.</summary>
    [DllImport(Security)]
    static extern int SecKeychainFindGenericPassword(IntPtr keychains, uint serviceLength, byte[] service, uint accountLength, byte[] account,
        IntPtr passwordLength, IntPtr password, out IntPtr item);

    [DllImport(Security)]
    static extern int SecKeychainItemModifyAttributesAndData(IntPtr item, IntPtr attributes, uint length, byte[] data);

    [DllImport(Security)]
    static extern int SecKeychainItemDelete(IntPtr item);

    [DllImport(Security)]
    static extern int SecKeychainItemFreeContent(IntPtr attributes, IntPtr data);

    [DllImport(CoreFoundation)]
    static extern void CFRelease(IntPtr cf);

    /// <summary>What the item holds, empty when there is none; null when the Keychain did not let it be read.</summary>
    JObject Read()
    {
        var s = Bytes(item);
        var a = Bytes(Account);
        int status = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)s.Length, s, (uint)a.Length, a, out uint length, out IntPtr data, out IntPtr found);
        if (status == NotFound) return new JObject();
        if (status != 0) return null;
        try
        {
            return Parsed(data, (int)length);
        }
        finally
        {
            SecKeychainItemFreeContent(IntPtr.Zero, data);
            if (found != IntPtr.Zero) CFRelease(found);
        }
    }

    void Write(string text)
    {
        var s = Bytes(item);
        var a = Bytes(Account);
        var p = Bytes(text);
        int status = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)s.Length, s, (uint)a.Length, a, IntPtr.Zero, IntPtr.Zero, out IntPtr found);
        if (status == 0)
        {
            SecKeychainItemModifyAttributesAndData(found, IntPtr.Zero, (uint)p.Length, p);
            CFRelease(found);
        }
        else if (SecKeychainAddGenericPassword(IntPtr.Zero, (uint)s.Length, s, (uint)a.Length, a, (uint)p.Length, p, out IntPtr added) == 0
            && added != IntPtr.Zero)
            CFRelease(added);
    }

    /// <summary>The whole item gone (the tests' own).</summary>
    public void Delete()
    {
        var s = Bytes(item);
        var a = Bytes(Account);
        if (SecKeychainFindGenericPassword(IntPtr.Zero, (uint)s.Length, s, (uint)a.Length, a, IntPtr.Zero, IntPtr.Zero, out IntPtr found) != 0) return;
        SecKeychainItemDelete(found);
        CFRelease(found);
    }
#endif
}
}
