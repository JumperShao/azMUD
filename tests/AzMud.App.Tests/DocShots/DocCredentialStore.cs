using AzMud.App.Services;

namespace AzMud.App.Tests.DocShots;

/// <summary>A password store for the screenshots: in memory, named as the macOS one is ("macOS Keychain").</summary>
internal sealed class DocCredentialStore : ICredentialStore
{
    private readonly MemoryCredentialStore _inner = new();

    public bool IsAvailable => true;
    public string Name => "macOS Keychain";
    public string? Get(string key) => _inner.Get(key);
    public bool Set(string key, string secret) => _inner.Set(key, secret);
    public void Delete(string key) => _inner.Delete(key);
}
