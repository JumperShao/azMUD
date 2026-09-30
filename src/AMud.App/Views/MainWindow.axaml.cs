using Avalonia.VisualTree;
using AMud.App.Input;
using AMud.App.Output;
using AMud.App.Services;
using AMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace AMud.App.Views;

/// <summary>
/// View glue only: key routing to macros and the active session tab, focus management, clipboard/edit actions and the
/// window icon (%iconstate).
/// </summary>
public partial class MainWindow : Window, IEditActions, IClipboardService
{
    private static readonly KeyModifiers Primary = PlatformInfo.IsMacOS ? KeyModifiers.Meta : KeyModifiers.Control;
    private MainWindowViewModel? _subscribed;
    private WindowIcon? _baseIcon;
    private readonly Dictionary<int, WindowIcon> _stateIcons = new();

    public MainWindow()
    {
        InitializeComponent();
        if (PlatformInfo.IsMacOS) Classes.Add("mac");

        // Tunnel so macros see keys before the command line does (zMUD semantics).
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        Opened += (_, _) => FocusCommandLine();
        Activated += (_, _) => FocusCommandLine();
        _baseIcon = Icon;
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is { } old)
        {
            old.ActiveSessionChanged -= OnActiveSessionChanged;
            old.InputFocusRequested -= OnInputFocusRequested;
            old.IconStateChanged -= OnIconStateChanged;
            if (ReferenceEquals(old.Clipboard, this)) old.Clipboard = null;
        }
        _subscribed = ViewModel;
        if (ViewModel is not { } vm) return;
        NativeMenu.SetMenu(this, MainMenu.BuildWindowMenu(vm, this));
        vm.ActiveSessionChanged += OnActiveSessionChanged;
        vm.InputFocusRequested += OnInputFocusRequested;
        vm.IconStateChanged += OnIconStateChanged;
        vm.Clipboard = this;
    }

    private void OnActiveSessionChanged(object? sender, EventArgs e) => FocusCommandLine();

    private void OnInputFocusRequested(object? sender, EventArgs e) => FocusCommandLine();

    private void FocusCommandLine() => Dispatcher.UIThread.Post(() => ActiveView?.CommandInput.Focus(), DispatcherPriority.Input);

    /// <summary>The active tab's view, or null before it is realized.</summary>
    public SessionView? ActiveView
    {
        get
        {
            if (ViewModel is not { } vm) return null;
            var index = vm.Sessions.IndexOf(vm.Active);
            return index >= 0 && SessionsHost.ContainerFromIndex(index) is ContentPresenter { Child: SessionView view } ? view : null;
        }
    }

    /// <summary>The views of all tabs (tests, screenshot tour).</summary>
    public IEnumerable<SessionView> SessionViews =>
        Enumerable.Range(0, ViewModel?.Sessions.Count ?? 0)
            .Select(i => SessionsHost.ContainerFromIndex(i) is ContentPresenter { Child: SessionView v } ? v : null)
            .OfType<SessionView>();

    /// <summary>The active tab's named-window tabs (tests, screenshot tour).</summary>
    public TabControl NamedWindowsTabs => ActiveView!.NamedWindowsTabs;

    /// <summary>The active tab's gauge/status strip (tests, screenshot tour).</summary>
    public Border ScriptStatusStrip => ActiveView!.ScriptStatusStrip;

    /// <summary>The active tab's docked mapper panel (tests, screenshot tour).</summary>
    public MapPanel DockedMapPanel => ActiveView!.DockedMapPanel;

    /// <summary>The session tab strip.</summary>
    public ItemsControl SessionTabStrip => SessionTabs;

    /// <summary>Focus is in the command line or the output (not the find box, a named window or the map).</summary>
    private bool IsCommandLineOrOutputFocused(SessionView view)
    {
        var focused = FocusManager?.GetFocusedElement() as Avalonia.Visual;
        if (focused is null) return true;
        return ReferenceEquals(focused, view.CommandInput) || view.CommandInput.IsVisualAncestorOf(focused)
               || ReferenceEquals(focused, view.Output) || view.Output.IsVisualAncestorOf(focused);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm || ActiveView is not { } view) return;
        var session = vm.Active;

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            // zMUD/cMUD: while scrolled back, ESC first returns to the latest output (closing the split view) and
            // does nothing else.
            if (view.Output.Main.IsScrolledBack && IsCommandLineOrOutputFocused(view))
            {
                view.Output.ScrollToEnd();
                e.Handled = true;
                return;
            }
            // Otherwise it aborts running scripts (cMUD); the key still reaches the command line, which clears its text.
            vm.AbortScripts();
        }

        // Ctrl+` switches the command line between zScript and Lua (cMUD).
        if (e.Key is Key.OemTilde or Key.Oem8 && e.KeyModifiers == KeyModifiers.Control)
        {
            session.ToggleLuaModeCommand.Execute(null);
            view.CommandInput.Focus();
            e.Handled = true;
            return;
        }

        // Ctrl+Tab / Ctrl+Shift+Tab: the next / previous session tab.
        if (e.Key == Key.Tab && (e.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.Control)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) vm.PreviousSessionCommand.Execute(null);
            else vm.NextSessionCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // The find bar handles its own keys.
        if (view.FindTextBox.IsFocused) return;

        // Copy from the output when the command line has no selection of its own.
        if (e.Key == Key.C && e.KeyModifiers == Primary && view.Output.HasSelection && string.IsNullOrEmpty(view.CommandInput.SelectedText))
        {
            _ = view.Output.CopySelectionAsync();
            e.Handled = true;
            return;
        }

        if (KeyNames.FromKeyEvent(e) is { } keyName && session.MacroHandler.HandleKey(keyName))
        {
            e.Handled = true;
            return;
        }

        // The docked map has keyboard focus: let it handle its keys (levels, zoom, panning).
        if (view.DockedMapPanel.IsKeyboardFocusWithin) return;

        switch (e.Key)
        {
            case Key.PageUp when e.KeyModifiers == KeyModifiers.None:
                view.Output.PageUp();
                e.Handled = true;
                return;
            case Key.PageDown when e.KeyModifiers == KeyModifiers.None:
                view.Output.PageDown();
                e.Handled = true;
                return;
            case Key.End when e.KeyModifiers == Primary:
                view.Output.ScrollToEnd();
                e.Handled = true;
                return;
            case Key.Home when e.KeyModifiers == Primary:
                view.Output.ScrollToHome();
                e.Handled = true;
                return;
        }

        // Typing anywhere in the window goes to the command line.
        if (!view.CommandInput.IsFocused && KeyNames.IsEditingKey(e.Key) && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Alt)) == 0)
            view.CommandInput.Focus();
    }

    // ------------------------------------------------------------------ edit actions

    public void Cut() => ActiveView?.CommandInput.Cut();

    public async Task CopyAsync()
    {
        if (ActiveView is not { } view) return;
        if (!string.IsNullOrEmpty(view.CommandInput.SelectedText)) view.CommandInput.Copy();
        else await view.Output.CopySelectionAsync();
    }

    public async Task CopyAsync(OutputCopyFormat format)
    {
        if (ActiveView is { } view) await view.Output.CopySelectionAsync(format);
    }

    public void Paste()
    {
        if (ActiveView is not { } view) return;
        view.CommandInput.Focus();
        view.CommandInput.Paste();
    }

    public void SelectAll()
    {
        if (ActiveView is not { } view) return;
        if (view.CommandInput.IsFocused && !string.IsNullOrEmpty(view.CommandInput.Text)) view.CommandInput.SelectAll();
        else view.Output.SelectAll();
    }

    public void Minimize() => WindowState = WindowState.Minimized;

    public void Zoom() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    // ------------------------------------------------------------------ %clip

    /// <summary>
    /// %clip: the clipboard text. The Avalonia clipboard is asynchronous; scripts need the value now, so the UI thread
    /// runs a nested dispatcher frame until it arrives (at most a second).
    /// </summary>
    public string? GetText()
    {
        if (Clipboard is not { } clipboard) return null;
        var task = clipboard.TryGetTextAsync();
        if (!task.IsCompleted)
        {
            var frame = new DispatcherFrame();
            void Stop() => Dispatcher.UIThread.Post(() => frame.Continue = false, DispatcherPriority.Send);
            _ = task.ContinueWith(_ => Stop(), TaskScheduler.Default);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            timeout.Token.Register(Stop);
            Dispatcher.UIThread.PushFrame(frame);
        }
        return task.IsCompletedSuccessfully ? task.Result : null;
    }

    public void SetText(string text) => _ = Clipboard?.SetTextAsync(text);

    // ------------------------------------------------------------------ %iconstate

    /// <summary>The window icon shows the active tab's %iconstate as a coloured badge (2 green, 3 red, 4 yellow).</summary>
    private void OnIconStateChanged(object? sender, EventArgs e)
    {
        if (ViewModel is not { } vm || _baseIcon is null) return;
        var state = vm.Active.IconState;
        if (state is < 2 or > 4)
        {
            Icon = _baseIcon;
            return;
        }
        if (!_stateIcons.TryGetValue(state, out var icon))
        {
            icon = BadgeIcon(vm.Active.IconStateBrush);
            if (icon is null) return;
            _stateIcons[state] = icon;
        }
        Icon = icon;
    }

    private static WindowIcon? BadgeIcon(IBrush badge)
    {
        try
        {
            using var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://AMud.App/Assets/aMUD.png"));
            using var source = new Bitmap(stream);
            var size = source.PixelSize;
            using var target = new RenderTargetBitmap(size);
            using (var ctx = target.CreateDrawingContext())
            {
                ctx.DrawImage(source, new Rect(0, 0, size.Width, size.Height));
                var r = size.Width * 0.22;
                ctx.DrawEllipse(badge, new Pen(Brushes.White, size.Width * 0.03), new Point(size.Width - r - 4, size.Height - r - 4), r, r);
            }
            var memory = new MemoryStream();
            target.Save(memory, PngBitmapEncoderOptions.Default);
            memory.Position = 0;
            return new WindowIcon(memory);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or FileNotFoundException)
        {
            return null;
        }
    }
}
