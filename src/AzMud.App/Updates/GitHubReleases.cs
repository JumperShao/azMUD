using System.Net.Http.Headers;
using System.Text.Json;

namespace AzMud.App.Updates;

/// <summary>A file attached to a release: its name, where to download it, its size and (when GitHub gives one) its SHA-256.</summary>
public sealed record ReleaseAsset(string Name, Uri DownloadUrl, long Size, string? Sha256);

/// <summary>A published release: its version, its page and its files.</summary>
public sealed record GitHubRelease(ReleaseVersion Version, string Tag, Uri? Page, IReadOnlyList<ReleaseAsset> Assets)
{
    public ReleaseAsset? Asset(string name) => Assets.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// The latest release of azMUD on GitHub (<c>GET /repos/{owner}/{repo}/releases/latest</c>: the newest release that is not
/// a draft or a pre-release). Anonymous requests: GitHub allows 60 an hour from one address, and azMUD makes one at
/// start-up and one every few hours.
/// </summary>
public static class GitHubReleases
{
    /// <summary>The repository azMUD's releases are published in.</summary>
    public const string Repository = "peter-dolkens/azMUD";

    public static Uri LatestUrl { get; } = new($"https://api.github.com/repos/{Repository}/releases/latest");

    /// <summary>The releases page, for a download by hand.</summary>
    public static Uri ReleasesPage { get; } = new($"https://github.com/{Repository}/releases/latest");

    /// <summary>
    /// The latest release, or null when there is none to read: no network, GitHub unavailable, the repository private or
    /// without releases, a tag that is not a version. Never throws for those; cancellation does throw.
    /// </summary>
    public static async Task<GitHubRelease?> LatestAsync(HttpClient http, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            await using var body = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: cancel).ConfigureAwait(false);
            return Parse(json.RootElement);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException
                                       || (ex is TaskCanceledException && !cancel.IsCancellationRequested))
        {
            return null; // offline, refused, timed out (HttpClient.Timeout), unreadable
        }
    }

    /// <summary>A release from the GitHub API's JSON; null for a draft, a pre-release or a tag that is not a version.</summary>
    public static GitHubRelease? Parse(JsonElement release)
    {
        if (release.ValueKind != JsonValueKind.Object) return null;
        if (Bool(release, "draft") || Bool(release, "prerelease")) return null;
        var tag = Text(release, "tag_name");
        if (ReleaseVersion.Parse(tag) is not { IsPrerelease: false } version) return null;
        var assets = new List<ReleaseAsset>();
        if (release.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in list.EnumerateArray())
            {
                var name = Text(a, "name");
                if (name is null || !Uri.TryCreate(Text(a, "browser_download_url"), UriKind.Absolute, out var url)) continue;
                if (url.Scheme != Uri.UriSchemeHttps) continue;
                var size = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
                // GitHub's digest: "sha256:<hex>" (assets uploaded since mid-2025).
                var digest = Text(a, "digest");
                var sha = digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..].ToLowerInvariant() : null;
                assets.Add(new ReleaseAsset(name, url, size, sha));
            }
        }
        Uri.TryCreate(Text(release, "html_url"), UriKind.Absolute, out var page);
        return new GitHubRelease(version, tag!, page, assets);
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
