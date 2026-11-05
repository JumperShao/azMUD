using AzMud.Core.Model;
using Avalonia.Media.Imaging;

namespace AzMud.App.Services;

/// <summary>
/// A session's icon in the sessions list (cMUD's session icons, Edit Session › Image file): an image file named by
/// <see cref="Profile.SessionIcon"/> (absolute, or relative to the session folder or to the imported cMUD session's
/// folder), else the picture an imported cMUD session folder had (<c>cmud.icon</c>). cMUD's built-in image names
/// (<c>cmudicon</c>) have no image here.
/// </summary>
public static class SessionIcons
{
    private static readonly string[] ImageExtensions = [".png", ".gif", ".jpg", ".jpeg", ".bmp", ".ico", ".webp"];

    /// <summary>The icon's image file, or null when there is none on disk.</summary>
    public static string? Resolve(Profile profile, string? icon)
    {
        foreach (var candidate in Candidates(profile, icon))
        {
            try
            {
                if (ImageExtensions.Contains(Path.GetExtension(candidate), StringComparer.OrdinalIgnoreCase) && File.Exists(candidate)) return candidate;
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { }
        }
        return null;
    }

    private static IEnumerable<string> Candidates(Profile profile, string? icon)
    {
        if (icon is { Length: > 0 })
        {
            if (Path.IsPathRooted(icon)) yield return icon;
            else
            {
                yield return Path.Combine(SessionFolders.For(profile), icon);
                if (profile.Options.GetValueOrDefault("cmud.sessionFolder") is { Length: > 0 } cmud) yield return Path.Combine(cmud, icon);
            }
        }
        if (profile.Options.GetValueOrDefault("cmud.icon") is { Length: > 0 } imported) yield return imported;
    }

    /// <summary>Loads an icon (null when it is not an image Avalonia can read).</summary>
    public static Bitmap? Load(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, 64);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException
                                       or NotSupportedException or FormatException)
        {
            return null; // not an image Avalonia can decode
        }
    }
}

/// <summary>A session's notes (cMUD's Notes tab of Edit Session): <c>azmud.notes</c>, else an imported session's description.</summary>
public static class SessionNotes
{
    public const string Key = "azmud.notes";

    public static string Get(Profile profile) =>
        profile.Options.TryGetValue(Key, out var notes) ? notes : profile.Options.GetValueOrDefault("cmud.description") ?? "";

    public static void Set(Profile profile, string notes)
    {
        notes = notes.ReplaceLineEndings("\n").TrimEnd();
        if (notes.Length == 0 && !profile.Options.ContainsKey("cmud.description")) profile.Options.Remove(Key);
        else profile.Options[Key] = notes;
    }
}
