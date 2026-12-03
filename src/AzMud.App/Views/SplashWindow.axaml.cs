using AzMud.App.Preferences;
using AzMud.Client.Telnet;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace AzMud.App.Views;

/// <summary>
/// The splash screen shown when azMUD starts: what azMUD is, and PayPal donation links for Zuggsoft (zMUD and cMUD) and
/// for azMUD. It closes by itself after the hidden <c>SplashSeconds</c> preference's seconds (0: it is not shown at all),
/// or sooner on a click anywhere but its buttons, or on Escape, Enter or Space. It does not close by itself while the
/// pointer is over a donate pane. A donate button opens the page in the browser and keeps the splash open until it is
/// clicked away.
/// </summary>
public partial class SplashWindow : Window
{
    /// <summary>Zuggsoft's PayPal donation page (zMUD and cMUD's makers).</summary>
    public const string ZuggsoftDonateUrl = "https://www.paypal.com/donate/?hosted_button_id=QBEABP4SZEP78";

    /// <summary>azMUD's PayPal donation page.</summary>
    public const string AzMudDonateUrl = "https://www.paypal.com/donate/?hosted_button_id=ZEEQ6V8UX7HW4";

    /// <summary>How often the countdown is redrawn and the time checked.</summary>
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(200);

    /// <summary>The least time left after the pointer leaves a donate pane, so the splash does not vanish at once.</summary>
    public static readonly TimeSpan MinimumResume = TimeSpan.FromSeconds(2);

    private readonly DispatcherTimer? _tick; // null: it never closes by itself
    private readonly TextBlock _countdown;
    private TimeSpan _left;  // the time left when the countdown last started or paused
    private DateTime _since; // when it last started
    private bool _donated;
    private bool _started; // the countdown has run (resuming after a pause keeps at least MinimumResume)

    public SplashWindow() : this(Preferences.PreferenceCatalog.DefaultSplashSeconds)
    {
    }

    /// <param name="seconds">How long it stays before closing by itself; 0 or less: until it is clicked away.</param>
    public SplashWindow(int seconds)
    {
        AvaloniaXamlLoader.Load(this);
        this.FindControl<TextBlock>("VersionText")!.Text = "Version " + TelnetSessionOptions.DefaultClientVersion;
        _countdown = this.FindControl<TextBlock>("CountdownLabel")!;
        this.FindControl<Image>("AppIconImage")!.Source = AzMud.App.Services.AppIcons.Picture(AzMud.App.Services.AppIcons.Current);
        this.FindControl<Button>("ZuggsoftDonate")!.Click += (_, e) => Donate(ZuggsoftDonateUrl, e);
        this.FindControl<Button>("AzMudDonate")!.Click += (_, e) => Donate(AzMudDonateUrl, e);
        if (seconds > 0)
        {
            _left = TimeSpan.FromSeconds(seconds);
            _tick = new DispatcherTimer { Interval = TickInterval };
            _tick.Tick += (_, _) => OnTick();
            Opened += (_, _) => Resume();
        }
        Closed += (_, _) => _tick?.Stop();
        // While the pointer is over a donate pane the splash stays; leaving it lets the rest of the time run.
        foreach (var name in new[] { "ZuggsoftPane", "AzMudPane" })
        {
            var pane = this.FindControl<Border>(name)!;
            pane.PointerEntered += (_, _) => Pause();
            pane.PointerExited += (_, _) => Resume();
        }
        ShowCountdown();
    }

    /// <summary>Whether it is counting down to close by itself (not while the pointer is over a donate pane, nor once one was used).</summary>
    public bool ClosesByItself => _tick?.IsEnabled ?? false;

    /// <summary>The countdown line in the corner.</summary>
    public string CountdownLine => _countdown.Text ?? "";

    /// <summary>The time left before it closes by itself; null when it will not.</summary>
    public TimeSpan? Remaining => _tick is null || _donated ? null : _tick.IsEnabled ? _left - (DateTime.UtcNow - _since) : _left;

    /// <summary>
    /// The countdown line: "Closing in N s" while it counts down, "Paused" while the pointer is over a donate pane, and
    /// only the hint once it no longer closes by itself.
    /// </summary>
    public static string CountdownText(TimeSpan? left, bool paused) =>
        left is not { } l ? "Click anywhere to continue"
        : paused ? "Paused · click anywhere to continue"
        : $"Closing in {Math.Max(1, (int)Math.Ceiling(l.TotalSeconds))} s · click anywhere to continue";

    private void ShowCountdown() => _countdown.Text = CountdownText(Remaining, _started && _tick is { IsEnabled: false });

    private void OnTick()
    {
        if (Remaining is { } left && left <= TimeSpan.Zero) Close();
        else ShowCountdown();
    }

    private void Pause()
    {
        if (_tick is not { IsEnabled: true }) return;
        _left = Remaining ?? _left;
        _tick.Stop();
        ShowCountdown();
    }

    private void Resume()
    {
        if (_tick is null || _tick.IsEnabled || _donated) return;
        if (_started && _left < MinimumResume) _left = MinimumResume;
        _started = true;
        _since = DateTime.UtcNow;
        _tick.Start();
        ShowCountdown();
    }

    /// <summary>
    /// Shows the splash, centred on the screen <paramref name="owner"/> is on, for <paramref name="seconds"/> (the <c>SplashSeconds</c>
    /// preference); nothing when it is 0 or less. Returns the window, or null when none was shown.
    /// </summary>
    public static SplashWindow? ShowFor(Window owner, int seconds)
    {
        if (seconds <= 0) return null;
        var splash = new SplashWindow(seconds);
        splash.Show(owner);
        return splash;
    }

    /// <summary>
    /// Shows the splash for startup: the hidden <c>SkipDonatePrompt</c> preference (set in azMUD.json) suppresses it,
    /// otherwise <c>SplashSeconds</c> gives how long it stays. As above, nothing shows when the duration is 0 or less.
    /// </summary>
    public static SplashWindow? ShowFor(Window owner, PreferenceService prefs) =>
        ShowFor(owner, prefs.GetBool(PreferenceCatalog.SkipDonatePromptId, null)
            ? 0
            : prefs.GetInt(PreferenceCatalog.SplashSecondsId, null));

    private void Donate(string url, RoutedEventArgs e)
    {
        e.Handled = true;
        _donated = true;
        _tick?.Stop(); // stay up while the browser opens; a click closes it
        ShowCountdown();
        _ = Launcher.LaunchUriAsync(new Uri(url));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!e.Handled && e.InitialPressMouseButton == MouseButton.Left) Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key is not (Key.Escape or Key.Enter or Key.Space)) return;
        e.Handled = true;
        Close();
    }
}
