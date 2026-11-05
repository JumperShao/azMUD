using AzMud.Client.Mcp;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The editor for MCP's <c>dns-org-mud-moo-simpleedit</c>: the server sent text to edit (a MOO object's description, a
/// verb's code...); Save sends the edited text back with <c>dns-org-mud-moo-simpleedit-set</c> and closes, Cancel
/// discards it. The window is not modal, so the session can be used while it is open.
/// </summary>
public sealed partial class McpEditorViewModel : ViewModelBase
{
    private readonly Action<McpEditRequest, string> _send;

    public McpEditorViewModel(McpEditRequest request, string sessionName, Action<McpEditRequest, string> send)
    {
        Request = request;
        _send = send;
        Text = request.Content;
        var what = request.Name.Length > 0 ? request.Name : request.Reference;
        Title = sessionName.Length > 0 ? $"Edit {what} — {sessionName}" : $"Edit {what}";
    }

    /// <summary>What the server asked to edit.</summary>
    public McpEditRequest Request { get; }

    public string Title { get; }

    /// <summary>The server's reference, shown under the text (<c>#123.description</c>).</summary>
    public string Reference => Request.Type is { Length: > 0 } type ? $"{Request.Reference}  ({type})" : Request.Reference;

    /// <summary>A <c>string</c> value is one line: the text box does not take Enter.</summary>
    public bool AcceptsReturn => !Request.IsSingleLine;

    /// <summary>The text being edited.</summary>
    [ObservableProperty] public partial string Text { get; set; }

    /// <summary>True once Save sent the text.</summary>
    public bool Saved { get; private set; }

    public event EventHandler? CloseRequested;

    /// <summary>Sends the edited text to the server and closes.</summary>
    [RelayCommand]
    public void Save()
    {
        if (!Saved) _send(Request, Text ?? "");
        Saved = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Closes without sending anything: the server keeps its text.</summary>
    [RelayCommand]
    public void Cancel() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
