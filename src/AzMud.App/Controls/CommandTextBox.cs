using AzMud.App.Input;
using AzMud.App.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace AzMud.App.Controls;

/// <summary>
/// The command line. A TextBox that forwards Enter / Up / Down / Alt+Down / Tab / Esc and the caret position to an
/// <see cref="ICommandLineController"/>; Shift+Enter inserts a newline (the box grows up to <see cref="TextBox.MaxLines"/>),
/// Ctrl+Shift+Enter (⌘⇧↩) opens the command editor and Ctrl+Backspace clears the line (cMUD's "clear command").
/// </summary>
public sealed partial class CommandTextBox : TextBox
{
    public static readonly StyledProperty<ICommandLineController?> ControllerProperty =
        AvaloniaProperty.Register<CommandTextBox, ICommandLineController?>(nameof(Controller));

    private bool _settingText;

    /// <summary>The platform's paste modifier: ⌘ on macOS, Ctrl elsewhere.</summary>
    private static readonly KeyModifiers PasteModifier = PlatformInfo.IsMacOS ? KeyModifiers.Meta : KeyModifiers.Control;

    public CommandTextBox()
    {
        AcceptsReturn = true;
        TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        MaxLines = 8;
        // The kept command stays selected while another window (or app) has the keyboard, so Enter resends it and typing
        // replaces it when the user comes back (cMUD's AutoClear off).
        ClearSelectionOnLostFocus = false;
    }

    private (string Text, int Start, int End)? _selectionWhenLeft;

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        _selectionWhenLeft = (Text ?? "", SelectionStart, SelectionEnd);
        base.OnLostFocus(e);
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        // Switching apps and back with the keyboard (⌘Tab, ⌘`) can still reset it: put back what was selected, if the text
        // is the same and nothing was selected in between.
        if (_selectionWhenLeft is { } was && was.Text == (Text ?? "") && was.Start != was.End && SelectionStart == SelectionEnd)
        {
            SelectionStart = was.Start;
            SelectionEnd = was.End;
        }
        _selectionWhenLeft = null;
    }

    protected override Type StyleKeyOverride => typeof(TextBox);

    public ICommandLineController? Controller
    {
        get => GetValue(ControllerProperty);
        set => SetValue(ControllerProperty, value);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Shift with the paste (Ctrl+Shift+V, ⌘⇧V): the clipboard's text without colour codes.
        if (!e.Handled && e.Key == Key.V && e.KeyModifiers == (PasteModifier | KeyModifiers.Shift))
        {
            e.Handled = true;
            PastePlain();
            return;
        }
        if (Controller is { } controller && !e.Handled && HandleKey(controller, e))
        {
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        OnSpellingPropertyChanged(change); // CommandTextBox.Spelling.cs
        if (change.Property == TextProperty)
        {
            if (!_settingText) Controller?.TextEdited();
            Controller?.TextChanged(Text ?? "");
        }
        else if (change.Property == CaretIndexProperty)
        {
            Controller?.CaretMoved(CaretIndex);
        }
        else if (change.Property == ControllerProperty)
        {
            if (change.OldValue is ICommandLineEditor old) old.TextReplaceRequested -= OnReplaceRequested;
            if (change.NewValue is ICommandLineEditor editor) editor.TextReplaceRequested += OnReplaceRequested;
            (change.NewValue as ICommandLineController)?.TextChanged(Text ?? "");
        }
    }

    private void OnReplaceRequested(object? sender, CommandLineReplace e)
    {
        SetText(e.Text, e.Caret ?? e.Text.Length);
        if (e.SelectAll) SelectAll();
    }

    private bool HandleKey(ICommandLineController controller, KeyEventArgs e)
    {
        var text = Text ?? "";
        var mods = e.KeyModifiers;
        var searchModifier = mods.HasFlag(KeyModifiers.Control) || mods.HasFlag(KeyModifiers.Meta);
        switch (e.Key)
        {
            // cMUD's "Shift-Ctrl-Enter open text editor window"; on macOS ⌘⇧↩ as well as ⌃⇧↩.
            case Key.Enter when mods.HasFlag(KeyModifiers.Shift) && (mods.HasFlag(KeyModifiers.Control) || mods.HasFlag(KeyModifiers.Meta))
                                && !mods.HasFlag(KeyModifiers.Alt):
                return controller.OpenEditor(text);

            case Key.Enter when !mods.HasFlag(KeyModifiers.Shift):
                // Auto Correct: the last word typed is corrected before the line is sent.
                if (CaretIndex == text.Length && AutoCorrectAt(text.Length)) text = Text ?? "";
                var result = controller.Submit(text);
                SetText(result.Text, result.Text.Length);
                if (result.SelectAll) SelectAll();
                return true;

            case Key.Up when searchModifier:
                return Replace(controller.SearchHistory(text, older: true));
            case Key.Down when searchModifier:
                return Replace(controller.SearchHistory(text, older: false));
            case Key.Up when mods == KeyModifiers.None && IsCaretOnFirstLine(text):
                return Replace(controller.NavigateHistory(text, older: true));
            case Key.Down when mods == KeyModifiers.None && IsCaretOnLastLine(text):
                return Replace(controller.NavigateHistory(text, older: false));
            case Key.Down when mods == KeyModifiers.Alt:
                return Replace(controller.StoreInHistory(text)); // cMUD's Alt-Down: store in the history

            case Key.Tab when (mods & ~KeyModifiers.Shift) == KeyModifiers.None:
                if (controller.Complete(text, CaretIndex, outputOnly: mods.HasFlag(KeyModifiers.Shift)) is { } edit)
                    SetText(edit.Text, edit.Caret);
                return true; // never move focus away from the command line

            case Key.Escape when text.Length > 0:
            case Key.Back when mods == KeyModifiers.Control: // cMUD's "Ctrl-Backspace clear command"
                SetText("", 0);
                controller.TextEdited();
                return true;
        }
        return false;
    }

    private bool Replace(string? text)
    {
        if (text is null) return true; // swallow the key at the ends of history
        SetText(text, text.Length);
        return true;
    }

    private void SetText(string text, int caret)
    {
        _settingText = true;
        try
        {
            Text = text;
            ClearSelection();
            CaretIndex = Math.Clamp(caret, 0, text.Length);
        }
        finally { _settingText = false; }
    }

    private bool IsCaretOnFirstLine(string text) => text.LastIndexOf('\n', Math.Max(0, Math.Min(CaretIndex, text.Length) - 1)) < 0 || CaretIndex == 0;

    private bool IsCaretOnLastLine(string text) => text.IndexOf('\n', Math.Min(CaretIndex, text.Length)) < 0;
}
