using AzMud.App.Docking;
using AzMud.Core.Model;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's child windows: #MAKEWINDOW's options on the dock system (an internal window docks at an edge, a window with a
/// position or size floats there, <c>title</c>, <c>scrolling</c>, <c>persistant</c>, <c>force</c>), and a capture
/// window's Window Options (its own command line and status bar, scrollback, word wrap and timestamps), kept per window
/// name in the profile.
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>The profile option that turns a window's command line on (<c>azmud.window.&lt;name&gt;.commandline</c>).</summary>
    public static string WindowOptionKey(string window, string option) => $"azmud.window.{window.Trim().ToLowerInvariant()}.{option}";

    /// <summary>
    /// #MAKEWINDOW name open [options] (and #WINDOW's implicit open): creates the window if needed and places it as the
    /// options say. A persistant window that has a remembered place (the saved layout, or where it was when it closed)
    /// keeps it unless <c>force</c> is given; other windows go where the options say each time.
    /// </summary>
    public void OpenWindow(string window, IReadOnlyDictionary<string, string> options)
    {
        var name = window.Trim();
        if (name.Length == 0) return;
        var parsed = MakeWindowOptions.Parse(options);
        var remembered = Layout.HasRememberedPlace(name);
        WindowText(name, null);
        if (FindNamedWindow(name) is not { } named) return;
        if (parsed.Scrolling is { } scrolling) named.IsScrolling = scrolling;
        var keep = parsed.Persistent && !parsed.Force && remembered;
        var font = Display.OutputFontSize > 0 ? Display.OutputFontSize : 13;
        Layout.ApplyWindowOptions(named, parsed, keepPlace: keep, charWidth: font * 0.6, charHeight: font * 1.3);
    }

    /// <summary>
    /// Sets up a new named window: its command line (into the session) and status bar, and its other Window Options
    /// (scrollback, word wrap, timestamps), from the profile's options.
    /// </summary>
    private void ConfigureNamedWindow(NamedWindowViewModel window)
    {
        window.Submit = SubmitFromWindow;
        window.Status = StatusStrip;
        window.Images = InlineImages;
        window.EditOptions = EditWindowOptionsAsync;
        if (_session?.Profile is { } profile)
        {
            string? Option(string option) => profile.Options.GetValueOrDefault(WindowOptionKey(window.Name, option));
            window.HasCommandLine = Option("commandline") == "1";
            window.HasStatusBar = Option("statusbar") == "1";
            window.WordWrap = Option("wordwrap") != "0";
            window.ScrollbackLines = int.TryParse(Option("scrollback"), out var lines) && lines > 0 ? lines : 0;
            window.Timestamps = Option("timestamps") switch { "1" => "1", "0" => "0", _ => "" };
        }
        ApplyWindowScrollback(window);
        ApplyWindowDisplay(window);
        window.OptionsChanged += SaveWindowOptions;
    }

    /// <summary>The lines a window keeps: its own (Window Options), else the session's child-window scrollback (<c>MemChild</c>).</summary>
    private void ApplyWindowScrollback(NamedWindowViewModel window) =>
        window.Output.Capacity = window.ScrollbackLines > 0 ? window.ScrollbackLines : Shell.Prefs.GetInt("MemChild", _session?.Profile);

    /// <summary>Window Options…: the window's options in a dialog; Save applies and keeps them, Cancel changes nothing.</summary>
    internal async Task EditWindowOptionsAsync(NamedWindowViewModel window)
    {
        var options = new WindowOptionsViewModel(window, Shell.Prefs.GetInt("MemChild", _session?.Profile));
        await Shell.Windows.ShowWindowOptionsAsync(options);
        if (!options.Saved || FindNamedWindow(window.Name) is not { } open || !ReferenceEquals(open, window)) return;
        ApplyWindowScrollback(window);
        ApplyWindowDisplay(window);
        window.RaiseOptionsChanged();
    }

    /// <summary>A window's Window Options changed: kept in the profile for the next time it opens.</summary>
    private void SaveWindowOptions(NamedWindowViewModel window)
    {
        if (_session?.Profile is not { } profile) return;
        Set(WindowOptionKey(window.Name, "commandline"), window.HasCommandLine ? "1" : null);
        Set(WindowOptionKey(window.Name, "statusbar"), window.HasStatusBar ? "1" : null);
        Set(WindowOptionKey(window.Name, "wordwrap"), window.WordWrap ? null : "0");
        Set(WindowOptionKey(window.Name, "scrollback"), window.ScrollbackLines > 0 ? window.ScrollbackLines.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
        Set(WindowOptionKey(window.Name, "timestamps"), window.Timestamps.Length > 0 ? window.Timestamps : null);
        Shell.Library.MarkDirty(profile);

        void Set(string key, string? value)
        {
            if (value is not null) profile.Options[key] = value;
            else profile.Options.Remove(key);
        }
    }

    /// <summary>A line typed in a named window's own command line: run in the session as though typed in the main one.</summary>
    private void SubmitFromWindow(NamedWindowViewModel window, string text)
    {
        if (Shell.Preferences.ScrollToEndOnInput) window.Output.RequestScrollToEnd();
        SubmitInput(text);
    }
}
