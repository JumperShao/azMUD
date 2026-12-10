using System.ComponentModel;
using System.Globalization;
using System.Security;
using AzMud.App.Controls;
using AzMud.App.Scripting;
using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.App.Sound;
using AzMud.Client;
using AzMud.Client.Mxp;
using AzMud.Core.Model;
using AzMud.Core.Text;
using AzMud.Import;
using AzMud.Lua;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The script-facing features of a session tab: #FREEZE, #WRAP, #IMAGE, #STYLE, %iconstate, the Lua command line,
/// packages (#LOAD/#UNLOAD/%packages), sounds, the debugger hooks, the clicked-line state and %pref.
/// </summary>
public sealed partial class SessionViewModel
{
    private SoundManager? _sound;
    private ClientSession? _featureClient;
    private SessionScripting? _featureScripting;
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

    /// <summary>The wrap column (0 = the window width): the preferences' (AutoWrap, WrapCol) until #WRAP col sets one.</summary>
    [ObservableProperty] public partial int WrapColumn { get; set; }

    /// <summary>#WRAP [column]: turns word wrap on or off; a column wraps there instead of at the window width.</summary>
    public void SetWordWrap(bool enabled, int column)
    {
        WordWrap = enabled;
        WrapColumn = enabled ? Math.Max(0, column) : WrapColumn;
    }

    // ------------------------------------------------------------------ Lua command line (Ctrl-`)

    /// <summary>The command line runs Lua (cMUD's Ctrl-`), shown by the "Lua" badge and the command line's colour.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InputWatermark))]
    public partial bool IsLuaMode { get; set; }

    public string InputWatermark => IsLuaMode ? $"Lua — Enter runs it, an expression prints its value; Ctrl+` returns to zScript"
        : !IsParsing && !Input.IsPasswordMode ? "Parsing is off: lines go to the MUD as typed — Ctrl+R turns it on" : Input.Watermark;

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

    /// <summary>#SHOWPIC file: loads the image and shows it in its own floating window; no file closes that window.</summary>
    public void ShowPicture(string source)
    {
        if (string.IsNullOrWhiteSpace(source)) Shell.Windows.ClosePictureWindow();
        else _ = ShowPictureAsync(source);
    }

    private PkuCaptcha? _pkuCaptcha;

    /// <summary>
    /// #PKU_FULLME filename: puts the first PKUXKX (北侠) verification picture into the output as an inline MXP image
    /// at the current position, with the client's MXP image loader doing the download. The other three are fetched
    /// normally and joined into one under the session's images folder. The joined picture is not opened automatically:
    /// the user decides whether and when to show it with #SHOWPIC. Status lines go through #SAY so triggers and #GAG
    /// can act on them.
    /// </summary>
    public void PkuFullme(string filename)
    {
        if (string.IsNullOrWhiteSpace(filename)) return;
        _ = PkuFullmeAsync(filename.Trim());
    }

    private async Task PkuFullmeAsync(string filename)
    {
        try
        {
            var images = Path.Combine(ProfileDirectory, "images");
            _pkuCaptcha ??= new PkuCaptcha();

            void Finish(PkuCaptcha.Result result)
            {
                // The joined picture stays on disk: opening it is the user's job (#SHOWPIC).
                SayStatus($"fullme {filename}: saved {result.SavedPath}");
                foreach (var error in result.Errors) SayStatus($"  {error}", error: true);
            }

            if (ImageDownloadsAllowed)
            {
                // Only the small robot.php page is fetched here. Its real picture URL goes straight to #MXP,
                // which inserts the <IMAGE> placeholder at the current output position at once and lets the
                // MXP image loader download the picture in the background.
                var url = await _pkuCaptcha.ResolveImageUrlAsync(filename);
                if (url is not null) ShowInlineMxpUrl(url);
                else SayStatus($"fullme {filename}: could not resolve the first picture URL", error: true);

                Finish(await _pkuCaptcha.DownloadAsync(filename, images));
            }
            else
            {
                // MXP cannot fetch remote URLs while DownloadImage is off: download the first picture locally and
                // show that file through #MXP instead. The callback runs on a thread-pool continuation.
                var result = await _pkuCaptcha.DownloadAsync(filename, images, 4, (index, path) =>
                {
                    if (index == 0) Dispatcher.UIThread.Post(() => ShowInlineMxpImage(path));
                });
                Finish(result);
            }
        }
        catch (Exception ex)
        {
            SayStatus($"fullme {filename}: {ex.Message}", error: true);
        }
    }

    /// <summary>
    /// Prints a #PKU_FULLME status line through #SAY, so line triggers (including #GAG) see it; the styling stays the
    /// same as other azMUD local messages. Without a client there is no trigger pipeline to run.
    /// </summary>
    private void SayStatus(string text, bool error = false)
    {
        if (Client?.Client is { } client)
            client.Say(new StyledLine(text, error ? LocalErrorStyle : LocalStyle) { IsLocal = true });
        else LocalLine(text, error);
    }

    /// <summary>
    /// Inserts a remote picture URL as an inline MXP image at the current output position (#MXP). The client's image
    /// loader fetches the URL; the placeholder stays where the tag was even when more text arrives.
    /// </summary>
    private void ShowInlineMxpUrl(string url) =>
        Client?.Client?.ShowMxp($"<IMAGE url=\"{SecurityElement.Escape(url)}\">");

    /// <summary>
    /// Displays an already-downloaded captcha inside the output line, using the same path as #MXP / MXP &lt;IMAGE&gt;.
    /// Used when DownloadImage is off, so MXP can only show a local file.
    /// </summary>
    private void ShowInlineMxpImage(string path)
    {
        var file = SecurityElement.Escape(Path.GetFileName(path));
        Client?.Client?.ShowMxp($"<IMAGE fname=\"{file}\">");
    }

    /// <summary>
    /// #INSERTPIC: inserts an image inline at the current output position. An http(s) URL goes through MXP
    /// <c>&lt;IMAGE url&gt;</c> so the client's image loader downloads it; a local file is resolved (session
    /// <c>images/</c> folder, session folder, or the data directory) and injected as <c>&lt;IMAGE fname&gt;</c>
    /// with its full path. As with any MXP &lt;IMAGE&gt;, the placeholder stays where the tag was even when
    /// more text arrives, and nothing is shown while the image is still loading.
    /// </summary>
    public void InsertPicture(string source)
    {
        source = source.Trim();
        if (source.Length == 0) return;
        // HMax caps the drawn height at 200 px (the renderer scales down keeping the aspect ratio). Only this
        // command sets it, so MUD-sent <IMAGE> and #PKU_FULLME keep their natural size.
        if (Uri.TryCreate(source, UriKind.Absolute, out var u) && u.Scheme is "http" or "https")
        {
            Client?.Client?.ShowMxp($"<IMAGE url=\"{SecurityElement.Escape(source)}\" hmax=\"200\">");
            return;
        }
        var resolved = ResolvePictureSource(source);
        var file = SecurityElement.Escape(resolved);
        Client?.Client?.ShowMxp($"<IMAGE fname=\"{file}\" hmax=\"200\">");
    }

    /// <summary>As <see cref="ShowPicture"/>; completes when the image is shown (or failed).</summary>
    public async Task<bool> ShowPictureAsync(string source)
    {
        source = source.Trim();
        try
        {
            var resolved = ResolvePictureSource(source);
            var bitmap = await ImageLoader.LoadAsync(resolved);
            var caption = Uri.TryCreate(resolved, UriKind.Absolute, out var u) && !u.IsFile ? u.ToString() : Path.GetFileName(resolved);
            Shell.Windows.ShowPictureWindow(bitmap, caption, resolved);
            return true;
        }
        catch (ImageLoadException ex)
        {
            StatusText = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Resolves a #SHOWPIC name with the same rules as MXP &lt;IMAGE&gt;: an absolute path or http(s) URL, or a file in
    /// the session's <c>images/</c> folder (optionally under its <c>T</c> subfolder), the session folder, and finally
    /// zScript's <c>data/</c> directory for compatibility. Keeps #SHOWPIC and MXP images pointing at the same files.
    /// </summary>
    internal string ResolvePictureSource(string source)
    {
        // SessionImages.Resolve covers absolute paths, http(s) URLs, images/[T]/ and the session folder.
        var fromSession = InlineImages.Resolve(new InlineImage(source));
        if (fromSession is not null) return fromSession;
        // Compatibility: a plain name (or relative path) in the zScript data directory.
        var data = Path.GetFullPath(source, Client?.Scripting?.DataDirectory ?? AppPaths.Home);
        if (File.Exists(data)) return data;
        return source; // let ImageLoader report the missing file
    }

    private void OnMxpTag(object? sender, MxpTagEventArgs tag)
    {
        // MXP <IMAGE> is drawn in the line (InlineImages); #IMAGE keeps cMUD's popup pane.
        if (tag.Tag is "FRAME" or "RELOCATE") OnMxpUiTag(tag); // SessionViewModel.More.cs
    }

    private AzMud.App.Output.SessionImages? _inlineImages;

    /// <summary>
    /// The output's inline images (MXP &lt;IMAGE&gt;): files in the session folder (its <c>images</c> folder first), or
    /// downloaded from the tag's URL while cMUD's <c>DownloadImage</c> is on, through the app's image cache.
    /// </summary>
    public AzMud.App.Output.SessionImages InlineImages => _inlineImages ??= new AzMud.App.Output.SessionImages(() => ProfileDirectory, () => ImageDownloadsAllowed);

    // ------------------------------------------------------------------ #STYLE

    /// <summary>#STYLE 0: the output's text colour, or null for the theme's.</summary>
    [ObservableProperty] public partial IBrush? OutputForeground { get; set; }

    /// <summary>#STYLE 0: the output's background, or null for the theme's.</summary>
    [ObservableProperty] public partial IBrush? OutputBackground { get; set; }

    /// <summary>#STYLE 4: the colour of links, or null for the theme's.</summary>
    [ObservableProperty] public partial IBrush? LinkForeground { get; set; }

    /// <summary>The output font: #STYLE 0's, else the session's preference (<c>OutputFontName</c>), else the app's.</summary>
    public FontFamily OutputFont => _fontOverride ?? _preferredFont ?? Display.OutputFont;

    public double OutputFontSize => _fontSizeOverride ?? _preferredFontSize ?? Display.OutputFontSize;

    /// <summary>#STYLE 3: the timestamp style (its colour is the timestamp column's).</summary>
    public TextStyle TimestampStyle { get; private set; } = TextStyle.Default;

    /// <summary>
    /// #STYLE n: 0 the session text (colours, font, size), 1 azMUD's information messages, 2 the command echo, 3 timestamps,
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
                if (fore is { } f3) TimestampForeground = new SolidColorBrush(f3);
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

    public IBrush IconStateBrush => BrushForIconState(IconState);

    /// <summary>The colour of an icon state: 2 green, 3 red, 4 yellow (else none).</summary>
    public static IBrush BrushForIconState(int state) => state switch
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
            var previous = IsMapperVisible ? 1 : 0;
            if (state is { } s) IsMapperVisible = s != 0;
            if (state == -1) _ = HideLater(() => IsMapperVisible = false);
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

    // ------------------------------------------------------------------ %pref (the preferences registry)

    /// <summary>
    /// %pref(name[, value]) for the preferences registry (<see cref="AzMud.App.Preferences.PreferenceCatalog"/>, cMUD's
    /// IDs): the value before the change, or null for a name the registry does not know (the engine handles those). A
    /// new value is stored where cMUD keeps it (application-wide preferences in the app, the others in this session),
    /// applied at once and again when the session next opens.
    /// </summary>
    public string? Preference(string id, string? value) => Shell.Prefs.Script(_session?.Profile, id, value);

    // ------------------------------------------------------------------ packages (#LOAD, #UNLOAD, %packages)

    /// <summary>
    /// #LOAD: loads a package into the session as a module and adds it to the profile's package list. zScript resolves
    /// the name in its data folder; when there is no such file, a library package of that name
    /// (<c>~/.azMUD/packages/&lt;name&gt;/</c>) is loaded instead and listed by name.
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
        var visible = show ?? !Layout.IsOpen(Layout.Debugger);
        if (visible)
        {
            Debugger.IsEnabled = true;
            Debugger.RefreshClasses();
            Layout.Show(Layout.Debugger);
        }
        else Layout.Close(Layout.Debugger);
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
        _sound = new SoundManager(Shell.SoundPlayer, new SessionPaths(ProfileDirectory).Sounds);
        ApplySoundPreferences(_sound, client.Profile);
        OnPropertyChanged(nameof(SoundsOn));
        _sound.Problem += OnSoundProblem;
        c.SoundRequested += OnSoundRequested;
        c.BeepRequested += OnBeepRequested;
        c.MediaRequested += OnMediaRequested;
        c.MediaCommand += OnMediaCommand;
        c.Bell += OnBell;
        c.MxpTagReceived += OnMxpTag;
        c.McpEditRequested += OnMcpEditRequested;
        c.Triggers.Fired += OnTriggerFired;
        if (client.Scripting is { } scripting)
        {
            _featureScripting = scripting;
            scripting.ZScript.Diagnostic += OnZScriptDiagnostic;
            scripting.Lua.ScriptError += OnLuaError;
        }
        AttachCommandLine(client.Scripting);
        AttachDebugger(client);
        AttachScreen(client); // SessionViewModel.Vt100.cs
        foreach (var problem in PackageLoader.LoadAll(client.Profile, ProfileDirectory)) LocalLine(problem, error: true);
        if (PackageLoader.Loaded(client.Profile).Any()) client.NotifySettingsChanged();
        Shell.OnMacrosChanged(this);
        if (OperatingSystem.IsMacOS() && ReservedKeyNotices.Add(client.Profile.Name)
            && AzMud.App.Input.ProfileKeyMacroHandler.MacOSReservedNotice(MacroHandler.MacroKeys()) is { } notice)
            foreach (var line in notice.Split('\n')) LocalLine(line);
    }

    /// <summary>The profiles already told (this run) which of their macros macOS keeps for itself.</summary>
    private static readonly HashSet<string> ReservedKeyNotices = new(StringComparer.OrdinalIgnoreCase);

    private void DetachFeatures()
    {
        if (_featureClient is { } c)
        {
            c.SoundRequested -= OnSoundRequested;
            c.BeepRequested -= OnBeepRequested;
            c.MediaRequested -= OnMediaRequested;
            c.MediaCommand -= OnMediaCommand;
            c.Bell -= OnBell;
            c.MxpTagReceived -= OnMxpTag;
            c.McpEditRequested -= OnMcpEditRequested;
            c.Triggers.Fired -= OnTriggerFired;
        }
        _featureClient = null;
        if (_featureScripting is { } s)
        {
            s.ZScript.Diagnostic -= OnZScriptDiagnostic;
            s.Lua.ScriptError -= OnLuaError;
        }
        _featureScripting = null;
        DetachCommandLine();
        DetachDebugger();
        DetachScreen();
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
    public const string SoundOptionKey = "azmud.sounds";

    /// <summary>View › Sounds: the session plays MSP/MXP sounds, #PLAY and beeps.</summary>
    public bool SoundsOn => _sound is { Muted: false };

    /// <summary>View › Sounds: this session's <c>Sound</c> preference (its own value from now on).</summary>
    [RelayCommand]
    private void ToggleSounds()
    {
        if (_sound is null || _session is null) return;
        var on = _sound.Muted;
        if (!on) _sound.StopAll();
        Shell.Prefs.Set("Sound", _session.Profile, AzMud.App.Preferences.PreferenceValues.Bool(on));
        _sound.Muted = !on;
        OnPropertyChanged(nameof(SoundsOn));
    }

    private void OnSoundRequested(object? sender, string? path) => _sound?.PlayFile(path, ProfileDirectory);

    private void OnMediaRequested(object? sender, MediaRequest request)
    {
        if (_sound is { } sound) _ = sound.HandleAsync(request);
    }

    private void OnMediaCommand(object? sender, string command) => _sound?.Command(command);

    private void OnBell(object? sender, EventArgs e) => _sound?.Beep();

    private void OnBeepRequested(object? sender, int sound) => _sound?.Beep(sound);

    /// <summary>MCP simpleedit: opens the editor; Save sends the text back on this session's connection.</summary>
    private void OnMcpEditRequested(object? sender, AzMud.Client.Mcp.McpEditRequest request)
    {
        if (sender is not AzMud.Client.ClientSession client) return;
        Dispatcher.UIThread.Post(() =>
        {
            var editor = new McpEditorViewModel(request, SessionName, client.SendMcpEdit);
            McpEditors.Add(editor);
            editor.CloseRequested += (_, _) => McpEditors.Remove(editor);
            Shell.Windows.ShowMcpEditor(editor);
        });
    }

    /// <summary>The MCP editors open for this session.</summary>
    public List<McpEditorViewModel> McpEditors { get; } = new();

    private void OnSoundProblem(string message) => Dispatcher.UIThread.Post(() => StatusText = message);

    private void OnTriggerFired(AzMud.Core.Model.Trigger trigger, int state, IReadOnlyList<string> captures)
    {
        if (!Debugger.IsEnabled || !Debugger.ShowTriggers) return;
        var name = trigger.Name is { Length: > 0 } id ? $"{id} ({trigger.Pattern})" : trigger.Pattern;
        var where = trigger.Parent is { IsRoot: false } cls ? $" in {cls.Name}" : "";
        var args = captures.Count > 1 ? "  " + string.Join("  ", captures.Skip(1).Select((v, i) => $"%{i + 1}={v}")) : "";
        Debugger.Add(DebugKind.Trigger, $"{name}{where}{(state > 0 ? $" state {state}" : "")} fired on \"{captures.FirstOrDefault()}\"{args}",
            trigger.Parent is { IsRoot: false } folder ? folder : null, trigger);
    }

    private void OnZScriptDiagnostic(string message) => Debugger.Add(DebugKind.Error, message);

    private void OnLuaError(object? sender, LuaScriptError error) => Debugger.Add(DebugKind.Error, error.FormattedMessage);
}
