using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's full-screen command editor ("Shift-Ctrl-Enter open text editor window"): the command line's text in a large
/// multi-line editor. Send (cMUD's "Ctrl-Shift-Enter send and close") sends it as the command line would, each line a
/// command, and closes; Cancel closes and the command line keeps what it had.
/// </summary>
public sealed partial class CommandEditorViewModel : ViewModelBase
{
    private readonly Action<string> _send;

    /// <param name="text">The command line's text when the editor opened.</param>
    /// <param name="send">Sends the edited text through the command line (history, then the command line resets).</param>
    public CommandEditorViewModel(string text, Action<string> send)
    {
        _send = send;
        Text = text;
    }

    /// <summary>The text being edited; its lines are separate commands, as Shift+Enter makes them on the command line.</summary>
    [ObservableProperty] public partial string Text { get; set; }

    /// <summary>The editor was closed with Send.</summary>
    public bool Sent { get; private set; }

    /// <summary>What the editor's keys are, for its hint line.</summary>
    public static string SendKeyHint => Services.PlatformInfo.IsMacOS ? "⌘⇧↩ or ⌃⇧↩ sends and closes; Esc cancels." : "Ctrl+Shift+Enter sends and closes; Esc cancels.";

    /// <summary>Raised when the editor should close.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>
    /// Sends the text and closes. Line breaks are the command line's (a line per command); the trailing ones are dropped,
    /// so a final Enter in the editor does not send an empty command.
    /// </summary>
    [RelayCommand]
    public void Send()
    {
        var text = (Text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');
        Sent = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
        _send(text);
    }

    [RelayCommand]
    public void Cancel() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
