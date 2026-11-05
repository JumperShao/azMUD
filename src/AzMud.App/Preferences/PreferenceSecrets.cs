using AzMud.App.Services;
using AzMud.Core.Model;

namespace AzMud.App.Preferences;

/// <summary>
/// Where secret preferences (the proxy passwords) are kept: the platform's credential store (the macOS Keychain, the
/// Windows Credential Manager, the Secret Service), as the session passwords are, never the preferences file or a
/// profile. Without a store they are kept only while azMUD runs. Values are cached, so reading one costs nothing.
/// </summary>
public static class PreferenceSecrets
{
    private static readonly Dictionary<string, string?> Cache = new(StringComparer.Ordinal);
    private static readonly object Gate = new();
    private static ICredentialStore? _store;

    /// <summary>The profile option holding the id a session's secrets are saved under.</summary>
    public const string SecretIdOption = "azmud.secretId";

    /// <summary>The credential store (set by the app from the profile library's; null: memory only).</summary>
    public static ICredentialStore? Store
    {
        get => _store;
        set
        {
            lock (Gate)
            {
                _store = value is { IsAvailable: true } ? value : null;
                Cache.Clear();
            }
        }
    }

    /// <summary>The application-wide value of secret preference <paramref name="id"/>.</summary>
    public static AppSlot App(string id) => new(_ => Get("pref." + id), (_, v) => Set("pref." + id, v));

    /// <summary>A session's value of secret preference <paramref name="id"/> (under the session's secret id).</summary>
    public static ProfileSlot Profile(string id) => new(
        p => p.Options.TryGetValue(SecretIdOption, out var sid) ? Get($"pref.{id}.{sid}") : null,
        (p, v) =>
        {
            if (!p.Options.TryGetValue(SecretIdOption, out var sid))
            {
                if (v is null) return;
                p.Options[SecretIdOption] = sid = Guid.NewGuid().ToString("N");
            }
            Set($"pref.{id}.{sid}", v);
        });

    private static string? Get(string key)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var value = _store?.Get("azmud." + key);
            Cache[key] = value;
            return value;
        }
    }

    private static void Set(string key, string? value)
    {
        lock (Gate)
        {
            Cache[key] = string.IsNullOrEmpty(value) ? null : value;
            if (_store is not { } store) return;
            if (string.IsNullOrEmpty(value)) store.Delete("azmud." + key);
            else store.Set("azmud." + key, value);
        }
    }
}
