using System.Globalization;
using AzMud.App.Services;
using AzMud.App.ViewModels;
using AzMud.Core.Scripting;
using Profile = AzMud.Core.Model.Profile;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using AvaloniaApplication = Avalonia.Application;

namespace AzMud.App.Views;

/// <summary><see cref="IWindowService"/> and the script dialogs for the desktop: dialogs are owned by the main window.</summary>
public sealed partial class WindowService(Window owner, ProfileLibrary library) : IWindowService, IScriptDialogService
{
    private readonly Dictionary<object, Window> _open = new();

    // #SHOWPIC keeps a single reused window: its last position is remembered across calls and app restarts.
    private PictureWindow? _pictureWindow;
    private string? _picturePath; // resolved path of the picture currently shown; the seed for wheel cycling
    private int _cycling; // 0 = idle, 1 = a wheel-triggered load is in flight (ignore rapid repeated scrolls)
    private const string PicturePositionKey = "azmud.showpic.position";
    private static readonly string[] PictureExtensions = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp"];

    /// <summary>
    /// The owner of dialogs and pickers: the active session's own window while it is torn off (the dialog belongs to that
    /// session and opens over it), else the main window. Windows that stay open (Help, the Syntax and Compatibility
    /// Report) are the main window's.
    /// </summary>
    private Window Owner => (owner as MainWindow)?.ActiveSessionWindow ?? owner;

    public async Task<Profile?> ShowSessionsAsync() => (await ChooseSessionAsync())?.Profile;

    /// <summary>The sessions list: the session to open (connected or offline), or null.</summary>
    public async Task<SessionChoice?> ChooseSessionAsync()
    {
        var current = (owner.DataContext as MainWindowViewModel)?.Session?.Profile;
        var shell = owner.DataContext as MainWindowViewModel;
        var vm = new SessionsViewModel(library, current)
        {
            DefaultPackages = shell?.Prefs.Get("DefPackages", null).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [],
        };
        if (shell is not null)
        {
            // cMUD's folders and Show All, kept in the preferences.
            vm.LoadFolders(shell.Preferences.SessionFolders, shell.Preferences.SessionsShowAll);
            vm.SaveFolders = (folders, showAll) =>
            {
                shell.Preferences.SessionFolders = [.. folders];
                shell.Preferences.SessionsShowAll = showAll;
                shell.SavePreferences();
            };
        }
        var dialog = new SessionsWindow { DataContext = vm };
        // "Prompt for password": Touch ID or the Mac's password, else the session's password in a popup over the list.
        vm.Unlock = (profile, access) => SessionProtection.UnlockAsync(profile, library.EnsurePassword(profile), access, shell?.SystemAuthenticator,
            caption => ScriptDialogs.CreatePrompt(caption, null, password: true).ShowDialog<string?>(dialog));
        vm.PickFile = async (title, filters) =>
        {
            var files = await dialog.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
                FileTypeFilter = filters.Select(f => new FilePickerFileType(f.Name) { Patterns = f.Patterns }).ToList(),
            });
            return files.Count > 0 ? files[0].TryGetLocalPath() : null;
        };
        vm.Ask = (question, buttons) =>
            ScriptDialogs.CreateYesNo(question, buttons.Select((b, i) => new DialogButton(b, IsDefault: i == 0)).ToList()).ShowDialog<int?>(dialog);
        vm.CloseRequested += profile => dialog.Close(profile);
        dialog.Closing += (_, e) =>
        {
            // The window's close button with unsaved edits: ask Save / Discard / Cancel first.
            if (vm.CanCloseNow) return;
            e.Cancel = true;
            vm.CloseCommand.Execute(null);
        };
        var chosen = await dialog.ShowDialog<Profile?>(Owner);
        return chosen is null ? null : vm.Choice ?? new SessionChoice(chosen);
    }

    public void ShowHelp(HelpViewModel help) => ShowTool(help, () => new HelpWindow { DataContext = help });

    public async Task ShowReportAsync(ReportViewModel report)
    {
        var dialog = new ReportWindow { DataContext = report };
        report.SetClipboard = text => _ = dialog.Clipboard?.SetTextAsync(text);
        report.PickSaveFile = async (title, suggested, filters) =>
        {
            var file = await dialog.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = title,
                SuggestedFileName = suggested,
                ShowOverwritePrompt = true,
                FileTypeChoices = filters.Select(f => new FilePickerFileType(f.Name) { Patterns = f.Patterns }).ToList(),
            });
            return file?.TryGetLocalPath();
        };
        report.CloseRequested += (_, _) => dialog.Close();
        await dialog.ShowDialog(Owner);
    }

    public void ShowScriptCheck(ScriptCheckViewModel report) =>
        ShowTool(typeof(ScriptCheckViewModel), () =>
        {
            var w = new ScriptCheckWindow { DataContext = report };
            report.SetClipboard = text => _ = w.Clipboard?.SetTextAsync(text);
            report.PickSaveFile = async (title, suggested, filters) =>
            {
                var file = await w.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = title,
                    SuggestedFileName = suggested,
                    ShowOverwritePrompt = true,
                    FileTypeChoices = filters.Select(f => new FilePickerFileType(f.Name) { Patterns = f.Patterns }).ToList(),
                });
                return file?.TryGetLocalPath();
            };
            return w;
        });

    public Task<string?> PickColorAsync(ColorPickerViewModel picker) => PickColorAsync(picker, Owner);

    /// <summary>The colour picker over <paramref name="over"/> (the package editor's own window, for its scripts).</summary>
    public static async Task<string?> PickColorAsync(ColorPickerViewModel picker, Window over) =>
        await new ColorPickerWindow { DataContext = picker }.ShowDialog<string?>(over);

    public async Task ShowDefineMacroAsync(DefineMacroViewModel macro)
    {
        var dialog = new DefineMacroWindow { DataContext = macro };
        await dialog.ShowDialog(Owner);
    }

    public async Task ShowWindowOptionsAsync(WindowOptionsViewModel options)
    {
        var dialog = new WindowOptionsWindow { DataContext = options };
        options.CloseRequested += (_, _) => dialog.Close();
        await dialog.ShowDialog(Owner);
    }

    public async Task ShowCommandEditorAsync(CommandEditorViewModel editor)
    {
        var dialog = new CommandEditorWindow { DataContext = editor };
        await dialog.ShowDialog(Owner);
    }

    public async Task ShowExportSettingsAsync(ExportSettingsViewModel export)
    {
        var dialog = new ExportSettingsWindow { DataContext = export };
        export.PickSaveFile = async (title, suggested, filters) =>
        {
            var file = await dialog.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = title,
                SuggestedFileName = suggested,
                ShowOverwritePrompt = true,
                FileTypeChoices = filters.Select(f => new FilePickerFileType(f.Name) { Patterns = f.Patterns }).ToList(),
            });
            return file?.TryGetLocalPath();
        };
        export.CloseRequested += (_, _) => dialog.Close();
        await dialog.ShowDialog(Owner);
    }

    public async Task ShowPreferencesAsync(PreferencesViewModel preferences)
    {
        var dialog = new PreferencesWindow { DataContext = preferences };
        preferences.CloseRequested += _ => dialog.Close();
        await dialog.ShowDialog(Owner);
    }

    public Task<string?> PickAppIconAsync(string current)
    {
        // Over the window in front: the Preferences window, when its App icon row asks.
        var front = (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)
            ?.Windows.FirstOrDefault(w => w.IsActive && w.IsVisible);
        return AppIconPickerWindow.ChooseAsync(front ?? Owner, current);
    }

    public async Task<string?> PickFileAsync(string title, IReadOnlyList<FileFilter> filters)
    {
        var files = await Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = filters.Select(f => new FilePickerFileType(f.Name) { Patterns = f.Patterns }).ToList(),
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var folders = await Owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickSaveFileAsync(string title, string suggestedName, IReadOnlyList<FileFilter> filters)
    {
        var file = await Owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            ShowOverwritePrompt = true,
            FileTypeChoices = filters.Select(f => new FilePickerFileType(f.Name) { Patterns = f.Patterns }).ToList(),
        });
        return file?.TryGetLocalPath();
    }

    /// <summary>Room Properties: an owned window, not modal (as cMUD's), so that rooms can be picked on the map while it is open.</summary>
    public void ShowRoomProperties(RoomPropertiesViewModel room)
    {
        var window = new RoomPropertiesWindow { DataContext = room };
        room.CloseRequested += window.Close;
        room.ActivateRequested += window.Activate;
        window.Closed += (_, _) => room.WindowClosed();
        window.Show(MapperOwner());
    }

    /// <summary>
    /// #SHOWPIC: one reused, borderless window sized to the image (drag to move, double-click to close). A later call
    /// swaps the picture in the same window, resizes it and restores its last position without stealing the focus.
    /// Mouse-wheel scroll over the window cycles through the newest joined (_4) images in the same directory.
    /// </summary>
    public void ShowPictureWindow(Avalonia.Media.Imaging.Bitmap bitmap, string caption, string? sourcePath = null)
    {
        // Showing/activating a window normally takes the keyboard focus. Remember what had it and give it back
        // afterwards, so a command typed into the input line (or a trigger fired while typing) is not interrupted.
        var focused = Owner.FocusManager?.GetFocusedElement();
        _picturePath = sourcePath;

        if (_pictureWindow is { } existing)
        {
            existing.SetPicture(bitmap, caption);
        }
        else
        {
            var window = new PictureWindow(bitmap, caption, ReadPicturePosition());
            window.PositionCallback = SavePicturePosition;
            window.WheelCallback = delta => _ = CyclePictureAsync(delta);
            window.Closed += (_, _) => { _pictureWindow = null; _picturePath = null; };
            _pictureWindow = window;
            // Show() without an owner keeps this a truly independent floating window. Showing it as owned makes the
            // platform relocate it relative to the main window on open, which loses the remembered position.
            window.Show();
        }

        // The picture window is independent (no owner), so the main window can cover it. Bring it to the front on
        // every #SHOWPIC so a new picture is always visible even if the window was previously behind the main one.
        // Activate() may grab focus; the restore below puts it back on the input line.
        _pictureWindow.Activate();

        if (focused is not null) Dispatcher.UIThread.Post(() => focused.Focus());
    }

    /// <summary>#SHOWPIC without an argument: closes the single reused picture window (its Closed handler saves the position).</summary>
    public void ClosePictureWindow() => _pictureWindow?.Close();

    /// <summary>
    /// Builds the list a wheel scroll cycles through: the newest 10 image files whose name (without the extension)
    /// ends in <c>_4</c> in the current picture's directory, in oldest-to-newest order. If such a current file is not
    /// among those 10, it is used as the 10th entry (so scrolling starts from the picture currently on screen). A
    /// current file without the <c>_4</c> suffix is not added: only joined pictures are cycled. A URL or a directory
    /// with no matching local images yields an empty list.
    /// </summary>
    internal static IReadOnlyList<string> BuildPictureCycle(string? currentPath)
    {
        if (string.IsNullOrWhiteSpace(currentPath)) return [];
        if (Uri.TryCreate(currentPath, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https") return [];

        string full;
        try { full = Path.GetFullPath(currentPath); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return []; }
        var dir = Path.GetDirectoryName(full);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return [];

        var images = new List<string>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                if (IsJoinedPicture(file))
                    images.Add(Path.GetFullPath(file));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }

        // Newest last; keep only the 10 most recent, preserving oldest -> newest order for intuitive cycling.
        var cycle = images
            .OrderBy(f => SafeLastWrite(f))
            .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
            .TakeLast(10)
            .ToList();

        var current = Path.GetFullPath(full);
        if (!cycle.Any(f => string.Equals(f, current, StringComparison.OrdinalIgnoreCase)))
        {
            // Only joined pictures are cycled. A different file (e.g. a single _1.._3 captcha tile) is just the
            // starting point, never a wheel entry.
            if (!IsJoinedPicture(current)) return cycle;
            // The current file is older than the newest 10: prepend the 9 newest neighbours and append it as #10.
            var result = cycle.TakeLast(9).ToList();
            result.Add(current);
            return result;
        }
        return cycle;
    }

    /// <summary>An image whose name (without the extension) ends in <c>_4</c>, e.g. <c>123456_4.jpg</c>.</summary>
    private static bool IsJoinedPicture(string path) =>
        PictureExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) &&
        Path.GetFileNameWithoutExtension(path).EndsWith("_4", StringComparison.Ordinal);

    private static DateTime SafeLastWrite(string path)
    {
        try { return File.GetLastWriteTimeUtc(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return DateTime.MinValue; }
    }

    /// <summary>Loads the neighbouring picture on a wheel scroll and swaps it into the reused window (resizing it).</summary>
    private async Task CyclePictureAsync(int step)
    {
        var window = _pictureWindow;
        var currentPath = _picturePath;
        if (window is null || currentPath is null) return;
        if (Interlocked.Exchange(ref _cycling, 1) == 1) return; // a load is already running; ignore extra wheel notches

        try
        {
            var cycle = BuildPictureCycle(currentPath);
            if (cycle.Count < 2) return;

            var current = Path.GetFullPath(currentPath);
            var index = -1;
            for (var i = 0; i < cycle.Count; i++)
            {
                if (string.Equals(cycle[i], current, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
            }
            if (index < 0) index = cycle.Count - 1;
            var next = (index + step + cycle.Count) % cycle.Count;
            var path = cycle[next];
            if (string.Equals(path, current, StringComparison.OrdinalIgnoreCase)) return;

            var bitmap = await ImageLoader.LoadAsync(path).ConfigureAwait(false);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                // The window may have been closed while the image was loading; don't leak the decoded bitmap.
                if (!ReferenceEquals(_pictureWindow, window)) { bitmap.Dispose(); return; }
                _picturePath = path;
                window.SetPicture(bitmap, Path.GetFileName(path));
            });
        }
        catch (ImageLoadException)
        {
            // A broken/unreadable neighbour: keep showing the current picture.
        }
        finally
        {
            Interlocked.Exchange(ref _cycling, 0);
        }
    }

    private PixelPoint? ReadPicturePosition()
    {
        if (owner.DataContext is not MainWindowViewModel shell) return null;
        if (!shell.Preferences.Values.TryGetValue(PicturePositionKey, out var saved)) return null;
        var parts = saved.Split(',');
        return parts.Length == 2
               && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x)
               && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y)
            ? new PixelPoint(x, y)
            : null;
    }

    private void SavePicturePosition(PixelPoint p)
    {
        if (owner.DataContext is not MainWindowViewModel shell) return;
        shell.Preferences.Values[PicturePositionKey] =
            $"{p.X.ToString(CultureInfo.InvariantCulture)},{p.Y.ToString(CultureInfo.InvariantCulture)}";
        shell.SavePreferences();
    }

    public async Task ShowMessageAsync(string title, string message)
    {
        var ok = new Button { Content = "OK", IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right };
        var dialog = new Window
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    ok,
                },
            },
        };
        ok.Click += (_, _) => dialog.Close();
        await dialog.ShowDialog(Owner);
    }

    public Task<string?> PromptAsync(string caption, string? defaultValue, bool password) =>
        ScriptDialog<string?>(ScriptDialogs.CreatePrompt(caption, defaultValue, password));

    public Task<IReadOnlyList<int>?> PickAsync(string? caption, IReadOnlyList<PickItem> items, bool multiple) =>
        ScriptDialog<IReadOnlyList<int>?>(ScriptDialogs.CreatePick(caption, items, multiple));

    public Task<int?> YesNoAsync(string question, IReadOnlyList<DialogButton> buttons) =>
        ScriptDialog<int?>(ScriptDialogs.CreateYesNo(question, buttons));

    /// <summary>Shows a script dialog, modal to the main window; the script awaits the answer.</summary>
    private Task<T> ScriptDialog<T>(Window dialog) => dialog.ShowDialog<T>(Owner);

    public void OpenUri(Uri uri) => _ = Owner.Launcher.LaunchUriAsync(uri);

    /// <summary>
    /// File › Print. macOS: the system print dialog, a sheet on the main window (<see cref="MacWindows.PrintHtml"/>).
    /// Elsewhere, or when AppKit could not lay the page out: the page is written to a temporary file and opened in the
    /// default browser, whose Print prints it (Avalonia has no printing of its own).
    /// </summary>
    public async Task<string> PrintHtmlAsync(string html, string title, AzMud.Core.Text.RgbColor? pageBackground)
    {
        var background = pageBackground is { } bg ? (bg.R / 255.0, bg.G / 255.0, bg.B / 255.0) : ((double, double, double)?)null;
        if (MacWindows.PrintHtml(Owner, html, title, background)) return "The print dialog is open.";
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "azMUD-print")).FullName;
            var name = string.Concat(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is ' ' ? '-' : c));
            var path = Path.Combine(folder, $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.html");
            await File.WriteAllTextAsync(path, html, new System.Text.UTF8Encoding(false));
            if (!await Owner.Launcher.LaunchUriAsync(new Uri(path))) return $"Could not open {path} to print it.";
            return "Opened in the browser: print it from there.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Could not print: {ex.Message}";
        }
    }

    public void Quit()
    {
        if (AvaloniaApplication.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    /// <summary>Shows a modeless tool window for <paramref name="key"/>, re-activating it if already open.</summary>
    public void ShowMcpEditor(McpEditorViewModel editor)
    {
        var window = new McpEditorWindow { DataContext = editor };
        window.Show(owner);
    }

    public void ShowLogViewer(LogViewerViewModel log)
    {
        var window = new LogViewerWindow { DataContext = log };
        window.Show(owner);
    }

    public async Task ShowSoundListAsync(SoundListViewModel sounds)
    {
        var dialog = new SoundListWindow { DataContext = sounds };
        sounds.CloseRequested += () => dialog.Close();
        await dialog.ShowDialog(Owner);
    }

    private void ShowTool(object key, Func<Window> create)
    {
        if (_open.TryGetValue(key, out var existing))
        {
            if (!existing.IsVisible) existing.Show();
            existing.Activate();
            return;
        }
        var window = create();
        _open[key] = window;
        window.Closed += (_, _) => _open.Remove(key);
        window.Show();
    }
}
