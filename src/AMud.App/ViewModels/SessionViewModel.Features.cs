using System.ComponentModel;
using System.Globalization;
using AMud.App.Controls;
using AMud.App.Scripting;
using AMud.App.Services;
using AMud.App.Session;
using AMud.App.Sound;
using AMud.Client;
using AMud.Client.Mxp;
using AMud.Core.Model;
using AMud.Core.Text;
using AMud.Import;
using AMud.Lua;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// The script-facing features of a session tab: #FREEZE, #WRAP, #IMAGE, #STYLE, %iconstate, the Lua command line,
/// packages (#LOAD/#UNLOAD/%packages), sounds, the debugger hooks, the clicked-line state and %pref.
/// </summary>
public sealed partial class SessionViewModel
{
    private SoundManager? _sound;
    private ClientSession? _featureClient;
    private SessionScripting? _featureScripting;
    private bool _wrapSetByScript;
    private CancellationTokenSource? _imageLoad;
    private FontFamily? _fontOverride;
    private double? _fontSizeOverride;
    private bool _displaySubscribed;

    // ------------------------------------------------------------------ #FREEZE, #WRAP

    /// <summary>#FREEZE (View › Freeze Output): the output stays still, split, while text keeps arriving.</summary>
    [ObservableProperty] public partial bool IsFrozen { get; set; }

    public void SetFrozen(bool frozen) => IsFrozen = frozen;

    [RelayCommand]
    private void ToggleFreeze() => IsFrozen = !IsFrozen;

    /// <summary>#WRAP: word wrap on or off.</summary>
    [ObservableProperty] public partial bool WordWrap { get; set; } = true;

    /// <summary>The wrap column (0 = the window width): the preferences' unless #WRAP col set one.</summary>
    [ObservableProperty] public partial int WrapColumn { get; set; }

    /// <summary>#WRAP [column]: turns word wrap on or off; a column wraps there instead of at the window width.</summary>
    public void SetWordWrap(bool enabled, int column)
    {
        _wrapSetByScript = true;
        WordWrap = enabled;
        WrapColumn = enabled ? Math.Max(0, column) : WrapColumn;
    }

    // ------------------------------------------------------------------ Lua command line (Ctrl-`)

    /// <summary>The command line runs Lua (cMUD's Ctrl-`), shown by the "Lua" badge and the command line's colour.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InputWatermark))]
    public partial bool IsLuaMode { get; set; }

    public string InputWatermark => IsLuaMode ? $"Lua — Enter runs it, an expression prints its value; Ctrl+` returns to zScript" : Input.Watermark;

    [RelayCommand]
    private void ToggleLuaMode() => IsLuaMode = !IsLuaMode;

    private void SubmitLua(string text)
    {
        Output.Append(new StyledLine("lua> " + text, LocalStyle) { IsLocal = true });
        if (Client?.Scripting is not { } scripting)
        {
            LocalLine("Lua is not available in this session.", error: true);
            return;
        }
        try { scripting.Lua.ExecuteCommandLine(text); }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            LocalLine($"Lua: {ex.Message}", error: true);
        }
    }

    // ------------------------------------------------------------------ #IMAGE, MXP <IMAGE>

    /// <summary>The image shown in the image pane (#IMAGE, MXP &lt;IMAGE&gt;), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsImageVisible))]
    public partial Bitmap? Image { get; set; }

    public bool IsImageVisible => Image is not null;

    [ObservableProperty] public partial string ImageCaption { get; set; } = "";

    /// <summary>#IMAGE file (or an MXP image URL): loads the image in the background and shows it; null closes the pane.</summary>
    public void ShowImage(string? source) => _ = ShowImageAsync(source);

    /// <summary>As <see cref="ShowImage"/>; completes when the image is shown (or failed).</summary>
    public async Task<bool> ShowImageAsync(string? source)
    {
        _imageLoad?.Cancel();
        if (string.IsNullOrWhiteSpace(source))
        {
            CloseImage();
            return true;
        }
        var cts = _imageLoad = new CancellationTokenSource();
        try
        {
            var bitmap = await ImageLoader.LoadAsync(source.Trim(), cts.Token);
            if (cts.IsCancellationRequested)
            {
                bitmap.Dispose();
                return false;
            }
            var old = Image;
            Image = bitmap;
            ImageCaption = Uri.TryCreate(source, UriKind.Absolute, out var u) && !u.IsFile ? u.ToString() : Path.GetFileName(source);
            old?.Dispose();
            return true;
        }
        catch (ImageLoadException ex)
        {
            if (!cts.IsCancellationRequested) StatusText = ex.Message;
            return false;
        }
    }

    [RelayCommand]
    private void CloseImage()
    {
        _imageLoad?.Cancel();
        var old = Image;
        Image = null;
        ImageCaption = "";
        old?.Dispose();
    }

    private void OnMxpTag(object? sender, MxpTagEventArgs tag)
    {
        if (tag.Tag != "IMAGE") return;
        var name = tag["FNAME"] ?? tag["fname"] ?? tag.Attributes.FirstOrDefault(a => a.Key.Equals("fname", StringComparison.OrdinalIgnoreCase)).Value;
        var url = tag.Attributes.FirstOrDefault(a => a.Key.Equals("url", StringComparison.OrdinalIgnoreCase)).Value;
        if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(url)) return;
        string source;
        if (!string.IsNullOrWhiteSpace(url))
            source = string.IsNullOrWhiteSpace(name) ? url : url.TrimEnd('/') + "/" + name.TrimStart('/');
        else
        {
            var folder = ProfileDirectory;
            source = Path.IsPathRooted(name!) ? name! : Path.Combine(folder, "images", name!);
            if (!File.Exists(source)) source = Path.Combine(folder, name!);
        }
        ShowImage(source);
    }

    // ------------------------------------------------------------------ #STYLE

    /// <summary>#STYLE 0: the output's text colour, or null for the theme's.</summary>
    [ObservableProperty] public partial IBrush? OutputForeground { get; set; }

    /// <summary>#STYLE 0: the output's background, or null for the theme's.</summary>
    [ObservableProperty] public partial IBrush? OutputBackground { get; set; }

    /// <summary>#STYLE 4: the colour of links, or null for the theme's.</summary>
    [ObservableProperty] public partial IBrush? LinkForeground { get; set; }

    /// <summary>The output font: the preferences' unless #STYLE 0 font: set one.</summary>
    public FontFamily OutputFont => _fontOverride ?? Display.OutputFont;

    public double OutputFontSize => _fontSizeOverride ?? Display.OutputFontSize;

    /// <summary>#STYLE 3: the timestamp style (kept for when the output shows timestamps).</summary>
    public TextStyle TimestampStyle { get; private set; } = TextStyle.Default;

    /// <summary>
    /// #STYLE n: 0 the session text (colours, font, size), 1 aMUD's information messages, 2 the command echo, 3 timestamps,
    /// 4 links. Colours are names or #RRGGBB.
    /// </summary>
    public void SetSystemStyle(int style, IReadOnlyDictionary<string, string> definition)
    {
        var fore = Color(definition, "fore");
        var back = Color(definition, "back");
        var attributes = TextAttributes.None;
        if (definition.ContainsKey("bold")) attributes |= TextAttributes.Bold;
        if (definition.ContainsKey("italic")) attributes |= TextAttributes.Italic;
        if (definition.ContainsKey("underlined") || definition.ContainsKey("underline")) attributes |= TextAttributes.Underline;
        TextStyle Styled(TextStyle current) => new(fore is { } f ? new RgbColor(f.R, f.G, f.B) : current.Foreground,
            back is { } b ? new RgbColor(b.R, b.G, b.B) : current.Background, attributes == TextAttributes.None ? current.Attributes : attributes);
        switch (style)
        {
            case 0:
                if (fore is { } f0) OutputForeground = new SolidColorBrush(f0);
                if (back is { } b0) OutputBackground = new SolidColorBrush(b0);
                if (definition.TryGetValue("font", out var font) && font.Trim().Length > 0) _fontOverride = new FontFamily(font.Trim());
                if (definition.TryGetValue("size", out var size) && double.TryParse(size, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s is >= 4 and <= 96)
                    _fontSizeOverride = s;
                OnPropertyChanged(nameof(OutputFont));
                OnPropertyChanged(nameof(OutputFontSize));
                break;
            case 1:
                LocalStyle = Styled(LocalStyle);
                break;
            case 2:
                if (Client?.Client is { } c) c.Options.LocalEchoStyle = Styled(c.Options.LocalEchoStyle);
                break;
            case 3:
                TimestampStyle = Styled(TimestampStyle);
                break;
            case 4:
                if (fore is { } f4) LinkForeground = new SolidColorBrush(f4);
                break;
        }
    }

    private static Color? Color(IReadOnlyDictionary<string, string> definition, string key) =>
        definition.TryGetValue(key, out var value) ? StatusStripViewModel.ParseColor(value) : null;

    private void OnDisplayChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DisplaySettings.OutputFont)) OnPropertyChanged(nameof(OutputFont));
        else if (e.PropertyName == nameof(DisplaySettings.OutputFontSize)) OnPropertyChanged(nameof(OutputFontSize));
    }

    /// <summary>Follows the shared display settings (fonts) for <see cref="OutputFont"/>.</summary>
    internal void SubscribeDisplay()
    {
        if (_displaySubscribed) return;
        _displaySubscribed = true;
        Display.PropertyChanged += OnDisplayChanged;
    }

    // ------------------------------------------------------------------ %iconstate

    /// <summary>%iconstate: 1 normal, 2 green, 3 red, 4 yellow (shown on the tab and the window icon).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIconState), nameof(IconStateBrush))]
    public partial int IconState { get; set; } = 1;

    public bool HasIconState => IconState is >= 2 and <= 4;

    public IBrush IconStateBrush => IconState switch
    {
        2 => Brushes.LimeGreen,
        3 => Brushes.Red,
        4 => Brushes.Gold,
        _ => Brushes.Transparent,
    };

    // ------------------------------------------------------------------ mouse and menu state (%selected, %selline...)

    /// <summary>The last right-click in the output (set by the view).</summary>
    public OutputClick? LastClick { get; set; }

    /// <summary>Reads the selection of the output or the command line (set by the view).</summary>
    public Func<string>? SelectedTextProvider { get; set; }

    /// <summary>%caption: the caption of the menu item (or link) whose command runs.</summary>
    public string MenuCaption { get; set; } = "";

    // ------------------------------------------------------------------ %autohide

    /// <summary>
    /// %autohide(window, state): 1 shown, 0 hidden, -1 shown for a few seconds. For a named window (its tab) or the
    /// mapper panel; null for other windows.
    /// </summary>
    public int? AutoHide(string window, int? state)
    {
        var name = window.Trim();
        if (name.Equals("mapper", StringComparison.OrdinalIgnoreCase) || name.Equals("map", StringComparison.OrdinalIgnoreCase))
        {
            var previous = Display.IsMapperDocked ? 1 : 0;
            if (state is { } s) Display.IsMapperDocked = s != 0;
            if (state == -1) _ = HideLater(() => Display.IsMapperDocked = false);
            return previous;
        }
        if (FindNamedWindow(name) is not { } named) return null;
        var was = named.IsHidden ? 0 : 1;
        if (state is { } st)
        {
            named.IsHidden = st == 0;
            if (st == -1) _ = HideLater(() => named.IsHidden = true);
            if (named.IsHidden && ReferenceEquals(SelectedNamedWindow, named))
                SelectedNamedWindow = NamedWindows.FirstOrDefault(w => !w.IsHidden);
            else if (!named.IsHidden) SelectedNamedWindow = named;
            OnPropertyChanged(nameof(HasNamedWindows));
        }
        return was;
    }

    private static async Task HideLater(Action hide)
    {
        await Task.Delay(TimeSpan.FromSeconds(3));
        hide();
    }

    // ------------------------------------------------------------------ %pref (the UI's preferences)

    /// <summary>
    /// %pref for the preferences the UI owns: <c>OutputFontName</c>, <c>OutputFontSize</c>, <c>ScrollBack</c>
    /// (scrollback lines), <c>SplitScroll</c>, <c>KeepSelected</c>, <c>KeypadNav</c>, <c>HistorySize</c> and
    /// <c>ScrollOnInput</c> (app-wide). Returns the previous value, or null for other ids.
    /// </summary>
    public string? Preference(string id, string? value)
    {
        var p = Shell.Preferences;
        static string B(bool b) => b ? "1" : "0";
        bool True() => value is "1" || value?.Equals("true", StringComparison.OrdinalIgnoreCase) == true || value?.Equals("yes", StringComparison.OrdinalIgnoreCase) == true;
        int? Int() => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
        string previous;
        switch (id.Trim().ToLowerInvariant())
        {
            case "outputfontname" or "fontname":
                previous = p.FontFamily;
                if (!string.IsNullOrWhiteSpace(value)) p.FontFamily = value.Trim();
                break;
            case "outputfontsize" or "fontsize":
                previous = p.FontSize.ToString(CultureInfo.InvariantCulture);
                if (Int() is { } size) p.FontSize = Math.Clamp(size, 6, 48);
                break;
            case "scrollback" or "scrollbacklines" or "buffersize":
                previous = p.ScrollbackLines.ToString(CultureInfo.InvariantCulture);
                if (Int() is { } lines) p.ScrollbackLines = Math.Clamp(lines, 100, 1_000_000);
                break;
            case "splitscroll" or "splitscrollback":
                previous = B(p.SplitScrollback);
                if (value is not null) p.SplitScrollback = True();
                break;
            case "keepselected" or "keepinput":
                previous = B(p.KeepInputSelected);
                if (value is not null) p.KeepInputSelected = True();
                break;
            case "keypadnav" or "keypad":
                previous = B(p.KeypadNavigation);
                if (value is not null) p.KeypadNavigation = True();
                break;
            case "historysize" or "cmdhistory":
                previous = p.HistorySize.ToString(CultureInfo.InvariantCulture);
                if (Int() is { } history) p.HistorySize = Math.Clamp(history, 10, 100_000);
                break;
            case "scrolloninput" or "scrollonenter" or "scrolltoendoninput":
                previous = B(p.ScrollToEndOnInput);
                if (value is not null) p.ScrollToEndOnInput = True();
                break;
            default:
                return null;
        }
        if (value is not null) Shell.PreferencesChangedByScript();
        return previous;
    }

    // ------------------------------------------------------------------ packages (#LOAD, #UNLOAD, %packages)

    /// <summary>
    /// #LOAD: loads a package into the session as a module and adds it to the profile's package list. zScript resolves
    /// the name in its data folder; when there is no such file, a library package of that name
    /// (<c>~/.aMUD/packages/&lt;name&gt;/</c>) is loaded instead and listed by name.
    /// </summary>
    public bool LoadPackage(string path)
    {
        if (_session?.Profile is not { } profile) return false;
        var entry = Path.GetFullPath(path, ProfileDirectory);
        if (!File.Exists(entry) && PackageLibrary.Default.Find(PackageLoader.NameOf(entry)) is { } library) entry = library.Name;
        try { PackageLoader.Load(profile, entry, ProfileDirectory); }
        catch (SettingsImportException ex)
        {
            StatusText = $"Package not loaded: {ex.Message}";
            return false;
        }
        PackageLoader.SetPaths(profile, [.. PackageLoader.GetPaths(profile), entry]);
        OnSettingsChanged(null);
        return true;
    }

    /// <summary>#UNLOAD: removes a loaded package (and takes it off the profile's package list).</summary>
    public bool UnloadPackage(string name)
    {
        if (_session?.Profile is not { } profile) return false;
        var module = PackageLoader.Loaded(profile).FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        var file = module?.GetExtension(PackageLoader.PackageExtension);
        if (!PackageLoader.Unload(profile, name)) return false;
        PackageLoader.SetPaths(profile, PackageLoader.GetPaths(profile).Where(p =>
            !string.Equals(p, file, StringComparison.OrdinalIgnoreCase) && !string.Equals(PackageLoader.NameOf(p), name, StringComparison.OrdinalIgnoreCase)));
        OnSettingsChanged(null);
        return true;
    }

    /// <summary>%packages: the enabled packages of this session.</summary>
    public IReadOnlyList<string> GetPackages() =>
        _session?.Profile is { } profile ? PackageLoader.Loaded(profile).Where(c => c.Enabled).Select(c => c.Name).ToList() : [];

    /// <summary>%packages(window, list): enables the loaded packages in the list and disables the others.</summary>
    public bool SetPackages(IReadOnlyList<string> packages)
    {
        if (_session?.Profile is not { } profile) return false;
        foreach (var module in PackageLoader.Loaded(profile))
            module.Enabled = packages.Contains(module.Name, StringComparer.OrdinalIgnoreCase);
        OnSettingsChanged(null);
        return true;
    }

    // ------------------------------------------------------------------ debugger and help

    /// <summary>#DEBUG: shows (true), hides (false) or toggles (null) the script debugger.</summary>
    public void ShowDebugger(bool? show)
    {
        var visible = show ?? !Debugger.IsVisible;
        if (visible)
        {
            Debugger.IsEnabled = true;
            Shell.Windows.ShowDebugger(Debugger);
        }
        else Shell.Windows.CloseDebugger(Debugger);
    }

    [RelayCommand]
    private void OpenDebugger() => ShowDebugger(true);

    /// <summary>#DEBUG message / #WATCH: a line in the debugger ("-" is a separator).</summary>
    public void DebugMessage(string text)
    {
        if (text.Trim() == "-") Debugger.AddSeparator();
        else Debugger.Add(IsWatchText(text) ? DebugKind.Watch : DebugKind.Message, text);
    }

    /// <summary>#WATCH changes arrive as "expression = value" with a variable, function or expression on the left.</summary>
    private static bool IsWatchText(string text)
    {
        var eq = text.IndexOf(" = ", StringComparison.Ordinal);
        return eq > 0 && text[0] is '@' or '%' or '(' or '$';
    }

    /// <summary>#HELP: the command reference on a topic.</summary>
    public bool ShowHelp(string? topic) => Shell.ShowHelp(topic);

    // ------------------------------------------------------------------ attach / detach

    /// <summary>The session folder (sounds, images, maps and package files relative to it; see <see cref="SessionPaths"/>).</summary>
    internal string ProfileDirectory =>
        Client?.Scripting?.ProfileDirectory
        ?? SessionScripting.ProfileDirectoryFor((Shell.SessionFactory as ClientSessionFactory)?.DataDirectory ?? AppPaths.Home,
            _session?.Profile ?? new Profile());

    private void AttachFeatures(ClientMudSession client)
    {
        SubscribeDisplay();
        var c = client.Client;
        _featureClient = c;
        _sound = new SoundManager(Shell.SoundPlayer, new SessionPaths(ProfileDirectory).Sounds)
        {
            Muted = client.Profile.Options.TryGetValue(SoundOptionKey, out var sound) && sound is "0" or "off",
        };
        OnPropertyChanged(nameof(SoundsOn));
        _sound.Problem += OnSoundProblem;
        c.SoundRequested += OnSoundRequested;
        c.MediaRequested += OnMediaRequested;
        c.MediaCommand += OnMediaCommand;
        c.Bell += OnBell;
        c.MxpTagReceived += OnMxpTag;
        c.Triggers.Fired += OnTriggerFired;
        if (client.Scripting is { } scripting)
        {
            _featureScripting = scripting;
            scripting.ZScript.Diagnostic += OnZScriptDiagnostic;
            scripting.Lua.ScriptError += OnLuaError;
        }
        foreach (var problem in PackageLoader.LoadAll(client.Profile, ProfileDirectory)) LocalLine(problem, error: true);
        if (PackageLoader.Loaded(client.Profile).Any()) client.NotifySettingsChanged();
    }

    private void DetachFeatures()
    {
        if (_featureClient is { } c)
        {
            c.SoundRequested -= OnSoundRequested;
            c.MediaRequested -= OnMediaRequested;
            c.MediaCommand -= OnMediaCommand;
            c.Bell -= OnBell;
            c.MxpTagReceived -= OnMxpTag;
            c.Triggers.Fired -= OnTriggerFired;
        }
        _featureClient = null;
        if (_featureScripting is { } s)
        {
            s.ZScript.Diagnostic -= OnZScriptDiagnostic;
            s.Lua.ScriptError -= OnLuaError;
        }
        _featureScripting = null;
        if (_sound is { } sound)
        {
            sound.Problem -= OnSoundProblem;
            sound.Dispose();
        }
        _sound = null;
        CloseImage();
        IsLuaMode = false;
        IsFrozen = false;
    }

    /// <summary>The session's sounds (MSP/MXP, #PLAY, #BEEP), or null without a client session.</summary>
    public SoundManager? Sound => _sound;

    /// <summary><see cref="Profile.Options"/> key: "0" turns the profile's sounds off (View › Sounds).</summary>
    public const string SoundOptionKey = "amud.sounds";

    /// <summary>View › Sounds: the session plays MSP/MXP sounds, #PLAY and beeps.</summary>
    public bool SoundsOn => _sound is { Muted: false };

    [RelayCommand]
    private void ToggleSounds()
    {
        if (_sound is null || _session is null) return;
        _sound.Muted = !_sound.Muted;
        if (_sound.Muted)
        {
            _sound.StopAll();
            _session.Profile.Options[SoundOptionKey] = "0";
        }
        else _session.Profile.Options.Remove(SoundOptionKey);
        OnPropertyChanged(nameof(SoundsOn));
    }

    private void OnSoundRequested(object? sender, string? path) => _sound?.PlayFile(path, ProfileDirectory);

    private void OnMediaRequested(object? sender, MediaRequest request)
    {
        if (_sound is { } sound) _ = sound.HandleAsync(request);
    }

    private void OnMediaCommand(object? sender, string command) => _sound?.Command(command);

    private void OnBell(object? sender, EventArgs e) => _sound?.Beep();

    private void OnSoundProblem(string message) => Dispatcher.UIThread.Post(() => StatusText = message);

    private void OnTriggerFired(AMud.Core.Model.Trigger trigger, int state, IReadOnlyList<string> captures)
    {
        if (!Debugger.IsEnabled || !Debugger.ShowTriggers) return;
        var name = trigger.Name is { Length: > 0 } id ? $"{id} ({trigger.Pattern})" : trigger.Pattern;
        var where = trigger.Parent is { IsRoot: false } cls ? $" in {cls.Name}" : "";
        var args = captures.Count > 1 ? "  " + string.Join("  ", captures.Skip(1).Select((v, i) => $"%{i + 1}={v}")) : "";
        Debugger.Add(DebugKind.Trigger, $"{name}{where}{(state > 0 ? $" state {state}" : "")} fired on \"{captures.FirstOrDefault()}\"{args}");
    }

    private void OnZScriptDiagnostic(string message) => Debugger.Add(DebugKind.Error, message);

    private void OnLuaError(object? sender, LuaScriptError error) => Debugger.Add(DebugKind.Error, error.FormattedMessage);
}
