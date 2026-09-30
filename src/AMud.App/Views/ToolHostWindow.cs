using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Recycling;
using Avalonia.Controls.Recycling.Model;
using Dock.Avalonia.Controls;
using Dock.Model.Core;

namespace AMud.App.Views;

/// <summary>
/// The OS window of a floating dock tool (a Dock <see cref="HostWindow"/>): owned by the main window (so it stays in
/// front of it and closes with it), titled after its tool ("Map — Aardwolf"), with the app's menu, sharing its
/// session's view cache, and kept on a screen when a saved position is no longer on one.
/// </summary>
public class ToolHostWindow : HostWindow, IHostWindow
{
    public ToolHostWindow(Window owner, IControlRecycling recycling)
    {
        MainOwner = owner;
        Icon = owner.Icon;
        MinWidth = 160;
        MinHeight = 60;
        ControlRecyclingDataTemplate.SetControlRecycling(this, recycling);
        if (Services.PlatformInfo.IsMacOS) Classes.Add("mac");
        // Keys typed here reach the macros and the command line as in the main window (tunnelling, so macros come first).
        AddHandler(KeyDownEvent, (_, e) => (MainOwner as MainWindow)?.RouteFloatingKey(e, this), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, (_, e) => (MainOwner as MainWindow)?.RouteFloatingText(e, this), Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    protected override Type StyleKeyOverride => typeof(HostWindow);

    /// <summary>The main window (the owner).</summary>
    public Window MainOwner { get; }

    /// <summary>Shows the window owned by the main window (Dock would pick the owner, and copy its title).</summary>
    void IHostWindow.Present(bool isDialog)
    {
        if (IsVisible) return;
        if (Window is { } model)
        {
            model.Factory?.OnWindowOpened(model);
            if (model.Title is { Length: > 0 } title) Title = title;
        }
        Show(MainOwner);
    }

    /// <summary>A window without a saved position opens centred on the main window.</summary>
    void IHostWindow.SetPosition(double x, double y)
    {
        if (double.IsFinite(x) && double.IsFinite(y))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            SetPosition(x, y);
        }
        else WindowStartupLocation = WindowStartupLocation.CenterOwner;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (Window is { Title: { Length: > 0 } title }) Title = title;
        KeepOnScreen();
    }

    protected override void OnClosed(EventArgs e)
    {
        // The layout it showed lives on (its tools moved or closed): stop binding to it before Dock takes it apart.
        DataContext = null;
        base.OnClosed(e);
    }

    void IHostWindow.Exit()
    {
        Exit();
        DataContext = null;
    }

    /// <summary>Moves the window onto the owner's screen when its saved position is off every screen.</summary>
    private void KeepOnScreen()
    {
        if (Screens.All.Count == 0) return;
        var scale = RenderScaling;
        var width = double.IsFinite(Width) ? Width : Bounds.Width;
        var height = double.IsFinite(Height) ? Height : Bounds.Height;
        var size = new PixelSize((int)Math.Max(1, width * scale), (int)Math.Max(1, height * scale));
        var bounds = new PixelRect(Position, size);
        var titleBar = new PixelRect(Position, new PixelSize(size.Width, (int)Math.Min(size.Height, 40 * scale)));
        if (Screens.All.Any(s => s.WorkingArea.Intersects(titleBar) && s.WorkingArea.Intersect(titleBar).Width >= 80 * scale)) return;
        var screen = Screens.ScreenFromWindow(MainOwner) ?? Screens.Primary ?? Screens.All[0];
        var area = screen.WorkingArea;
        var x = area.X + Math.Max(0, (area.Width - bounds.Width) / 2);
        var y = area.Y + Math.Max(0, (area.Height - bounds.Height) / 3);
        Position = new PixelPoint(x, y);
    }
}
