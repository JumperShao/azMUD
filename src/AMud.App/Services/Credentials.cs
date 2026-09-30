using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using AMud.Core.Model;

namespace AMud.App.Services;

/// <summary>
/// Where saved character passwords live: the macOS Keychain, the Windows Credential Manager or the Linux Secret Service
/// (<c>secret-tool</c>). Never a file of aMUD's: when the platform has no store (<see cref="IsAvailable"/> false),
/// passwords are not saved at all.
/// </summary>
public interface ICredentialStore
{
    /// <summary>The store can save secrets on this machine.</summary>
    bool IsAvailable { get; }

    /// <summary>A short name for the UI ("macOS Keychain").</summary>
    string Name { get; }

    /// <summary>The secret saved under <paramref name="key"/>, or null.</summary>
    string? Get(string key);

    /// <summary>Saves (or replaces) the secret; false if it could not be saved.</summary>
    bool Set(string key, string secret);

    /// <summary>Removes the secret (nothing happens if there is none).</summary>
    void Delete(string key);

    /// <summary>
    /// The last <see cref="Get"/> found the secret but was not allowed to read it (the macOS Keychain's prompt was denied or
    /// could not be answered), as opposed to there being no secret.
    /// </summary>
    bool LastReadDenied => false;
}

/// <summary>The platform's credential store.</summary>
public static class CredentialStores
{
    /// <summary>The service name the secrets are saved under.</summary>
    public const string Service = "aMUD";

    public static ICredentialStore CreateDefault()
    {
        if (OperatingSystem.IsMacOS()) return new KeychainCredentialStore();
        if (OperatingSystem.IsWindows()) return new WindowsCredentialStore();
        if (OperatingSystem.IsLinux()) return new SecretToolCredentialStore();
        return new UnavailableCredentialStore();
    }
}

/// <summary>No credential store: nothing is saved.</summary>
public sealed class UnavailableCredentialStore : ICredentialStore
{
    public bool IsAvailable => false;
    public string Name => "no password store";
    public string? Get(string key) => null;
    public bool Set(string key, string secret) => false;
    public void Delete(string key) { }
}

/// <summary>An in-memory store (tests).</summary>
public sealed class MemoryCredentialStore : ICredentialStore
{
    public Dictionary<string, string> Secrets { get; } = new();
    public bool IsAvailable { get; set; } = true;
    public string Name => "memory";

    /// <summary>Keys whose reads are refused, as the Keychain refuses a build it does not trust when its prompt is denied.</summary>
    public HashSet<string> Denied { get; } = new();

    public bool LastReadDenied { get; private set; }

    public string? Get(string key)
    {
        LastReadDenied = Denied.Contains(key);
        return LastReadDenied ? null : Secrets.GetValueOrDefault(key);
    }

    public bool Set(string key, string secret)
    {
        if (!IsAvailable) return false;
        Secrets[key] = secret;
        return true;
    }

    public void Delete(string key) => Secrets.Remove(key);
}

/// <summary>
/// The macOS login keychain, through Security.framework's generic-password API: service <c>aMUD</c>, account = the key.
/// The password never appears on a command line.
/// </summary>
public sealed class KeychainCredentialStore(string service = CredentialStores.Service) : ICredentialStore
{
    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const int ErrSecItemNotFound = -25300;
    private const int ErrSecAuthFailed = -25293;
    private const int ErrSecInteractionNotAllowed = -25308;
    private const int ErrSecUserCanceled = -128;

    public bool IsAvailable => OperatingSystem.IsMacOS();

    public string Name => "macOS Keychain";

    /// <summary>The last OSStatus (diagnostics, tests).</summary>
    public int LastStatus { get; private set; }

    public string? Get(string key)
    {
        if (!IsAvailable) return null;
        var s = Encoding.UTF8.GetBytes(service);
        var a = Encoding.UTF8.GetBytes(key);
        LastStatus = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)s.Length, s, (uint)a.Length, a, out var length, out var data, out var item);
        if (item != IntPtr.Zero) CFRelease(item);
        if (LastStatus != 0) return null;
        try
        {
            var bytes = new byte[length];
            Marshal.Copy(data, bytes, 0, (int)length);
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            SecKeychainItemFreeContent(IntPtr.Zero, data);
        }
    }

    public bool Set(string key, string secret)
    {
        if (!IsAvailable) return false;
        var s = Encoding.UTF8.GetBytes(service);
        var a = Encoding.UTF8.GetBytes(key);
        var p = Encoding.UTF8.GetBytes(secret);
        LastStatus = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)s.Length, s, (uint)a.Length, a, out _, IntPtr.Zero, out var item);
        try
        {
            if (LastStatus == 0 && item != IntPtr.Zero)
                LastStatus = SecKeychainItemModifyAttributesAndData(item, IntPtr.Zero, (uint)p.Length, p);
            else
            {
                LastStatus = SecKeychainAddGenericPassword(IntPtr.Zero, (uint)s.Length, s, (uint)a.Length, a, (uint)p.Length, p, out var added);
                if (added != IntPtr.Zero) CFRelease(added);
            }
        }
        finally
        {
            if (item != IntPtr.Zero) CFRelease(item);
        }
        return LastStatus == 0;
    }

    public void Delete(string key)
    {
        if (!IsAvailable) return;
        var s = Encoding.UTF8.GetBytes(service);
        var a = Encoding.UTF8.GetBytes(key);
        LastStatus = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)s.Length, s, (uint)a.Length, a, out _, IntPtr.Zero, out var item);
        if (LastStatus != 0 || item == IntPtr.Zero) return;
        try { LastStatus = SecKeychainItemDelete(item); }
        finally { CFRelease(item); }
    }

    /// <summary>True when the last call failed only because the item did not exist.</summary>
    public bool LastWasNotFound => LastStatus == ErrSecItemNotFound;

    /// <summary>
    /// The item exists but this build may not read it: the Keychain asked ("aMUD wants to use your confidential
    /// information…", for the login keychain's password) and was denied or cancelled, or could not ask.
    /// </summary>
    public bool LastReadDenied => LastStatus is ErrSecAuthFailed or ErrSecUserCanceled or ErrSecInteractionNotAllowed;

    [DllImport(Security)]
    private static extern int SecKeychainFindGenericPassword(IntPtr keychainOrArray, uint serviceNameLength, byte[] serviceName,
        uint accountNameLength, byte[] accountName, out uint passwordLength, out IntPtr passwordData, out IntPtr itemRef);

    [DllImport(Security)]
    private static extern int SecKeychainFindGenericPassword(IntPtr keychainOrArray, uint serviceNameLength, byte[] serviceName,
        uint accountNameLength, byte[] accountName, out uint passwordLength, IntPtr passwordData, out IntPtr itemRef);

    [DllImport(Security)]
    private static extern int SecKeychainAddGenericPassword(IntPtr keychain, uint serviceNameLength, byte[] serviceName,
        uint accountNameLength, byte[] accountName, uint passwordLength, byte[] passwordData, out IntPtr itemRef);

    [DllImport(Security)]
    private static extern int SecKeychainItemModifyAttributesAndData(IntPtr itemRef, IntPtr attrList, uint length, byte[] data);

    [DllImport(Security)]
    private static extern int SecKeychainItemFreeContent(IntPtr attrList, IntPtr data);

    [DllImport(Security)]
    private static extern int SecKeychainItemDelete(IntPtr itemRef);

    [DllImport(CoreFoundation)]
    private static extern void CFRelease(IntPtr cf);
}

/// <summary>The Windows Credential Manager (generic credentials named <c>aMUD:key</c>), through <c>advapi32</c>.</summary>
public sealed class WindowsCredentialStore(string service = CredentialStores.Service) : ICredentialStore
{
    private const int CredTypeGeneric = 1;
    private const int CredPersistLocalMachine = 2;

    public bool IsAvailable => OperatingSystem.IsWindows();

    public string Name => "Windows Credential Manager";

    private string Target(string key) => service + ":" + key;

    public string? Get(string key)
    {
        if (!IsAvailable) return null;
        try
        {
            if (!CredReadW(Target(key), CredTypeGeneric, 0, out var ptr)) return null;
            try
            {
                var cred = Marshal.PtrToStructure<Credential>(ptr);
                if (cred.CredentialBlob == IntPtr.Zero || cred.CredentialBlobSize == 0) return "";
                var bytes = new byte[cred.CredentialBlobSize];
                Marshal.Copy(cred.CredentialBlob, bytes, 0, bytes.Length);
                return Encoding.Unicode.GetString(bytes);
            }
            finally { CredFree(ptr); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    public bool Set(string key, string secret)
    {
        if (!IsAvailable) return false;
        var blob = Encoding.Unicode.GetBytes(secret);
        var handle = GCHandle.Alloc(blob, GCHandleType.Pinned);
        try
        {
            var cred = new Credential
            {
                Type = CredTypeGeneric,
                TargetName = Target(key),
                CredentialBlobSize = (uint)blob.Length,
                CredentialBlob = handle.AddrOfPinnedObject(),
                Persist = CredPersistLocalMachine,
                UserName = key,
            };
            return CredWriteW(ref cred, 0);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return false; }
        finally { handle.Free(); }
    }

    public void Delete(string key)
    {
        if (!IsAvailable) return;
        try { CredDeleteW(Target(key), CredTypeGeneric, 0); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public long LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string target, int type, int flags, out IntPtr credential);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWriteW(ref Credential credential, int flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDeleteW(string target, int type, int flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);
}

/// <summary>
/// The freedesktop Secret Service (GNOME Keyring, KWallet) through <c>secret-tool</c>; the secret goes through stdin.
/// Unavailable when <c>secret-tool</c> is not installed.
/// </summary>
public sealed class SecretToolCredentialStore(string service = CredentialStores.Service) : ICredentialStore
{
    private readonly string? _tool = Sound.LinuxSoundPlayer.FindOnPath("secret-tool");

    public bool IsAvailable => _tool is not null;

    public string Name => "Secret Service";

    public string? Get(string key)
    {
        var (ok, output) = Run(["lookup", "service", service, "account", key], null);
        return ok && output.Length > 0 ? output.TrimEnd('\n') : null;
    }

    public bool Set(string key, string secret) =>
        Run(["store", $"--label={service} ({key})", "service", service, "account", key], secret).Ok;

    public void Delete(string key) => Run(["clear", "service", service, "account", key], null);

    private (bool Ok, string Output) Run(string[] args, string? input)
    {
        if (_tool is null) return (false, "");
        var info = new ProcessStartInfo(_tool)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var a in args) info.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(info);
            if (p is null) return (false, "");
            if (input is not null) p.StandardInput.Write(input);
            p.StandardInput.Close();
            var output = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(10_000))
            {
                p.Kill();
                return (false, "");
            }
            return (p.ExitCode == 0, output);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return (false, "");
        }
    }
}

/// <summary>
/// Keeps <see cref="Profile.Password"/> out of the profile files: a profile with <see cref="Profile.SavePassword"/> has
/// its password saved in the <see cref="ICredentialStore"/> under a stable id (<see cref="CredentialIdKey"/> in
/// <see cref="Profile.Options"/>) and read back when profiles load. The inner store never sees a password. A
/// password found in an older profile file is moved into the credential store (or dropped when there is none).
/// </summary>
public sealed class CredentialProfileStore(IProfileStore inner, ICredentialStore credentials) : IProfileStore
{
    /// <summary><see cref="Profile.Options"/> key of the id the password is saved under.</summary>
    public const string CredentialIdKey = "amud.credentialId";

    public ICredentialStore Credentials { get; } = credentials;

    // The password last read from or written to the credential store, per profile. A profile that is not here has not
    // been read yet: its password is unknown (not empty), so saving it must leave the stored password alone.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Profile, System.Runtime.CompilerServices.StrongBox<string?>> _known = new();

    /// <summary>The profile has a password saved in the credential store (it may not have been read yet).</summary>
    public static bool HasStoredPassword(Profile profile) =>
        profile.SavePassword && profile.Options.ContainsKey(CredentialIdKey);

    /// <summary>
    /// Reads the profile's saved password into <see cref="Profile.Password"/> the first time it is needed (connecting, or
    /// showing the session's details), not when profiles are loaded. Each read of the macOS Keychain by a build the
    /// Keychain does not yet trust asks the user, so reading only on demand keeps those prompts to real use.
    /// </summary>
    public string? EnsurePassword(Profile profile)
    {
        if (profile.Password is { Length: > 0 } || _known.TryGetValue(profile, out _)) return profile.Password;
        if (!HasStoredPassword(profile) || !Credentials.IsAvailable || _unreadable.TryGetValue(profile, out _)) return profile.Password;
        if (ReadDenied)
        {
            // The user already refused the Keychain once this run: do not ask again for the other sessions.
            _unreadable.AddOrUpdate(profile, Marker);
            return profile.Password;
        }
        var password = Credentials.Get(profile.Options[CredentialIdKey]);
        if (Credentials.LastReadDenied)
        {
            // Not "no password": the saved one is there but this build may not read it. It stays unknown, so saving the
            // profile leaves it alone rather than deleting it.
            ReadDenied = true;
            _unreadable.AddOrUpdate(profile, Marker);
            return profile.Password;
        }
        profile.Password = password;
        _known.AddOrUpdate(profile, new(password));
        return password;
    }

    private static readonly object Marker = new();

    // Profiles whose saved password this build could not read (the Keychain's prompt was denied).
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Profile, object> _unreadable = new();

    /// <summary>A read of the credential store was refused this run (the Keychain's prompt was denied); no more are tried.</summary>
    public bool ReadDenied { get; private set; }

    /// <summary>
    /// The profile has a saved password this build could not read (the Keychain's prompt was denied). Typing the password
    /// again and saving stores it anew, under a new id this build can read.
    /// </summary>
    public bool IsPasswordUnreadable(Profile profile) => _unreadable.TryGetValue(profile, out _);

    /// <summary>The store the profile files are written to.</summary>
    public IProfileStore Inner => inner;

    public IReadOnlyList<Profile> LoadAll()
    {
        var profiles = inner.LoadAll();
        foreach (var profile in profiles)
        {
            if (profile.Password is { Length: > 0 } legacy)
            {
                // A plain-text password from an older file: move it into the credential store and rewrite the file.
                profile.Password = legacy;
                Save(profile);
                continue;
            }
            // The saved password is read on demand (EnsurePassword), not here.
        }
        return profiles;
    }

    public void Save(Profile profile) => PrepareSave(profile)();

    /// <summary>Saves the password in the credential store now; the returned write never contains it.</summary>
    public Action PrepareSave(Profile profile)
    {
        var password = profile.Password;
        var known = _known.TryGetValue(profile, out var last);
        if (_unreadable.TryGetValue(profile, out _))
        {
            // The saved password could not be read, so it is left as it is (changing or deleting it would ask again).
            // A password typed since is saved as a new entry, which this build created and so may read; turning saving
            // off forgets the old entry's id. The old entry stays in the Keychain (Keychain Access can remove it).
            if (profile.SavePassword && password is { Length: > 0 })
            {
                profile.Options.Remove(CredentialIdKey);
                _unreadable.Remove(profile);
            }
            else if (!profile.SavePassword)
            {
                profile.Options.Remove(CredentialIdKey);
                _unreadable.Remove(profile);
                known = true;
            }
            else
            {
                profile.Password = null;
                try { return inner.PrepareSave(profile); }
                finally { profile.Password = password; }
            }
        }
        if (profile.SavePassword && Credentials.IsAvailable && password is { Length: > 0 })
        {
            // Write only when the password changed: profiles are saved often (in the background), and every write to the
            // Keychain by an untrusted build asks the user.
            var hasId = profile.Options.TryGetValue(CredentialIdKey, out var id);
            if (!hasId || !known || last!.Value != password)
            {
                if (!hasId) profile.Options[CredentialIdKey] = id = Guid.NewGuid().ToString("N");
                Credentials.Set(id!, password);
                _known.AddOrUpdate(profile, new(password));
            }
        }
        else if (profile.Options.TryGetValue(CredentialIdKey, out var id)
                 && (!profile.SavePassword || (known && string.IsNullOrEmpty(password))))
        {
            // Saving turned off, or a password that was read (or set) has been cleared. An unread password (null because it
            // was never loaded) is left as it is.
            Credentials.Delete(id);
            _known.AddOrUpdate(profile, new(null));
        }

        // The file never holds the password (the snapshot is taken now); the in-memory profile keeps it for this run.
        profile.Password = null;
        try { return inner.PrepareSave(profile); }
        finally { profile.Password = password; }
    }

    public void Delete(Profile profile)
    {
        if (profile.Options.TryGetValue(CredentialIdKey, out var id)) Credentials.Delete(id);
        inner.Delete(profile);
    }
}
