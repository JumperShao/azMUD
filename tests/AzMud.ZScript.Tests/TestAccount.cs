namespace AzMud.ZScript.Tests;

/// <summary>
/// The live test account's details, read from the environment or the repository's git-ignored <c>.env</c>
/// (<c>AZMUD_DEV_CHARACTER</c>, <c>AZMUD_DEV_EMAIL</c>, ...; see <c>.env.example</c>). Nothing personal is committed: without
/// them the tests use placeholders.
/// </summary>
internal static class TestAccount
{
    private static readonly Lazy<Dictionary<string, string>> DotEnv = new(Load);

    /// <summary>The account's e-mail address (an address with an @ in it), else a placeholder.</summary>
    public static string Email => Get("AZMUD_DEV_EMAIL") ?? "player@example.com";

    public static string? Get(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : DotEnv.Value.GetValueOrDefault(name);

    private static Dictionary<string, string> Load()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, ".env");
            if (!File.Exists(file)) continue;
            foreach (var line in File.ReadAllLines(file))
            {
                var text = line.Trim();
                var eq = text.IndexOf('=');
                if (text.Length == 0 || text.StartsWith('#') || eq <= 0) continue;
                values[text[..eq].Trim()] = text[(eq + 1)..].Trim().Trim('"');
            }
            break;
        }
        return values;
    }
}
