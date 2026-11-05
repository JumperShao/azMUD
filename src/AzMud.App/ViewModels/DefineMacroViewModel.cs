using AzMud.App.Input;
using AzMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's "Define Macro" (Ctrl-K in cMUD: "pressing the Control-K key on the keyboard, then pressing the key you wish to
/// assign a macro to"): press the key, type its command, Save. A key that already has a macro shows its command, and
/// Save changes it; Open in Package Editor saves and shows the macro with all its options. Nothing changes until Save.
/// </summary>
public sealed partial class DefineMacroViewModel : ViewModelBase
{
    private readonly Profile _profile;
    private readonly Action<Macro> _saved;
    private readonly Action<Macro>? _openInEditor;

    /// <param name="profile">The session's profile the macro goes into.</param>
    /// <param name="saved">Called with the new or changed macro after Save (the session applies and saves it).</param>
    /// <param name="openInEditor">Shows a saved macro in the package editor.</param>
    public DefineMacroViewModel(Profile profile, Action<Macro> saved, Action<Macro>? openInEditor = null)
    {
        _profile = profile;
        _saved = saved;
        _openInEditor = openInEditor;
    }

    /// <summary>The key in zMUD notation (<c>F5</c>, <c>CTRL-A</c>, <c>KEY_PAD8</c>), as the key box writes it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave), nameof(KeyStatus))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(OpenInEditorCommand))]
    public partial string Key { get; set; } = "";

    /// <summary>The command the key runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Command { get; set; } = "";

    /// <summary>The macro the key has now, or null.</summary>
    public Macro? Existing => Key.Length == 0 ? null
        : _profile.All<Macro>().FirstOrDefault(m => ProfileKeyMacroHandler.CanonicalKey(m.Key) == ProfileKeyMacroHandler.CanonicalKey(Key));

    partial void OnKeyChanged(string value)
    {
        // A key that has a macro: its command, to change.
        if (Existing is { } macro && (Command.Length == 0 || _filledFrom is not null)) Command = macro.Script;
        _filledFrom = Existing;
    }

    private Macro? _filledFrom;

    /// <summary>What the dialog says about the key.</summary>
    public string KeyStatus => Key.Length == 0
        ? "Click in the box and press the key (with Ctrl, Alt, Shift or ⌘ if you like)."
        : Existing is { } m ? $"{Key} already has a macro{(m.Enabled ? "" : " (disabled)")}: Save changes its command." : $"{Key} has no macro yet.";

    public bool CanSave => Key.Length > 0 && Command.Trim().Length > 0;

    /// <summary>The dialog was closed with Save.</summary>
    public bool Saved { get; private set; }

    /// <summary>The macro saved, or null.</summary>
    public Macro? Result { get; private set; }

    /// <summary>Raised when the dialog should close.</summary>
    public event EventHandler? CloseRequested;

    [RelayCommand(CanExecute = nameof(CanSave))]
    public void Save()
    {
        if (!CanSave) return;
        var macro = Existing;
        if (macro is null)
        {
            macro = new Macro { Key = Key, Options = MacroOptions.Default };
            _profile.Root.Add(macro);
        }
        macro.Script = Command.Trim();
        Result = macro;
        Saved = true;
        _saved(macro);
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private bool CanOpen() => Key.Length > 0;

    /// <summary>Saves (when there is a command) and shows the macro in the package editor, with all its options.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    public void OpenInEditor()
    {
        if (CanSave) Save();
        else CloseRequested?.Invoke(this, EventArgs.Empty);
        if ((Result ?? Existing) is { } macro) _openInEditor?.Invoke(macro);
    }

    [RelayCommand]
    public void Cancel() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
