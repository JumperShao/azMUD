using AzMud.App.Session;
using AzMud.Client;
using AzMud.Client.Ansi;
using AzMud.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's VT102 emulation (<c>DoVT100</c>) in the tab: the rows a MUD keeps outside its scroll region (a status bar) are
/// shown in fixed panes above and below the output, updated in place; a full-screen program's alternate screen covers
/// the output; and character mode's keys follow the cursor-key and keypad modes the MUD asked for.
/// </summary>
public sealed partial class SessionViewModel
{
    private ClientSession? _screenClient;
    private IMudSession? _screenSession;

    /// <summary>The rows above the MUD's scroll region (empty: no top pane).</summary>
    [ObservableProperty] public partial IReadOnlyList<StyledLine> VtTopRows { get; private set; } = [];

    /// <summary>The rows below the MUD's scroll region (empty: no bottom pane).</summary>
    [ObservableProperty] public partial IReadOnlyList<StyledLine> VtBottomRows { get; private set; } = [];

    /// <summary>The whole alternate screen of a full-screen program, shown over the output; null on the main screen.</summary>
    [ObservableProperty] public partial IReadOnlyList<StyledLine>? VtScreenRows { get; private set; }

    /// <summary>DECCKM: in character mode the arrows send ESC O A…D.</summary>
    public bool VtCursorKeysApplication { get; private set; }

    /// <summary>DECKPAM: in character mode the numeric keypad sends ESC O p…y.</summary>
    public bool VtKeypadApplication { get; private set; }

    private void AttachScreen(ClientMudSession client)
    {
        _screenClient = client.Client;
        _screenSession = client;
        _screenClient.ScreenChanged += OnScreenChanged;
        ApplyScreen(_screenClient.ScreenDisplay);
    }

    private void DetachScreen()
    {
        if (_screenClient is { } c) c.ScreenChanged -= OnScreenChanged;
        _screenClient = null;
        _screenSession = null;
        ApplyScreen(VtDisplay.Empty);
    }

    // In order with the lines, so a status bar painted after a room shows with the room.
    private void OnScreenChanged(object? sender, VtDisplay display)
    {
        if (_screenSession is { } session) Enqueue(session, () => ApplyScreen(display));
    }

    /// <summary>Shows the VT100 screen's status rows, full screen and keyboard modes (tests call it directly).</summary>
    internal void ApplyScreen(VtDisplay display)
    {
        VtTopRows = display.Top;
        VtBottomRows = display.Bottom;
        VtScreenRows = display.Screen;
        VtCursorKeysApplication = display.CursorKeysApplication;
        VtKeypadApplication = display.KeypadApplication;
    }
}
