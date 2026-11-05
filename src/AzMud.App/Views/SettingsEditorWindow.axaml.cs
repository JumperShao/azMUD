using AzMud.App.Controls;
using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AzMud.App.Views;

/// <summary>
/// The package editor pane (<see cref="SettingsEditorView"/>) in a window of its own, outside a session's layout: the
/// tests and the screenshot tour show an editor this way (the app shows it as the session's Package Editor tool, floating
/// or docked). The window's menu is the pane's (the macOS menu bar); its keys are the pane's wherever the keyboard is in
/// it; closing it with unsaved edits asks Save / Discard / Cancel first; the editor's File › Close closes it.
/// </summary>
public partial class SettingsEditorWindow : Window, IPackageEditorActions
{
    private SettingsEditorViewModel? _subscribed;

    public SettingsEditorWindow()
    {
        InitializeComponent();
        // A key pressed while nothing in the pane has the keyboard (the window itself has it) is the pane's too.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Source is not Visual source || source.FindAncestorOfType<SettingsEditorView>(includeSelf: true) is null) View.HandleKey(e);
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>The editor pane.</summary>
    public SettingsEditorView View => EditorView;

    private SettingsEditorViewModel? ViewModel => DataContext as SettingsEditorViewModel;

    /// <summary>A named control of the pane (or of the window): the pane's names are in its own name scope.</summary>
    public T? FindControl<T>(string name) where T : Control =>
        ControlExtensions.FindControl<T>(this, name) ?? ControlExtensions.FindControl<T>(View, name);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is { } old) old.CloseRequested -= OnCloseRequested;
        _subscribed = ViewModel;
        if (_subscribed is { } vm) vm.CloseRequested += OnCloseRequested;
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ViewModel?.OnOpened();
        ViewModel?.RefreshLibrary();
        // The window's menu is the pane's own (set once: macOS cannot give a window another menu).
        if (NativeMenu.GetMenu(this) is null && View.MenuModel is { } menu) NativeMenu.SetMenu(this, menu);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        // The close button with unsaved edits: ask Save / Discard / Cancel first (File › Close closes it after that).
        if (ViewModel is { CanCloseNow: false } vm)
        {
            e.Cancel = true;
            _ = vm.CloseCommand.ExecuteAsync(null);
        }
    }

    // ------------------------------------------------------------------ the pane's (tests)

    /// <inheritdoc cref="SettingsEditorView.TreeMenu"/>
    internal ContextMenu? TreeMenu => View.TreeMenu;

    /// <inheritdoc cref="SettingsEditorView.TreeColumnWidth"/>
    internal GridLength TreeColumnWidth => View.TreeColumnWidth;

    /// <inheritdoc cref="SettingsEditorView.CurrentScriptEditor"/>
    internal ScriptEditor? CurrentScriptEditor => View.CurrentScriptEditor;

    internal bool FocusScriptAt(EditorCaretRequest request) => View.FocusScriptAt(request);

    public void OpenNewMenu() => View.OpenNewMenu();

    public void Undo() => View.Undo();

    public void Redo() => View.Redo();

    public Task CutAsync() => View.CutAsync();

    public Task CopyAsync() => View.CopyAsync();

    public Task PasteAsync() => View.PasteAsync();

    public void FocusSearch() => View.FocusSearch();

    public void FindInScript(bool replace) => View.FindInScript(replace);

    public void FindAgainInScript() => View.FindAgainInScript();

    public Task InsertColorAsync() => View.InsertColorAsync();
}
