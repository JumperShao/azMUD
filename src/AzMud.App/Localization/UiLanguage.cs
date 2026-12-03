using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AzMud.App.Localization;

/// <summary>
/// The interface language. English is the built-in fallback: a string missing from the dictionary stays as it is.
/// The dictionary maps the English UI string to its Chinese translation, so a translation can be added without
/// touching a window or a view model: the text is localized when a control is loaded and re-localized when the
/// language changes. Native menus are handled the same way; their original captions are kept because scripts
/// (#MENU paths) and the macOS pane menus still identify items by their English captions.
/// </summary>
public static class UiLanguage
{
    public const string English = "en";
    public const string Chinese = "zh-CN";

    private static readonly ConditionalWeakTable<Control, Dictionary<string, string>> VisualOriginals = new();
    private static readonly ConditionalWeakTable<NativeMenuItem, string> MenuOriginals = new();
    private static Dictionary<string, string> _chinese = new(StringComparer.Ordinal);
    private static Func<IEnumerable<Window>>? _windows;
    private static readonly HashSet<Window> KnownWindows = new();
    private static DispatcherTimer? _windowWatch;

    /// <summary>The active interface language (English until the preference is loaded).</summary>
    public static string Current { get; private set; } = English;

    /// <summary>Raised after the language changes so menus and open windows can be refreshed.</summary>
    public static event EventHandler? Changed;

    /// <summary>Loads the Chinese dictionary and the saved preference. Call before the first window is shown.</summary>
    public static void Initialize(string? code)
    {
        LoadChinese();
        Current = Normalize(code);
    }

    /// <summary>Switches the interface language; unknown values mean English.</summary>
    public static void Set(string? code)
    {
        var next = Normalize(code);
        if (next == Current) return;
        Current = next;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    private static string Normalize(string? code) =>
        string.Equals(code, Chinese, StringComparison.OrdinalIgnoreCase) ? Chinese : English;

    private static void LoadChinese()
    {
        const string name = "Localization.zh-CN.txt";
        using var stream = typeof(UiLanguage).Assembly.GetManifestResourceStream(name);
        if (stream is null) return; // a trimmed or test assembly without the resource: English fallback
        using var reader = new StreamReader(stream);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] is '#' or ';') continue;
            var at = line.IndexOf('=');
            if (at <= 0) continue;
            var english = line[..at];
            var translated = line[(at + 1)..];
            if (translated.Length > 0) result[english] = translated;
        }
        _chinese = result;
    }

    /// <summary>Translates one UI string into the active language (English strings are left alone).</summary>
    public static string T(string text) => Translate(text, Current);

    /// <summary>The Chinese translation of a string, independent of the active language (tests, tooling).</summary>
    public static bool TryChinese(string text, out string translated) => _chinese.TryGetValue(text, out translated!);

    private static string Translate(string text, string language) =>
        language == Chinese && _chinese.TryGetValue(text, out var translated) ? translated : text;

    /// <summary>
    /// Watches the application's windows so a window that opens later is localized too. The desktop lifetime owns
    /// the window list; Avalonia has no public class-level Loaded hook. Safe to call more than once.
    /// </summary>
    public static void Attach(Func<IEnumerable<Window>> windows)
    {
        _windows = windows;
        if (_windowWatch is not null) return;
        _windowWatch = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, WatchWindows);
        _windowWatch.Start();
    }

    private static void WatchWindows(object? sender, EventArgs e)
    {
        if (_windows is null) return;
        foreach (var window in _windows())
        {
            if (!KnownWindows.Add(window)) continue;
            ApplyToWindow(window);
        }
    }

    /// <summary>Localizes one control (not its children) after it has loaded.</summary>
    public static void Apply(Control control)
    {
        switch (control)
        {
            case TextBlock text:
                Localize(control, "Text", text.Text, value => text.Text = value);
                break;
            case MenuItem item when item.Header is string header:
                Localize(control, "Header", header, value => item.Header = value);
                break;
            case TabItem tab when tab.Header is string header:
                Localize(control, "Header", header, value => tab.Header = value);
                break;
            case TextBox box:
                Localize(control, "Placeholder", box.PlaceholderText, value => box.PlaceholderText = value);
                break;
            case Window window:
                Localize(control, "Title", window.Title, value => window.Title = value);
                break;
            case ContentControl content when content.Content is string caption:
                Localize(control, "Content", caption, value => content.Content = value);
                break;
        }

        if (ToolTip.GetTip(control) is string tip)
            Localize(control, "ToolTip", tip, value => ToolTip.SetTip(control, value));
    }

    /// <summary>Re-localizes every open window and its menu bar after a language change.</summary>
    public static void ApplyToOpenWindows()
    {
        if (_windows is null) return;
        foreach (var window in _windows())
        {
            KnownWindows.Add(window);
            ApplyToWindow(window);
        }
    }

    private static void ApplyToWindow(Window window)
    {
        Apply(window);
        foreach (var control in window.GetVisualDescendants().OfType<Control>()) Apply(control);
        if (NativeMenu.GetMenu(window) is { } menu) Localize(menu);
    }

    /// <summary>Localizes a native menu (also on Windows/Linux, where it is rendered in the window).</summary>
    public static void Localize(NativeMenu? menu)
    {
        if (menu is null) return;
        foreach (var item in menu.Items.OfType<NativeMenuItem>())
        {
            if (item.Header is string header)
            {
                var original = MenuOriginals.GetValue(item, _ => header);
                item.Header = T(original);
            }
            if (item.Menu is { } submenu) Localize(submenu);
        }
    }

    /// <summary>The English caption a native menu item was built with (scripts use those in #MENU paths).</summary>
    public static string? OriginalHeader(NativeMenuItem item) =>
        MenuOriginals.TryGetValue(item, out var original) ? original : item.Header as string;

    /// <summary>Compares a native menu item's original caption, regardless of the active language.</summary>
    public static bool IsHeader(NativeMenuItem item, string english) =>
        string.Equals(OriginalHeader(item), english, StringComparison.Ordinal);

    private static void Localize(Control control, string property, string? value, Action<string> set)
    {
        if (string.IsNullOrEmpty(value)) return;
        var store = VisualOriginals.GetValue(control, _ => new Dictionary<string, string>(StringComparer.Ordinal));
        // A binding can replace the text after it was localized. Treat such a value as the new original, but keep
        // the stored original when the current value is just its translation in either language (a language switch).
        if (!store.TryGetValue(property, out var original)
            || (!string.Equals(value, original, StringComparison.Ordinal)
                && !string.Equals(value, Translate(original, Chinese), StringComparison.Ordinal)))
            original = value;
        store[property] = original;
        var translated = T(original);
        if (!string.Equals(value, translated, StringComparison.Ordinal)) set(translated);
    }
}
