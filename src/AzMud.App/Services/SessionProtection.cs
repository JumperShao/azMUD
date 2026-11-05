using AzMud.Core.Model;

namespace AzMud.App.Services;

/// <summary>What a protected session is being unlocked for.</summary>
public enum SessionAccess
{
    /// <summary>Connecting or opening it offline.</summary>
    Open,
    /// <summary>Showing its properties in the sessions list.</summary>
    Edit,
}

/// <summary>
/// The system's own check that the person at the computer is its user: Touch ID or the login password on macOS
/// (<see cref="MacLocalAuthentication"/>).
/// </summary>
public interface ISystemAuthenticator
{
    /// <summary>How the check is named in the sessions list ("Touch ID or your Mac's password").</summary>
    string Name { get; }

    /// <summary>
    /// Asks the user to authenticate, saying <paramref name="reason"/>: true when they did, false when they failed or
    /// cancelled, null when the system cannot ask (no Touch ID and no password set, or not available), so the session's
    /// own password is asked instead.
    /// </summary>
    Task<bool?> AuthenticateAsync(string reason);
}

/// <summary>
/// cMUD's "Prompt for password" (Edit Session › Character): "When a password is set for this session, enabling this
/// option will require that the password be entered into a popup window before this session can be edited or opened."
/// The switch is the profile's <see cref="Key"/> option (cMUD's <c>PromptPass</c> in <c>sessions.db</c>). On macOS the
/// check is Touch ID or the Mac's password (<see cref="ISystemAuthenticator"/>); without one, the session's password is
/// typed into a popup, as in cMUD. A session without a password is not protected, as cMUD says.
/// </summary>
public static class SessionProtection
{
    public const string Key = "azmud.promptPassword";

    /// <summary>"Prompt for password" is on.</summary>
    public static bool IsEnabled(Profile profile) => profile.Options.TryGetValue(Key, out var v) && v is "1" or "true";

    public static void SetEnabled(Profile profile, bool on)
    {
        if (on) profile.Options[Key] = "1";
        else profile.Options.Remove(Key);
    }

    /// <summary>The session asks before it is opened or edited: the switch is on and it has a password.</summary>
    public static bool IsProtected(Profile profile, string? password) => IsEnabled(profile) && !string.IsNullOrEmpty(password);

    /// <summary>
    /// Asks for the session (Touch ID or the system password when <paramref name="system"/> can ask, else the session's
    /// password in <paramref name="askPassword"/>); true when it may be opened or edited. An unprotected session is allowed
    /// without asking.
    /// </summary>
    public static async Task<bool> UnlockAsync(Profile profile, string? password, SessionAccess access, ISystemAuthenticator? system,
        Func<string, Task<string?>>? askPassword)
    {
        if (!IsProtected(profile, password)) return true;
        var what = access == SessionAccess.Open ? "open" : "edit";
        if (system is not null && await system.AuthenticateAsync($"{what} the session “{profile.Name}”") is { } authenticated)
            return authenticated;
        if (askPassword is null) return false;
        var typed = await askPassword($"“{profile.Name}” is protected. Enter its password to {what} it:");
        return typed is not null && string.Equals(typed, password, StringComparison.Ordinal);
    }
}
